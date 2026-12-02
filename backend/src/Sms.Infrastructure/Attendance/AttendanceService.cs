using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using Sms.Application.Attendance;
using Sms.Application.Common.Exceptions;
using Sms.Application.Common.Interfaces;
using Sms.Application.Security;
using Sms.Contracts.Attendance;
using Sms.Domain.Attendance;
using Sms.Domain.Security;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Sms.Infrastructure.Vault;

namespace Sms.Infrastructure.Attendance;

public sealed class AttendanceService(
    SmsDbContext dbContext,
    ICurrentUserContext currentUser,
    INodeConfiguration nodeConfig,
    AesGcmFieldEncryptionService encryptionService) : IAttendanceService
{
    public async Task<AttendanceOverviewDto> GetOverviewAsync(Guid? branchId = null, CancellationToken ct = default)
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");

        if (!currentUser.HasPermission(PermissionCodes.AttendanceMark) &&
            !currentUser.HasPermission(PermissionCodes.AttendanceApproveCorrection) &&
            !currentUser.HasPermission(PermissionCodes.AttendanceStaffManage))
        {
            throw new ForbiddenDomainException("PERMISSION_DENIED", $"Missing permission: {PermissionCodes.AttendanceMark}");
        }

        if (branchId.HasValue && !currentUser.CanAccessBranch(branchId.Value))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var allowed = currentUser.AllowedBranchIds.ToArray();
        var sessAllowed = allowed.Length > 0 ? "AND s.branch_id = ANY(@allowed)" : string.Empty;
        var corrAllowed = allowed.Length > 0 ? "AND c.branch_id = ANY(@allowed)" : string.Empty;
        var staffAllowed = allowed.Length > 0 ? "AND sa.branch_id = ANY(@allowed)" : string.Empty;

        var sessions = new List<AttendanceSessionSummaryDto>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT s.id, s.branch_id, s.section_id, sec.name, cls.name_en, acs.code,
                   s.subject_id, sub.code, s.attendance_date, s.mode,
                   COUNT(*) FILTER (WHERE r.status = 'Present')::int,
                   COUNT(*) FILTER (WHERE r.status = 'Late')::int,
                   COUNT(*) FILTER (WHERE r.status = 'Absent')::int,
                   COUNT(*) FILTER (WHERE r.status = 'Excused')::int
              FROM attendance.student_attendance_sessions s
              JOIN academics.sections sec ON sec.id = s.section_id
              JOIN academics.academic_classes cls ON cls.id = sec.class_id
              JOIN academics.academic_sessions acs ON acs.id = s.academic_session_id
              LEFT JOIN academics.subjects sub ON sub.id = s.subject_id
              LEFT JOIN attendance.student_attendance_records r ON r.session_id = s.id
             WHERE s.institution_id = @inst
               AND (CAST(@branch AS uuid) IS NULL OR s.branch_id = CAST(@branch AS uuid))
               {sessAllowed}
             GROUP BY s.id, s.branch_id, s.section_id, sec.name, cls.name_en, acs.code, s.subject_id, sub.code, s.attendance_date, s.mode, s.created_at
             ORDER BY s.attendance_date DESC, s.created_at DESC
             LIMIT 50;
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.Add(new NpgsqlParameter("branch", NpgsqlDbType.Uuid) { Value = (object?)branchId ?? DBNull.Value });
            if (allowed.Length > 0)
                cmd.Parameters.Add(new NpgsqlParameter("allowed", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = allowed });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                sessions.Add(new AttendanceSessionSummaryDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetString(3), r.GetString(4), r.GetString(5),
                    r.IsDBNull(6) ? null : r.GetGuid(6), r.IsDBNull(7) ? null : r.GetString(7),
                    r.GetFieldValue<DateOnly>(8), r.GetString(9),
                    r.GetInt32(10), r.GetInt32(11), r.GetInt32(12), r.GetInt32(13)));
            }
        }

        var records = new List<AttendanceRecordListItemDto>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT r.id, r.session_id, s.attendance_date, r.student_id, st.student_code,
                   p.name_en, p.name_bn, r.status, r.original_status, r.remarks
              FROM attendance.student_attendance_records r
              JOIN attendance.student_attendance_sessions s ON s.id = r.session_id
              JOIN people.students st ON st.id = r.student_id
              JOIN people.persons p ON p.id = st.person_id
             WHERE s.institution_id = @inst
               AND (CAST(@branch AS uuid) IS NULL OR s.branch_id = CAST(@branch AS uuid))
               {sessAllowed}
             ORDER BY s.attendance_date DESC, r.marked_at DESC
             LIMIT 100;
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.Add(new NpgsqlParameter("branch", NpgsqlDbType.Uuid) { Value = (object?)branchId ?? DBNull.Value });
            if (allowed.Length > 0)
                cmd.Parameters.Add(new NpgsqlParameter("allowed", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = allowed });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                records.Add(new AttendanceRecordListItemDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetFieldValue<DateOnly>(2), r.GetGuid(3), r.GetString(4),
                    r.GetString(5), r.GetString(6), r.GetString(7), r.GetString(8),
                    r.IsDBNull(9) ? null : r.GetString(9)));
            }
        }

        var corrections = new List<AttendanceCorrectionListItemDto>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT c.id, c.attendance_record_id, c.student_id, st.student_code, p.name_en,
                   c.original_status, c.requested_status, c.status, c.reason, c.requested_by_user_id, c.review_note
              FROM attendance.correction_requests c
              JOIN people.students st ON st.id = c.student_id
              JOIN people.persons p ON p.id = st.person_id
             WHERE c.institution_id = @inst
               AND (CAST(@branch AS uuid) IS NULL OR c.branch_id = CAST(@branch AS uuid))
               {corrAllowed}
             ORDER BY c.requested_at DESC
             LIMIT 50;
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.Add(new NpgsqlParameter("branch", NpgsqlDbType.Uuid) { Value = (object?)branchId ?? DBNull.Value });
            if (allowed.Length > 0)
                cmd.Parameters.Add(new NpgsqlParameter("allowed", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = allowed });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                corrections.Add(new AttendanceCorrectionListItemDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetString(3), r.GetString(4),
                    r.GetString(5), r.GetString(6), r.GetString(7), r.GetString(8),
                    r.GetGuid(9), r.IsDBNull(10) ? null : r.GetString(10)));
            }
        }

        var staff = new List<StaffAttendanceListItemDto>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT sa.id, sa.employee_id, e.employee_code, p.name_en, sa.attendance_date, sa.status, sa.remarks
              FROM attendance.staff_attendance_records sa
              JOIN people.employees e ON e.id = sa.employee_id
              JOIN people.persons p ON p.id = e.person_id
             WHERE sa.institution_id = @inst
               AND (CAST(@branch AS uuid) IS NULL OR sa.branch_id = CAST(@branch AS uuid))
               {staffAllowed}
             ORDER BY sa.attendance_date DESC, sa.created_at DESC
             LIMIT 50;
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.Add(new NpgsqlParameter("branch", NpgsqlDbType.Uuid) { Value = (object?)branchId ?? DBNull.Value });
            if (allowed.Length > 0)
                cmd.Parameters.Add(new NpgsqlParameter("allowed", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = allowed });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                staff.Add(new StaffAttendanceListItemDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetString(3),
                    r.GetFieldValue<DateOnly>(4), r.GetString(5), r.IsDBNull(6) ? null : r.GetString(6)));
            }
        }

        return new AttendanceOverviewDto(sessions, records, corrections, staff);
    }

    public async Task<TeacherAssignmentDto> AssignTeacherAsync(AssignTeacherRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.AcademicsStructureManage);
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var id = Guid.CreateVersion7();
        await using var cmd = new NpgsqlCommand("""
            INSERT INTO academics.teacher_assignments (
                id, institution_id, branch_id, academic_session_id, employee_id, section_id, subject_id, is_class_teacher, is_active
            ) VALUES (
                @id, @inst, @branch, @sess, @emp, @sec, @sub, @ct, TRUE
            )
            ON CONFLICT (academic_session_id, employee_id, section_id, subject_id) DO UPDATE SET
                is_class_teacher = EXCLUDED.is_class_teacher,
                is_active = TRUE
            RETURNING id;
            """, conn);
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        cmd.Parameters.AddWithValue("branch", request.BranchId);
        cmd.Parameters.AddWithValue("sess", request.AcademicSessionId);
        cmd.Parameters.AddWithValue("emp", request.EmployeeId);
        cmd.Parameters.AddWithValue("sec", request.SectionId);
        cmd.Parameters.AddWithValue("sub", request.SubjectId);
        cmd.Parameters.AddWithValue("ct", request.IsClassTeacher);
        var savedId = (Guid)(await cmd.ExecuteScalarAsync(ct))!;

        return new TeacherAssignmentDto(
            savedId, request.BranchId, request.AcademicSessionId,
            request.EmployeeId, request.SectionId, request.SubjectId, request.IsClassTeacher);
    }

    public async Task<StudentAttendanceSessionDto> MarkStudentAttendanceAsync(MarkStudentAttendanceRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.AttendanceMark);
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        if (request.Mode is not ("Daily" or "SubjectWise"))
            throw new DomainRuleException("INVALID_ATTENDANCE_MODE", "Mode must be 'Daily' or 'SubjectWise'.");
        if (request.Mode == "SubjectWise" && !request.SubjectId.HasValue)
            throw new DomainRuleException("SUBJECT_REQUIRED", "SubjectId is required for SubjectWise attendance.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        var isAdmin = currentUser.Roles.Contains(RoleCodes.SuperAdmin) ||
                      currentUser.Roles.Contains(RoleCodes.Owner) ||
                      currentUser.Roles.Contains(RoleCodes.BranchAdmin);

        var hasMatchingAssignment = false;
        if (!isAdmin)
        {
            await using var assignCmd = new NpgsqlCommand("""
                SELECT 1
                  FROM academics.teacher_assignments ta
                  JOIN people.employees e ON e.id = ta.employee_id
                 WHERE ta.institution_id = @inst
                   AND e.user_account_id = @uid
                   AND ta.academic_session_id = @sess
                   AND ta.section_id = @sec
                   AND ta.is_active = TRUE
                   AND (
                       (@mode = 'Daily' AND ta.is_class_teacher = TRUE)
                       OR (@mode = 'SubjectWise' AND ta.subject_id = CAST(@sub AS UUID))
                   )
                 LIMIT 1;
                """, conn, tx);
            assignCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            assignCmd.Parameters.AddWithValue("uid", currentUser.UserId);
            assignCmd.Parameters.AddWithValue("sess", request.AcademicSessionId);
            assignCmd.Parameters.AddWithValue("sec", request.SectionId);
            assignCmd.Parameters.AddWithValue("mode", request.Mode);
            assignCmd.Parameters.Add(new NpgsqlParameter("sub", NpgsqlDbType.Uuid) { Value = (object?)request.SubjectId ?? DBNull.Value });
            hasMatchingAssignment = (await assignCmd.ExecuteScalarAsync(ct)) is not null;
        }

        if (!TeacherAttendanceAuthorizationPolicy.CanMark(isAdmin, hasMatchingAssignment, request.Mode))
            throw new ForbiddenDomainException("TEACHER_NOT_ASSIGNED", "You are not assigned to mark attendance for this section/subject.");

        // Serialize concurrent submissions for the exact same section + date + mode/subject
        var lockKey = $"att_{request.SectionId}_{request.AttendanceDate:yyyy-MM-dd}_{(request.SubjectId?.ToString() ?? "daily")}";
        await using (var lockCmd = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended(@lkey, 601));", conn, tx))
        {
            lockCmd.Parameters.AddWithValue("lkey", lockKey);
            await lockCmd.ExecuteNonQueryAsync(ct);
        }

        Guid sessionId;
        var upsertSessionSql = request.Mode == "Daily"
            ? """
              INSERT INTO attendance.student_attendance_sessions (
                  id, institution_id, branch_id, academic_session_id, section_id, subject_id,
                  attendance_date, mode, taken_by_user_id, is_offline_lan_entry, origin_node_id
              ) VALUES (
                  @id, @inst, @branch, @sess, @sec, NULL,
                  @dt, 'Daily', @actor, @lan, @node
              )
              ON CONFLICT (section_id, attendance_date) WHERE mode = 'Daily'
              DO UPDATE SET updated_at = NOW(), taken_by_user_id = EXCLUDED.taken_by_user_id
              RETURNING id;
              """
            : """
              INSERT INTO attendance.student_attendance_sessions (
                  id, institution_id, branch_id, academic_session_id, section_id, subject_id,
                  attendance_date, mode, taken_by_user_id, is_offline_lan_entry, origin_node_id
              ) VALUES (
                  @id, @inst, @branch, @sess, @sec, @sub,
                  @dt, 'SubjectWise', @actor, @lan, @node
              )
              ON CONFLICT (section_id, subject_id, attendance_date) WHERE mode = 'SubjectWise' AND subject_id IS NOT NULL
              DO UPDATE SET updated_at = NOW(), taken_by_user_id = EXCLUDED.taken_by_user_id
              RETURNING id;
              """;

        await using (var sCmd = new NpgsqlCommand(upsertSessionSql, conn, tx))
        {
            sCmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
            sCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            sCmd.Parameters.AddWithValue("branch", request.BranchId);
            sCmd.Parameters.AddWithValue("sess", request.AcademicSessionId);
            sCmd.Parameters.AddWithValue("sec", request.SectionId);
            sCmd.Parameters.Add(new NpgsqlParameter("sub", NpgsqlDbType.Uuid) { Value = (object?)request.SubjectId ?? DBNull.Value });
            sCmd.Parameters.AddWithValue("dt", request.AttendanceDate);
            sCmd.Parameters.AddWithValue("actor", currentUser.UserId);
            sCmd.Parameters.AddWithValue("lan", request.IsOfflineLanEntry);
            sCmd.Parameters.AddWithValue("node", nodeConfig.NodeId);
            sessionId = (Guid)(await sCmd.ExecuteScalarAsync(ct))!;
        }

        var records = new List<StudentAttendanceRecordDto>(request.Entries.Count);
        var jobsEnqueued = 0;

        foreach (var entry in request.Entries)
        {
            if (entry.Status is not ("Present" or "Absent" or "Late" or "Excused"))
                throw new DomainRuleException("INVALID_ATTENDANCE_STATUS", $"Unsupported attendance status '{entry.Status}'.");

            Guid recordId;
            string currentStatus;
            string originalStatus;
            Guid? existingJobId;

            // Upsert record while strictly preserving original_status on updates
            await using (var rCmd = new NpgsqlCommand("""
                INSERT INTO attendance.student_attendance_records (
                    id, session_id, institution_id, branch_id, student_id, status, original_status, remarks
                ) VALUES (
                    @id, @sid, @inst, @branch, @stu, @status, @status, @rem
                )
                ON CONFLICT (session_id, student_id) DO UPDATE SET
                    status = EXCLUDED.status,
                    remarks = EXCLUDED.remarks,
                    updated_at = NOW()
                RETURNING id, status, original_status, absence_job_id;
                """, conn, tx))
            {
                rCmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
                rCmd.Parameters.AddWithValue("sid", sessionId);
                rCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
                rCmd.Parameters.AddWithValue("branch", request.BranchId);
                rCmd.Parameters.AddWithValue("stu", entry.StudentId);
                rCmd.Parameters.AddWithValue("status", entry.Status);
                rCmd.Parameters.Add(new NpgsqlParameter("rem", NpgsqlDbType.Text) { Value = (object?)entry.Remarks?.Trim() ?? DBNull.Value });

                await using var r = await rCmd.ExecuteReaderAsync(ct);
                await r.ReadAsync(ct);
                recordId = r.GetGuid(0);
                currentStatus = r.GetString(1);
                originalStatus = r.GetString(2);
                existingJobId = r.IsDBNull(3) ? null : r.GetGuid(3);
            }

            if (currentStatus == "Absent" && existingJobId is null)
            {
                var jobId = Guid.CreateVersion7();
                var payload = $$"""{"studentId":"{{entry.StudentId}}","branchId":"{{request.BranchId}}","date":"{{request.AttendanceDate:yyyy-MM-dd}}","mode":"{{request.Mode}}","offlineLan":{{request.IsOfflineLanEntry.ToString().ToLowerInvariant()}}}""";

                await using (var jCmd = new NpgsqlCommand("""
                    INSERT INTO core.job_records (
                        id, institution_id, job_type, payload_json, status, attempt_count, max_attempts, next_run_at
                    ) VALUES (
                        @jid, @inst, 'SEND_ABSENCE_NOTIFICATION', @payload::jsonb, 'Pending', 0, 5, NOW()
                    );
                    UPDATE attendance.student_attendance_records
                       SET absence_job_id = @jid
                     WHERE id = @rid;
                    """, conn, tx))
                {
                    jCmd.Parameters.AddWithValue("jid", jobId);
                    jCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
                    jCmd.Parameters.AddWithValue("payload", payload);
                    jCmd.Parameters.AddWithValue("rid", recordId);
                    await jCmd.ExecuteNonQueryAsync(ct);
                }

                existingJobId = jobId;
                jobsEnqueued++;
            }

            records.Add(new StudentAttendanceRecordDto(
                recordId, entry.StudentId, currentStatus, originalStatus, entry.Remarks?.Trim(), existingJobId));
        }

        await tx.CommitAsync(ct);

        return new StudentAttendanceSessionDto(
            sessionId, request.SectionId, request.SubjectId, request.AttendanceDate,
            request.Mode, request.IsOfflineLanEntry, jobsEnqueued, records);
    }

    public async Task<StudentAttendanceSummaryDto> GetStudentAttendanceSummaryAsync(Guid studentId, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.AttendanceMark);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var statuses = new List<string>();
        await using var cmd = new NpgsqlCommand("""
            SELECT r.status
              FROM attendance.student_attendance_records r
              JOIN attendance.student_attendance_sessions s ON s.id = r.session_id
             WHERE r.student_id = @sid
               AND r.institution_id = @inst
               AND s.mode = 'Daily';
            """, conn);
        cmd.Parameters.AddWithValue("sid", studentId);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            statuses.Add(r.GetString(0));

        var snap = AttendanceSummaryCalculator.Calculate(statuses);
        return new StudentAttendanceSummaryDto(
            studentId, snap.TotalDays, snap.PresentCount, snap.LateCount,
            snap.ExcusedCount, snap.AbsentCount, snap.AttendancePercentage);
    }

    public async Task<AttendanceCorrectionDto> RequestCorrectionAsync(RequestAttendanceCorrectionRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.AttendanceMark);
        if (request.RequestedStatus is not ("Present" or "Absent" or "Late" or "Excused"))
            throw new DomainRuleException("INVALID_ATTENDANCE_STATUS", $"Unsupported status '{request.RequestedStatus}'.");
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length < 5)
            throw new DomainRuleException("CORRECTION_REASON_TOO_SHORT", "Correction reason must be at least 5 characters.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        Guid branchId;
        Guid studentId;
        string originalStatus;
        await using (var recCmd = new NpgsqlCommand("""
            SELECT branch_id, student_id, original_status
              FROM attendance.student_attendance_records
             WHERE id = @rid AND institution_id = @inst;
            """, conn))
        {
            recCmd.Parameters.AddWithValue("rid", request.AttendanceRecordId);
            recCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await recCmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new DomainRuleException("ATTENDANCE_RECORD_NOT_FOUND", "Attendance record not found.", 404);
            branchId = r.GetGuid(0);
            studentId = r.GetGuid(1);
            originalStatus = r.GetString(2);
        }

        if (!currentUser.CanAccessBranch(branchId))
            throw new DomainRuleException("NOT_FOUND", "Attendance record not found.", 404);

        var correctionId = Guid.CreateVersion7();
        await using var insCmd = new NpgsqlCommand("""
            INSERT INTO attendance.correction_requests (
                id, institution_id, branch_id, attendance_record_id, student_id,
                original_status, requested_status, reason, requested_by_user_id, status
            ) VALUES (
                @id, @inst, @branch, @rid, @sid, @orig, @req, @reason, @actor, 'Pending'
            );
            """, conn);
        insCmd.Parameters.AddWithValue("id", correctionId);
        insCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        insCmd.Parameters.AddWithValue("branch", branchId);
        insCmd.Parameters.AddWithValue("rid", request.AttendanceRecordId);
        insCmd.Parameters.AddWithValue("sid", studentId);
        insCmd.Parameters.AddWithValue("orig", originalStatus);
        insCmd.Parameters.AddWithValue("req", request.RequestedStatus);
        insCmd.Parameters.AddWithValue("reason", request.Reason.Trim());
        insCmd.Parameters.AddWithValue("actor", currentUser.UserId);
        await insCmd.ExecuteNonQueryAsync(ct);

        return new AttendanceCorrectionDto(
            correctionId, request.AttendanceRecordId, studentId,
            originalStatus, request.RequestedStatus, "Pending",
            request.Reason.Trim(), currentUser.UserId, null, null);
    }

    public async Task<AttendanceCorrectionDto> ReviewCorrectionAsync(Guid correctionId, ReviewAttendanceCorrectionRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.AttendanceApproveCorrection);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        Guid branchId;
        Guid recordId;
        Guid studentId;
        string originalStatus;
        string requestedStatus;
        string reason;
        Guid requestedBy;
        string corrStatus;
        string currentRecordStatus;

        await using (var lockCmd = new NpgsqlCommand("""
            SELECT c.branch_id, c.attendance_record_id, c.student_id, c.original_status,
                   c.requested_status, c.reason, c.requested_by_user_id, c.status, r.status
              FROM attendance.correction_requests c
              JOIN attendance.student_attendance_records r ON r.id = c.attendance_record_id
             WHERE c.id = @cid AND c.institution_id = @inst
             FOR UPDATE OF c, r;
            """, conn, tx))
        {
            lockCmd.Parameters.AddWithValue("cid", correctionId);
            lockCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await lockCmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new DomainRuleException("CORRECTION_NOT_FOUND", "Correction request not found.", 404);

            branchId = r.GetGuid(0);
            recordId = r.GetGuid(1);
            studentId = r.GetGuid(2);
            originalStatus = r.GetString(3);
            requestedStatus = r.GetString(4);
            reason = r.GetString(5);
            requestedBy = r.GetGuid(6);
            corrStatus = r.GetString(7);
            currentRecordStatus = r.GetString(8);
        }

        if (!currentUser.CanAccessBranch(branchId))
            throw new DomainRuleException("NOT_FOUND", "Correction request not found.", 404);
        if (corrStatus != "Pending")
            throw new ConflictDomainException("ALREADY_REVIEWED", $"Correction request is already '{corrStatus}'.");

        if (request.Approve)
        {
            var guard = AttendanceCorrectionGuard.ValidateApproval(
                requestedBy, currentUser.UserId, currentRecordStatus, requestedStatus, reason);
            if (!guard.IsValid)
                throw new ConflictDomainException(guard.ErrorCode!, guard.ErrorMessage!);

            // Update ONLY status, preserving original_status untouched!
            await using var updRec = new NpgsqlCommand("""
                UPDATE attendance.student_attendance_records
                   SET status = @req, updated_at = NOW()
                 WHERE id = @rid;
                """, conn, tx);
            updRec.Parameters.AddWithValue("req", requestedStatus);
            updRec.Parameters.AddWithValue("rid", recordId);
            await updRec.ExecuteNonQueryAsync(ct);
        }

        var finalCorrStatus = request.Approve ? "Approved" : "Rejected";
        await using (var updCorr = new NpgsqlCommand("""
            UPDATE attendance.correction_requests
               SET status = @st,
                   reviewed_by_user_id = @rev,
                   review_note = @note,
                   reviewed_at = NOW()
             WHERE id = @cid;
            """, conn, tx))
        {
            updCorr.Parameters.AddWithValue("st", finalCorrStatus);
            updCorr.Parameters.AddWithValue("rev", currentUser.UserId);
            updCorr.Parameters.Add(new NpgsqlParameter("note", NpgsqlDbType.Text) { Value = (object?)request.ReviewNote?.Trim() ?? DBNull.Value });
            updCorr.Parameters.AddWithValue("cid", correctionId);
            await updCorr.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);

        var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vault.AppendAsync(conn, new VaultAuditEntryInput(
            currentUser.InstitutionId, branchId, currentUser.UserId,
            request.Approve ? "ATTENDANCE_CORRECTION_APPROVED" : "ATTENDANCE_CORRECTION_REJECTED",
            "AttendanceRecord", recordId.ToString(), currentUser.ClientIp,
            $$"""{"originalStatus":"{{originalStatus}}","requestedStatus":"{{requestedStatus}}"}"""), ct);

        return new AttendanceCorrectionDto(
            correctionId, recordId, studentId, originalStatus, requestedStatus,
            finalCorrStatus, reason, requestedBy, currentUser.UserId, request.ReviewNote?.Trim());
    }

    public async Task<StaffAttendanceRecordDto> MarkStaffAttendanceAsync(MarkStaffAttendanceRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.AttendanceStaffManage);
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);
        if (request.Status is not ("Present" or "Absent" or "Late" or "HalfDay" or "OnLeave"))
            throw new DomainRuleException("INVALID_STAFF_ATTENDANCE_STATUS", $"Unsupported staff status '{request.Status}'.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var id = Guid.CreateVersion7();
        await using var cmd = new NpgsqlCommand("""
            INSERT INTO attendance.staff_attendance_records (
                id, institution_id, branch_id, employee_id, attendance_date, status,
                check_in_utc, check_out_utc, remarks, recorded_by_user_id, origin_node_id
            ) VALUES (
                @id, @inst, @branch, @emp, @dt, @st, @cin, @cout, @rem, @actor, @node
            )
            ON CONFLICT (employee_id, attendance_date) DO UPDATE SET
                status = EXCLUDED.status,
                check_in_utc = EXCLUDED.check_in_utc,
                check_out_utc = EXCLUDED.check_out_utc,
                remarks = EXCLUDED.remarks,
                updated_at = NOW()
            RETURNING id;
            """, conn);
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        cmd.Parameters.AddWithValue("branch", request.BranchId);
        cmd.Parameters.AddWithValue("emp", request.EmployeeId);
        cmd.Parameters.AddWithValue("dt", request.AttendanceDate);
        cmd.Parameters.AddWithValue("st", request.Status);
        cmd.Parameters.Add(new NpgsqlParameter("cin", NpgsqlDbType.TimestampTz) { Value = (object?)request.CheckInUtc?.ToUniversalTime() ?? DBNull.Value });
        cmd.Parameters.Add(new NpgsqlParameter("cout", NpgsqlDbType.TimestampTz) { Value = (object?)request.CheckOutUtc?.ToUniversalTime() ?? DBNull.Value });
        cmd.Parameters.Add(new NpgsqlParameter("rem", NpgsqlDbType.Text) { Value = (object?)request.Remarks?.Trim() ?? DBNull.Value });
        cmd.Parameters.AddWithValue("actor", currentUser.UserId);
        cmd.Parameters.AddWithValue("node", nodeConfig.NodeId);
        var savedId = (Guid)(await cmd.ExecuteScalarAsync(ct))!;

        return new StaffAttendanceRecordDto(
            savedId, request.EmployeeId, request.AttendanceDate, request.Status,
            request.CheckInUtc, request.CheckOutUtc, request.Remarks?.Trim());
    }

    private void RequirePermission(string permissionCode)
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");
        if (!currentUser.HasPermission(permissionCode))
            throw new ForbiddenDomainException("PERMISSION_DENIED", $"Missing permission: {permissionCode}");
    }
}
