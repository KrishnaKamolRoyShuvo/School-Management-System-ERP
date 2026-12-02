using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using Sms.Application.Common.Exceptions;
using Sms.Application.Common.Interfaces;
using Sms.Application.Security;
using Sms.Application.Timetable;
using Sms.Contracts.Timetable;
using Sms.Domain.Security;
using Sms.Domain.Timetable;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Sms.Infrastructure.Vault;

namespace Sms.Infrastructure.Timetable;

public sealed class TimetableService(
    SmsDbContext dbContext,
    ICurrentUserContext currentUser,
    AesGcmFieldEncryptionService encryptionService) : ITimetableService
{
    public async Task<TimetableOverviewDto> GetOverviewAsync(Guid? branchId = null, CancellationToken ct = default)
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");

        RequirePermission(PermissionCodes.TimetableManage);

        if (branchId.HasValue && !currentUser.CanAccessBranch(branchId.Value))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var allowed = currentUser.AllowedBranchIds.ToArray();
        var holAllowed = allowed.Length > 0 ? "AND branch_id = ANY(@allowed)" : string.Empty;
        var shAllowed = allowed.Length > 0 ? "AND sh.branch_id = ANY(@allowed)" : string.Empty;
        var tsAllowed = allowed.Length > 0 ? "AND ts.branch_id = ANY(@allowed)" : string.Empty;
        var subAllowed = allowed.Length > 0 ? "AND sa.branch_id = ANY(@allowed)" : string.Empty;

        var holidays = new List<SchoolHolidayDto>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT id, branch_id, holiday_date, title_en, title_bn
              FROM core.school_holidays
             WHERE institution_id = @inst
               AND (CAST(@branch AS uuid) IS NULL OR branch_id = CAST(@branch AS uuid))
               {holAllowed}
             ORDER BY holiday_date ASC;
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.Add(new NpgsqlParameter("branch", NpgsqlDbType.Uuid) { Value = (object?)branchId ?? DBNull.Value });
            if (allowed.Length > 0)
                cmd.Parameters.Add(new NpgsqlParameter("allowed", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = allowed });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                holidays.Add(new SchoolHolidayDto(r.GetGuid(0), r.GetGuid(1), r.GetFieldValue<DateOnly>(2), r.GetString(3), r.GetString(4)));
            }
        }

        var periods = new List<ShiftPeriodDto>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT sp.id, sp.shift_id, sp.period_number, sp.label_en, sp.start_time, sp.end_time, sp.is_break
              FROM academics.shift_periods sp
              JOIN academics.shifts sh ON sh.id = sp.shift_id
             WHERE sp.institution_id = @inst
               AND (CAST(@branch AS uuid) IS NULL OR sh.branch_id = CAST(@branch AS uuid))
               {shAllowed}
             ORDER BY sh.code ASC, sp.period_number ASC;
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.Add(new NpgsqlParameter("branch", NpgsqlDbType.Uuid) { Value = (object?)branchId ?? DBNull.Value });
            if (allowed.Length > 0)
                cmd.Parameters.Add(new NpgsqlParameter("allowed", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = allowed });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                periods.Add(new ShiftPeriodDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetInt32(2), r.GetString(3),
                    r.GetFieldValue<TimeOnly>(4), r.GetFieldValue<TimeOnly>(5), r.GetBoolean(6)));
            }
        }

        var rooms = new List<ClassroomDto>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT id, branch_id, building_name, room_code, room_type, capacity
              FROM academics.classrooms
             WHERE institution_id = @inst AND is_active = TRUE
               AND (CAST(@branch AS uuid) IS NULL OR branch_id = CAST(@branch AS uuid))
               {holAllowed}
             ORDER BY building_name ASC, room_code ASC;
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.Add(new NpgsqlParameter("branch", NpgsqlDbType.Uuid) { Value = (object?)branchId ?? DBNull.Value });
            if (allowed.Length > 0)
                cmd.Parameters.Add(new NpgsqlParameter("allowed", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = allowed });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                rooms.Add(new ClassroomDto(r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetInt32(5)));
            }
        }

        var slots = new List<TimetableSlotDetailDto>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT ts.id, ts.branch_id, ts.academic_session_id, ts.day_of_week,
                   ts.period_id, sp.period_number, sp.label_en, sp.start_time, sp.end_time,
                   ts.section_id, sec.name, cls.name_en,
                   ts.subject_id, sub.code,
                   ts.teacher_employee_id, tp.name_en,
                   ts.room_id, rm.room_code, ts.revision_no
              FROM academics.timetable_slots ts
              JOIN academics.shift_periods sp ON sp.id = ts.period_id
              JOIN academics.sections sec ON sec.id = ts.section_id
              JOIN academics.academic_classes cls ON cls.id = sec.class_id
              JOIN academics.subjects sub ON sub.id = ts.subject_id
              JOIN people.employees emp ON emp.id = ts.teacher_employee_id
              JOIN people.persons tp ON tp.id = emp.person_id
              JOIN academics.classrooms rm ON rm.id = ts.room_id
             WHERE ts.institution_id = @inst AND ts.is_active = TRUE
               AND (CAST(@branch AS uuid) IS NULL OR ts.branch_id = CAST(@branch AS uuid))
               {tsAllowed}
             ORDER BY ts.day_of_week ASC, sp.period_number ASC, sec.name ASC
             LIMIT 200;
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.Add(new NpgsqlParameter("branch", NpgsqlDbType.Uuid) { Value = (object?)branchId ?? DBNull.Value });
            if (allowed.Length > 0)
                cmd.Parameters.Add(new NpgsqlParameter("allowed", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = allowed });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                slots.Add(new TimetableSlotDetailDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetInt16(3),
                    r.GetGuid(4), r.GetInt32(5), r.GetString(6), r.GetFieldValue<TimeOnly>(7), r.GetFieldValue<TimeOnly>(8),
                    r.GetGuid(9), r.GetString(10), r.GetString(11),
                    r.GetGuid(12), r.GetString(13),
                    r.GetGuid(14), r.GetString(15),
                    r.GetGuid(16), r.GetString(17), r.GetInt32(18)));
            }
        }

        var substitutes = new List<SubstituteListItemDto>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT sa.id, sa.timetable_slot_id, sa.substitute_date, sa.substitute_employee_id, p.name_en, sa.reason
              FROM academics.substitute_assignments sa
              JOIN people.employees e ON e.id = sa.substitute_employee_id
              JOIN people.persons p ON p.id = e.person_id
             WHERE sa.institution_id = @inst
               AND (CAST(@branch AS uuid) IS NULL OR sa.branch_id = CAST(@branch AS uuid))
               {subAllowed}
             ORDER BY sa.substitute_date DESC, sa.assigned_at DESC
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
                substitutes.Add(new SubstituteListItemDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetFieldValue<DateOnly>(2),
                    r.GetGuid(3), r.GetString(4), r.GetString(5)));
            }
        }

        return new TimetableOverviewDto(holidays, periods, rooms, slots, substitutes);
    }

    public async Task<SchoolHolidayDto> CreateHolidayAsync(CreateSchoolHolidayRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.TimetableManage);
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var id = Guid.CreateVersion7();
        await using var cmd = new NpgsqlCommand("""
            INSERT INTO core.school_holidays (id, institution_id, branch_id, holiday_date, title_en, title_bn)
            VALUES (@id, @inst, @branch, @dt, @en, @bn)
            ON CONFLICT (institution_id, branch_id, holiday_date) DO UPDATE SET
                title_en = EXCLUDED.title_en,
                title_bn = EXCLUDED.title_bn
            RETURNING id;
            """, conn);
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        cmd.Parameters.AddWithValue("branch", request.BranchId);
        cmd.Parameters.AddWithValue("dt", request.HolidayDate);
        cmd.Parameters.AddWithValue("en", request.TitleEn.Trim());
        cmd.Parameters.AddWithValue("bn", request.TitleBn.Trim());
        var savedId = (Guid)(await cmd.ExecuteScalarAsync(ct))!;

        return new SchoolHolidayDto(savedId, request.BranchId, request.HolidayDate, request.TitleEn.Trim(), request.TitleBn.Trim());
    }

    public async Task<ShiftPeriodDto> CreateShiftPeriodAsync(CreateShiftPeriodRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.TimetableManage);
        if (request.EndTime <= request.StartTime)
            throw new DomainRuleException("INVALID_PERIOD_TIME", "Period end time must be after start time.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var id = Guid.CreateVersion7();
        await using var cmd = new NpgsqlCommand("""
            INSERT INTO academics.shift_periods (id, institution_id, shift_id, period_number, label_en, start_time, end_time, is_break)
            VALUES (@id, @inst, @shift, @num, @lbl, @st, @et, @brk)
            ON CONFLICT (shift_id, period_number) DO UPDATE SET
                label_en = EXCLUDED.label_en,
                start_time = EXCLUDED.start_time,
                end_time = EXCLUDED.end_time,
                is_break = EXCLUDED.is_break
            RETURNING id;
            """, conn);
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        cmd.Parameters.AddWithValue("shift", request.ShiftId);
        cmd.Parameters.AddWithValue("num", request.PeriodNumber);
        cmd.Parameters.AddWithValue("lbl", request.LabelEn.Trim());
        cmd.Parameters.AddWithValue("st", request.StartTime);
        cmd.Parameters.AddWithValue("et", request.EndTime);
        cmd.Parameters.AddWithValue("brk", request.IsBreak);
        var savedId = (Guid)(await cmd.ExecuteScalarAsync(ct))!;

        return new ShiftPeriodDto(savedId, request.ShiftId, request.PeriodNumber, request.LabelEn.Trim(),
            request.StartTime, request.EndTime, request.IsBreak);
    }

    public async Task<ClassroomDto> CreateClassroomAsync(CreateClassroomRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.TimetableManage);
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var id = Guid.CreateVersion7();
        var code = request.RoomCode.Trim().ToUpperInvariant();
        await using var cmd = new NpgsqlCommand("""
            INSERT INTO academics.classrooms (id, institution_id, branch_id, building_name, room_code, room_type, capacity, is_active)
            VALUES (@id, @inst, @branch, @bld, @code, @rtype, @cap, TRUE)
            ON CONFLICT (branch_id, room_code) DO UPDATE SET
                building_name = EXCLUDED.building_name,
                room_type = EXCLUDED.room_type,
                capacity = EXCLUDED.capacity,
                is_active = TRUE
            RETURNING id;
            """, conn);
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        cmd.Parameters.AddWithValue("branch", request.BranchId);
        cmd.Parameters.AddWithValue("bld", request.BuildingName.Trim());
        cmd.Parameters.AddWithValue("code", code);
        cmd.Parameters.AddWithValue("rtype", request.RoomType.Trim());
        cmd.Parameters.AddWithValue("cap", request.Capacity);
        var savedId = (Guid)(await cmd.ExecuteScalarAsync(ct))!;

        return new ClassroomDto(savedId, request.BranchId, request.BuildingName.Trim(), code, request.RoomType.Trim(), request.Capacity);
    }

    public async Task<TimetableGenerationResultDto> AutoGenerateAndPublishTimetableAsync(
        AutoGenerateTimetableRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.TimetableManage);
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        var workingDays = request.WorkingDays
            .Select(d => Enum.Parse<DayOfWeek>(d.Trim(), ignoreCase: true))
            .Distinct()
            .ToList();

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        await using (var lockCmd = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended('tt_' || @branch::text || '_' || @sess::text, 801));", conn, tx))
        {
            lockCmd.Parameters.AddWithValue("branch", request.BranchId);
            lockCmd.Parameters.AddWithValue("sess", request.AcademicSessionId);
            await lockCmd.ExecuteNonQueryAsync(ct);
        }

        var periodIds = new List<Guid>();
        await using (var pCmd = new NpgsqlCommand("""
            SELECT id
              FROM academics.shift_periods
             WHERE institution_id = @inst AND shift_id = @shift AND is_break = FALSE
             ORDER BY period_number ASC;
            """, conn, tx))
        {
            pCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            pCmd.Parameters.AddWithValue("shift", request.ShiftId);
            await using var r = await pCmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                periodIds.Add(r.GetGuid(0));
        }

        var roomIds = new List<Guid>();
        await using (var rCmd = new NpgsqlCommand("""
            SELECT id
              FROM academics.classrooms
             WHERE institution_id = @inst AND branch_id = @branch AND is_active = TRUE
             ORDER BY room_code ASC;
            """, conn, tx))
        {
            rCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            rCmd.Parameters.AddWithValue("branch", request.BranchId);
            await using var r = await rCmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                roomIds.Add(r.GetGuid(0));
        }

        var suggestion = ClassTimetableAutoSuggester.Suggest(new TimetableSuggestionInput(
            workingDays,
            periodIds,
            roomIds,
            request.Demands.Select(d => new TimetableDemand(
                d.SectionId, d.SubjectId, d.TeacherEmployeeId, d.WeeklyPeriodsRequired, d.PreferredRoomId)).ToList()));

        int nextRevision;
        await using (var revCmd = new NpgsqlCommand("""
            SELECT COALESCE(MAX(revision_no), 0) + 1
              FROM academics.timetable_revisions
             WHERE branch_id = @branch AND academic_session_id = @sess;
            """, conn, tx))
        {
            revCmd.Parameters.AddWithValue("branch", request.BranchId);
            revCmd.Parameters.AddWithValue("sess", request.AcademicSessionId);
            nextRevision = (int)(await revCmd.ExecuteScalarAsync(ct))!;
        }

        await using (var deactCmd = new NpgsqlCommand("""
            UPDATE academics.timetable_slots
               SET is_active = FALSE, updated_at = NOW()
             WHERE branch_id = @branch AND academic_session_id = @sess AND is_active = TRUE;
            """, conn, tx))
        {
            deactCmd.Parameters.AddWithValue("branch", request.BranchId);
            deactCmd.Parameters.AddWithValue("sess", request.AcademicSessionId);
            await deactCmd.ExecuteNonQueryAsync(ct);
        }

        var slotDtos = new List<TimetableSlotDto>(suggestion.Slots.Count);
        foreach (var s in suggestion.Slots)
        {
            var slotId = Guid.CreateVersion7();
            await using var insCmd = new NpgsqlCommand("""
                INSERT INTO academics.timetable_slots (
                    id, institution_id, branch_id, academic_session_id, day_of_week,
                    period_id, section_id, subject_id, teacher_employee_id, room_id, revision_no, is_active
                ) VALUES (
                    @id, @inst, @branch, @sess, @dow, @pid, @sec, @sub, @tchr, @room, @rev, TRUE
                );
                """, conn, tx);
            insCmd.Parameters.AddWithValue("id", slotId);
            insCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            insCmd.Parameters.AddWithValue("branch", request.BranchId);
            insCmd.Parameters.AddWithValue("sess", request.AcademicSessionId);
            insCmd.Parameters.AddWithValue("dow", (short)s.DayOfWeek);
            insCmd.Parameters.AddWithValue("pid", s.PeriodId);
            insCmd.Parameters.AddWithValue("sec", s.SectionId);
            insCmd.Parameters.AddWithValue("sub", s.SubjectId);
            insCmd.Parameters.AddWithValue("tchr", s.TeacherEmployeeId);
            insCmd.Parameters.AddWithValue("room", s.RoomId);
            insCmd.Parameters.AddWithValue("rev", nextRevision);
            await insCmd.ExecuteNonQueryAsync(ct);

            slotDtos.Add(new TimetableSlotDto(
                slotId, s.DayOfWeek, s.PeriodId, s.SectionId, s.SubjectId, s.TeacherEmployeeId, s.RoomId, nextRevision));
        }

        await using (var revLog = new NpgsqlCommand("""
            INSERT INTO academics.timetable_revisions (
                id, institution_id, branch_id, academic_session_id, revision_no, change_summary, created_by_user_id
            ) VALUES (
                @id, @inst, @branch, @sess, @rev, @sum, @actor
            );
            """, conn, tx))
        {
            revLog.Parameters.AddWithValue("id", Guid.CreateVersion7());
            revLog.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            revLog.Parameters.AddWithValue("branch", request.BranchId);
            revLog.Parameters.AddWithValue("sess", request.AcademicSessionId);
            revLog.Parameters.AddWithValue("rev", nextRevision);
            revLog.Parameters.AddWithValue("sum", string.IsNullOrWhiteSpace(request.RevisionSummary) ? "Auto-generated timetable" : request.RevisionSummary.Trim());
            revLog.Parameters.AddWithValue("actor", currentUser.UserId);
            await revLog.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);

        var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vault.AppendAsync(conn, new VaultAuditEntryInput(
            currentUser.InstitutionId, request.BranchId, currentUser.UserId, "TIMETABLE_REVISION_PUBLISHED",
            "Timetable", request.AcademicSessionId.ToString(), currentUser.ClientIp,
            $$"""{"revision":{{nextRevision}},"scheduled":{{slotDtos.Count}},"unscheduled":{{suggestion.UnscheduledCount}}}"""), ct);

        return new TimetableGenerationResultDto(nextRevision, slotDtos.Count, suggestion.UnscheduledCount, slotDtos);
    }

    public async Task<SubstituteAssignmentDto> AssignSubstituteAsync(AssignSubstituteRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.TimetableManage);
        if (string.IsNullOrWhiteSpace(request.Reason))
            throw new DomainRuleException("SUBSTITUTE_REASON_REQUIRED", "A substitute reason is required.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        await using (var lockCmd = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended('sub_' || @slot::text || '_' || @dt::text, 802));", conn, tx))
        {
            lockCmd.Parameters.AddWithValue("slot", request.TimetableSlotId);
            lockCmd.Parameters.AddWithValue("dt", request.SubstituteDate);
            await lockCmd.ExecuteNonQueryAsync(ct);
        }

        Guid branchId, sessionId, periodId, regularTeacherId;
        short dayOfWeek;
        await using (var slotCmd = new NpgsqlCommand("""
            SELECT branch_id, academic_session_id, day_of_week, period_id, teacher_employee_id
              FROM academics.timetable_slots
             WHERE id = @sid AND institution_id = @inst AND is_active = TRUE
             FOR UPDATE;
            """, conn, tx))
        {
            slotCmd.Parameters.AddWithValue("sid", request.TimetableSlotId);
            slotCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await slotCmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new DomainRuleException("TIMETABLE_SLOT_NOT_FOUND", "Active timetable slot not found.", 404);
            branchId = r.GetGuid(0);
            sessionId = r.GetGuid(1);
            dayOfWeek = r.GetInt16(2);
            periodId = r.GetGuid(3);
            regularTeacherId = r.GetGuid(4);
        }

        if (!currentUser.CanAccessBranch(branchId))
            throw new DomainRuleException("NOT_FOUND", "Timetable slot not found.", 404);
        if (regularTeacherId == request.SubstituteEmployeeId)
            throw new DomainRuleException("SAME_TEACHER", "Substitute teacher must differ from regular assigned teacher.");

        // Block substitute assignment on declared school holidays
        await using (var holCmd = new NpgsqlCommand("""
            SELECT 1 FROM core.school_holidays
             WHERE institution_id = @inst AND branch_id = @branch AND holiday_date = @dt
             LIMIT 1;
            """, conn, tx))
        {
            holCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            holCmd.Parameters.AddWithValue("branch", branchId);
            holCmd.Parameters.AddWithValue("dt", request.SubstituteDate);
            if (await holCmd.ExecuteScalarAsync(ct) is not null)
                throw new ConflictDomainException("HOLIDAY_NO_CLASSES", "Cannot assign substitute teacher on a declared school holiday.");
        }

        // Verify substitute teacher is NOT already teaching another class at this day+period or substituting elsewhere
        await using (var busyCmd = new NpgsqlCommand("""
            SELECT 1
              FROM academics.timetable_slots
             WHERE academic_session_id = @sess
               AND day_of_week = @dow
               AND period_id = @pid
               AND teacher_employee_id = @subEmp
               AND is_active = TRUE
            UNION ALL
            SELECT 1
              FROM academics.substitute_assignments sa
              JOIN academics.timetable_slots ts ON ts.id = sa.timetable_slot_id
             WHERE sa.substitute_date = @dt
               AND sa.substitute_employee_id = @subEmp
               AND ts.period_id = @pid
             LIMIT 1;
            """, conn, tx))
        {
            busyCmd.Parameters.AddWithValue("sess", sessionId);
            busyCmd.Parameters.AddWithValue("dow", dayOfWeek);
            busyCmd.Parameters.AddWithValue("pid", periodId);
            busyCmd.Parameters.AddWithValue("subEmp", request.SubstituteEmployeeId);
            busyCmd.Parameters.AddWithValue("dt", request.SubstituteDate);
            if (await busyCmd.ExecuteScalarAsync(ct) is not null)
                throw new ConflictDomainException("SUBSTITUTE_TEACHER_BUSY", "Selected substitute teacher already has a class in this period.");
        }

        var subId = Guid.CreateVersion7();
        try
        {
            await using var insCmd = new NpgsqlCommand("""
                INSERT INTO academics.substitute_assignments (
                    id, institution_id, branch_id, timetable_slot_id, substitute_date,
                    substitute_employee_id, reason, assigned_by_user_id
                ) VALUES (
                    @id, @inst, @branch, @slot, @dt, @emp, @reason, @actor
                );
                """, conn, tx);
            insCmd.Parameters.AddWithValue("id", subId);
            insCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            insCmd.Parameters.AddWithValue("branch", branchId);
            insCmd.Parameters.AddWithValue("slot", request.TimetableSlotId);
            insCmd.Parameters.AddWithValue("dt", request.SubstituteDate);
            insCmd.Parameters.AddWithValue("emp", request.SubstituteEmployeeId);
            insCmd.Parameters.AddWithValue("reason", request.Reason.Trim());
            insCmd.Parameters.AddWithValue("actor", currentUser.UserId);
            await insCmd.ExecuteNonQueryAsync(ct);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            throw new ConflictDomainException("SUBSTITUTE_ALREADY_ASSIGNED", "A substitute teacher is already assigned for this slot and date.");
        }

        await tx.CommitAsync(ct);

        var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vault.AppendAsync(conn, new VaultAuditEntryInput(
            currentUser.InstitutionId, branchId, currentUser.UserId, "SUBSTITUTE_TEACHER_ASSIGNED",
            "SubstituteAssignment", subId.ToString(), currentUser.ClientIp,
            $$"""{"slotId":"{{request.TimetableSlotId}}","date":"{{request.SubstituteDate:yyyy-MM-dd}}","substitute":"{{request.SubstituteEmployeeId}}"}"""), ct);

        return new SubstituteAssignmentDto(subId, request.TimetableSlotId, request.SubstituteDate, request.SubstituteEmployeeId, request.Reason.Trim());
    }

    private void RequirePermission(string permissionCode)
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");
        if (!currentUser.HasPermission(permissionCode))
            throw new ForbiddenDomainException("PERMISSION_DENIED", $"Missing permission: {permissionCode}");
    }
}
