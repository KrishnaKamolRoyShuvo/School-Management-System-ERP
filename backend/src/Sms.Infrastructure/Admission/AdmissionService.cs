using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Sms.Application.Admission;
using Sms.Application.Common.Exceptions;
using Sms.Application.Common.Interfaces;
using Sms.Application.Security;
using Sms.Contracts.Admission;
using Sms.Domain.Admission;
using Sms.Domain.Common;
using Sms.Domain.Security;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Sms.Infrastructure.Vault;

namespace Sms.Infrastructure.Admission;

public sealed class AdmissionService(
    SmsDbContext dbContext,
    ICurrentUserContext currentUser,
    INodeConfiguration nodeConfig,
    IBusinessClock clock,
    AesGcmFieldEncryptionService encryptionService) : IAdmissionService
{
    public async Task<AdmissionCycleDto> CreateCycleAsync(CreateAdmissionCycleRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.AdmissionManage);
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        if (request.SeatCapacity <= 0 || request.SeatCapacity > 500)
            throw new DomainRuleException("INVALID_SEAT_CAPACITY", "Seat capacity must be between 1 and 500.");
        if (request.SeatHoldTtlMinutes is < 1 or > 10080)
            throw new DomainRuleException("INVALID_HOLD_TTL", "Seat hold TTL must be between 1 and 10080 minutes.");
        if (request.ClosesAtUtc <= request.OpensAtUtc)
            throw new DomainRuleException("INVALID_WINDOW", "Closing timestamp must be after opening timestamp.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var id = Guid.CreateVersion7();
        var code = request.Code.Trim().ToUpperInvariant();
        try
        {
            await using var cmd = new NpgsqlCommand("""
                INSERT INTO admission.admission_cycles (
                    id, institution_id, branch_id, wing_id, academic_session_id, class_id, section_id,
                    code, name_en, name_bn, opens_at, closes_at, seat_capacity, seat_hold_ttl_minutes,
                    min_age_years, max_age_years, min_passing_score, gender_policy, status
                ) VALUES (
                    @id, @inst, @branch, @wing, @sess, @cls, @sec,
                    @code, @en, @bn, @opens, @closes, @cap, @ttl,
                    @minAge, @maxAge, @minPass, @gp, 'Open'
                );
                """, conn);
            cmd.Parameters.AddWithValue("id", id);
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.AddWithValue("branch", request.BranchId);
            cmd.Parameters.AddWithValue("wing", request.WingId);
            cmd.Parameters.AddWithValue("sess", request.AcademicSessionId);
            cmd.Parameters.AddWithValue("cls", request.ClassId);
            cmd.Parameters.AddWithValue("sec", request.SectionId);
            cmd.Parameters.AddWithValue("code", code);
            cmd.Parameters.AddWithValue("en", request.NameEn.Trim());
            cmd.Parameters.AddWithValue("bn", request.NameBn.Trim());
            cmd.Parameters.AddWithValue("opens", request.OpensAtUtc);
            cmd.Parameters.AddWithValue("closes", request.ClosesAtUtc);
            cmd.Parameters.AddWithValue("cap", request.SeatCapacity);
            cmd.Parameters.AddWithValue("ttl", request.SeatHoldTtlMinutes);
            cmd.Parameters.AddWithValue("minAge", (object?)request.MinAgeYears ?? DBNull.Value);
            cmd.Parameters.AddWithValue("maxAge", (object?)request.MaxAgeYears ?? DBNull.Value);
            cmd.Parameters.AddWithValue("minPass", request.MinPassingScore);
            cmd.Parameters.AddWithValue("gp", request.GenderPolicy.Trim());
            await cmd.ExecuteNonQueryAsync(ct);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            throw new ConflictDomainException("CYCLE_CODE_EXISTS", "An admission cycle with this code already exists in this branch and session.");
        }

        return new AdmissionCycleDto(
            id, request.BranchId, request.WingId, request.AcademicSessionId, request.ClassId, request.SectionId,
            code, request.NameEn.Trim(), request.NameBn.Trim(),
            request.OpensAtUtc, request.ClosesAtUtc,
            request.SeatCapacity, 0, request.SeatCapacity, request.SeatHoldTtlMinutes,
            request.MinAgeYears, request.MaxAgeYears, request.MinPassingScore, request.GenderPolicy.Trim(), "Open");
    }

    public async Task<IReadOnlyList<AdmissionCycleDto>> ListOpenCyclesAsync(Guid? branchId, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand("""
            SELECT c.id, c.branch_id, c.wing_id, c.academic_session_id, c.class_id, c.section_id,
                   c.code, c.name_en, c.name_bn, c.opens_at, c.closes_at, c.seat_capacity,
                   c.seat_hold_ttl_minutes, c.min_age_years, c.max_age_years, c.min_passing_score,
                   c.gender_policy, c.status,
                   (SELECT COUNT(*)
                      FROM admission.seat_holds h
                     WHERE h.cycle_id = c.id
                       AND (h.status = 'Converted' OR (h.status = 'Active' AND h.expires_at > NOW()))) AS occupied
              FROM admission.admission_cycles c
             WHERE c.status = 'Open'
               AND (CAST(@branch AS UUID) IS NULL OR c.branch_id = CAST(@branch AS UUID))
             ORDER BY c.opens_at DESC, c.code ASC;
            """, conn);
        cmd.Parameters.Add(new NpgsqlParameter("branch", NpgsqlTypes.NpgsqlDbType.Uuid) { Value = (object?)branchId ?? DBNull.Value });

        var items = new List<AdmissionCycleDto>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var cap = r.GetInt32(11);
            var occupied = (int)r.GetInt64(18);
            items.Add(new AdmissionCycleDto(
                r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetGuid(3), r.GetGuid(4), r.GetGuid(5),
                r.GetString(6), r.GetString(7), r.GetString(8),
                r.GetFieldValue<DateTimeOffset>(9), r.GetFieldValue<DateTimeOffset>(10),
                cap, occupied, Math.Max(0, cap - occupied),
                r.GetInt32(12),
                r.IsDBNull(13) ? null : r.GetInt32(13),
                r.IsDBNull(14) ? null : r.GetInt32(14),
                r.GetDecimal(15), r.GetString(16), r.GetString(17)));
        }

        return items;
    }

    public async Task<AdmissionApplicationDto> SubmitApplicationAsync(SubmitAdmissionApplicationRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.ApplicantNameEn) || string.IsNullOrWhiteSpace(request.GuardianNameEn))
            throw new DomainRuleException("APPLICANT_FIELDS_REQUIRED", "Applicant and guardian names are required.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        var idempotencyKey = string.IsNullOrWhiteSpace(request.IdempotencyKey) ? null : request.IdempotencyKey.Trim();
        if (idempotencyKey is not null)
        {
            var existing = await FindByIdempotencyKeyAsync(conn, tx, request.CycleId, idempotencyKey, ct);
            if (existing is not null)
            {
                await tx.CommitAsync(ct);
                return existing with { IsIdempotentReplay = true };
            }
        }

        Guid institutionId;
        Guid branchId;
        Guid wingId;
        string branchCode;
        string cycleStatus;
        DateTimeOffset opensAt;
        DateTimeOffset closesAt;
        string genderPolicy;
        int? minAge;
        int? maxAge;

        await using (var cycCmd = new NpgsqlCommand("""
            SELECT c.institution_id, c.branch_id, c.wing_id, b.branch_code, c.status,
                   c.opens_at, c.closes_at, c.gender_policy, c.min_age_years, c.max_age_years
              FROM admission.admission_cycles c
              JOIN core.branches b ON b.id = c.branch_id
             WHERE c.id = @cid;
            """, conn, tx))
        {
            cycCmd.Parameters.AddWithValue("cid", request.CycleId);
            await using var r = await cycCmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new DomainRuleException("CYCLE_NOT_FOUND", "Admission cycle not found.", 404);

            institutionId = r.GetGuid(0);
            branchId = r.GetGuid(1);
            wingId = r.GetGuid(2);
            branchCode = r.GetString(3);
            cycleStatus = r.GetString(4);
            opensAt = r.GetFieldValue<DateTimeOffset>(5);
            closesAt = r.GetFieldValue<DateTimeOffset>(6);
            genderPolicy = r.GetString(7);
            minAge = r.IsDBNull(8) ? null : r.GetInt32(8);
            maxAge = r.IsDBNull(9) ? null : r.GetInt32(9);
        }

        var eligibility = AdmissionEligibilityEvaluator.Evaluate(new AdmissionEligibilityInput(
            cycleStatus, opensAt, closesAt, clock.UtcNow, genderPolicy,
            minAge, maxAge, request.DateOfBirth, request.Gender, clock.GetBusinessDate()));
        if (!eligibility.IsEligible)
            throw new DomainRuleException(eligibility.RejectionCode!, eligibility.RejectionMessage!, 400);

        // Allocate sequential gapless tracking code per branch under advisory lock
        await using (var lockCmd = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended('adm_track_' || @bcode, 401));", conn, tx))
        {
            lockCmd.Parameters.AddWithValue("bcode", branchCode);
            await lockCmd.ExecuteNonQueryAsync(ct);
        }

        long nextSeq;
        await using (var seqCmd = new NpgsqlCommand(
            "SELECT COUNT(*) + 1 FROM admission.applications WHERE branch_id = @branch;", conn, tx))
        {
            seqCmd.Parameters.AddWithValue("branch", branchId);
            nextSeq = (long)(await seqCmd.ExecuteScalarAsync(ct))!;
        }

        var trackingCode = $"ADM-{branchCode}-{nextSeq:D6}";
        var appId = Guid.CreateVersion7();

        byte[]? bcnEnc = null;
        string? bcnHash = null;
        if (!string.IsNullOrWhiteSpace(request.BirthRegistrationNumber))
        {
            var normalizedBcn = request.BirthRegistrationNumber.Trim();
            bcnEnc = encryptionService.Encrypt(normalizedBcn);
            bcnHash = encryptionService.ComputeBlindHash(normalizedBcn);
        }

        byte[]? gNidEnc = null;
        string? gNidHash = null;
        if (!string.IsNullOrWhiteSpace(request.GuardianNationalIdNumber))
        {
            var normalizedNid = request.GuardianNationalIdNumber.Trim();
            gNidEnc = encryptionService.Encrypt(normalizedNid);
            gNidHash = encryptionService.ComputeBlindHash(normalizedNid);
        }

        try
        {
            await using var insCmd = new NpgsqlCommand("""
                INSERT INTO admission.applications (
                    id, institution_id, branch_id, wing_id, cycle_id, tracking_code, idempotency_key,
                    applicant_name_en, applicant_name_bn, date_of_birth, gender, blood_group, religion,
                    address_en, address_bn, phone_e164, birth_reg_encrypted, birth_reg_blind_hash,
                    guardian_name_en, guardian_name_bn, guardian_phone_e164, guardian_relationship,
                    guardian_nid_encrypted, guardian_nid_blind_hash, status
                ) VALUES (
                    @id, @inst, @branch, @wing, @cid, @tcode, @ikey,
                    @anEn, @anBn, @dob, @gen, @bg, @rel,
                    @addrEn, @addrBn, @phone, @bcnEnc, @bcnHash,
                    @gnEn, @gnBn, @gPhone, @gRel,
                    @gNidEnc, @gNidHash, 'Submitted'
                );
                """, conn, tx);
            insCmd.Parameters.AddWithValue("id", appId);
            insCmd.Parameters.AddWithValue("inst", institutionId);
            insCmd.Parameters.AddWithValue("branch", branchId);
            insCmd.Parameters.AddWithValue("wing", wingId);
            insCmd.Parameters.AddWithValue("cid", request.CycleId);
            insCmd.Parameters.AddWithValue("tcode", trackingCode);
            insCmd.Parameters.AddWithValue("ikey", (object?)idempotencyKey ?? DBNull.Value);
            insCmd.Parameters.AddWithValue("anEn", request.ApplicantNameEn.Trim());
            insCmd.Parameters.AddWithValue("anBn", request.ApplicantNameBn.Trim());
            insCmd.Parameters.AddWithValue("dob", request.DateOfBirth);
            insCmd.Parameters.AddWithValue("gen", request.Gender.Trim());
            insCmd.Parameters.AddWithValue("bg", string.IsNullOrWhiteSpace(request.BloodGroup) ? "Unknown" : request.BloodGroup.Trim());
            insCmd.Parameters.AddWithValue("rel", string.IsNullOrWhiteSpace(request.Religion) ? "Islam" : request.Religion.Trim());
            insCmd.Parameters.AddWithValue("addrEn", request.AddressEn.Trim());
            insCmd.Parameters.AddWithValue("addrBn", request.AddressBn.Trim());
            insCmd.Parameters.AddWithValue("phone", request.PhoneE164.Trim());
            insCmd.Parameters.AddWithValue("bcnEnc", (object?)bcnEnc ?? DBNull.Value);
            insCmd.Parameters.AddWithValue("bcnHash", (object?)bcnHash ?? DBNull.Value);
            insCmd.Parameters.AddWithValue("gnEn", request.GuardianNameEn.Trim());
            insCmd.Parameters.AddWithValue("gnBn", request.GuardianNameBn.Trim());
            insCmd.Parameters.AddWithValue("gPhone", request.GuardianPhoneE164.Trim());
            insCmd.Parameters.AddWithValue("gRel", request.GuardianRelationship.Trim());
            insCmd.Parameters.AddWithValue("gNidEnc", (object?)gNidEnc ?? DBNull.Value);
            insCmd.Parameters.AddWithValue("gNidHash", (object?)gNidHash ?? DBNull.Value);
            await insCmd.ExecuteNonQueryAsync(ct);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            if (idempotencyKey is not null && ex.ConstraintName == "ux_admission_app_idempotency")
            {
                await tx.RollbackAsync(ct);
                await using var replayConn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
                await replayConn.OpenAsync(ct);
                await using var replayTx = await replayConn.BeginTransactionAsync(ct);
                var replay = await FindByIdempotencyKeyAsync(replayConn, replayTx, request.CycleId, idempotencyKey, ct);
                if (replay is not null)
                    return replay with { IsIdempotentReplay = true };
            }

            throw new ConflictDomainException("DUPLICATE_APPLICATION", "An active admission application already exists for this Birth Registration Number in this cycle.");
        }

        await tx.CommitAsync(ct);

        return new AdmissionApplicationDto(
            appId, request.CycleId, branchId, trackingCode,
            request.ApplicantNameEn.Trim(), request.ApplicantNameBn.Trim(),
            request.DateOfBirth, request.Gender.Trim(),
            request.GuardianNameEn.Trim(), request.GuardianPhoneE164.Trim(),
            null, null, null, "Submitted", null, null, false);
    }

    public async Task<IReadOnlyList<AdmissionApplicationDto>> ListCycleApplicationsAsync(Guid cycleId, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.AdmissionManage);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand("""
            SELECT id, cycle_id, branch_id, tracking_code, applicant_name_en, applicant_name_bn,
                   date_of_birth, gender, guardian_name_en, guardian_phone_e164,
                   exam_score, merit_rank, waitlist_position, status,
                   converted_student_id, converted_enrollment_id
              FROM admission.applications
             WHERE cycle_id = @cid AND institution_id = @inst
             ORDER BY merit_rank ASC NULLS LAST, waitlist_position ASC NULLS LAST, created_at ASC;
            """, conn);
        cmd.Parameters.AddWithValue("cid", cycleId);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);

        var items = new List<AdmissionApplicationDto>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var bId = r.GetGuid(2);
            if (!currentUser.CanAccessBranch(bId))
                continue;

            items.Add(ReadApplicationDto(r, isReplay: false));
        }

        return items;
    }

    public async Task<MeritListPublishResultDto> PublishMeritListAsync(Guid cycleId, PublishMeritListRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.AdmissionManage);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        await LockCycleAsync(conn, tx, cycleId, ct);

        Guid branchId;
        int capacity;
        decimal minPassing;
        await using (var cycCmd = new NpgsqlCommand("""
            SELECT branch_id, seat_capacity, min_passing_score
              FROM admission.admission_cycles
             WHERE id = @cid AND institution_id = @inst
             FOR UPDATE;
            """, conn, tx))
        {
            cycCmd.Parameters.AddWithValue("cid", cycleId);
            cycCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await cycCmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new DomainRuleException("CYCLE_NOT_FOUND", "Admission cycle not found.", 404);
            branchId = r.GetGuid(0);
            capacity = r.GetInt32(1);
            minPassing = r.GetDecimal(2);
        }

        if (!currentUser.CanAccessBranch(branchId))
            throw new DomainRuleException("NOT_FOUND", "Admission cycle not found.", 404);

        foreach (var score in request.Scores)
        {
            await using var updScore = new NpgsqlCommand("""
                UPDATE admission.applications
                   SET exam_score = @score,
                       updated_at = NOW(),
                       row_version = row_version + 1
                 WHERE id = @aid AND cycle_id = @cid AND status IN ('Submitted', 'UnderReview', 'MeritListed', 'Waitlisted');
                """, conn, tx);
            updScore.Parameters.AddWithValue("score", score.ExamScore);
            updScore.Parameters.AddWithValue("aid", score.ApplicationId);
            updScore.Parameters.AddWithValue("cid", cycleId);
            await updScore.ExecuteNonQueryAsync(ct);
        }

        // Compute remaining seats not already Confirmed or actively SeatHeld
        int occupied;
        await using (var occCmd = new NpgsqlCommand("""
            SELECT COUNT(*)
              FROM admission.seat_holds
             WHERE cycle_id = @cid
               AND (status = 'Converted' OR (status = 'Active' AND expires_at > NOW()));
            """, conn, tx))
        {
            occCmd.Parameters.AddWithValue("cid", cycleId);
            occupied = (int)(long)(await occCmd.ExecuteScalarAsync(ct))!;
        }

        var availableSeats = Math.Max(0, capacity - occupied);

        var candidates = new List<ApplicantScoreCandidate>();
        await using (var candCmd = new NpgsqlCommand("""
            SELECT id, exam_score, date_of_birth, created_at
              FROM admission.applications
             WHERE cycle_id = @cid
               AND exam_score IS NOT NULL
               AND status IN ('Submitted', 'UnderReview', 'MeritListed', 'Waitlisted');
            """, conn, tx))
        {
            candCmd.Parameters.AddWithValue("cid", cycleId);
            await using var r = await candCmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                candidates.Add(new ApplicantScoreCandidate(
                    r.GetGuid(0),
                    r.GetDecimal(1),
                    r.GetFieldValue<DateOnly>(2),
                    r.GetFieldValue<DateTimeOffset>(3)));
            }
        }

        var ranked = MeritListRanker.Rank(candidates, availableSeats, minPassing);
        var meritCount = 0;
        var waitlistCount = 0;
        var rejectedCount = 0;

        foreach (var decision in ranked)
        {
            if (decision.ResultingStatus == "MeritListed") meritCount++;
            else if (decision.ResultingStatus == "Waitlisted") waitlistCount++;
            else rejectedCount++;

            await using var applyCmd = new NpgsqlCommand("""
                UPDATE admission.applications
                   SET status = @status,
                       merit_rank = @mrank,
                       waitlist_position = @wpos,
                       updated_at = NOW(),
                       row_version = row_version + 1
                 WHERE id = @aid;
                """, conn, tx);
            applyCmd.Parameters.AddWithValue("status", decision.ResultingStatus);
            applyCmd.Parameters.AddWithValue("mrank", (object?)decision.MeritRank ?? DBNull.Value);
            applyCmd.Parameters.AddWithValue("wpos", (object?)decision.WaitlistPosition ?? DBNull.Value);
            applyCmd.Parameters.AddWithValue("aid", decision.ApplicationId);
            await applyCmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);

        var apps = await ListCycleApplicationsAsync(cycleId, ct);
        return new MeritListPublishResultDto(cycleId, meritCount, waitlistCount, rejectedCount, apps);
    }

    public async Task<SeatHoldDto> ReserveSeatHoldAsync(Guid applicationId, ReserveSeatHoldRequest request, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        // Fetch cycle_id first so we lock in deterministic order: Cycle Advisory Lock -> Cycle Row FOR UPDATE -> App Row FOR UPDATE
        Guid cycleId;
        await using (var findCycle = new NpgsqlCommand(
            "SELECT cycle_id FROM admission.applications WHERE id = @aid;", conn, tx))
        {
            findCycle.Parameters.AddWithValue("aid", applicationId);
            var obj = await findCycle.ExecuteScalarAsync(ct);
            if (obj is not Guid cid)
                throw new DomainRuleException("APPLICATION_NOT_FOUND", "Admission application not found.", 404);
            cycleId = cid;
        }

        // Strict serialization per admission cycle (CON-01: zero seat overbooking across all instances)
        await LockCycleAsync(conn, tx, cycleId, ct);

        Guid institutionId;
        Guid branchId;
        int capacity;
        int defaultTtlMinutes;
        await using (var cycCmd = new NpgsqlCommand("""
            SELECT institution_id, branch_id, seat_capacity, seat_hold_ttl_minutes
              FROM admission.admission_cycles
             WHERE id = @cid
             FOR UPDATE;
            """, conn, tx))
        {
            cycCmd.Parameters.AddWithValue("cid", cycleId);
            await using var r = await cycCmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new DomainRuleException("CYCLE_NOT_FOUND", "Admission cycle not found.", 404);
            institutionId = r.GetGuid(0);
            branchId = r.GetGuid(1);
            capacity = r.GetInt32(2);
            defaultTtlMinutes = r.GetInt32(3);
        }

        if (currentUser.IsAuthenticated && !currentUser.CanAccessBranch(branchId))
            throw new DomainRuleException("NOT_FOUND", "Admission application not found.", 404);

        // Sweep any expired active holds in this cycle so their seats become immediately reusable
        await ExpireStaleHoldsInTransactionAsync(conn, tx, cycleId, ct);

        string appStatus;
        await using (var appCmd = new NpgsqlCommand(
            "SELECT status FROM admission.applications WHERE id = @aid FOR UPDATE;", conn, tx))
        {
            appCmd.Parameters.AddWithValue("aid", applicationId);
            appStatus = (string)(await appCmd.ExecuteScalarAsync(ct))!;
        }

        if (appStatus == "Confirmed")
            throw new ConflictDomainException("ALREADY_CONFIRMED", "This application is already confirmed as an enrolled student.");
        if (appStatus is "Rejected" or "Cancelled")
            throw new DomainRuleException("APPLICATION_NOT_ELIGIBLE_FOR_HOLD", $"Cannot hold a seat for application in status '{appStatus}'.", 409);

        // Idempotent replay if this application already holds an active non-expired seat
        await using (var existingHold = new NpgsqlCommand("""
            SELECT id, held_at, expires_at
              FROM admission.seat_holds
             WHERE application_id = @aid AND status = 'Active' AND expires_at > NOW();
            """, conn, tx))
        {
            existingHold.Parameters.AddWithValue("aid", applicationId);
            await using var r = await existingHold.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct))
            {
                var hId = r.GetGuid(0);
                var heldAt = r.GetFieldValue<DateTimeOffset>(1);
                var expAt = r.GetFieldValue<DateTimeOffset>(2);
                await r.DisposeAsync();
                var rem = await CountAvailableSeatsAsync(conn, tx, cycleId, capacity, ct);
                await tx.CommitAsync(ct);
                return new SeatHoldDto(hId, cycleId, applicationId, "Active", heldAt, expAt, rem);
            }
        }

        var availableBefore = await CountAvailableSeatsAsync(conn, tx, cycleId, capacity, ct);
        if (availableBefore <= 0)
            throw new ConflictDomainException("ADMISSION_SEATS_FULL", "No seats remain available in this admission cycle.");

        var ttlMinutes = request.OverrideTtlMinutes is >= 1 and <= 10080
            ? request.OverrideTtlMinutes.Value
            : defaultTtlMinutes;

        var holdId = Guid.CreateVersion7();
        DateTimeOffset actualHeldAt;
        DateTimeOffset actualExpiresAt;
        try
        {
            await using var insHold = new NpgsqlCommand("""
                INSERT INTO admission.seat_holds (
                    id, institution_id, branch_id, cycle_id, application_id, status, held_at, expires_at
                ) VALUES (
                    @id, @inst, @branch, @cid, @aid, 'Active', NOW(), NOW() + make_interval(mins => @ttl)
                )
                RETURNING held_at, expires_at;
                """, conn, tx);
            insHold.Parameters.AddWithValue("id", holdId);
            insHold.Parameters.AddWithValue("inst", institutionId);
            insHold.Parameters.AddWithValue("branch", branchId);
            insHold.Parameters.AddWithValue("cid", cycleId);
            insHold.Parameters.AddWithValue("aid", applicationId);
            insHold.Parameters.AddWithValue("ttl", ttlMinutes);
            await using var r = await insHold.ExecuteReaderAsync(ct);
            await r.ReadAsync(ct);
            actualHeldAt = r.GetFieldValue<DateTimeOffset>(0);
            actualExpiresAt = r.GetFieldValue<DateTimeOffset>(1);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.CheckViolation || ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            throw new ConflictDomainException("ADMISSION_SEATS_FULL", "Seat could not be reserved because capacity was reached.");
        }

        await using (var updApp = new NpgsqlCommand("""
            UPDATE admission.applications
               SET status = 'SeatHeld',
                   updated_at = NOW(),
                   row_version = row_version + 1
             WHERE id = @aid;
            """, conn, tx))
        {
            updApp.Parameters.AddWithValue("aid", applicationId);
            await updApp.ExecuteNonQueryAsync(ct);
        }

        var remainingAfter = Math.Max(0, availableBefore - 1);
        await tx.CommitAsync(ct);

        return new SeatHoldDto(holdId, cycleId, applicationId, "Active", actualHeldAt, actualExpiresAt, remainingAfter);
    }

    public async Task<ExpireAndPromoteResultDto> ExpireStaleHoldsAndPromoteWaitlistAsync(Guid cycleId, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.AdmissionManage);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        await LockCycleAsync(conn, tx, cycleId, ct);

        Guid branchId;
        int capacity;
        await using (var cycCmd = new NpgsqlCommand("""
            SELECT branch_id, seat_capacity
              FROM admission.admission_cycles
             WHERE id = @cid AND institution_id = @inst
             FOR UPDATE;
            """, conn, tx))
        {
            cycCmd.Parameters.AddWithValue("cid", cycleId);
            cycCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await cycCmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new DomainRuleException("CYCLE_NOT_FOUND", "Admission cycle not found.", 404);
            branchId = r.GetGuid(0);
            capacity = r.GetInt32(1);
        }

        if (!currentUser.CanAccessBranch(branchId))
            throw new DomainRuleException("NOT_FOUND", "Admission cycle not found.", 404);

        var expiredCount = await ExpireStaleHoldsInTransactionAsync(conn, tx, cycleId, ct);
        var available = await CountAvailableSeatsAsync(conn, tx, cycleId, capacity, ct);

        var promotedIds = new List<Guid>();
        if (available > 0)
        {
            var maxRank = 0;
            await using (var mrCmd = new NpgsqlCommand(
                "SELECT COALESCE(MAX(merit_rank), 0) FROM admission.applications WHERE cycle_id = @cid;", conn, tx))
            {
                mrCmd.Parameters.AddWithValue("cid", cycleId);
                maxRank = (int)(await mrCmd.ExecuteScalarAsync(ct))!;
            }

            await using (var wlCmd = new NpgsqlCommand("""
                SELECT id
                  FROM admission.applications
                 WHERE cycle_id = @cid AND status = 'Waitlisted'
                 ORDER BY waitlist_position ASC NULLS LAST, created_at ASC
                 LIMIT @lim
                 FOR UPDATE;
                """, conn, tx))
            {
                wlCmd.Parameters.AddWithValue("cid", cycleId);
                wlCmd.Parameters.AddWithValue("lim", available);
                await using var r = await wlCmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct))
                    promotedIds.Add(r.GetGuid(0));
            }

            foreach (var aid in promotedIds)
            {
                maxRank++;
                await using var promCmd = new NpgsqlCommand("""
                    UPDATE admission.applications
                       SET status = 'MeritListed',
                           merit_rank = @rank,
                           waitlist_position = NULL,
                           updated_at = NOW(),
                           row_version = row_version + 1
                     WHERE id = @aid;
                    """, conn, tx);
                promCmd.Parameters.AddWithValue("rank", maxRank);
                promCmd.Parameters.AddWithValue("aid", aid);
                await promCmd.ExecuteNonQueryAsync(ct);
            }
        }

        await tx.CommitAsync(ct);
        return new ExpireAndPromoteResultDto(cycleId, expiredCount, promotedIds.Count, promotedIds);
    }

    public async Task<AdmissionConfirmationDto> ConfirmAdmissionAsync(Guid applicationId, ConfirmAdmissionRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.AdmissionManage);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        // Lock per application AND per cycle to make repeated/concurrent confirmations 100% idempotent (CON-02)
        await using (var appLock = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended('adm_confirm_' || @aid::text, 402));", conn, tx))
        {
            appLock.Parameters.AddWithValue("aid", applicationId);
            await appLock.ExecuteNonQueryAsync(ct);
        }

        Guid institutionId;
        Guid branchId;
        Guid wingId;
        Guid cycleId;
        string status;
        Guid? convertedStudentId;
        Guid? convertedEnrollmentId;
        string applicantNameEn;
        string applicantNameBn;
        DateOnly dob;
        string gender;
        string bloodGroup;
        string religion;
        string addrEn;
        string addrBn;
        string phone;
        byte[]? bcnEnc;
        string? bcnHash;
        string gNameEn;
        string gNameBn;
        string gPhone;
        string gRel;
        byte[]? gNidEnc;
        string? gNidHash;

        await using (var appCmd = new NpgsqlCommand("""
            SELECT institution_id, branch_id, wing_id, cycle_id, status,
                   converted_student_id, converted_enrollment_id,
                   applicant_name_en, applicant_name_bn, date_of_birth, gender, blood_group, religion,
                   address_en, address_bn, phone_e164, birth_reg_encrypted, birth_reg_blind_hash,
                   guardian_name_en, guardian_name_bn, guardian_phone_e164, guardian_relationship,
                   guardian_nid_encrypted, guardian_nid_blind_hash
              FROM admission.applications
             WHERE id = @aid AND institution_id = @inst
             FOR UPDATE;
            """, conn, tx))
        {
            appCmd.Parameters.AddWithValue("aid", applicationId);
            appCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await appCmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new DomainRuleException("APPLICATION_NOT_FOUND", "Admission application not found.", 404);

            institutionId = r.GetGuid(0);
            branchId = r.GetGuid(1);
            wingId = r.GetGuid(2);
            cycleId = r.GetGuid(3);
            status = r.GetString(4);
            convertedStudentId = r.IsDBNull(5) ? null : r.GetGuid(5);
            convertedEnrollmentId = r.IsDBNull(6) ? null : r.GetGuid(6);
            applicantNameEn = r.GetString(7);
            applicantNameBn = r.GetString(8);
            dob = r.GetFieldValue<DateOnly>(9);
            gender = r.GetString(10);
            bloodGroup = r.GetString(11);
            religion = r.GetString(12);
            addrEn = r.GetString(13);
            addrBn = r.GetString(14);
            phone = r.GetString(15);
            bcnEnc = r.IsDBNull(16) ? null : (byte[])r.GetValue(16);
            bcnHash = r.IsDBNull(17) ? null : r.GetString(17);
            gNameEn = r.GetString(18);
            gNameBn = r.GetString(19);
            gPhone = r.GetString(20);
            gRel = r.GetString(21);
            gNidEnc = r.IsDBNull(22) ? null : (byte[])r.GetValue(22);
            gNidHash = r.IsDBNull(23) ? null : r.GetString(23);
        }

        if (!currentUser.CanAccessBranch(branchId))
            throw new DomainRuleException("NOT_FOUND", "Admission application not found.", 404);

        // Idempotent replay: return existing confirmed student/enrollment/onboarding hint cleanly
        if (status == "Confirmed" && convertedStudentId.HasValue && convertedEnrollmentId.HasValue)
        {
            await using var replayCmd = new NpgsqlCommand("""
                SELECT s.student_code, e.roll_number, oc.guardian_id, oc.is_sibling_match, oc.code_hint, oc.expires_at
                  FROM people.students s
                  JOIN academics.enrollments e ON e.id = @eid
                  JOIN admission.guardian_onboarding_codes oc ON oc.application_id = @aid
                 WHERE s.id = @sid;
                """, conn, tx);
            replayCmd.Parameters.AddWithValue("sid", convertedStudentId.Value);
            replayCmd.Parameters.AddWithValue("eid", convertedEnrollmentId.Value);
            replayCmd.Parameters.AddWithValue("aid", applicationId);
            await using var r = await replayCmd.ExecuteReaderAsync(ct);
            await r.ReadAsync(ct);
            var replayDto = new AdmissionConfirmationDto(
                applicationId, convertedStudentId.Value, convertedEnrollmentId.Value,
                r.GetGuid(2), r.GetString(0), r.GetInt32(1),
                r.GetBoolean(3), true, null, r.GetString(4), r.GetFieldValue<DateTimeOffset>(5));
            await r.DisposeAsync();
            await tx.CommitAsync(ct);
            return replayDto;
        }

        await LockCycleAsync(conn, tx, cycleId, ct);

        Guid academicSessionId;
        Guid classId;
        Guid sectionId;
        string branchCode;
        await using (var cycCmd = new NpgsqlCommand("""
            SELECT c.academic_session_id, c.class_id, c.section_id, b.branch_code
              FROM admission.admission_cycles c
              JOIN core.branches b ON b.id = c.branch_id
             WHERE c.id = @cid
             FOR UPDATE OF c;
            """, conn, tx))
        {
            cycCmd.Parameters.AddWithValue("cid", cycleId);
            await using var r = await cycCmd.ExecuteReaderAsync(ct);
            await r.ReadAsync(ct);
            academicSessionId = r.GetGuid(0);
            classId = r.GetGuid(1);
            sectionId = r.GetGuid(2);
            branchCode = r.GetString(3);
        }

        // Verify an active non-expired seat hold exists
        Guid holdId;
        await using (var holdCmd = new NpgsqlCommand("""
            SELECT id
              FROM admission.seat_holds
             WHERE application_id = @aid AND status = 'Active' AND expires_at > NOW()
             FOR UPDATE;
            """, conn, tx))
        {
            holdCmd.Parameters.AddWithValue("aid", applicationId);
            var obj = await holdCmd.ExecuteScalarAsync(ct);
            if (obj is not Guid hid)
                throw new ConflictDomainException("ACTIVE_SEAT_HOLD_REQUIRED", "An active, non-expired seat hold is required before confirming admission.");
            holdId = hid;
        }

        // 1. Create student person + student profile
        var studentPersonId = Guid.CreateVersion7();
        await using (var spCmd = new NpgsqlCommand("""
            INSERT INTO people.persons (
                id, institution_id, name_en, name_bn, date_of_birth, gender, blood_group, religion,
                address_en, address_bn, phone_e164, birth_reg_encrypted, birth_reg_blind_hash
            ) VALUES (
                @id, @inst, @en, @bn, @dob, @gen, @bg, @rel,
                @addrEn, @addrBn, @phone, @bcnEnc, @bcnHash
            );
            """, conn, tx))
        {
            spCmd.Parameters.AddWithValue("id", studentPersonId);
            spCmd.Parameters.AddWithValue("inst", institutionId);
            spCmd.Parameters.AddWithValue("en", applicantNameEn);
            spCmd.Parameters.AddWithValue("bn", applicantNameBn);
            spCmd.Parameters.AddWithValue("dob", dob);
            spCmd.Parameters.AddWithValue("gen", gender);
            spCmd.Parameters.AddWithValue("bg", bloodGroup);
            spCmd.Parameters.AddWithValue("rel", religion);
            spCmd.Parameters.AddWithValue("addrEn", addrEn);
            spCmd.Parameters.AddWithValue("addrBn", addrBn);
            spCmd.Parameters.AddWithValue("phone", phone);
            spCmd.Parameters.AddWithValue("bcnEnc", (object?)bcnEnc ?? DBNull.Value);
            spCmd.Parameters.AddWithValue("bcnHash", (object?)bcnHash ?? DBNull.Value);
            await spCmd.ExecuteNonQueryAsync(ct);
        }

        int nextRoll;
        await using (var rollCmd = new NpgsqlCommand(
            "SELECT COALESCE(MAX(roll_number), 0) + 1 FROM academics.enrollments WHERE section_id = @sec AND academic_session_id = @sess;", conn, tx))
        {
            rollCmd.Parameters.AddWithValue("sec", sectionId);
            rollCmd.Parameters.AddWithValue("sess", academicSessionId);
            nextRoll = (int)(await rollCmd.ExecuteScalarAsync(ct))!;
        }

        var studentId = Guid.CreateVersion7();
        var studentCode = string.IsNullOrWhiteSpace(request.CustomStudentCode)
            ? $"STU-{branchCode}-{clock.GetBusinessDate().Year}-{nextRoll:D4}"
            : request.CustomStudentCode.Trim().ToUpperInvariant();

        await using (var stCmd = new NpgsqlCommand("""
            INSERT INTO people.students (
                id, institution_id, branch_id, wing_id, person_id, student_code, status, origin_node_id
            ) VALUES (
                @id, @inst, @branch, @wing, @pid, @code, 'Active', @node
            );
            """, conn, tx))
        {
            stCmd.Parameters.AddWithValue("id", studentId);
            stCmd.Parameters.AddWithValue("inst", institutionId);
            stCmd.Parameters.AddWithValue("branch", branchId);
            stCmd.Parameters.AddWithValue("wing", wingId);
            stCmd.Parameters.AddWithValue("pid", studentPersonId);
            stCmd.Parameters.AddWithValue("code", studentCode);
            stCmd.Parameters.AddWithValue("node", nodeConfig.NodeId);
            await stCmd.ExecuteNonQueryAsync(ct);
        }

        // 2. Sibling Guardian Matching (match existing guardian by NID blind hash OR normalized phone within institution)
        Guid guardianId = Guid.Empty;
        var isSiblingMatch = false;

        await using (var matchCmd = new NpgsqlCommand("""
            SELECT g.id
              FROM people.guardians g
              JOIN people.persons p ON p.id = g.person_id
             WHERE g.institution_id = @inst
               AND (
                   (CAST(@nidHash AS CHAR(64)) IS NOT NULL AND p.national_id_blind_hash = CAST(@nidHash AS CHAR(64)))
                   OR p.phone_e164 = @phone
               )
             ORDER BY g.created_at ASC
             LIMIT 1;
            """, conn, tx))
        {
            matchCmd.Parameters.AddWithValue("inst", institutionId);
            matchCmd.Parameters.Add(new NpgsqlParameter("nidHash", NpgsqlTypes.NpgsqlDbType.Text) { Value = (object?)gNidHash ?? DBNull.Value });
            matchCmd.Parameters.AddWithValue("phone", gPhone);
            var existingGuardian = await matchCmd.ExecuteScalarAsync(ct);
            if (existingGuardian is Guid matchedId)
            {
                guardianId = matchedId;
                isSiblingMatch = true;
            }
        }

        if (!isSiblingMatch)
        {
            var gPersonId = Guid.CreateVersion7();
            await using (var gpCmd = new NpgsqlCommand("""
                INSERT INTO people.persons (
                    id, institution_id, name_en, name_bn, date_of_birth, gender, blood_group, religion,
                    address_en, address_bn, phone_e164, national_id_encrypted, national_id_blind_hash
                ) VALUES (
                    @id, @inst, @en, @bn, '1985-01-01', 'Other', 'Unknown', @rel,
                    @addrEn, @addrBn, @phone, @nidEnc, @nidHash
                );
                """, conn, tx))
            {
                gpCmd.Parameters.AddWithValue("id", gPersonId);
                gpCmd.Parameters.AddWithValue("inst", institutionId);
                gpCmd.Parameters.AddWithValue("en", gNameEn);
                gpCmd.Parameters.AddWithValue("bn", gNameBn);
                gpCmd.Parameters.AddWithValue("rel", religion);
                gpCmd.Parameters.AddWithValue("addrEn", addrEn);
                gpCmd.Parameters.AddWithValue("addrBn", addrBn);
                gpCmd.Parameters.AddWithValue("phone", gPhone);
                gpCmd.Parameters.AddWithValue("nidEnc", (object?)gNidEnc ?? DBNull.Value);
                gpCmd.Parameters.AddWithValue("nidHash", (object?)gNidHash ?? DBNull.Value);
                await gpCmd.ExecuteNonQueryAsync(ct);
            }

            guardianId = Guid.CreateVersion7();
            await using var gCmd = new NpgsqlCommand(
                "INSERT INTO people.guardians (id, institution_id, person_id) VALUES (@id, @inst, @pid);", conn, tx);
            gCmd.Parameters.AddWithValue("id", guardianId);
            gCmd.Parameters.AddWithValue("inst", institutionId);
            gCmd.Parameters.AddWithValue("pid", gPersonId);
            await gCmd.ExecuteNonQueryAsync(ct);
        }

        await using (var linkCmd = new NpgsqlCommand("""
            INSERT INTO people.student_guardians (
                id, institution_id, student_id, guardian_id, relationship, is_legal_guardian, is_active
            ) VALUES (
                @id, @inst, @sid, @gid, @rel, TRUE, TRUE
            );
            """, conn, tx))
        {
            linkCmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
            linkCmd.Parameters.AddWithValue("inst", institutionId);
            linkCmd.Parameters.AddWithValue("sid", studentId);
            linkCmd.Parameters.AddWithValue("gid", guardianId);
            linkCmd.Parameters.AddWithValue("rel", gRel);
            await linkCmd.ExecuteNonQueryAsync(ct);
        }

        // 3. Create active enrollment in the target section
        var enrollmentId = Guid.CreateVersion7();
        await using (var enrCmd = new NpgsqlCommand("""
            INSERT INTO academics.enrollments (
                id, institution_id, branch_id, wing_id, student_id,
                academic_session_id, class_id, section_id, roll_number, status, origin_node_id
            ) VALUES (
                @id, @inst, @branch, @wing, @sid,
                @sess, @cls, @sec, @roll, 'Active', @node
            );
            """, conn, tx))
        {
            enrCmd.Parameters.AddWithValue("id", enrollmentId);
            enrCmd.Parameters.AddWithValue("inst", institutionId);
            enrCmd.Parameters.AddWithValue("branch", branchId);
            enrCmd.Parameters.AddWithValue("wing", wingId);
            enrCmd.Parameters.AddWithValue("sid", studentId);
            enrCmd.Parameters.AddWithValue("sess", academicSessionId);
            enrCmd.Parameters.AddWithValue("cls", classId);
            enrCmd.Parameters.AddWithValue("sec", sectionId);
            enrCmd.Parameters.AddWithValue("roll", nextRoll);
            enrCmd.Parameters.AddWithValue("node", nodeConfig.NodeId);
            await enrCmd.ExecuteNonQueryAsync(ct);
        }

        // 4. Convert seat hold + mark application confirmed
        await using (var convHold = new NpgsqlCommand(
            "UPDATE admission.seat_holds SET status = 'Converted' WHERE id = @hid;", conn, tx))
        {
            convHold.Parameters.AddWithValue("hid", holdId);
            await convHold.ExecuteNonQueryAsync(ct);
        }

        await using (var convApp = new NpgsqlCommand("""
            UPDATE admission.applications
               SET status = 'Confirmed',
                   converted_student_id = @sid,
                   converted_enrollment_id = @eid,
                   confirmed_at = NOW(),
                   confirmed_by = @actor,
                   updated_at = NOW(),
                   row_version = row_version + 1
             WHERE id = @aid;
            """, conn, tx))
        {
            convApp.Parameters.AddWithValue("sid", studentId);
            convApp.Parameters.AddWithValue("eid", enrollmentId);
            convApp.Parameters.AddWithValue("actor", currentUser.UserId);
            convApp.Parameters.AddWithValue("aid", applicationId);
            await convApp.ExecuteNonQueryAsync(ct);
        }

        // 5. Issue expiring first-time guardian onboarding code (only SHA-256 hash stored in DB)
        var rawCode = GenerateOnboardingCode();
        var codeHash = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(rawCode)));
        var codeHint = $"G-****{rawCode[^2..]}";
        var expiresAt = clock.UtcNow.AddHours(72);

        await using (var codeCmd = new NpgsqlCommand("""
            INSERT INTO admission.guardian_onboarding_codes (
                id, institution_id, branch_id, guardian_id, application_id,
                code_hash, code_hint, is_sibling_match, expires_at
            ) VALUES (
                @id, @inst, @branch, @gid, @aid, @hash, @hint, @sib, @exp
            );
            """, conn, tx))
        {
            codeCmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
            codeCmd.Parameters.AddWithValue("inst", institutionId);
            codeCmd.Parameters.AddWithValue("branch", branchId);
            codeCmd.Parameters.AddWithValue("gid", guardianId);
            codeCmd.Parameters.AddWithValue("aid", applicationId);
            codeCmd.Parameters.AddWithValue("hash", codeHash);
            codeCmd.Parameters.AddWithValue("hint", codeHint);
            codeCmd.Parameters.AddWithValue("sib", isSiblingMatch);
            codeCmd.Parameters.AddWithValue("exp", expiresAt);
            await codeCmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);

        var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vault.AppendAsync(conn, new VaultAuditEntryInput(
            institutionId, branchId, currentUser.UserId, "ADMISSION_CONFIRMED",
            "AdmissionApplication", applicationId.ToString(), currentUser.ClientIp,
            $$"""{"studentId":"{{studentId}}","enrollmentId":"{{enrollmentId}}","siblingMatch":{{isSiblingMatch.ToString().ToLowerInvariant()}}}"""), ct);

        return new AdmissionConfirmationDto(
            applicationId, studentId, enrollmentId, guardianId, studentCode, nextRoll,
            isSiblingMatch, false, rawCode, codeHint, expiresAt);
    }

    private static async Task LockCycleAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid cycleId, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended('adm_cycle_' || @cid::text, 404));", conn, tx);
        cmd.Parameters.AddWithValue("cid", cycleId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<int> ExpireStaleHoldsInTransactionAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, Guid cycleId, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("""
            WITH expired AS (
                UPDATE admission.seat_holds
                   SET status = 'Expired',
                       released_at = NOW()
                 WHERE cycle_id = @cid
                   AND status = 'Active'
                   AND expires_at <= NOW()
                RETURNING application_id
            )
            UPDATE admission.applications a
               SET status = 'Expired',
                   updated_at = NOW(),
                   row_version = row_version + 1
              FROM expired e
             WHERE a.id = e.application_id
               AND a.status = 'SeatHeld';
            """, conn, tx);
        cmd.Parameters.AddWithValue("cid", cycleId);
        return await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<int> CountAvailableSeatsAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, Guid cycleId, int capacity, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("""
            SELECT COUNT(*)
              FROM admission.seat_holds
             WHERE cycle_id = @cid
               AND (status = 'Converted' OR (status = 'Active' AND expires_at > NOW()));
            """, conn, tx);
        cmd.Parameters.AddWithValue("cid", cycleId);
        var occupied = (int)(long)(await cmd.ExecuteScalarAsync(ct))!;
        return Math.Max(0, capacity - occupied);
    }

    private static async Task<AdmissionApplicationDto?> FindByIdempotencyKeyAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, Guid cycleId, string idempotencyKey, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("""
            SELECT id, cycle_id, branch_id, tracking_code, applicant_name_en, applicant_name_bn,
                   date_of_birth, gender, guardian_name_en, guardian_phone_e164,
                   exam_score, merit_rank, waitlist_position, status,
                   converted_student_id, converted_enrollment_id
              FROM admission.applications
             WHERE cycle_id = @cid AND idempotency_key = @ikey;
            """, conn, tx);
        cmd.Parameters.AddWithValue("cid", cycleId);
        cmd.Parameters.AddWithValue("ikey", idempotencyKey);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct))
            return null;
        return ReadApplicationDto(r, isReplay: true);
    }

    private static AdmissionApplicationDto ReadApplicationDto(NpgsqlDataReader r, bool isReplay) => new(
        r.GetGuid(0),
        r.GetGuid(1),
        r.GetGuid(2),
        r.GetString(3),
        r.GetString(4),
        r.GetString(5),
        r.GetFieldValue<DateOnly>(6),
        r.GetString(7),
        r.GetString(8),
        r.GetString(9),
        r.IsDBNull(10) ? null : r.GetDecimal(10),
        r.IsDBNull(11) ? null : r.GetInt32(11),
        r.IsDBNull(12) ? null : r.GetInt32(12),
        r.GetString(13),
        r.IsDBNull(14) ? null : r.GetGuid(14),
        r.IsDBNull(15) ? null : r.GetGuid(15),
        isReplay);

    private static string GenerateOnboardingCode()
    {
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        Span<byte> bytes = stackalloc byte[8];
        RandomNumberGenerator.Fill(bytes);
        Span<char> chars = stackalloc char[8];
        for (var i = 0; i < chars.Length; i++)
        {
            chars[i] = alphabet[bytes[i] % alphabet.Length];
        }
        return new string(chars);
    }

    private void RequirePermission(string permissionCode)
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");
        if (!currentUser.HasPermission(permissionCode))
            throw new ForbiddenDomainException("PERMISSION_DENIED", $"Missing permission: {permissionCode}");
    }
}
