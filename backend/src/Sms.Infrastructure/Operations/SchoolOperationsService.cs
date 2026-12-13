using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using Sms.Application.Common.Exceptions;
using Sms.Application.Operations;
using Sms.Application.Security;
using Sms.Contracts.Operations;
using Sms.Domain.Security;
using Sms.Infrastructure.Persistence;

namespace Sms.Infrastructure.Operations;

public sealed class SchoolOperationsService(
    SmsDbContext dbContext,
    ICurrentUserContext currentUser) : ISchoolOperationsService
{
    public async Task<SchoolOperationsOverviewDto> GetOverviewAsync(Guid? branchId = null, CancellationToken ct = default)
    {
        EnsureAcademicOrOpsRead();
        if (branchId.HasValue && !currentUser.CanAccessBranch(branchId.Value))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var allowed = currentUser.AllowedBranchIds.ToArray();
        var hwAllowed = allowed.Length > 0 ? "AND h.branch_id = ANY(@allowed)" : string.Empty;
        var lpAllowed = allowed.Length > 0 ? "AND lp.branch_id = ANY(@allowed)" : string.Empty;
        var brAllowed = allowed.Length > 0 ? "AND r.branch_id = ANY(@allowed)" : string.Empty;
        var lvAllowed = allowed.Length > 0 ? "AND l.branch_id = ANY(@allowed)" : string.Empty;
        var gpAllowed = allowed.Length > 0 ? "AND gp.branch_id = ANY(@allowed)" : string.Empty;

        var homeworks = new List<HomeworkAssignmentDto>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT h.id, h.branch_id, h.section_id, sec.name, cls.name_en,
                   h.subject_id, COALESCE(sub.name_en, 'General'),
                   h.title_en, h.title_bn, h.instructions, h.due_date,
                   (SELECT COUNT(*)::int FROM academics.homework_submissions hs WHERE hs.assignment_id = h.id),
                   h.created_at
              FROM academics.homework_assignments h
              JOIN academics.sections sec ON sec.id = h.section_id
              JOIN academics.academic_classes cls ON cls.id = sec.class_id
              LEFT JOIN academics.subjects sub ON sub.id = h.subject_id
             WHERE h.institution_id = @inst
               AND (CAST(@branch AS uuid) IS NULL OR h.branch_id = CAST(@branch AS uuid))
               {hwAllowed}
             ORDER BY h.due_date DESC, h.created_at DESC
             LIMIT 100;
            """, conn))
        {
            BindScope(cmd, branchId, allowed);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                homeworks.Add(new HomeworkAssignmentDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetString(3), r.GetString(4),
                    r.IsDBNull(5) ? null : r.GetGuid(5), r.GetString(6),
                    r.GetString(7), r.GetString(8), r.GetString(9),
                    r.GetFieldValue<DateOnly>(10), r.GetInt32(11), r.GetFieldValue<DateTimeOffset>(12)));
            }
        }

        var lessonPlans = new List<LessonPlanDto>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT lp.id, lp.branch_id, lp.section_id, sec.name, cls.name_en,
                   lp.subject_id, COALESCE(sub.name_en, 'General'),
                   lp.topic_title, lp.planned_date, lp.completion_percent, lp.notes, lp.created_at
              FROM academics.lesson_plans lp
              JOIN academics.sections sec ON sec.id = lp.section_id
              JOIN academics.academic_classes cls ON cls.id = sec.class_id
              LEFT JOIN academics.subjects sub ON sub.id = lp.subject_id
             WHERE lp.institution_id = @inst
               AND (CAST(@branch AS uuid) IS NULL OR lp.branch_id = CAST(@branch AS uuid))
               {lpAllowed}
             ORDER BY lp.planned_date DESC, lp.created_at DESC
             LIMIT 100;
            """, conn))
        {
            BindScope(cmd, branchId, allowed);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                lessonPlans.Add(new LessonPlanDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetString(3), r.GetString(4),
                    r.IsDBNull(5) ? null : r.GetGuid(5), r.GetString(6),
                    r.GetString(7), r.GetFieldValue<DateOnly>(8), r.GetInt32(9),
                    r.IsDBNull(10) ? null : r.GetString(10), r.GetFieldValue<DateTimeOffset>(11)));
            }
        }

        var remarks = new List<StudentBehaviorRemarkDto>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT r.id, r.branch_id, r.student_id, st.student_code, p.name_en,
                   r.category, r.remark_text, r.recorded_at
              FROM academics.student_behavior_remarks r
              JOIN people.students st ON st.id = r.student_id
              JOIN people.persons p ON p.id = st.person_id
             WHERE r.institution_id = @inst
               AND (CAST(@branch AS uuid) IS NULL OR r.branch_id = CAST(@branch AS uuid))
               {brAllowed}
             ORDER BY r.recorded_at DESC
             LIMIT 100;
            """, conn))
        {
            BindScope(cmd, branchId, allowed);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                remarks.Add(new StudentBehaviorRemarkDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetString(3), r.GetString(4),
                    r.GetString(5), r.GetString(6), r.GetFieldValue<DateTimeOffset>(7)));
            }
        }

        var leaves = new List<StudentLeaveApplicationDto>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT l.id, l.branch_id, l.student_id, st.student_code, p.name_en,
                   l.from_date, l.to_date, l.reason, l.status, l.created_at, l.reviewed_at
              FROM attendance.student_leave_applications l
              JOIN people.students st ON st.id = l.student_id
              JOIN people.persons p ON p.id = st.person_id
             WHERE l.institution_id = @inst
               AND (CAST(@branch AS uuid) IS NULL OR l.branch_id = CAST(@branch AS uuid))
               {lvAllowed}
             ORDER BY l.created_at DESC
             LIMIT 100;
            """, conn))
        {
            BindScope(cmd, branchId, allowed);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                leaves.Add(new StudentLeaveApplicationDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetString(3), r.GetString(4),
                    r.GetFieldValue<DateOnly>(5), r.GetFieldValue<DateOnly>(6), r.GetString(7),
                    r.GetString(8), r.GetFieldValue<DateTimeOffset>(9),
                    r.IsDBNull(10) ? null : r.GetFieldValue<DateTimeOffset>(10)));
            }
        }

        var passes = new List<VisitorGatePassDto>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT gp.id, gp.branch_id, gp.pass_code, gp.visitor_name, gp.purpose,
                   gp.host_name, gp.status, gp.checked_in_at, gp.checked_out_at
              FROM core.visitor_gate_passes gp
             WHERE gp.institution_id = @inst
               AND (CAST(@branch AS uuid) IS NULL OR gp.branch_id = CAST(@branch AS uuid))
               {gpAllowed}
             ORDER BY gp.checked_in_at DESC
             LIMIT 100;
            """, conn))
        {
            BindScope(cmd, branchId, allowed);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                passes.Add(new VisitorGatePassDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetString(3), r.GetString(4),
                    r.GetString(5), r.GetString(6), r.GetFieldValue<DateTimeOffset>(7),
                    r.IsDBNull(8) ? null : r.GetFieldValue<DateTimeOffset>(8)));
            }
        }

        return new SchoolOperationsOverviewDto(homeworks, lessonPlans, remarks, leaves, passes);
    }

    public async Task<HomeworkAssignmentDto> CreateHomeworkAsync(CreateHomeworkRequest request, CancellationToken ct = default)
    {
        EnsureAcademicWrite();
        if (string.IsNullOrWhiteSpace(request.TitleEn) || string.IsNullOrWhiteSpace(request.Instructions))
            throw new DomainRuleException("INVALID_HOMEWORK", "Homework title and instructions are required.");
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        var id = Guid.NewGuid();
        var titleBn = string.IsNullOrWhiteSpace(request.TitleBn) ? request.TitleEn.Trim() : request.TitleBn.Trim();

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using (var cmd = new NpgsqlCommand("""
            INSERT INTO academics.homework_assignments (
                id, institution_id, branch_id, section_id, subject_id,
                title_en, title_bn, instructions, due_date, created_by_user_id)
            VALUES (@id, @inst, @branch, @sec, @sub, @tEn, @tBn, @instr, @due, @uid);
            """, conn))
        {
            cmd.Parameters.AddWithValue("id", id);
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.AddWithValue("branch", request.BranchId);
            cmd.Parameters.AddWithValue("sec", request.SectionId);
            cmd.Parameters.Add(new NpgsqlParameter("sub", NpgsqlDbType.Uuid) { Value = (object?)request.SubjectId ?? DBNull.Value });
            cmd.Parameters.AddWithValue("tEn", request.TitleEn.Trim());
            cmd.Parameters.AddWithValue("tBn", titleBn);
            cmd.Parameters.AddWithValue("instr", request.Instructions.Trim());
            cmd.Parameters.AddWithValue("due", request.DueDate);
            cmd.Parameters.AddWithValue("uid", currentUser.UserId);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        var overview = await GetOverviewAsync(request.BranchId, ct);
        return overview.HomeworkAssignments.First(x => x.Id == id);
    }

    public async Task<HomeworkSubmissionDto> SubmitHomeworkAsync(Guid assignmentId, SubmitHomeworkRequest request, CancellationToken ct = default)
    {
        EnsureAuthenticated();
        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await EnsureStudentInInstitutionAsync(conn, request.StudentId, ct);

        await using var checkCmd = new NpgsqlCommand("""
            SELECT 1 FROM academics.homework_assignments WHERE id = @aid AND institution_id = @inst;
            """, conn);
        checkCmd.Parameters.AddWithValue("aid", assignmentId);
        checkCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        if (await checkCmd.ExecuteScalarAsync(ct) is null)
            throw new DomainRuleException("NOT_FOUND", "Homework assignment not found.", 404);

        var subId = Guid.NewGuid();
        var note = string.IsNullOrWhiteSpace(request.SubmissionNote) ? null : request.SubmissionNote.Trim();
        await using var cmd = new NpgsqlCommand("""
            INSERT INTO academics.homework_submissions (
                id, assignment_id, student_id, status, submission_note, submitted_by_user_id)
            VALUES (@id, @aid, @sid, 'Submitted', @note, @uid)
            ON CONFLICT (assignment_id, student_id) DO UPDATE SET
                status = 'Submitted',
                submission_note = EXCLUDED.submission_note,
                submitted_by_user_id = EXCLUDED.submitted_by_user_id,
                submitted_at = NOW()
            RETURNING id, status, submitted_at;
            """, conn);
        cmd.Parameters.AddWithValue("id", subId);
        cmd.Parameters.AddWithValue("aid", assignmentId);
        cmd.Parameters.AddWithValue("sid", request.StudentId);
        cmd.Parameters.Add(new NpgsqlParameter("note", NpgsqlDbType.Text) { Value = (object?)note ?? DBNull.Value });
        cmd.Parameters.AddWithValue("uid", currentUser.UserId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        await r.ReadAsync(ct);
        return new HomeworkSubmissionDto(
            r.GetGuid(0), assignmentId, request.StudentId, r.GetString(1), note, r.GetFieldValue<DateTimeOffset>(2));
    }

    public async Task<LessonPlanDto> CreateLessonPlanAsync(CreateLessonPlanRequest request, CancellationToken ct = default)
    {
        EnsureAcademicWrite();
        if (string.IsNullOrWhiteSpace(request.TopicTitle))
            throw new DomainRuleException("INVALID_LESSON_PLAN", "Lesson topic title is required.");
        if (request.CompletionPercent < 0 || request.CompletionPercent > 100)
            throw new DomainRuleException("INVALID_PROGRESS", "Completion percent must be between 0 and 100.");
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        var id = Guid.NewGuid();
        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using (var cmd = new NpgsqlCommand("""
            INSERT INTO academics.lesson_plans (
                id, institution_id, branch_id, section_id, subject_id,
                topic_title, planned_date, completion_percent, notes, created_by_user_id)
            VALUES (@id, @inst, @branch, @sec, @sub, @topic, @pdate, @pct, @notes, @uid);
            """, conn))
        {
            cmd.Parameters.AddWithValue("id", id);
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.AddWithValue("branch", request.BranchId);
            cmd.Parameters.AddWithValue("sec", request.SectionId);
            cmd.Parameters.Add(new NpgsqlParameter("sub", NpgsqlDbType.Uuid) { Value = (object?)request.SubjectId ?? DBNull.Value });
            cmd.Parameters.AddWithValue("topic", request.TopicTitle.Trim());
            cmd.Parameters.AddWithValue("pdate", request.PlannedDate);
            cmd.Parameters.AddWithValue("pct", request.CompletionPercent);
            cmd.Parameters.Add(new NpgsqlParameter("notes", NpgsqlDbType.Text) { Value = (object?)request.Notes?.Trim() ?? DBNull.Value });
            cmd.Parameters.AddWithValue("uid", currentUser.UserId);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        var overview = await GetOverviewAsync(request.BranchId, ct);
        return overview.LessonPlans.First(x => x.Id == id);
    }

    public async Task<LessonPlanDto> UpdateLessonPlanProgressAsync(Guid lessonPlanId, UpdateLessonPlanProgressRequest request, CancellationToken ct = default)
    {
        EnsureAcademicWrite();
        if (request.CompletionPercent < 0 || request.CompletionPercent > 100)
            throw new DomainRuleException("INVALID_PROGRESS", "Completion percent must be between 0 and 100.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using (var cmd = new NpgsqlCommand("""
            UPDATE academics.lesson_plans
               SET completion_percent = @pct,
                   notes = COALESCE(@notes, notes)
             WHERE id = @id AND institution_id = @inst;
            """, conn))
        {
            cmd.Parameters.AddWithValue("id", lessonPlanId);
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.AddWithValue("pct", request.CompletionPercent);
            cmd.Parameters.Add(new NpgsqlParameter("notes", NpgsqlDbType.Text) { Value = (object?)request.Notes?.Trim() ?? DBNull.Value });
            var rows = await cmd.ExecuteNonQueryAsync(ct);
            if (rows == 0)
                throw new DomainRuleException("NOT_FOUND", "Lesson plan not found.", 404);
        }

        var overview = await GetOverviewAsync(null, ct);
        return overview.LessonPlans.First(x => x.Id == lessonPlanId);
    }

    public async Task<StudentBehaviorRemarkDto> CreateBehaviorRemarkAsync(CreateBehaviorRemarkRequest request, CancellationToken ct = default)
    {
        EnsureAcademicWrite();
        if (string.IsNullOrWhiteSpace(request.RemarkText))
            throw new DomainRuleException("INVALID_REMARK", "Remark text is required.");
        if (request.Category is not ("Merit" or "Guidance" or "Disciplinary"))
            throw new DomainRuleException("INVALID_CATEGORY", "Category must be Merit, Guidance, or Disciplinary.");
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        var id = Guid.NewGuid();
        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await EnsureStudentInInstitutionAsync(conn, request.StudentId, ct);

        await using (var cmd = new NpgsqlCommand("""
            INSERT INTO academics.student_behavior_remarks (
                id, institution_id, branch_id, student_id, category, remark_text, recorded_by_user_id)
            VALUES (@id, @inst, @branch, @sid, @cat, @txt, @uid);
            """, conn))
        {
            cmd.Parameters.AddWithValue("id", id);
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.AddWithValue("branch", request.BranchId);
            cmd.Parameters.AddWithValue("sid", request.StudentId);
            cmd.Parameters.AddWithValue("cat", request.Category);
            cmd.Parameters.AddWithValue("txt", request.RemarkText.Trim());
            cmd.Parameters.AddWithValue("uid", currentUser.UserId);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        var overview = await GetOverviewAsync(request.BranchId, ct);
        return overview.BehaviorRemarks.First(x => x.Id == id);
    }

    public async Task<StudentLeaveApplicationDto> CreateStudentLeaveAsync(CreateStudentLeaveRequest request, CancellationToken ct = default)
    {
        EnsureAuthenticated();
        if (request.ToDate < request.FromDate)
            throw new DomainRuleException("INVALID_DATES", "To date must be on or after From date.");
        if (string.IsNullOrWhiteSpace(request.Reason))
            throw new DomainRuleException("INVALID_REASON", "Leave reason is required.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        var (branchId, studentCode, studentNameEn) = await EnsureStudentInInstitutionAsync(conn, request.StudentId, ct);

        var id = Guid.NewGuid();
        DateTimeOffset createdAt;
        await using (var cmd = new NpgsqlCommand("""
            INSERT INTO attendance.student_leave_applications (
                id, institution_id, branch_id, student_id, from_date, to_date, reason, status, submitted_by_user_id)
            VALUES (@id, @inst, @branch, @sid, @fromD, @toD, @reason, 'Pending', @uid)
            RETURNING created_at;
            """, conn))
        {
            cmd.Parameters.AddWithValue("id", id);
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.AddWithValue("branch", branchId);
            cmd.Parameters.AddWithValue("sid", request.StudentId);
            cmd.Parameters.AddWithValue("fromD", request.FromDate);
            cmd.Parameters.AddWithValue("toD", request.ToDate);
            cmd.Parameters.AddWithValue("reason", request.Reason.Trim());
            cmd.Parameters.AddWithValue("uid", currentUser.UserId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            await r.ReadAsync(ct);
            createdAt = r.GetFieldValue<DateTimeOffset>(0);
        }

        return new StudentLeaveApplicationDto(
            id, branchId, request.StudentId, studentCode, studentNameEn,
            request.FromDate, request.ToDate, request.Reason.Trim(), "Pending", createdAt, null);
    }

    public async Task<StudentLeaveApplicationDto> DecideStudentLeaveAsync(Guid leaveId, DecideStudentLeaveRequest request, CancellationToken ct = default)
    {
        EnsureAcademicWrite();
        if (request.Decision is not ("Approved" or "Rejected"))
            throw new DomainRuleException("INVALID_DECISION", "Decision must be Approved or Rejected.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using (var cmd = new NpgsqlCommand("""
            UPDATE attendance.student_leave_applications
               SET status = @status,
                   reviewed_by_user_id = @uid,
                   reviewed_at = NOW()
             WHERE id = @id AND institution_id = @inst;
            """, conn))
        {
            cmd.Parameters.AddWithValue("id", leaveId);
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.AddWithValue("status", request.Decision);
            cmd.Parameters.AddWithValue("uid", currentUser.UserId);
            if (await cmd.ExecuteNonQueryAsync(ct) == 0)
                throw new DomainRuleException("NOT_FOUND", "Leave application not found.", 404);
        }

        var overview = await GetOverviewAsync(null, ct);
        return overview.StudentLeaves.First(x => x.Id == leaveId);
    }

    public async Task<IReadOnlyList<DirectMessageDto>> ListDirectMessagesAsync(Guid studentId, CancellationToken ct = default)
    {
        EnsureAuthenticated();
        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await EnsureStudentInInstitutionAsync(conn, studentId, ct);

        var items = new List<DirectMessageDto>();
        await using var cmd = new NpgsqlCommand("""
            SELECT id, student_id, sender_role, sender_name, message_body, sent_at
              FROM comms.direct_messages
             WHERE institution_id = @inst AND student_id = @sid
             ORDER BY sent_at ASC
             LIMIT 100;
            """, conn);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        cmd.Parameters.AddWithValue("sid", studentId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            items.Add(new DirectMessageDto(
                r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetFieldValue<DateTimeOffset>(5)));
        }
        return items;
    }

    public async Task<DirectMessageDto> SendDirectMessageAsync(SendDirectMessageRequest request, CancellationToken ct = default)
    {
        EnsureAuthenticated();
        if (string.IsNullOrWhiteSpace(request.MessageBody))
            throw new DomainRuleException("INVALID_MESSAGE", "Message body is required.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        var (branchId, _, _) = await EnsureStudentInInstitutionAsync(conn, request.StudentId, ct);

        var id = Guid.NewGuid();
        var senderRole = currentUser.Roles.FirstOrDefault() ?? "USER";
        var senderName = currentUser.Username;
        DateTimeOffset sentAt;
        await using (var cmd = new NpgsqlCommand("""
            INSERT INTO comms.direct_messages (
                id, institution_id, branch_id, student_id, sender_user_id, sender_role, sender_name, message_body)
            VALUES (@id, @inst, @branch, @sid, @uid, @srole, @sname, @body)
            RETURNING sent_at;
            """, conn))
        {
            cmd.Parameters.AddWithValue("id", id);
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.AddWithValue("branch", branchId);
            cmd.Parameters.AddWithValue("sid", request.StudentId);
            cmd.Parameters.AddWithValue("uid", currentUser.UserId);
            cmd.Parameters.AddWithValue("srole", senderRole);
            cmd.Parameters.AddWithValue("sname", senderName);
            cmd.Parameters.AddWithValue("body", request.MessageBody.Trim());
            await using var r = await cmd.ExecuteReaderAsync(ct);
            await r.ReadAsync(ct);
            sentAt = r.GetFieldValue<DateTimeOffset>(0);
        }

        return new DirectMessageDto(id, request.StudentId, senderRole, senderName, request.MessageBody.Trim(), sentAt);
    }

    public async Task<VisitorGatePassDto> CheckInVisitorAsync(CreateVisitorGatePassRequest request, CancellationToken ct = default)
    {
        EnsureFrontDeskWrite();
        if (string.IsNullOrWhiteSpace(request.VisitorName) || string.IsNullOrWhiteSpace(request.Purpose))
            throw new DomainRuleException("INVALID_VISITOR", "Visitor name and purpose are required.");
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        var id = Guid.NewGuid();
        var passCode = $"GP-{DateTime.UtcNow:yyyy}-{Random.Shared.Next(1000, 9999)}";
        var hostName = string.IsNullOrWhiteSpace(request.HostName) ? "Front Desk" : request.HostName.Trim();

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        DateTimeOffset checkedInAt;
        await using (var cmd = new NpgsqlCommand("""
            INSERT INTO core.visitor_gate_passes (
                id, institution_id, branch_id, pass_code, visitor_name, purpose, host_name, status, logged_by_user_id)
            VALUES (@id, @inst, @branch, @code, @vname, @purpose, @host, 'CheckedIn', @uid)
            RETURNING checked_in_at;
            """, conn))
        {
            cmd.Parameters.AddWithValue("id", id);
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.AddWithValue("branch", request.BranchId);
            cmd.Parameters.AddWithValue("code", passCode);
            cmd.Parameters.AddWithValue("vname", request.VisitorName.Trim());
            cmd.Parameters.AddWithValue("purpose", request.Purpose.Trim());
            cmd.Parameters.AddWithValue("host", hostName);
            cmd.Parameters.AddWithValue("uid", currentUser.UserId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            await r.ReadAsync(ct);
            checkedInAt = r.GetFieldValue<DateTimeOffset>(0);
        }

        return new VisitorGatePassDto(
            id, request.BranchId, passCode, request.VisitorName.Trim(), request.Purpose.Trim(),
            hostName, "CheckedIn", checkedInAt, null);
    }

    public async Task<VisitorGatePassDto> CheckOutVisitorAsync(Guid passId, CancellationToken ct = default)
    {
        EnsureFrontDeskWrite();
        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand("""
            UPDATE core.visitor_gate_passes
               SET status = 'CheckedOut',
                   checked_out_at = COALESCE(checked_out_at, NOW())
             WHERE id = @id AND institution_id = @inst
            RETURNING branch_id, pass_code, visitor_name, purpose, host_name, status, checked_in_at, checked_out_at;
            """, conn);
        cmd.Parameters.AddWithValue("id", passId);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct))
            throw new DomainRuleException("NOT_FOUND", "Visitor gate pass not found.", 404);

        return new VisitorGatePassDto(
            passId, r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3),
            r.GetString(4), r.GetString(5), r.GetFieldValue<DateTimeOffset>(6),
            r.IsDBNull(7) ? null : r.GetFieldValue<DateTimeOffset>(7));
    }

    private async Task<(Guid BranchId, string StudentCode, string NameEn)> EnsureStudentInInstitutionAsync(
        NpgsqlConnection conn,
        Guid studentId,
        CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("""
            SELECT st.branch_id, st.student_code, p.name_en
              FROM people.students st
              JOIN people.persons p ON p.id = st.person_id
             WHERE st.id = @sid AND st.institution_id = @inst;
            """, conn);
        cmd.Parameters.AddWithValue("sid", studentId);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct))
            throw new DomainRuleException("NOT_FOUND", "Student not found.", 404);
        return (r.GetGuid(0), r.GetString(1), r.GetString(2));
    }

    private void BindScope(NpgsqlCommand cmd, Guid? branchId, Guid[] allowed)
    {
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        cmd.Parameters.Add(new NpgsqlParameter("branch", NpgsqlDbType.Uuid) { Value = (object?)branchId ?? DBNull.Value });
        if (allowed.Length > 0)
            cmd.Parameters.Add(new NpgsqlParameter("allowed", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = allowed });
    }

    private void EnsureAuthenticated()
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");
    }

    private void EnsureAcademicOrOpsRead()
    {
        EnsureAuthenticated();
        if (!currentUser.HasPermission(PermissionCodes.AttendanceMark) &&
            !currentUser.HasPermission(PermissionCodes.ExamsManage) &&
            !currentUser.HasPermission(PermissionCodes.TimetableManage) &&
            !currentUser.HasPermission(PermissionCodes.AcademicsStructureManage) &&
            !currentUser.HasPermission(PermissionCodes.TransportManage) &&
            !currentUser.HasPermission(PermissionCodes.StudentsLifecycleManage) &&
            !currentUser.HasPermission(PermissionCodes.AdminSettingsManage) &&
            !currentUser.HasPermission(PermissionCodes.ReportsView))
        {
            throw new ForbiddenDomainException("PERMISSION_DENIED", $"Missing permission: {PermissionCodes.AttendanceMark}");
        }
    }

    private void EnsureAcademicWrite()
    {
        EnsureAuthenticated();
        if (!currentUser.HasPermission(PermissionCodes.AttendanceMark) &&
            !currentUser.HasPermission(PermissionCodes.ExamsManage) &&
            !currentUser.HasPermission(PermissionCodes.TimetableManage) &&
            !currentUser.HasPermission(PermissionCodes.AcademicsStructureManage))
        {
            throw new ForbiddenDomainException("PERMISSION_DENIED", $"Missing permission: {PermissionCodes.AttendanceMark}");
        }
    }

    private void EnsureFrontDeskWrite()
    {
        EnsureAuthenticated();
        if (!currentUser.HasPermission(PermissionCodes.TransportManage) &&
            !currentUser.HasPermission(PermissionCodes.StudentsLifecycleManage) &&
            !currentUser.HasPermission(PermissionCodes.AcademicsStructureManage) &&
            !currentUser.HasPermission(PermissionCodes.AdminSettingsManage))
        {
            throw new ForbiddenDomainException("PERMISSION_DENIED", $"Missing permission: {PermissionCodes.TransportManage}");
        }
    }
}
