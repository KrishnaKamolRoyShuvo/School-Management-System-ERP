using Microsoft.EntityFrameworkCore;
using Npgsql;
using Sms.Application.Common.Exceptions;
using Sms.Application.Comms;
using Sms.Application.Security;
using Sms.Contracts.Comms;
using Sms.Contracts.Portal;
using Sms.Domain.Security;
using Sms.Infrastructure.Persistence;

namespace Sms.Infrastructure.Portal;

public sealed class RolePortalService(
    SmsDbContext dbContext,
    ICurrentUserContext currentUser,
    IRolePolicyService rolePolicyService,
    ICommsAndPortalService commsService) : IRolePortalService
{
    public async Task<ParentPortalWorkspaceDto> GetParentPortalAsync(CancellationToken ct = default)
        => await BuildStudentOrGuardianPortalAsync(RoleCodes.Guardian, ct);

    public async Task<ParentPortalWorkspaceDto> GetStudentPortalAsync(CancellationToken ct = default)
        => await BuildStudentOrGuardianPortalAsync(RoleCodes.Student, ct);

    public async Task<PayStudentFeeFromPortalResponse> PayFeeFromParentPortalAsync(
        PayStudentFeeFromPortalRequest request,
        CancellationToken ct = default)
    {
        RequireAuthenticated();

        var isAllowed = await rolePolicyService.IsFeatureEnabledAsync(
            currentUser.InstitutionId, currentUser.Roles.ToList(), "guardian.fees_pay", ct);
        if (!isAllowed)
        {
            throw new DomainRuleException("NOT_FOUND", "The requested resource was not found.", 404);
        }

        if (request.Amount <= 0)
            throw new DomainRuleException("INVALID_AMOUNT", "Payment amount must be greater than zero.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        Guid branchId, enrollmentId, studentId;
        string branchCode;
        decimal netAmount, paidAmount;

        await using (var schedCmd = new NpgsqlCommand("""
            SELECT s.branch_id, b.branch_code, s.enrollment_id, e.student_id, s.net_amount, s.paid_amount
              FROM finance.student_fee_schedules s
              JOIN academics.enrollments e ON e.id = s.enrollment_id
              JOIN core.branches b ON b.id = s.branch_id
             WHERE s.id = @sid AND s.institution_id = @inst
               FOR UPDATE OF s;
            """, conn, tx))
        {
            schedCmd.Parameters.AddWithValue("sid", request.FeeScheduleId);
            schedCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await schedCmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new DomainRuleException("FEE_SCHEDULE_NOT_FOUND", "Fee schedule not found.", 404);

            branchId = r.GetGuid(0);
            branchCode = r.GetString(1);
            enrollmentId = r.GetGuid(2);
            studentId = r.GetGuid(3);
            netAmount = r.GetDecimal(4);
            paidAmount = r.GetDecimal(5);
        }

        var remaining = netAmount - paidAmount;
        if (remaining <= 0)
            throw new DomainRuleException("ALREADY_PAID", "This fee schedule is already fully paid.");

        var payNow = Math.Min(request.Amount, remaining);
        var nextPaid = paidAmount + payNow;
        var nextRemaining = netAmount - nextPaid;
        var nextStatus = nextRemaining <= 0 ? "PAID" : "PARTIALLY_PAID";

        long serial;
        await using (var cntCmd = new NpgsqlCommand("""
            INSERT INTO finance.number_counters (branch_code, last_serial)
            VALUES (@bcode, 1)
            ON CONFLICT (branch_code) DO UPDATE SET
                last_serial = finance.number_counters.last_serial + 1,
                updated_at = NOW()
            RETURNING last_serial;
            """, conn, tx))
        {
            cntCmd.Parameters.AddWithValue("bcode", branchCode);
            serial = Convert.ToInt64(await cntCmd.ExecuteScalarAsync(ct));
        }

        var receiptNo = $"{branchCode}-{serial:000000}";
        var journalId = Guid.CreateVersion7();
        var paymentId = Guid.CreateVersion7();

        await using (var jeCmd = new NpgsqlCommand("""
            INSERT INTO finance.journal_entries (
                id, institution_id, branch_id, reference_code, reference_serial,
                source_type, source_id, business_date, status
            ) VALUES (
                @jeid, @inst, @branch, @bcode, @serial,
                'FEE_COLLECTION', @payId, CURRENT_DATE, 'POSTED'
            );

            INSERT INTO finance.journal_lines (id, journal_entry_id, institution_id, branch_id, account_id, debit, credit)
            SELECT gen_random_uuid(), @jeid, @inst, @branch, id,
                   CASE WHEN code = '1010' THEN @amt ELSE 0.00 END,
                   CASE WHEN code = '4010' THEN @amt ELSE 0.00 END
              FROM finance.accounts
             WHERE institution_id = @inst AND code IN ('1010', '4010');

            INSERT INTO finance.fee_payments (
                id, institution_id, branch_id, student_id, enrollment_id, idempotency_key,
                receipt_number, payment_channel, total_paid_bdt, advance_credit_bdt, journal_entry_id, paid_by_user_id
            ) VALUES (
                @payId, @inst, @branch, @sid, @eid, @idem,
                @rec, @chan, @amt, 0.00, @jeid, @actor
            );

            UPDATE finance.student_fee_schedules
               SET paid_amount = @nextPaid,
                   status = @nextStatus,
                   paid_receipt_number = @rec
             WHERE id = @schedId;
            """, conn, tx))
        {
            jeCmd.Parameters.AddWithValue("jeid", journalId);
            jeCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            jeCmd.Parameters.AddWithValue("branch", branchId);
            jeCmd.Parameters.AddWithValue("bcode", branchCode);
            jeCmd.Parameters.AddWithValue("serial", serial);
            jeCmd.Parameters.AddWithValue("payId", paymentId);
            jeCmd.Parameters.AddWithValue("amt", payNow);
            jeCmd.Parameters.AddWithValue("sid", studentId);
            jeCmd.Parameters.AddWithValue("eid", enrollmentId);
            jeCmd.Parameters.AddWithValue("idem", $"PORTAL-{paymentId:N}");
            jeCmd.Parameters.AddWithValue("rec", receiptNo);
            jeCmd.Parameters.AddWithValue("chan", string.Equals(request.PaymentMethod?.Trim(), "CounterCash", StringComparison.OrdinalIgnoreCase) ? "CounterCash" : "OnlineSimulated");
            jeCmd.Parameters.AddWithValue("actor", currentUser.UserId);
            jeCmd.Parameters.AddWithValue("nextPaid", nextPaid);
            jeCmd.Parameters.AddWithValue("nextStatus", nextStatus);
            jeCmd.Parameters.AddWithValue("schedId", request.FeeScheduleId);
            await jeCmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
        return new PayStudentFeeFromPortalResponse(paymentId, receiptNo, payNow, nextRemaining, nextStatus);
    }

    public async Task<TeacherPortalWorkspaceDto> GetTeacherPortalAsync(CancellationToken ct = default)
    {
        RequireAuthenticated();
        var enabled = await rolePolicyService.GetEffectiveEnabledFeaturesForUserAsync(
            currentUser.InstitutionId, currentUser.Roles.ToList(), ct);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var timetable = new List<PortalTimetableSlotDto>();
        if (enabled.Contains("teacher.timetable_view", StringComparer.OrdinalIgnoreCase))
        {
            await using var ttCmd = new NpgsqlCommand("""
                SELECT CASE ts.day_of_week
                           WHEN 0 THEN 'Sunday'
                           WHEN 1 THEN 'Monday'
                           WHEN 2 THEN 'Tuesday'
                           WHEN 3 THEN 'Wednesday'
                           WHEN 4 THEN 'Thursday'
                           WHEN 5 THEN 'Friday'
                           ELSE 'Saturday'
                       END,
                       sp.period_number, TO_CHAR(sp.start_time, 'HH24:MI'), TO_CHAR(sp.end_time, 'HH24:MI'),
                       sub.name_en, sub.name_bn, cr.room_code, COALESCE(p.name_en, 'Teacher')
                  FROM academics.timetable_slots ts
                  JOIN academics.shift_periods sp ON sp.id = ts.period_id
                  JOIN academics.subjects sub ON sub.id = ts.subject_id
                  JOIN academics.classrooms cr ON cr.id = ts.room_id
                  LEFT JOIN people.employees emp ON emp.id = ts.teacher_employee_id
                  LEFT JOIN people.persons p ON p.id = emp.person_id
                 WHERE ts.institution_id = @inst AND ts.is_active = TRUE
                 ORDER BY ts.day_of_week, sp.period_number
                 LIMIT 25;
                """, conn);
            ttCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await ttCmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                timetable.Add(new PortalTimetableSlotDto(
                    r.GetString(0), r.GetInt32(1), r.GetString(2), r.GetString(3),
                    r.GetString(4), r.GetString(5), r.GetString(6), r.GetString(7)));
            }
        }

        var examRoutine = new List<PortalExamRoutineItemDto>();
        if (enabled.Contains("teacher.exams_routine", StringComparer.OrdinalIgnoreCase))
        {
            examRoutine = await LoadExamRoutineAsync(conn, currentUser.InstitutionId, classId: null, ct);
        }

        var sections = new List<TeacherSectionSummaryDto>();
        if (enabled.Contains("teacher.sections_roster", StringComparer.OrdinalIgnoreCase))
        {
            await using var secCmd = new NpgsqlCommand("""
                SELECT sec.id, cls.name_en, cls.name_bn, sec.name,
                       (SELECT COUNT(*)::int FROM academics.enrollments e WHERE e.section_id = sec.id AND e.status = 'Active')
                  FROM academics.sections sec
                  JOIN academics.academic_classes cls ON cls.id = sec.class_id
                 WHERE sec.institution_id = @inst
                 ORDER BY cls.sort_order, sec.name;
                """, conn);
            secCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var sr = await secCmd.ExecuteReaderAsync(ct);
            while (await sr.ReadAsync(ct))
            {
                sections.Add(new TeacherSectionSummaryDto(
                    sr.GetGuid(0), sr.GetString(1), sr.GetString(2), sr.GetString(3), sr.GetInt32(4)));
            }
        }

        int present = 0, late = 0, total = 0;
        if (enabled.Contains("teacher.attendance_mark", StringComparer.OrdinalIgnoreCase))
        {
            await using var attCmd = new NpgsqlCommand("""
                SELECT COUNT(*) FILTER (WHERE status = 'Present')::int,
                       COUNT(*) FILTER (WHERE status = 'Late')::int,
                       COUNT(*)::int
                  FROM attendance.student_attendance_records
                 WHERE institution_id = @inst;
                """, conn);
            attCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var ar = await attCmd.ExecuteReaderAsync(ct);
            if (await ar.ReadAsync(ct))
            {
                present = ar.GetInt32(0);
                late = ar.GetInt32(1);
                total = ar.GetInt32(2);
            }
        }

        var portal = await commsService.GetMyPortalDashboardAsync(ct);
        return new TeacherPortalWorkspaceDto(
            currentUser.UserId,
            currentUser.Username,
            enabled,
            timetable,
            examRoutine,
            sections,
            present,
            late,
            total,
            enabled.Contains("teacher.notices", StringComparer.OrdinalIgnoreCase) ? portal.VisibleNotices : []);
    }

    private async Task<ParentPortalWorkspaceDto> BuildStudentOrGuardianPortalAsync(string rolePrefix, CancellationToken ct)
    {
        RequireAuthenticated();
        var prefix = rolePrefix == RoleCodes.Student ? "student" : "guardian";
        var enabled = await rolePolicyService.GetEffectiveEnabledFeaturesForUserAsync(
            currentUser.InstitutionId, currentUser.Roles.ToList(), ct);

        bool Has(string suffix) => enabled.Contains($"{prefix}.{suffix}", StringComparer.OrdinalIgnoreCase);

        var portal = await commsService.GetMyPortalDashboardAsync(ct);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var children = new List<StudentAcademicSnapshotDto>();
        var limit = rolePrefix == RoleCodes.Student ? 1 : (Has("child_switcher") ? 3 : 1);

        var studentRows = new List<(Guid StudentId, Guid EnrollmentId, string Code, string NameEn, string NameBn, Guid ClassId, string ClassEn, string ClassBn, Guid SectionId, string SecName, int Roll)>();
        await using (var sCmd = new NpgsqlCommand("""
            SELECT st.id, e.id, st.student_code, p.name_en, p.name_bn,
                   cls.id, cls.name_en, cls.name_bn, sec.id, sec.name, e.roll_number
              FROM people.students st
              JOIN people.persons p ON p.id = st.person_id
              JOIN academics.enrollments e ON e.student_id = st.id AND e.status = 'Active'
              JOIN academics.academic_classes cls ON cls.id = e.class_id
              JOIN academics.sections sec ON sec.id = e.section_id
             WHERE st.institution_id = @inst
             ORDER BY cls.sort_order, e.roll_number
             LIMIT @lim;
            """, conn))
        {
            sCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            sCmd.Parameters.AddWithValue("lim", limit);
            await using var sr = await sCmd.ExecuteReaderAsync(ct);
            while (await sr.ReadAsync(ct))
            {
                studentRows.Add((
                    sr.GetGuid(0), sr.GetGuid(1), sr.GetString(2), sr.GetString(3), sr.GetString(4),
                    sr.GetGuid(5), sr.GetString(6), sr.GetString(7), sr.GetGuid(8), sr.GetString(9), sr.GetInt32(10)));
            }
        }

        foreach (var st in studentRows)
        {
            int presentDays = 0, lateDays = 0, absentDays = 0;
            decimal attPct = 0m;
            if (Has("attendance"))
            {
                await using var aCmd = new NpgsqlCommand("""
                    SELECT COUNT(*) FILTER (WHERE status = 'Present')::int,
                           COUNT(*) FILTER (WHERE status = 'Late')::int,
                           COUNT(*) FILTER (WHERE status = 'Absent')::int,
                           COUNT(*)::int
                      FROM attendance.student_attendance_records
                     WHERE institution_id = @inst AND student_id = @sid;
                    """, conn);
                aCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
                aCmd.Parameters.AddWithValue("sid", st.StudentId);
                await using var ar = await aCmd.ExecuteReaderAsync(ct);
                if (await ar.ReadAsync(ct))
                {
                    presentDays = ar.GetInt32(0);
                    lateDays = ar.GetInt32(1);
                    absentDays = ar.GetInt32(2);
                    var tot = ar.GetInt32(3);
                    attPct = tot == 0 ? 100m : Math.Round((presentDays + lateDays) * 100m / tot, 1);
                }
            }

            var routine = Has("class_routine")
                ? await LoadSectionTimetableAsync(conn, currentUser.InstitutionId, st.SectionId, ct)
                : [];

            var examRoutine = Has("exam_routine")
                ? await LoadExamRoutineAsync(conn, currentUser.InstitutionId, st.ClassId, ct)
                : [];

            var results = Has("results")
                ? await LoadPublishedResultsAsync(conn, currentUser.InstitutionId, st.StudentId, ct)
                : [];

            var fees = Has("fees_view")
                ? await LoadFeeSchedulesAsync(conn, currentUser.InstitutionId, st.EnrollmentId, ct)
                : [];

            var transport = await LoadTransportAssignmentAsync(conn, currentUser.InstitutionId, st.EnrollmentId, ct);
            var homework = await LoadHomeworkAsync(conn, currentUser.InstitutionId, st.SectionId, st.StudentId, ct);
            var leaves = await LoadStudentLeavesAsync(conn, currentUser.InstitutionId, st.StudentId, ct);
            var directMessages = await LoadDirectMessagesAsync(conn, currentUser.InstitutionId, st.StudentId, ct);

            children.Add(new StudentAcademicSnapshotDto(
                st.StudentId, st.EnrollmentId, st.Code, st.NameEn, st.NameBn,
                st.ClassEn, st.ClassBn, st.SecName, st.Roll,
                attPct, presentDays, lateDays, absentDays,
                routine, examRoutine, results, fees,
                transport, homework, leaves, directMessages));
        }

        return new ParentPortalWorkspaceDto(
            currentUser.UserId,
            currentUser.Username,
            rolePrefix,
            enabled,
            ResultsLocked: !Has("results"),
            FeesPayLocked: rolePrefix == RoleCodes.Guardian && !Has("fees_pay"),
            Children: children,
            VisibleNotices: Has("notices") ? portal.VisibleNotices : [],
            RecentNotifications: portal.RecentNotifications);
    }

    private static async Task<List<PortalTimetableSlotDto>> LoadSectionTimetableAsync(
        NpgsqlConnection conn, Guid institutionId, Guid sectionId, CancellationToken ct)
    {
        var list = new List<PortalTimetableSlotDto>();
        await using var cmd = new NpgsqlCommand("""
            SELECT CASE ts.day_of_week
                       WHEN 0 THEN 'Sunday'
                       WHEN 1 THEN 'Monday'
                       WHEN 2 THEN 'Tuesday'
                       WHEN 3 THEN 'Wednesday'
                       WHEN 4 THEN 'Thursday'
                       WHEN 5 THEN 'Friday'
                       ELSE 'Saturday'
                   END,
                   sp.period_number, TO_CHAR(sp.start_time, 'HH24:MI'), TO_CHAR(sp.end_time, 'HH24:MI'),
                   sub.name_en, sub.name_bn, cr.room_code, COALESCE(p.name_en, 'Faculty')
              FROM academics.timetable_slots ts
              JOIN academics.shift_periods sp ON sp.id = ts.period_id
              JOIN academics.subjects sub ON sub.id = ts.subject_id
              JOIN academics.classrooms cr ON cr.id = ts.room_id
              LEFT JOIN people.employees emp ON emp.id = ts.teacher_employee_id
              LEFT JOIN people.persons p ON p.id = emp.person_id
             WHERE ts.institution_id = @inst AND ts.section_id = @sec AND ts.is_active = TRUE
             ORDER BY ts.day_of_week, sp.period_number;
            """, conn);
        cmd.Parameters.AddWithValue("inst", institutionId);
        cmd.Parameters.AddWithValue("sec", sectionId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new PortalTimetableSlotDto(
                r.GetString(0), r.GetInt32(1), r.GetString(2), r.GetString(3),
                r.GetString(4), r.GetString(5), r.GetString(6), r.GetString(7)));
        }
        return list;
    }

    private static async Task<List<PortalExamRoutineItemDto>> LoadExamRoutineAsync(
        NpgsqlConnection conn, Guid institutionId, Guid? classId, CancellationToken ct)
    {
        var list = new List<PortalExamRoutineItemDto>();
        await using var cmd = new NpgsqlCommand("""
            SELECT t.name_en, t.name_bn, sub.name_en, sub.name_bn,
                   TO_CHAR(er.exam_date, 'YYYY-MM-DD'), TO_CHAR(er.start_time, 'HH24:MI'), COALESCE(er.room_label, 'TBA')
              FROM exams.exam_routine_entries er
              JOIN exams.exam_terms t ON t.id = er.exam_term_id
              JOIN academics.subjects sub ON sub.id = er.subject_id
             WHERE t.institution_id = @inst
               AND (@cls IS NULL OR t.class_id = @cls)
             ORDER BY er.exam_date, er.start_time;
            """, conn);
        cmd.Parameters.AddWithValue("inst", institutionId);
        cmd.Parameters.Add(new NpgsqlParameter("cls", NpgsqlTypes.NpgsqlDbType.Uuid) { Value = (object?)classId ?? DBNull.Value });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new PortalExamRoutineItemDto(
                r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3),
                r.GetString(4), r.GetString(5), r.GetString(6)));
        }
        return list;
    }

    private static async Task<List<PortalTermResultDto>> LoadPublishedResultsAsync(
        NpgsqlConnection conn, Guid institutionId, Guid studentId, CancellationToken ct)
    {
        var terms = new List<(Guid TermId, string NameEn, string NameBn, decimal Total, decimal MaxTotal, decimal Gpa, string Grade)>();
        await using (var tCmd = new NpgsqlCommand("""
            SELECT t.id, t.name_en, t.name_bn, pr.total_obtained, pr.total_max, pr.gpa, pr.letter_grade
              FROM exams.published_results pr
              JOIN exams.exam_terms t ON t.id = pr.exam_term_id
             WHERE t.institution_id = @inst AND pr.student_id = @sid
             ORDER BY pr.published_at ASC;
            """, conn))
        {
            tCmd.Parameters.AddWithValue("inst", institutionId);
            tCmd.Parameters.AddWithValue("sid", studentId);
            await using var tr = await tCmd.ExecuteReaderAsync(ct);
            while (await tr.ReadAsync(ct))
            {
                terms.Add((tr.GetGuid(0), tr.GetString(1), tr.GetString(2), tr.GetDecimal(3), tr.GetDecimal(4), tr.GetDecimal(5), tr.GetString(6)));
            }
        }

        var results = new List<PortalTermResultDto>();
        foreach (var term in terms)
        {
            var marks = new List<PortalSubjectMarkDto>();
            await using (var mCmd = new NpgsqlCommand("""
                SELECT sub.code, sub.name_en, sub.name_bn, (sm.cq_obtained + sm.mcq_obtained + sm.practical_obtained)
                  FROM exams.student_marks sm
                  JOIN academics.subjects sub ON sub.id = sm.subject_id
                 WHERE sm.institution_id = @inst AND sm.exam_term_id = @tid AND sm.student_id = @sid
                 ORDER BY sub.code;
                """, conn))
            {
                mCmd.Parameters.AddWithValue("inst", institutionId);
                mCmd.Parameters.AddWithValue("tid", term.TermId);
                mCmd.Parameters.AddWithValue("sid", studentId);
                await using var mr = await mCmd.ExecuteReaderAsync(ct);
                while (await mr.ReadAsync(ct))
                {
                    var score = mr.GetDecimal(3);
                    var (lg, gp) = score switch
                    {
                        >= 80m => ("A+", 5.00m),
                        >= 70m => ("A", 4.00m),
                        >= 60m => ("A-", 3.50m),
                        >= 50m => ("B", 3.00m),
                        >= 33m => ("C", 2.00m),
                        _ => ("F", 0.00m)
                    };
                    marks.Add(new PortalSubjectMarkDto(mr.GetString(0), mr.GetString(1), mr.GetString(2), score, 100m, lg, gp));
                }
            }

            results.Add(new PortalTermResultDto(
                term.TermId, term.NameEn, term.NameBn, term.Total,
                term.MaxTotal > 0 ? term.MaxTotal : (marks.Count > 0 ? marks.Count * 100m : 400m), term.Gpa, term.Grade, marks));
        }

        return results;
    }

    private static async Task<List<PortalFeeItemDto>> LoadFeeSchedulesAsync(
        NpgsqlConnection conn, Guid institutionId, Guid enrollmentId, CancellationToken ct)
    {
        var list = new List<PortalFeeItemDto>();
        await using var cmd = new NpgsqlCommand("""
            SELECT id, fee_type, billing_year_month, net_amount, paid_amount, status
              FROM finance.student_fee_schedules
             WHERE institution_id = @inst AND enrollment_id = @eid
             ORDER BY billing_year_month DESC, fee_type;
            """, conn);
        cmd.Parameters.AddWithValue("inst", institutionId);
        cmd.Parameters.AddWithValue("eid", enrollmentId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var net = r.GetDecimal(3);
            var paid = r.GetDecimal(4);
            list.Add(new PortalFeeItemDto(
                r.GetGuid(0), r.GetString(1), r.GetString(2),
                net, paid, Math.Max(0m, net - paid), r.GetString(5)));
        }
        return list;
    }

    private void RequireAuthenticated()
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");
    }

    private static async Task<PortalTransportAssignmentDto?> LoadTransportAssignmentAsync(
        NpgsqlConnection conn, Guid institutionId, Guid enrollmentId, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("""
            SELECT r.route_name_en, rs.stop_name_en, v.vehicle_code,
                   TO_CHAR(rs.pickup_time, 'HH24:MI'), TO_CHAR(rs.dropoff_time, 'HH24:MI')
              FROM transport.student_assignments sa
              JOIN transport.routes r ON r.id = sa.route_id
              JOIN transport.route_stops rs ON rs.id = sa.stop_id
              JOIN transport.vehicles v ON v.id = r.vehicle_id
             WHERE sa.institution_id = @inst AND sa.enrollment_id = @eid AND sa.status = 'Active'
             LIMIT 1;
            """, conn);
        cmd.Parameters.AddWithValue("inst", institutionId);
        cmd.Parameters.AddWithValue("eid", enrollmentId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct))
            return null;
        return new PortalTransportAssignmentDto(
            r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4));
    }

    private static async Task<List<PortalHomeworkItemDto>> LoadHomeworkAsync(
        NpgsqlConnection conn, Guid institutionId, Guid sectionId, Guid studentId, CancellationToken ct)
    {
        var list = new List<PortalHomeworkItemDto>();
        await using var cmd = new NpgsqlCommand("""
            SELECT h.id, COALESCE(sub.name_en, 'General'), h.title_en, h.title_bn,
                   h.instructions, h.due_date, COALESCE(hs.status, 'Pending')
              FROM academics.homework_assignments h
              LEFT JOIN academics.subjects sub ON sub.id = h.subject_id
              LEFT JOIN academics.homework_submissions hs ON hs.assignment_id = h.id AND hs.student_id = @sid
             WHERE h.institution_id = @inst AND h.section_id = @sec
             ORDER BY h.due_date DESC, h.created_at DESC
             LIMIT 25;
            """, conn);
        cmd.Parameters.AddWithValue("inst", institutionId);
        cmd.Parameters.AddWithValue("sec", sectionId);
        cmd.Parameters.AddWithValue("sid", studentId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new PortalHomeworkItemDto(
                r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3),
                r.GetString(4), r.GetFieldValue<DateOnly>(5), r.GetString(6)));
        }
        return list;
    }

    private static async Task<List<PortalStudentLeaveDto>> LoadStudentLeavesAsync(
        NpgsqlConnection conn, Guid institutionId, Guid studentId, CancellationToken ct)
    {
        var list = new List<PortalStudentLeaveDto>();
        await using var cmd = new NpgsqlCommand("""
            SELECT id, from_date, to_date, reason, status
              FROM attendance.student_leave_applications
             WHERE institution_id = @inst AND student_id = @sid
             ORDER BY created_at DESC
             LIMIT 20;
            """, conn);
        cmd.Parameters.AddWithValue("inst", institutionId);
        cmd.Parameters.AddWithValue("sid", studentId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new PortalStudentLeaveDto(
                r.GetGuid(0), r.GetFieldValue<DateOnly>(1), r.GetFieldValue<DateOnly>(2),
                r.GetString(3), r.GetString(4)));
        }
        return list;
    }

    private static async Task<List<PortalDirectMessageDto>> LoadDirectMessagesAsync(
        NpgsqlConnection conn, Guid institutionId, Guid studentId, CancellationToken ct)
    {
        var list = new List<PortalDirectMessageDto>();
        await using var cmd = new NpgsqlCommand("""
            SELECT id, sender_role, sender_name, message_body, sent_at
              FROM comms.direct_messages
             WHERE institution_id = @inst AND student_id = @sid
             ORDER BY sent_at ASC
             LIMIT 50;
            """, conn);
        cmd.Parameters.AddWithValue("inst", institutionId);
        cmd.Parameters.AddWithValue("sid", studentId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new PortalDirectMessageDto(
                r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3),
                r.GetFieldValue<DateTimeOffset>(4)));
        }
        return list;
    }
}
