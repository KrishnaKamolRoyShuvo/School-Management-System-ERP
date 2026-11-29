using Microsoft.EntityFrameworkCore;
using Npgsql;
using Sms.Application.Common.Exceptions;
using Sms.Application.Common.Interfaces;
using Sms.Application.People;
using Sms.Application.Security;
using Sms.Contracts.People;
using Sms.Domain.Academics;
using Sms.Domain.Security;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Sms.Infrastructure.Vault;

namespace Sms.Infrastructure.Academics;

public sealed class AcademicsService(
    SmsDbContext dbContext,
    ICurrentUserContext currentUser,
    INodeConfiguration nodeConfig,
    AesGcmFieldEncryptionService encryptionService) : IAcademicsService
{
    public async Task<AcademicSetupResultDto> CreateAcademicSetupAsync(CreateAcademicSetupRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.AcademicsStructureManage);
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        var sessionId = Guid.CreateVersion7();
        await using (var sCmd = new NpgsqlCommand("""
            INSERT INTO academics.academic_sessions (id, institution_id, wing_id, code, name_en, name_bn, start_date, end_date)
            VALUES (@id, @inst, @wing, @code, @en, @bn, @start, @end)
            ON CONFLICT (institution_id, wing_id, code) DO UPDATE SET name_en = EXCLUDED.name_en
            RETURNING id;
            """, conn, tx))
        {
            sCmd.Parameters.AddWithValue("id", sessionId);
            sCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            sCmd.Parameters.AddWithValue("wing", request.WingId);
            sCmd.Parameters.AddWithValue("code", request.SessionCode.Trim().ToUpperInvariant());
            sCmd.Parameters.AddWithValue("en", request.SessionNameEn.Trim());
            sCmd.Parameters.AddWithValue("bn", request.SessionNameBn.Trim());
            sCmd.Parameters.AddWithValue("start", request.SessionStartDate);
            sCmd.Parameters.AddWithValue("end", request.SessionEndDate);
            sessionId = (Guid)(await sCmd.ExecuteScalarAsync(ct))!;
        }

        var classId = Guid.CreateVersion7();
        await using (var cCmd = new NpgsqlCommand("""
            INSERT INTO academics.academic_classes (id, institution_id, code, name_en, name_bn, sort_order)
            VALUES (@id, @inst, @code, @en, @bn, @sort)
            ON CONFLICT (institution_id, code) DO UPDATE SET name_en = EXCLUDED.name_en
            RETURNING id;
            """, conn, tx))
        {
            cCmd.Parameters.AddWithValue("id", classId);
            cCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cCmd.Parameters.AddWithValue("code", request.ClassCode.Trim().ToUpperInvariant());
            cCmd.Parameters.AddWithValue("en", request.ClassNameEn.Trim());
            cCmd.Parameters.AddWithValue("bn", request.ClassNameBn.Trim());
            cCmd.Parameters.AddWithValue("sort", request.SortOrder);
            classId = (Guid)(await cCmd.ExecuteScalarAsync(ct))!;
        }

        var shiftId = Guid.CreateVersion7();
        await using (var shCmd = new NpgsqlCommand("""
            INSERT INTO academics.shifts (id, institution_id, branch_id, code, name_en, name_bn, start_time, end_time)
            VALUES (@id, @inst, @branch, @code, @en, @bn, '07:30:00', '12:30:00')
            ON CONFLICT (branch_id, code) DO UPDATE SET name_en = EXCLUDED.name_en
            RETURNING id;
            """, conn, tx))
        {
            shCmd.Parameters.AddWithValue("id", shiftId);
            shCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            shCmd.Parameters.AddWithValue("branch", request.BranchId);
            shCmd.Parameters.AddWithValue("code", request.ShiftCode.Trim().ToUpperInvariant());
            shCmd.Parameters.AddWithValue("en", request.ShiftNameEn.Trim());
            shCmd.Parameters.AddWithValue("bn", request.ShiftNameBn.Trim());
            shiftId = (Guid)(await shCmd.ExecuteScalarAsync(ct))!;
        }

        var sectionId = Guid.CreateVersion7();
        await using (var secCmd = new NpgsqlCommand("""
            INSERT INTO academics.sections (
                id, institution_id, branch_id, wing_id, academic_session_id, class_id, shift_id, name, capacity, gender_policy
            ) VALUES (
                @id, @inst, @branch, @wing, @sess, @cls, @sh, @name, @cap, @gp
            );
            """, conn, tx))
        {
            secCmd.Parameters.AddWithValue("id", sectionId);
            secCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            secCmd.Parameters.AddWithValue("branch", request.BranchId);
            secCmd.Parameters.AddWithValue("wing", request.WingId);
            secCmd.Parameters.AddWithValue("sess", sessionId);
            secCmd.Parameters.AddWithValue("cls", classId);
            secCmd.Parameters.AddWithValue("sh", shiftId);
            secCmd.Parameters.AddWithValue("name", request.SectionName.Trim());
            secCmd.Parameters.AddWithValue("cap", request.SectionCapacity);
            secCmd.Parameters.AddWithValue("gp", request.GenderPolicy.Trim());
            await secCmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
        return new AcademicSetupResultDto(sessionId, classId, shiftId, sectionId);
    }

    public async Task<SubjectDto> CreateSubjectAsync(CreateSubjectRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.AcademicsStructureManage);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var id = Guid.CreateVersion7();
        var code = request.Code.Trim().ToUpperInvariant();
        await using var cmd = new NpgsqlCommand("""
            INSERT INTO academics.subjects (id, institution_id, code, name_en, name_bn, paper_type, evaluation_mode)
            VALUES (@id, @inst, @code, @en, @bn, @pt, @em);
            """, conn);
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        cmd.Parameters.AddWithValue("code", code);
        cmd.Parameters.AddWithValue("en", request.NameEn.Trim());
        cmd.Parameters.AddWithValue("bn", request.NameBn.Trim());
        cmd.Parameters.AddWithValue("pt", request.PaperType.Trim());
        cmd.Parameters.AddWithValue("em", request.EvaluationMode.Trim());
        await cmd.ExecuteNonQueryAsync(ct);

        return new SubjectDto(id, code, request.NameEn.Trim(), request.NameBn.Trim(), request.PaperType.Trim(), request.EvaluationMode.Trim());
    }

    public async Task<Guid> EnsureSubjectGroupAsync(string code, string nameEn, string nameBn, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.AcademicsStructureManage);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand("""
            INSERT INTO academics.subject_groups (id, institution_id, code, name_en, name_bn)
            VALUES (@id, @inst, @code, @en, @bn)
            ON CONFLICT (institution_id, code) DO UPDATE SET name_en = EXCLUDED.name_en
            RETURNING id;
            """, conn);
        cmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        cmd.Parameters.AddWithValue("code", code.Trim().ToUpperInvariant());
        cmd.Parameters.AddWithValue("en", nameEn.Trim());
        cmd.Parameters.AddWithValue("bn", nameBn.Trim());
        return (Guid)(await cmd.ExecuteScalarAsync(ct))!;
    }

    public async Task<EnrollmentDto> CreateEnrollmentAsync(CreateEnrollmentRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.AcademicsStructureManage);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        Guid branchId;
        Guid wingId;
        int capacity;
        DateOnly sessionStart;

        await using (var secCmd = new NpgsqlCommand("""
            SELECT sec.branch_id, sec.wing_id, sec.capacity, sess.start_date
              FROM academics.sections sec
              JOIN academics.academic_sessions sess ON sess.id = sec.academic_session_id
             WHERE sec.id = @secId AND sec.institution_id = @inst
             FOR UPDATE OF sec;
            """, conn, tx))
        {
            secCmd.Parameters.AddWithValue("secId", request.SectionId);
            secCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await secCmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new DomainRuleException("SECTION_NOT_FOUND", "Section not found.", 404);

            branchId = r.GetGuid(0);
            wingId = r.GetGuid(1);
            capacity = r.GetInt32(2);
            sessionStart = r.GetFieldValue<DateOnly>(3);
        }

        if (!currentUser.CanAccessBranch(branchId))
            throw new DomainRuleException("NOT_FOUND", "Section not found.", 404);

        await using (var countCmd = new NpgsqlCommand(
            "SELECT COUNT(*) FROM academics.enrollments WHERE section_id = @secId AND status = 'Active';", conn, tx))
        {
            countCmd.Parameters.AddWithValue("secId", request.SectionId);
            var activeInSection = (long)(await countCmd.ExecuteScalarAsync(ct))!;
            if (activeInSection >= capacity)
                throw new ConflictDomainException("SECTION_FULL", "Target section has reached maximum seat capacity.");
        }

        var enrollmentId = Guid.CreateVersion7();
        try
        {
            await using var enrCmd = new NpgsqlCommand("""
                INSERT INTO academics.enrollments (
                    id, institution_id, branch_id, wing_id, student_id,
                    academic_session_id, class_id, section_id, subject_group_id, roll_number, status, origin_node_id
                ) VALUES (
                    @id, @inst, @branch, @wing, @sid, @sess, @cls, @sec, @grp, @roll, 'Active', @node
                );
                """, conn, tx);
            enrCmd.Parameters.AddWithValue("id", enrollmentId);
            enrCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            enrCmd.Parameters.AddWithValue("branch", branchId);
            enrCmd.Parameters.AddWithValue("wing", wingId);
            enrCmd.Parameters.AddWithValue("sid", request.StudentId);
            enrCmd.Parameters.AddWithValue("sess", request.AcademicSessionId);
            enrCmd.Parameters.AddWithValue("cls", request.ClassId);
            enrCmd.Parameters.AddWithValue("sec", request.SectionId);
            enrCmd.Parameters.AddWithValue("grp", (object?)request.SubjectGroupId ?? DBNull.Value);
            enrCmd.Parameters.AddWithValue("roll", request.RollNumber);
            enrCmd.Parameters.AddWithValue("node", nodeConfig.NodeId);
            await enrCmd.ExecuteNonQueryAsync(ct);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            throw new ConflictDomainException("ACTIVE_ENROLLMENT_EXISTS", "Student already has an active enrollment in this academic session.");
        }

        foreach (var sub in request.Subjects)
        {
            await using var subCmd = new NpgsqlCommand("""
                INSERT INTO academics.enrollment_subjects (
                    id, enrollment_id, subject_id, subject_role, is_active, effective_from
                ) VALUES (
                    @id, @eid, @subId, @role, TRUE, @eff
                );
                """, conn, tx);
            subCmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
            subCmd.Parameters.AddWithValue("eid", enrollmentId);
            subCmd.Parameters.AddWithValue("subId", sub.SubjectId);
            subCmd.Parameters.AddWithValue("role", sub.SubjectRole);
            subCmd.Parameters.AddWithValue("eff", sessionStart);
            await subCmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);

        return new EnrollmentDto(
            enrollmentId, request.StudentId, branchId, request.AcademicSessionId,
            request.ClassId, request.SectionId, request.SubjectGroupId, request.RollNumber, "Active",
            request.Subjects.Select(s => new EnrollmentSubjectDto(s.SubjectId, s.SubjectRole, true)).ToList());
    }

    public async Task ConfigureGroupChangePolicyAsync(ConfigureGroupChangePolicyRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.AcademicsStructureManage);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand("""
            INSERT INTO academics.class_group_change_policies (
                id, institution_id, academic_session_id, class_id, cutoff_mode,
                cutoff_days, deadline_date, allow_principal_override, block_during_active_exam
            ) VALUES (
                @id, @inst, @sess, @cls, @mode, @days, @deadline, @ovr, @blk
            )
            ON CONFLICT (institution_id, academic_session_id, class_id) DO UPDATE SET
                cutoff_mode = EXCLUDED.cutoff_mode,
                cutoff_days = EXCLUDED.cutoff_days,
                deadline_date = EXCLUDED.deadline_date,
                allow_principal_override = EXCLUDED.allow_principal_override,
                block_during_active_exam = EXCLUDED.block_during_active_exam;
            """, conn);
        cmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        cmd.Parameters.AddWithValue("sess", request.AcademicSessionId);
        cmd.Parameters.AddWithValue("cls", request.ClassId);
        cmd.Parameters.AddWithValue("mode", request.CutoffMode.Trim());
        cmd.Parameters.AddWithValue("days", (object?)request.CutoffDays ?? DBNull.Value);
        cmd.Parameters.AddWithValue("deadline", (object?)request.DeadlineDate ?? DBNull.Value);
        cmd.Parameters.AddWithValue("ovr", request.AllowPrincipalOverride);
        cmd.Parameters.AddWithValue("blk", request.BlockDuringActiveExam);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<EnrollmentDto> ExecuteGroupChangeAsync(Guid enrollmentId, ExecuteGroupChangeRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.AcademicsStructureManage);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        Guid studentId;
        Guid branchId;
        Guid sessionId;
        Guid classId;
        Guid? oldGroupId;
        int rollNumber;
        DateOnly sessionStart;

        await using (var enrCmd = new NpgsqlCommand("""
            SELECT e.student_id, e.branch_id, e.academic_session_id, e.class_id, e.subject_group_id, e.roll_number, sess.start_date
              FROM academics.enrollments e
              JOIN academics.academic_sessions sess ON sess.id = e.academic_session_id
             WHERE e.id = @eid AND e.institution_id = @inst AND e.status = 'Active'
             FOR UPDATE OF e;
            """, conn, tx))
        {
            enrCmd.Parameters.AddWithValue("eid", enrollmentId);
            enrCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await enrCmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new DomainRuleException("ENROLLMENT_NOT_FOUND", "Active enrollment not found.", 404);

            studentId = r.GetGuid(0);
            branchId = r.GetGuid(1);
            sessionId = r.GetGuid(2);
            classId = r.GetGuid(3);
            oldGroupId = r.IsDBNull(4) ? null : r.GetGuid(4);
            rollNumber = r.GetInt32(5);
            sessionStart = r.GetFieldValue<DateOnly>(6);
        }

        if (!currentUser.CanAccessBranch(branchId))
            throw new DomainRuleException("NOT_FOUND", "Enrollment not found.", 404);

        // Evaluate configurable non-hardcoded group-change policy (D-033)
        GroupChangeCutoffMode cutoffMode = GroupChangeCutoffMode.DaysFromSessionStart;
        int? cutoffDays = 60;
        DateOnly? deadlineDate = null;
        bool allowOverride = true;
        bool blockDuringExam = true;

        await using (var polCmd = new NpgsqlCommand("""
            SELECT cutoff_mode, cutoff_days, deadline_date, allow_principal_override, block_during_active_exam
              FROM academics.class_group_change_policies
             WHERE institution_id = @inst AND academic_session_id = @sess AND class_id = @cls;
            """, conn, tx))
        {
            polCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            polCmd.Parameters.AddWithValue("sess", sessionId);
            polCmd.Parameters.AddWithValue("cls", classId);
            await using var r = await polCmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct))
            {
                cutoffMode = Enum.Parse<GroupChangeCutoffMode>(r.GetString(0), ignoreCase: true);
                cutoffDays = r.IsDBNull(1) ? null : r.GetInt32(1);
                deadlineDate = r.IsDBNull(2) ? null : r.GetFieldValue<DateOnly>(2);
                allowOverride = r.GetBoolean(3);
                blockDuringExam = r.GetBoolean(4);
            }
        }

        var check = GroupChangePolicyEvaluator.Evaluate(new GroupChangeEligibilityInput(
            cutoffMode, sessionStart, cutoffDays, deadlineDate, allowOverride, blockDuringExam,
            request.IsExamCurrentlyActive, request.IsPrincipalOverride, request.Reason, request.EffectiveDate));

        if (!check.IsAllowed)
            throw new DomainRuleException(check.RejectionCode!, check.RejectionMessage!, 409);

        // Check target section capacity
        int targetCapacity;
        await using (var secCmd = new NpgsqlCommand(
            "SELECT capacity FROM academics.sections WHERE id = @sec AND branch_id = @branch FOR UPDATE;", conn, tx))
        {
            secCmd.Parameters.AddWithValue("sec", request.TargetSectionId);
            secCmd.Parameters.AddWithValue("branch", branchId);
            var capObj = await secCmd.ExecuteScalarAsync(ct);
            if (capObj is not int cap)
                throw new DomainRuleException("TARGET_SECTION_NOT_FOUND", "Target section not found in student's branch.", 404);
            targetCapacity = cap;
        }

        await using (var cntCmd = new NpgsqlCommand(
            "SELECT COUNT(*) FROM academics.enrollments WHERE section_id = @sec AND status = 'Active';", conn, tx))
        {
            cntCmd.Parameters.AddWithValue("sec", request.TargetSectionId);
            var currentCount = (long)(await cntCmd.ExecuteScalarAsync(ct))!;
            if (currentCount >= targetCapacity)
                throw new ConflictDomainException("TARGET_SECTION_FULL", "Target group section has no available seats.");
        }

        // Deactivate old GroupCompulsory/Elective/FourthOptional subjects while preserving Compulsory & history
        await using (var closeSubCmd = new NpgsqlCommand("""
            UPDATE academics.enrollment_subjects
               SET is_active = FALSE,
                   effective_to = @eff,
                   drop_reason = 'DROPPED_ON_GROUP_CHANGE'
             WHERE enrollment_id = @eid
               AND is_active = TRUE
               AND subject_role <> 'Compulsory';
            """, conn, tx))
        {
            closeSubCmd.Parameters.AddWithValue("eff", request.EffectiveDate);
            closeSubCmd.Parameters.AddWithValue("eid", enrollmentId);
            await closeSubCmd.ExecuteNonQueryAsync(ct);
        }

        foreach (var newSub in request.NewGroupSubjects)
        {
            await using var addSubCmd = new NpgsqlCommand("""
                INSERT INTO academics.enrollment_subjects (
                    id, enrollment_id, subject_id, subject_role, is_active, effective_from
                ) VALUES (
                    @id, @eid, @subId, @role, TRUE, @eff
                );
                """, conn, tx);
            addSubCmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
            addSubCmd.Parameters.AddWithValue("eid", enrollmentId);
            addSubCmd.Parameters.AddWithValue("subId", newSub.SubjectId);
            addSubCmd.Parameters.AddWithValue("role", newSub.SubjectRole);
            addSubCmd.Parameters.AddWithValue("eff", request.EffectiveDate);
            await addSubCmd.ExecuteNonQueryAsync(ct);
        }

        await using (var updEnrCmd = new NpgsqlCommand("""
            UPDATE academics.enrollments
               SET subject_group_id = @grp,
                   section_id = @sec,
                   row_version = row_version + 1,
                   updated_at = NOW()
             WHERE id = @eid;
            """, conn, tx))
        {
            updEnrCmd.Parameters.AddWithValue("grp", request.ToGroupId);
            updEnrCmd.Parameters.AddWithValue("sec", request.TargetSectionId);
            updEnrCmd.Parameters.AddWithValue("eid", enrollmentId);
            await updEnrCmd.ExecuteNonQueryAsync(ct);
        }

        await using (var reqLogCmd = new NpgsqlCommand("""
            INSERT INTO academics.group_change_requests (
                id, institution_id, branch_id, enrollment_id, from_group_id, to_group_id,
                target_section_id, effective_date, reason, is_override, status, processed_by
            ) VALUES (
                @id, @inst, @branch, @eid, @fromGrp, @toGrp, @sec, @eff, @reason, @ovr, 'Applied', @actor
            );
            """, conn, tx))
        {
            reqLogCmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
            reqLogCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            reqLogCmd.Parameters.AddWithValue("branch", branchId);
            reqLogCmd.Parameters.AddWithValue("eid", enrollmentId);
            reqLogCmd.Parameters.AddWithValue("fromGrp", (object?)oldGroupId ?? DBNull.Value);
            reqLogCmd.Parameters.AddWithValue("toGrp", request.ToGroupId);
            reqLogCmd.Parameters.AddWithValue("sec", request.TargetSectionId);
            reqLogCmd.Parameters.AddWithValue("eff", request.EffectiveDate);
            reqLogCmd.Parameters.AddWithValue("reason", request.Reason.Trim());
            reqLogCmd.Parameters.AddWithValue("ovr", request.IsPrincipalOverride);
            reqLogCmd.Parameters.AddWithValue("actor", currentUser.UserId);
            await reqLogCmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);

        var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vault.AppendAsync(conn, new VaultAuditEntryInput(
            currentUser.InstitutionId, branchId, currentUser.UserId, "STUDENT_GROUP_CHANGED",
            "Enrollment", enrollmentId.ToString(), currentUser.ClientIp,
            $$"""{"toGroup":"{{request.ToGroupId}}","reason":"{{request.Reason}}"}"""), ct);

        var activeSubjects = new List<EnrollmentSubjectDto>();
        await using (var listCmd = new NpgsqlCommand(
            "SELECT subject_id, subject_role, is_active FROM academics.enrollment_subjects WHERE enrollment_id = @eid ORDER BY effective_from;", conn))
        {
            listCmd.Parameters.AddWithValue("eid", enrollmentId);
            await using var r = await listCmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                activeSubjects.Add(new EnrollmentSubjectDto(r.GetGuid(0), r.GetString(1), r.GetBoolean(2)));
        }

        return new EnrollmentDto(
            enrollmentId, studentId, branchId, sessionId, classId,
            request.TargetSectionId, request.ToGroupId, rollNumber, "Active", activeSubjects);
    }

    private void RequirePermission(string permissionCode)
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");
        if (!currentUser.HasPermission(permissionCode))
            throw new ForbiddenDomainException("PERMISSION_DENIED", $"Missing permission: {permissionCode}");
    }
}
