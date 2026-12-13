using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using Sms.Application.Common.Exceptions;
using Sms.Application.Common.Interfaces;
using Sms.Application.Exams;
using Sms.Application.Security;
using Sms.Contracts.Exams;
using Sms.Domain.Exams;
using Sms.Domain.Security;
using Sms.Infrastructure.Documents;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Sms.Infrastructure.Vault;

namespace Sms.Infrastructure.Exams;

public sealed class ExamService(
    SmsDbContext dbContext,
    ICurrentUserContext currentUser,
    AesGcmFieldEncryptionService encryptionService) : IExamService
{
    public async Task<ExamsOverviewDto> GetOverviewAsync(Guid? branchId = null, CancellationToken ct = default)
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");

        if (!currentUser.HasPermission(PermissionCodes.ExamsManage) &&
            !currentUser.HasPermission(PermissionCodes.ExamsVerify) &&
            !currentUser.HasPermission(PermissionCodes.ExamsApprovePublish))
        {
            throw new ForbiddenDomainException("PERMISSION_DENIED", $"Missing permission: {PermissionCodes.ExamsManage}");
        }

        if (branchId.HasValue && !currentUser.CanAccessBranch(branchId.Value))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var allowed = currentUser.AllowedBranchIds.ToArray();
        var termAllowed = allowed.Length > 0 ? "AND et.branch_id = ANY(@allowed)" : string.Empty;

        var scales = new List<GradingScaleDto>();
        var bandsByScale = new Dictionary<Guid, List<GradingBandDto>>();
        await using (var cmd = new NpgsqlCommand("""
            SELECT b.grading_scale_id, b.letter_grade, b.grade_point, b.min_percentage, b.max_percentage, b.is_failing
              FROM exams.grading_scale_bands b
              JOIN exams.grading_scales gs ON gs.id = b.grading_scale_id
             WHERE gs.institution_id = @inst
             ORDER BY b.min_percentage DESC;
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var sid = r.GetGuid(0);
                if (!bandsByScale.TryGetValue(sid, out var list))
                {
                    list = [];
                    bandsByScale[sid] = list;
                }
                list.Add(new GradingBandDto(r.GetString(1), r.GetDecimal(2), r.GetDecimal(3), r.GetDecimal(4), r.GetBoolean(5)));
            }
        }

        await using (var cmd = new NpgsqlCommand("""
            SELECT id, wing_id, name_en, name_bn, max_gpa, fourth_subject_bonus_threshold
              FROM exams.grading_scales
             WHERE institution_id = @inst
             ORDER BY created_at DESC;
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var sid = r.GetGuid(0);
                scales.Add(new GradingScaleDto(
                    sid, r.GetGuid(1), r.GetString(2), r.GetString(3),
                    r.GetDecimal(4), r.GetDecimal(5),
                    bandsByScale.GetValueOrDefault(sid, [])));
            }
        }

        var terms = new List<ExamTermListItemDto>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT et.id, et.branch_id, et.wing_id, et.academic_session_id, et.class_id,
                   acs.code, cls.name_en, et.code, et.name_en, et.name_bn, et.status, et.verified_by_user_id,
                   (SELECT COUNT(*)::int FROM exams.exam_subject_configs c WHERE c.exam_term_id = et.id),
                   (SELECT COUNT(*)::int FROM exams.student_marks m WHERE m.exam_term_id = et.id),
                   (SELECT COUNT(*)::int FROM exams.published_results p WHERE p.exam_term_id = et.id)
              FROM exams.exam_terms et
              JOIN academics.academic_sessions acs ON acs.id = et.academic_session_id
              JOIN academics.academic_classes cls ON cls.id = et.class_id
             WHERE et.institution_id = @inst
               AND (CAST(@branch AS uuid) IS NULL OR et.branch_id = CAST(@branch AS uuid))
               {termAllowed}
             ORDER BY et.created_at DESC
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
                terms.Add(new ExamTermListItemDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetGuid(3), r.GetGuid(4),
                    r.GetString(5), r.GetString(6), r.GetString(7), r.GetString(8), r.GetString(9),
                    r.GetString(10), r.IsDBNull(11) ? null : r.GetGuid(11),
                    r.GetInt32(12), r.GetInt32(13), r.GetInt32(14)));
            }
        }

        var configs = new List<ExamSubjectConfigItemDto>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT c.exam_term_id, c.subject_id, sub.code, sub.name_en, c.pair_group_code, c.is_fourth_optional,
                   c.cq_max, c.cq_pass, c.mcq_max, c.mcq_pass, c.practical_max, c.practical_pass, c.required_study_gap_days
              FROM exams.exam_subject_configs c
              JOIN exams.exam_terms et ON et.id = c.exam_term_id
              JOIN academics.subjects sub ON sub.id = c.subject_id
             WHERE et.institution_id = @inst
               AND (CAST(@branch AS uuid) IS NULL OR et.branch_id = CAST(@branch AS uuid))
               {termAllowed}
             ORDER BY sub.code ASC;
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.Add(new NpgsqlParameter("branch", NpgsqlDbType.Uuid) { Value = (object?)branchId ?? DBNull.Value });
            if (allowed.Length > 0)
                cmd.Parameters.Add(new NpgsqlParameter("allowed", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = allowed });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                configs.Add(new ExamSubjectConfigItemDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetString(3),
                    r.IsDBNull(4) ? null : r.GetString(4), r.GetBoolean(5),
                    r.GetDecimal(6), r.GetDecimal(7), r.GetDecimal(8), r.GetDecimal(9),
                    r.GetDecimal(10), r.GetDecimal(11), r.GetInt32(12)));
            }
        }

        var routine = new List<ExamRoutineListItemDto>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT er.exam_term_id, er.subject_id, sub.code, sub.name_en, er.exam_date, er.start_time, er.end_time
              FROM exams.exam_routine_entries er
              JOIN exams.exam_terms et ON et.id = er.exam_term_id
              JOIN academics.subjects sub ON sub.id = er.subject_id
             WHERE et.institution_id = @inst
               AND (CAST(@branch AS uuid) IS NULL OR et.branch_id = CAST(@branch AS uuid))
               {termAllowed}
             ORDER BY er.exam_date ASC, er.start_time ASC;
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.Add(new NpgsqlParameter("branch", NpgsqlDbType.Uuid) { Value = (object?)branchId ?? DBNull.Value });
            if (allowed.Length > 0)
                cmd.Parameters.Add(new NpgsqlParameter("allowed", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = allowed });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                routine.Add(new ExamRoutineListItemDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetString(3),
                    r.GetFieldValue<DateOnly>(4), r.GetFieldValue<TimeOnly>(5), r.GetFieldValue<TimeOnly>(6)));
            }
        }

        var results = new List<PublishedResultListItemDto>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT pr.exam_term_id, pr.student_id, st.student_code, p.name_en, p.name_bn,
                   pr.total_obtained, pr.total_max, pr.gpa, pr.letter_grade, pr.passed, pr.merit_position
              FROM exams.published_results pr
              JOIN exams.exam_terms et ON et.id = pr.exam_term_id
              JOIN people.students st ON st.id = pr.student_id
              JOIN people.persons p ON p.id = st.person_id
             WHERE et.institution_id = @inst
               AND (CAST(@branch AS uuid) IS NULL OR et.branch_id = CAST(@branch AS uuid))
               {termAllowed}
             ORDER BY pr.published_at DESC, pr.merit_position ASC NULLS LAST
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
                results.Add(new PublishedResultListItemDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetString(3), r.GetString(4),
                    r.GetDecimal(5), r.GetDecimal(6), r.GetDecimal(7), r.GetString(8),
                    r.GetBoolean(9), r.IsDBNull(10) ? null : r.GetInt32(10)));
            }
        }

        return new ExamsOverviewDto(scales, terms, configs, routine, results);
    }

    public async Task<GradingScaleDto> CreateGradingScaleAsync(CreateGradingScaleRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.ExamsManage);
        if (request.Bands.Count == 0)
            throw new DomainRuleException("GRADING_BANDS_REQUIRED", "At least one grading band is required.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        var scaleId = Guid.CreateVersion7();
        await using (var sCmd = new NpgsqlCommand("""
            INSERT INTO exams.grading_scales (
                id, institution_id, wing_id, name_en, name_bn, max_gpa, fourth_subject_bonus_threshold, is_active
            ) VALUES (
                @id, @inst, @wing, @en, @bn, @maxGpa, @thresh, TRUE
            );
            """, conn, tx))
        {
            sCmd.Parameters.AddWithValue("id", scaleId);
            sCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            sCmd.Parameters.AddWithValue("wing", request.WingId);
            sCmd.Parameters.AddWithValue("en", request.NameEn.Trim());
            sCmd.Parameters.AddWithValue("bn", request.NameBn.Trim());
            sCmd.Parameters.AddWithValue("maxGpa", request.MaxGpa);
            sCmd.Parameters.AddWithValue("thresh", request.FourthSubjectBonusThreshold);
            await sCmd.ExecuteNonQueryAsync(ct);
        }

        foreach (var b in request.Bands)
        {
            await using var bCmd = new NpgsqlCommand("""
                INSERT INTO exams.grading_scale_bands (
                    id, grading_scale_id, letter_grade, grade_point, min_percentage, max_percentage, is_failing
                ) VALUES (
                    @id, @sid, @lg, @gp, @min, @max, @fail
                );
                """, conn, tx);
            bCmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
            bCmd.Parameters.AddWithValue("sid", scaleId);
            bCmd.Parameters.AddWithValue("lg", b.LetterGrade.Trim());
            bCmd.Parameters.AddWithValue("gp", b.GradePoint);
            bCmd.Parameters.AddWithValue("min", b.MinPercentage);
            bCmd.Parameters.AddWithValue("max", b.MaxPercentage);
            bCmd.Parameters.AddWithValue("fail", b.IsFailing);
            await bCmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
        return new GradingScaleDto(scaleId, request.WingId, request.NameEn.Trim(), request.NameBn.Trim(),
            request.MaxGpa, request.FourthSubjectBonusThreshold, request.Bands);
    }

    public async Task<ExamTermDto> CreateExamTermAsync(CreateExamTermRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.ExamsManage);
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var id = Guid.CreateVersion7();
        var code = request.Code.Trim().ToUpperInvariant();
        await using var cmd = new NpgsqlCommand("""
            INSERT INTO exams.exam_terms (
                id, institution_id, branch_id, wing_id, academic_session_id, class_id, code, name_en, name_bn, status
            ) VALUES (
                @id, @inst, @branch, @wing, @sess, @cls, @code, @en, @bn, 'Draft'
            );
            """, conn);
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        cmd.Parameters.AddWithValue("branch", request.BranchId);
        cmd.Parameters.AddWithValue("wing", request.WingId);
        cmd.Parameters.AddWithValue("sess", request.AcademicSessionId);
        cmd.Parameters.AddWithValue("cls", request.ClassId);
        cmd.Parameters.AddWithValue("code", code);
        cmd.Parameters.AddWithValue("en", request.NameEn.Trim());
        cmd.Parameters.AddWithValue("bn", request.NameBn.Trim());
        await cmd.ExecuteNonQueryAsync(ct);

        return new ExamTermDto(id, request.BranchId, request.WingId, request.AcademicSessionId, request.ClassId,
            code, request.NameEn.Trim(), request.NameBn.Trim(), "Draft");
    }

    public async Task ConfigureExamSubjectAsync(Guid examTermId, ConfigureExamSubjectRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.ExamsManage);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await EnsureTermEditableAsync(conn, tx: null, examTermId, ct);

        await using var cmd = new NpgsqlCommand("""
            INSERT INTO exams.exam_subject_configs (
                id, exam_term_id, subject_id, pair_group_code, is_fourth_optional,
                cq_max, cq_pass, mcq_max, mcq_pass, practical_max, practical_pass, required_study_gap_days
            ) VALUES (
                @id, @tid, @sub, @pair, @fourth,
                @cqm, @cqp, @mcqm, @mcqp, @pm, @pp, @gap
            )
            ON CONFLICT (exam_term_id, subject_id) DO UPDATE SET
                pair_group_code = EXCLUDED.pair_group_code,
                is_fourth_optional = EXCLUDED.is_fourth_optional,
                cq_max = EXCLUDED.cq_max,
                cq_pass = EXCLUDED.cq_pass,
                mcq_max = EXCLUDED.mcq_max,
                mcq_pass = EXCLUDED.mcq_pass,
                practical_max = EXCLUDED.practical_max,
                practical_pass = EXCLUDED.practical_pass,
                required_study_gap_days = EXCLUDED.required_study_gap_days;
            """, conn);
        cmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
        cmd.Parameters.AddWithValue("tid", examTermId);
        cmd.Parameters.AddWithValue("sub", request.SubjectId);
        cmd.Parameters.Add(new NpgsqlParameter("pair", NpgsqlDbType.Varchar) { Value = (object?)request.PairGroupCode?.Trim().ToUpperInvariant() ?? DBNull.Value });
        cmd.Parameters.AddWithValue("fourth", request.IsFourthOptional);
        cmd.Parameters.AddWithValue("cqm", request.CqMax);
        cmd.Parameters.AddWithValue("cqp", request.CqPass);
        cmd.Parameters.AddWithValue("mcqm", request.McqMax);
        cmd.Parameters.AddWithValue("mcqp", request.McqPass);
        cmd.Parameters.AddWithValue("pm", request.PracticalMax);
        cmd.Parameters.AddWithValue("pp", request.PracticalPass);
        cmd.Parameters.AddWithValue("gap", Math.Clamp(request.RequiredStudyGapDays, 0, 14));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<IReadOnlyList<ExamRoutineEntryDto>> SuggestAndSaveRoutineAsync(
        Guid examTermId, SuggestExamRoutineRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.ExamsManage);

        var offDays = request.WeeklyOffDays
            .Select(d => Enum.Parse<DayOfWeek>(d.Trim(), ignoreCase: true))
            .ToArray();
        var holidays = request.HolidayDates.ToHashSet();

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        await EnsureTermEditableAsync(conn, tx, examTermId, ct);

        var subjects = new List<RoutineSubjectInput>();
        await using (var subCmd = new NpgsqlCommand("""
            SELECT c.subject_id, s.code, c.required_study_gap_days
              FROM exams.exam_subject_configs c
              JOIN academics.subjects s ON s.id = c.subject_id
             WHERE c.exam_term_id = @tid;
            """, conn, tx))
        {
            subCmd.Parameters.AddWithValue("tid", examTermId);
            await using var r = await subCmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                subjects.Add(new RoutineSubjectInput(r.GetGuid(0), r.GetString(1), r.GetInt32(2)));
            }
        }

        var suggested = ExamRoutineAutoSuggester.Suggest(new ExamRoutineSuggestionInput(
            request.StartDate, offDays, holidays, subjects, request.StartTime, request.EndTime));

        await using (var delCmd = new NpgsqlCommand("DELETE FROM exams.exam_routine_entries WHERE exam_term_id = @tid;", conn, tx))
        {
            delCmd.Parameters.AddWithValue("tid", examTermId);
            await delCmd.ExecuteNonQueryAsync(ct);
        }

        foreach (var slot in suggested)
        {
            await using var insCmd = new NpgsqlCommand("""
                INSERT INTO exams.exam_routine_entries (
                    id, exam_term_id, subject_id, exam_date, start_time, end_time
                ) VALUES (
                    @id, @tid, @sub, @dt, @st, @et
                );
                """, conn, tx);
            insCmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
            insCmd.Parameters.AddWithValue("tid", examTermId);
            insCmd.Parameters.AddWithValue("sub", slot.SubjectId);
            insCmd.Parameters.AddWithValue("dt", slot.ExamDate);
            insCmd.Parameters.AddWithValue("st", slot.StartTime);
            insCmd.Parameters.AddWithValue("et", slot.EndTime);
            await insCmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
        return suggested.Select(s => new ExamRoutineEntryDto(s.SubjectId, s.SubjectCode, s.ExamDate, s.StartTime, s.EndTime)).ToList();
    }

    public async Task EnterStudentMarksAsync(Guid examTermId, EnterStudentMarksRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.ExamsManage);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var branchId = await EnsureTermEditableAsync(conn, tx: null, examTermId, ct);

        decimal cqMax, mcqMax, pracMax;
        await using (var cfgCmd = new NpgsqlCommand("""
            SELECT cq_max, mcq_max, practical_max
              FROM exams.exam_subject_configs
             WHERE exam_term_id = @tid AND subject_id = @sub;
            """, conn))
        {
            cfgCmd.Parameters.AddWithValue("tid", examTermId);
            cfgCmd.Parameters.AddWithValue("sub", request.SubjectId);
            await using var r = await cfgCmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new DomainRuleException("SUBJECT_NOT_CONFIGURED", "Subject is not configured for this exam term.", 404);
            cqMax = r.GetDecimal(0);
            mcqMax = r.GetDecimal(1);
            pracMax = r.GetDecimal(2);
        }

        if (request.CqObtained < 0 || request.CqObtained > cqMax ||
            request.McqObtained < 0 || request.McqObtained > mcqMax ||
            request.PracticalObtained < 0 || request.PracticalObtained > pracMax)
        {
            throw new DomainRuleException("MARKS_OUT_OF_RANGE", "Entered marks exceed configured subject maximums.");
        }

        await using var cmd = new NpgsqlCommand("""
            INSERT INTO exams.student_marks (
                id, exam_term_id, institution_id, branch_id, student_id, subject_id,
                is_absent, cq_obtained, mcq_obtained, practical_obtained, entered_by_user_id, updated_at
            ) VALUES (
                @id, @tid, @inst, @branch, @stu, @sub,
                @abs, @cq, @mcq, @prac, @actor, NOW()
            )
            ON CONFLICT (exam_term_id, student_id, subject_id) DO UPDATE SET
                is_absent = EXCLUDED.is_absent,
                cq_obtained = EXCLUDED.cq_obtained,
                mcq_obtained = EXCLUDED.mcq_obtained,
                practical_obtained = EXCLUDED.practical_obtained,
                entered_by_user_id = EXCLUDED.entered_by_user_id,
                updated_at = NOW();
            """, conn);
        cmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
        cmd.Parameters.AddWithValue("tid", examTermId);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        cmd.Parameters.AddWithValue("branch", branchId);
        cmd.Parameters.AddWithValue("stu", request.StudentId);
        cmd.Parameters.AddWithValue("sub", request.SubjectId);
        cmd.Parameters.AddWithValue("abs", request.IsAbsent);
        cmd.Parameters.AddWithValue("cq", request.IsAbsent ? 0m : request.CqObtained);
        cmd.Parameters.AddWithValue("mcq", request.IsAbsent ? 0m : request.McqObtained);
        cmd.Parameters.AddWithValue("prac", request.IsAbsent ? 0m : request.PracticalObtained);
        cmd.Parameters.AddWithValue("actor", currentUser.UserId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<ExamTermDto> VerifyExamTermAsync(Guid examTermId, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.ExamsVerify);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand("""
            UPDATE exams.exam_terms
               SET status = 'Verified',
                   verified_by_user_id = @actor,
                   verified_at = NOW()
             WHERE id = @tid AND institution_id = @inst AND status = 'Draft'
            RETURNING branch_id, wing_id, academic_session_id, class_id, code, name_en, name_bn, status;
            """, conn);
        cmd.Parameters.AddWithValue("actor", currentUser.UserId);
        cmd.Parameters.AddWithValue("tid", examTermId);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct))
            throw new ConflictDomainException("INVALID_EXAM_STATE", "Exam term not found or not in Draft status.");

        return new ExamTermDto(
            examTermId, r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetGuid(3),
            r.GetString(4), r.GetString(5), r.GetString(6), r.GetString(7));
    }

    public async Task<ExamTermDto> ApproveExamTermAsync(Guid examTermId, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.ExamsApprovePublish);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        string status;
        Guid? verifiedBy;
        Guid branchId, wingId, sessId, clsId;
        string code, nameEn, nameBn;

        await using (var selCmd = new NpgsqlCommand("""
            SELECT branch_id, wing_id, academic_session_id, class_id, code, name_en, name_bn, status, verified_by_user_id
              FROM exams.exam_terms
             WHERE id = @tid AND institution_id = @inst
             FOR UPDATE;
            """, conn, tx))
        {
            selCmd.Parameters.AddWithValue("tid", examTermId);
            selCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await selCmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new DomainRuleException("EXAM_TERM_NOT_FOUND", "Exam term not found.", 404);

            branchId = r.GetGuid(0);
            wingId = r.GetGuid(1);
            sessId = r.GetGuid(2);
            clsId = r.GetGuid(3);
            code = r.GetString(4);
            nameEn = r.GetString(5);
            nameBn = r.GetString(6);
            status = r.GetString(7);
            verifiedBy = r.IsDBNull(8) ? null : r.GetGuid(8);
        }

        var guard = ExamPublishGuard.ValidateApprove(status, verifiedBy, currentUser.UserId);
        if (!guard.IsAllowed)
            throw new ConflictDomainException(guard.ErrorCode!, guard.ErrorMessage!);

        await using (var updCmd = new NpgsqlCommand("""
            UPDATE exams.exam_terms
               SET status = 'Approved',
                   approved_by_user_id = @actor,
                   approved_at = NOW()
             WHERE id = @tid;
            """, conn, tx))
        {
            updCmd.Parameters.AddWithValue("actor", currentUser.UserId);
            updCmd.Parameters.AddWithValue("tid", examTermId);
            await updCmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
        return new ExamTermDto(examTermId, branchId, wingId, sessId, clsId, code, nameEn, nameBn, "Approved");
    }

    public async Task<IReadOnlyList<PublishedStudentResultDto>> PublishExamTermAsync(Guid examTermId, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.ExamsApprovePublish);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        await using (var lockCmd = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended('exam_pub_' || @tid::text, 701));", conn, tx))
        {
            lockCmd.Parameters.AddWithValue("tid", examTermId);
            await lockCmd.ExecuteNonQueryAsync(ct);
        }

        Guid branchId, wingId;
        string status;
        await using (var termCmd = new NpgsqlCommand("""
            SELECT branch_id, wing_id, status
              FROM exams.exam_terms
             WHERE id = @tid AND institution_id = @inst
             FOR UPDATE;
            """, conn, tx))
        {
            termCmd.Parameters.AddWithValue("tid", examTermId);
            termCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await termCmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new DomainRuleException("EXAM_TERM_NOT_FOUND", "Exam term not found.", 404);
            branchId = r.GetGuid(0);
            wingId = r.GetGuid(1);
            status = r.GetString(2);
        }

        // Idempotent replay when already Published
        if (status == "Published")
        {
            var existing = await LoadPublishedResultsAsync(conn, tx, examTermId, ct);
            await tx.CommitAsync(ct);
            return existing;
        }

        // Load active grading scale for this wing
        Guid? scaleId = null;
        decimal maxGpa = 5.00m;
        decimal bonusThreshold = 2.00m;
        await using (var gsCmd = new NpgsqlCommand("""
            SELECT id, max_gpa, fourth_subject_bonus_threshold
              FROM exams.grading_scales
             WHERE institution_id = @inst AND wing_id = @wing AND is_active = TRUE
             ORDER BY created_at DESC
             LIMIT 1;
            """, conn, tx))
        {
            gsCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            gsCmd.Parameters.AddWithValue("wing", wingId);
            await using var r = await gsCmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct))
            {
                scaleId = r.GetGuid(0);
                maxGpa = r.GetDecimal(1);
                bonusThreshold = r.GetDecimal(2);
            }
        }

        var bands = new List<GradingBandRule>();
        if (scaleId.HasValue)
        {
            await using var bCmd = new NpgsqlCommand("""
                SELECT letter_grade, grade_point, min_percentage, max_percentage, is_failing
                  FROM exams.grading_scale_bands
                 WHERE grading_scale_id = @sid;
                """, conn, tx);
            bCmd.Parameters.AddWithValue("sid", scaleId.Value);
            await using var r = await bCmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                bands.Add(new GradingBandRule(r.GetString(0), r.GetDecimal(1), r.GetDecimal(2), r.GetDecimal(3), r.GetBoolean(4)));
            }
        }

        var studentMarksRows = new Dictionary<Guid, (string NameEn, string NameBn, List<SubjectMarkEvaluationInput> Marks)>();
        await using (var mCmd = new NpgsqlCommand("""
            SELECT m.student_id, p.name_en, p.name_bn, m.subject_id, s.name_en,
                   c.pair_group_code, c.is_fourth_optional, m.is_absent,
                   m.cq_obtained, c.cq_max, c.cq_pass,
                   m.mcq_obtained, c.mcq_max, c.mcq_pass,
                   m.practical_obtained, c.practical_max, c.practical_pass
              FROM exams.student_marks m
              JOIN people.students st ON st.id = m.student_id
              JOIN people.persons p ON p.id = st.person_id
              JOIN academics.subjects s ON s.id = m.subject_id
              JOIN exams.exam_subject_configs c ON c.exam_term_id = m.exam_term_id AND c.subject_id = m.subject_id
             WHERE m.exam_term_id = @tid;
            """, conn, tx))
        {
            mCmd.Parameters.AddWithValue("tid", examTermId);
            await using var r = await mCmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var sid = r.GetGuid(0);
                if (!studentMarksRows.TryGetValue(sid, out var entry))
                {
                    entry = (r.GetString(1), r.GetString(2), []);
                    studentMarksRows[sid] = entry;
                }

                entry.Marks.Add(new SubjectMarkEvaluationInput(
                    r.GetGuid(3),
                    r.GetString(4),
                    r.IsDBNull(5) ? null : r.GetString(5),
                    r.GetBoolean(6),
                    r.GetBoolean(7),
                    r.GetDecimal(8), r.GetDecimal(9), r.GetDecimal(10),
                    r.GetDecimal(11), r.GetDecimal(12), r.GetDecimal(13),
                    r.GetDecimal(14), r.GetDecimal(15), r.GetDecimal(16)));
            }
        }

        var pubCheck = ExamPublishGuard.ValidatePublish(status, scaleId.HasValue && bands.Count > 0, studentMarksRows.Count);
        if (!pubCheck.IsAllowed)
            throw new ConflictDomainException(pubCheck.ErrorCode!, pubCheck.ErrorMessage!);

        var evaluated = studentMarksRows.Select(kvp => new
        {
            StudentId = kvp.Key,
            kvp.Value.NameEn,
            kvp.Value.NameBn,
            Eval = ExamResultEvaluator.EvaluateStudent(kvp.Value.Marks, bands, maxGpa, bonusThreshold)
        }).ToList();

        // Assign deterministic merit positions to passing students
        var meritOrder = evaluated
            .Where(e => e.Eval.Passed)
            .OrderByDescending(e => e.Eval.Gpa)
            .ThenByDescending(e => e.Eval.TotalObtained)
            .ThenBy(e => e.StudentId)
            .Select((e, idx) => (e.StudentId, Rank: idx + 1))
            .ToDictionary(x => x.StudentId, x => x.Rank);

        var publishedDtos = new List<PublishedStudentResultDto>(evaluated.Count);
        foreach (var item in evaluated)
        {
            int? merit = meritOrder.TryGetValue(item.StudentId, out var rank) ? rank : null;
            var subDtos = item.Eval.Subjects.Select(s => new PublishedSubjectBreakdownDto(
                s.Label, s.Obtained, s.MaxMarks, s.GradePoint, s.LetterGrade, s.Passed, s.IsFourthOptional)).ToList();

            var dto = new PublishedStudentResultDto(
                item.StudentId, item.NameEn, item.NameBn,
                item.Eval.TotalObtained, item.Eval.TotalMax, item.Eval.Gpa,
                item.Eval.LetterGrade, item.Eval.Passed, item.Eval.FailedSubjectsCount, merit, subDtos);
            publishedDtos.Add(dto);

            await using var insPub = new NpgsqlCommand("""
                INSERT INTO exams.published_results (
                    id, exam_term_id, student_id, total_obtained, total_max, gpa,
                    letter_grade, passed, failed_subjects_count, merit_position, result_json
                ) VALUES (
                    @id, @tid, @sid, @totObt, @totMax, @gpa,
                    @lg, @pass, @failCnt, @merit, @json::jsonb
                );
                """, conn, tx);
            insPub.Parameters.AddWithValue("id", Guid.CreateVersion7());
            insPub.Parameters.AddWithValue("tid", examTermId);
            insPub.Parameters.AddWithValue("sid", item.StudentId);
            insPub.Parameters.AddWithValue("totObt", item.Eval.TotalObtained);
            insPub.Parameters.AddWithValue("totMax", item.Eval.TotalMax);
            insPub.Parameters.AddWithValue("gpa", item.Eval.Gpa);
            insPub.Parameters.AddWithValue("lg", item.Eval.LetterGrade);
            insPub.Parameters.AddWithValue("pass", item.Eval.Passed);
            insPub.Parameters.AddWithValue("failCnt", item.Eval.FailedSubjectsCount);
            insPub.Parameters.Add(new NpgsqlParameter("merit", NpgsqlDbType.Integer) { Value = (object?)merit ?? DBNull.Value });
            insPub.Parameters.AddWithValue("json", JsonSerializer.Serialize(dto));
            await insPub.ExecuteNonQueryAsync(ct);
        }

        await using (var updTerm = new NpgsqlCommand("""
            UPDATE exams.exam_terms
               SET status = 'Published',
                   published_by_user_id = @actor,
                   published_at = NOW()
             WHERE id = @tid;
            """, conn, tx))
        {
            updTerm.Parameters.AddWithValue("actor", currentUser.UserId);
            updTerm.Parameters.AddWithValue("tid", examTermId);
            await updTerm.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);

        var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vault.AppendAsync(conn, new VaultAuditEntryInput(
            currentUser.InstitutionId, branchId, currentUser.UserId, "EXAM_RESULTS_PUBLISHED",
            "ExamTerm", examTermId.ToString(), currentUser.ClientIp,
            $$"""{"publishedStudents":{{publishedDtos.Count}}}"""), ct);

        return publishedDtos.OrderBy(p => p.MeritPosition ?? int.MaxValue).ThenBy(p => p.StudentNameEn).ToList();
    }

    public async Task<byte[]> GenerateReportCardPdfAsync(Guid examTermId, Guid studentId, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.ExamsManage);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand("""
            SELECT i.name_bn, i.name_en, b.branch_code || ' — ' || b.name_bn,
                   t.name_bn, t.name_en, st.student_code, pr.result_json::text
              FROM exams.published_results pr
              JOIN exams.exam_terms t ON t.id = pr.exam_term_id
              JOIN core.institutions i ON i.id = t.institution_id
              JOIN core.branches b ON b.id = t.branch_id
              JOIN people.students st ON st.id = pr.student_id
             WHERE pr.exam_term_id = @tid AND pr.student_id = @sid AND t.institution_id = @inst;
            """, conn);
        cmd.Parameters.AddWithValue("tid", examTermId);
        cmd.Parameters.AddWithValue("sid", studentId);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct))
            throw new DomainRuleException("PUBLISHED_RESULT_NOT_FOUND", "Published result not found for this student.", 404);

        var resultDto = JsonSerializer.Deserialize<PublishedStudentResultDto>(r.GetString(6))!;
        var generator = new BanglaExamDocumentPdfGenerator(encryptionService.BlindIndexKey);
        return generator.GenerateReportCardPdf(new ExamReportCardPdfModel(
            r.GetString(0), r.GetString(1), r.GetString(2),
            r.GetString(3), r.GetString(4), r.GetString(5), resultDto));
    }

    public async Task<byte[]> GenerateAdmitCardPdfAsync(Guid examTermId, Guid studentId, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.ExamsManage);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        string instBn, instEn, branchDisplay, examBn, examEn, stuCode, stuBn, stuEn;
        await using (var hdrCmd = new NpgsqlCommand("""
            SELECT i.name_bn, i.name_en, b.branch_code || ' — ' || b.name_bn,
                   t.name_bn, t.name_en, st.student_code, p.name_bn, p.name_en
              FROM exams.exam_terms t
              JOIN core.institutions i ON i.id = t.institution_id
              JOIN core.branches b ON b.id = t.branch_id
              JOIN people.students st ON st.id = @sid AND st.institution_id = t.institution_id
              JOIN people.persons p ON p.id = st.person_id
             WHERE t.id = @tid AND t.institution_id = @inst;
            """, conn))
        {
            hdrCmd.Parameters.AddWithValue("tid", examTermId);
            hdrCmd.Parameters.AddWithValue("sid", studentId);
            hdrCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await hdrCmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new DomainRuleException("ADMIT_CARD_DATA_NOT_FOUND", "Exam term or student not found.", 404);

            instBn = r.GetString(0);
            instEn = r.GetString(1);
            branchDisplay = r.GetString(2);
            examBn = r.GetString(3);
            examEn = r.GetString(4);
            stuCode = r.GetString(5);
            stuBn = r.GetString(6);
            stuEn = r.GetString(7);
        }

        var routine = new List<ExamRoutineEntryDto>();
        await using (var rCmd = new NpgsqlCommand("""
            SELECT re.subject_id, s.code, re.exam_date, re.start_time, re.end_time
              FROM exams.exam_routine_entries re
              JOIN academics.subjects s ON s.id = re.subject_id
             WHERE re.exam_term_id = @tid
             ORDER BY re.exam_date ASC, re.start_time ASC;
            """, conn))
        {
            rCmd.Parameters.AddWithValue("tid", examTermId);
            await using var r = await rCmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                routine.Add(new ExamRoutineEntryDto(
                    r.GetGuid(0), r.GetString(1),
                    r.GetFieldValue<DateOnly>(2), r.GetFieldValue<TimeOnly>(3), r.GetFieldValue<TimeOnly>(4)));
            }
        }

        var generator = new BanglaExamDocumentPdfGenerator(encryptionService.BlindIndexKey);
        return generator.GenerateAdmitCardPdf(new ExamAdmitCardPdfModel(
            instBn, instEn, branchDisplay, examBn, examEn, stuCode, stuBn, stuEn, routine));
    }

    private async Task<Guid> EnsureTermEditableAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, Guid examTermId, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("""
            SELECT branch_id, status
              FROM exams.exam_terms
             WHERE id = @tid AND institution_id = @inst;
            """, conn, tx);
        cmd.Parameters.AddWithValue("tid", examTermId);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct))
            throw new DomainRuleException("EXAM_TERM_NOT_FOUND", "Exam term not found.", 404);

        var branchId = r.GetGuid(0);
        var status = r.GetString(1);
        if (!currentUser.CanAccessBranch(branchId))
            throw new DomainRuleException("NOT_FOUND", "Exam term not found.", 404);
        if (status == "Published")
            throw new ConflictDomainException("EXAM_ALREADY_PUBLISHED", "Published exam terms are locked and cannot be edited.");

        return branchId;
    }

    private static async Task<IReadOnlyList<PublishedStudentResultDto>> LoadPublishedResultsAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, Guid examTermId, CancellationToken ct)
    {
        var items = new List<PublishedStudentResultDto>();
        await using var cmd = new NpgsqlCommand("""
            SELECT result_json::text
              FROM exams.published_results
             WHERE exam_term_id = @tid
             ORDER BY merit_position ASC NULLS LAST;
            """, conn, tx);
        cmd.Parameters.AddWithValue("tid", examTermId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            items.Add(JsonSerializer.Deserialize<PublishedStudentResultDto>(r.GetString(0))!);
        }
        return items;
    }

    private void RequirePermission(string permissionCode)
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");
        if (!currentUser.HasPermission(permissionCode))
            throw new ForbiddenDomainException("PERMISSION_DENIED", $"Missing permission: {permissionCode}");
    }

    public async Task<byte[]> GenerateTabulationSheetPdfAsync(Guid examTermId, CancellationToken ct = default)
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");
        if (!currentUser.HasPermission(PermissionCodes.ExamsManage) &&
            !currentUser.HasPermission(PermissionCodes.ExamsVerify) &&
            !currentUser.HasPermission(PermissionCodes.ExamsApprovePublish) &&
            !currentUser.HasPermission(PermissionCodes.ReportsView))
        {
            throw new ForbiddenDomainException("PERMISSION_DENIED", $"Missing permission: {PermissionCodes.ExamsManage}");
        }

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        string instBn, instEn, branchDisplay, examBn, examEn;
        await using (var hdrCmd = new NpgsqlCommand("""
            SELECT i.name_bn, i.name_en, b.branch_code || ' — ' || b.name_en, t.name_bn, t.name_en
              FROM exams.exam_terms t
              JOIN core.institutions i ON i.id = t.institution_id
              JOIN core.branches b ON b.id = t.branch_id
             WHERE t.id = @tid AND t.institution_id = @inst;
            """, conn))
        {
            hdrCmd.Parameters.AddWithValue("tid", examTermId);
            hdrCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await hdrCmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new DomainRuleException("NOT_FOUND", "Exam term not found.", 404);
            instBn = r.GetString(0);
            instEn = r.GetString(1);
            branchDisplay = r.GetString(2);
            examBn = r.GetString(3);
            examEn = r.GetString(4);
        }

        var results = new List<PublishedStudentResultDto>();
        var jsonOpts = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        await using (var rCmd = new NpgsqlCommand("""
            SELECT result_json::text
              FROM exams.published_results
             WHERE exam_term_id = @tid
             ORDER BY merit_position ASC NULLS LAST;
            """, conn))
        {
            rCmd.Parameters.AddWithValue("tid", examTermId);
            await using var r = await rCmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                results.Add(JsonSerializer.Deserialize<PublishedStudentResultDto>(r.GetString(0), jsonOpts)!);
            }
        }

        var generator = new BanglaExamDocumentPdfGenerator(encryptionService.BlindIndexKey);
        return generator.GenerateExamTabulationSheetPdf(new TabulationSheetPdfModel(
            instBn, instEn, branchDisplay, examBn, examEn, results));
    }
}
