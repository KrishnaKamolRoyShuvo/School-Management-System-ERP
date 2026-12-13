using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Sms.Application.Common.Exceptions;
using Sms.Application.Common.Interfaces;
using Sms.Application.People;
using Sms.Application.Security;
using Sms.Contracts.People;
using Sms.Domain.People;
using Sms.Domain.Security;
using Sms.Infrastructure.Documents;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Sms.Infrastructure.Vault;

namespace Sms.Infrastructure.People;

public sealed class PeopleService(
    SmsDbContext dbContext,
    ICurrentUserContext currentUser,
    INodeConfiguration nodeConfig,
    AesGcmFieldEncryptionService encryptionService,
    IConfiguration configuration) : IPeopleService
{
    public async Task<StudentProfileDto> CreateStudentAsync(CreateStudentRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.AcademicsStructureManage);
        EnsureBranchAccess(request.BranchId);

        if (string.IsNullOrWhiteSpace(request.NameEn) || string.IsNullOrWhiteSpace(request.NameBn))
            throw new DomainRuleException("NAME_REQUIRED", "Both English and Bangla names are required.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        var bcnEnc = string.IsNullOrWhiteSpace(request.BirthRegistrationNumber)
            ? null
            : encryptionService.Encrypt(request.BirthRegistrationNumber.Trim());
        var bcnHash = string.IsNullOrWhiteSpace(request.BirthRegistrationNumber)
            ? null
            : encryptionService.ComputeBlindHash(request.BirthRegistrationNumber.Trim());

        var nidEnc = string.IsNullOrWhiteSpace(request.NationalIdNumber)
            ? null
            : encryptionService.Encrypt(request.NationalIdNumber.Trim());
        var nidHash = string.IsNullOrWhiteSpace(request.NationalIdNumber)
            ? null
            : encryptionService.ComputeBlindHash(request.NationalIdNumber.Trim());

        var personId = Guid.CreateVersion7();
        try
        {
            await using var pCmd = new NpgsqlCommand("""
                INSERT INTO people.persons (
                    id, institution_id, name_en, name_bn, date_of_birth, gender, blood_group, religion,
                    address_en, address_bn, phone_e164, birth_reg_encrypted, birth_reg_blind_hash,
                    national_id_encrypted, national_id_blind_hash
                ) VALUES (
                    @id, @inst, @nen, @nbn, @dob, @gen, @bg, @rel,
                    @aen, @abn, @phone, @benc, @bhash, @nenc, @nhash
                );
                """, conn, tx);
            pCmd.Parameters.AddWithValue("id", personId);
            pCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            pCmd.Parameters.AddWithValue("nen", request.NameEn.Trim());
            pCmd.Parameters.AddWithValue("nbn", request.NameBn.Trim());
            pCmd.Parameters.AddWithValue("dob", request.DateOfBirth);
            pCmd.Parameters.AddWithValue("gen", request.Gender.Trim());
            pCmd.Parameters.AddWithValue("bg", request.BloodGroup.Trim());
            pCmd.Parameters.AddWithValue("rel", request.Religion.Trim());
            pCmd.Parameters.AddWithValue("aen", request.AddressEn.Trim());
            pCmd.Parameters.AddWithValue("abn", request.AddressBn.Trim());
            pCmd.Parameters.AddWithValue("phone", request.PhoneE164.Trim());
            pCmd.Parameters.AddWithValue("benc", (object?)bcnEnc ?? DBNull.Value);
            pCmd.Parameters.AddWithValue("bhash", (object?)bcnHash ?? DBNull.Value);
            pCmd.Parameters.AddWithValue("nenc", (object?)nidEnc ?? DBNull.Value);
            pCmd.Parameters.AddWithValue("nhash", (object?)nidHash ?? DBNull.Value);
            await pCmd.ExecuteNonQueryAsync(ct);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            throw new ConflictDomainException("DUPLICATE_IDENTITY", "A person with this birth registration or national ID already exists.");
        }

        var studentId = Guid.CreateVersion7();
        try
        {
            await using var sCmd = new NpgsqlCommand("""
                INSERT INTO people.students (
                    id, institution_id, branch_id, wing_id, person_id, student_code, status, origin_node_id
                ) VALUES (
                    @id, @inst, @branch, @wing, @pid, @code, 'Active', @node
                );
                """, conn, tx);
            sCmd.Parameters.AddWithValue("id", studentId);
            sCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            sCmd.Parameters.AddWithValue("branch", request.BranchId);
            sCmd.Parameters.AddWithValue("wing", request.WingId);
            sCmd.Parameters.AddWithValue("pid", personId);
            sCmd.Parameters.AddWithValue("code", request.StudentCode.Trim().ToUpperInvariant());
            sCmd.Parameters.AddWithValue("node", nodeConfig.NodeId);
            await sCmd.ExecuteNonQueryAsync(ct);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            throw new ConflictDomainException("DUPLICATE_STUDENT_CODE", "Student code already exists.");
        }

        await tx.CommitAsync(ct);

        return new StudentProfileDto(
            studentId, personId, request.BranchId, request.WingId,
            request.StudentCode.Trim().ToUpperInvariant(), request.NameEn.Trim(), request.NameBn.Trim(),
            request.DateOfBirth, request.Gender.Trim(), request.BloodGroup.Trim(), request.Religion.Trim(),
            request.PhoneE164.Trim(), "Active", []);
    }

    public async Task<StudentProfileDto?> GetStudentByIdAsync(Guid studentId, CancellationToken ct = default)
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        StudentProfileDto? student = null;
        await using (var cmd = new NpgsqlCommand("""
            SELECT s.id, s.person_id, s.branch_id, s.wing_id, s.student_code,
                   p.name_en, p.name_bn, p.date_of_birth, p.gender, p.blood_group, p.religion, p.phone_e164, s.status
              FROM people.students s
              JOIN people.persons p ON p.id = s.person_id
             WHERE s.id = @sid
               AND s.institution_id = @inst
               AND (COALESCE(array_length(@allowed, 1), 0) = 0 OR s.branch_id = ANY(@allowed));
            """, conn))
        {
            cmd.Parameters.AddWithValue("sid", studentId);
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.AddWithValue("allowed", currentUser.AllowedBranchIds.ToArray());

            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                return null;

            student = new StudentProfileDto(
                r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetGuid(3), r.GetString(4),
                r.GetString(5), r.GetString(6), r.GetFieldValue<DateOnly>(7), r.GetString(8),
                r.GetString(9), r.GetString(10), r.GetString(11), r.GetString(12), []);
        }

        var guardians = await LoadStudentGuardiansAsync(conn, studentId, ct);
        return student with { Guardians = guardians };
    }

    public async Task<IReadOnlyList<StudentProfileDto>> ListStudentsAsync(Guid? branchId = null, CancellationToken ct = default)
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");

        var canListStudents =
            currentUser.HasPermission(PermissionCodes.AcademicsStructureManage) ||
            currentUser.HasPermission(PermissionCodes.AdmissionManage) ||
            currentUser.HasPermission(PermissionCodes.AttendanceMark) ||
            currentUser.HasPermission(PermissionCodes.ExamsManage) ||
            currentUser.HasPermission(PermissionCodes.FinanceLedgerPost) ||
            currentUser.HasPermission(PermissionCodes.TransportManage) ||
            currentUser.HasPermission(PermissionCodes.StudentsLifecycleManage) ||
            currentUser.HasPermission(PermissionCodes.ReportsView);

        if (!canListStudents)
        {
            throw new ForbiddenDomainException("PERMISSION_DENIED", $"Missing permission: {PermissionCodes.AcademicsStructureManage}");
        }

        if (branchId.HasValue)
            EnsureBranchAccess(branchId.Value);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var allowed = currentUser.AllowedBranchIds.ToArray();
        var allowedFilter = allowed.Length > 0 ? "AND s.branch_id = ANY(@allowed)" : string.Empty;

        var list = new List<StudentProfileDto>();
        await using var cmd = new NpgsqlCommand($"""
            SELECT s.id, s.person_id, s.branch_id, s.wing_id, s.student_code,
                   p.name_en, p.name_bn, p.date_of_birth, p.gender, p.blood_group, p.religion, p.phone_e164, s.status
              FROM people.students s
              JOIN people.persons p ON p.id = s.person_id
             WHERE s.institution_id = @inst
               AND (CAST(@branch AS uuid) IS NULL OR s.branch_id = CAST(@branch AS uuid))
               {allowedFilter}
             ORDER BY s.created_at DESC
             LIMIT 100;
            """, conn);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        cmd.Parameters.Add(new NpgsqlParameter("branch", NpgsqlTypes.NpgsqlDbType.Uuid) { Value = (object?)branchId ?? DBNull.Value });
        if (allowed.Length > 0)
        {
            cmd.Parameters.Add(new NpgsqlParameter("allowed", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Uuid) { Value = allowed });
        }

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new StudentProfileDto(
                r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetGuid(3), r.GetString(4),
                r.GetString(5), r.GetString(6), r.GetFieldValue<DateOnly>(7), r.GetString(8),
                r.GetString(9), r.GetString(10), r.GetString(11), r.GetString(12), []));
        }

        return list;
    }

    public async Task<GuardianLinkDto> LinkGuardianAsync(Guid studentId, LinkGuardianRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.AcademicsStructureManage);

        var student = await GetStudentByIdAsync(studentId, ct)
            ?? throw new DomainRuleException("STUDENT_NOT_FOUND", "Student not found.", 404);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        // Lock student row so concurrent guardian additions cannot race past 2 active links
        await using (var lockCmd = new NpgsqlCommand("SELECT id FROM people.students WHERE id = @sid FOR UPDATE;", conn, tx))
        {
            lockCmd.Parameters.AddWithValue("sid", studentId);
            await lockCmd.ExecuteNonQueryAsync(ct);
        }

        if (request.ReplaceLinkId.HasValue)
        {
            await using var deactCmd = new NpgsqlCommand("""
                UPDATE people.student_guardians
                   SET is_active = FALSE, deactivated_at = NOW()
                 WHERE id = @lid AND student_id = @sid AND is_active = TRUE;
                """, conn, tx);
            deactCmd.Parameters.AddWithValue("lid", request.ReplaceLinkId.Value);
            deactCmd.Parameters.AddWithValue("sid", studentId);
            await deactCmd.ExecuteNonQueryAsync(ct);
        }

        Guid personId;
        Guid guardianId;

        var nidHash = string.IsNullOrWhiteSpace(request.NationalIdNumber)
            ? null
            : encryptionService.ComputeBlindHash(request.NationalIdNumber.Trim());
        var nidEnc = string.IsNullOrWhiteSpace(request.NationalIdNumber)
            ? null
            : encryptionService.Encrypt(request.NationalIdNumber.Trim());

        // Match existing guardian by NID blind hash for sibling accounts (D-018)
        Guid? matchedPersonId = null;
        if (nidHash is not null)
        {
            await using var findCmd = new NpgsqlCommand(
                "SELECT id FROM people.persons WHERE institution_id = @inst AND national_id_blind_hash = @hash LIMIT 1;", conn, tx);
            findCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            findCmd.Parameters.AddWithValue("hash", nidHash);
            matchedPersonId = await findCmd.ExecuteScalarAsync(ct) as Guid?;
        }

        if (matchedPersonId.HasValue)
        {
            personId = matchedPersonId.Value;
        }
        else
        {
            personId = Guid.CreateVersion7();
            await using var pCmd = new NpgsqlCommand("""
                INSERT INTO people.persons (
                    id, institution_id, name_en, name_bn, date_of_birth, gender,
                    address_en, address_bn, phone_e164, national_id_encrypted, national_id_blind_hash
                ) VALUES (
                    @id, @inst, @nen, @nbn, @dob, @gen, @aen, @abn, @phone, @nenc, @nhash
                );
                """, conn, tx);
            pCmd.Parameters.AddWithValue("id", personId);
            pCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            pCmd.Parameters.AddWithValue("nen", request.NameEn.Trim());
            pCmd.Parameters.AddWithValue("nbn", request.NameBn.Trim());
            pCmd.Parameters.AddWithValue("dob", request.DateOfBirth);
            pCmd.Parameters.AddWithValue("gen", request.Gender.Trim());
            pCmd.Parameters.AddWithValue("aen", request.AddressEn.Trim());
            pCmd.Parameters.AddWithValue("abn", request.AddressBn.Trim());
            pCmd.Parameters.AddWithValue("phone", request.PhoneE164.Trim());
            pCmd.Parameters.AddWithValue("nenc", (object?)nidEnc ?? DBNull.Value);
            pCmd.Parameters.AddWithValue("nhash", (object?)nidHash ?? DBNull.Value);
            await pCmd.ExecuteNonQueryAsync(ct);
        }

        await using (var gFind = new NpgsqlCommand(
            "SELECT id FROM people.guardians WHERE institution_id = @inst AND person_id = @pid LIMIT 1;", conn, tx))
        {
            gFind.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            gFind.Parameters.AddWithValue("pid", personId);
            var existingG = await gFind.ExecuteScalarAsync(ct) as Guid?;
            if (existingG.HasValue)
            {
                guardianId = existingG.Value;
            }
            else
            {
                guardianId = Guid.CreateVersion7();
                await using var gIns = new NpgsqlCommand(
                    "INSERT INTO people.guardians (id, institution_id, person_id) VALUES (@id, @inst, @pid);", conn, tx);
                gIns.Parameters.AddWithValue("id", guardianId);
                gIns.Parameters.AddWithValue("inst", currentUser.InstitutionId);
                gIns.Parameters.AddWithValue("pid", personId);
                await gIns.ExecuteNonQueryAsync(ct);
            }
        }

        var linkId = Guid.CreateVersion7();
        try
        {
            await using var linkCmd = new NpgsqlCommand("""
                INSERT INTO people.student_guardians (
                    id, institution_id, student_id, guardian_id, relationship, is_legal_guardian, is_active
                ) VALUES (
                    @id, @inst, @sid, @gid, @rel, @legal, TRUE
                );
                """, conn, tx);
            linkCmd.Parameters.AddWithValue("id", linkId);
            linkCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            linkCmd.Parameters.AddWithValue("sid", student.StudentId);
            linkCmd.Parameters.AddWithValue("gid", guardianId);
            linkCmd.Parameters.AddWithValue("rel", request.Relationship.Trim());
            linkCmd.Parameters.AddWithValue("legal", request.IsLegalGuardian);
            await linkCmd.ExecuteNonQueryAsync(ct);
        }
        catch (PostgresException ex) when (ex.Message.Contains("MAX_GUARDIANS_EXCEEDED"))
        {
            throw new ConflictDomainException("MAX_GUARDIANS_EXCEEDED", "A student can have at most 2 active guardians.");
        }

        await tx.CommitAsync(ct);

        return new GuardianLinkDto(
            linkId, guardianId, request.NameEn.Trim(), request.NameBn.Trim(),
            request.PhoneE164.Trim(), request.Relationship.Trim(), request.IsLegalGuardian,
            true, true, true, true, true);
    }

    public async Task<GuardianLinkDto> UpdateGuardianFlagsAsync(
        Guid studentId, Guid linkId, UpdateGuardianFlagsRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.AcademicsStructureManage);

        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length < 5)
            throw new DomainRuleException("REASON_REQUIRED", "A mandatory reason (min 5 chars) is required when changing Guardian Access Flags.");

        _ = await GetStudentByIdAsync(studentId, ct)
            ?? throw new DomainRuleException("STUDENT_NOT_FOUND", "Student not found.", 404);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        string oldFlagsJson;
        await using (var oldCmd = new NpgsqlCommand("""
            SELECT see_results, see_attendance, see_fees_and_pay, get_sms, pick_up_child
              FROM people.student_guardians
             WHERE id = @lid AND student_id = @sid AND is_active = TRUE
             FOR UPDATE;
            """, conn, tx))
        {
            oldCmd.Parameters.AddWithValue("lid", linkId);
            oldCmd.Parameters.AddWithValue("sid", studentId);
            await using var r = await oldCmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new DomainRuleException("GUARDIAN_LINK_NOT_FOUND", "Active guardian link not found.", 404);

            oldFlagsJson = JsonSerializer.Serialize(new
            {
                seeResults = r.GetBoolean(0),
                seeAttendance = r.GetBoolean(1),
                seeFeesAndPay = r.GetBoolean(2),
                getSms = r.GetBoolean(3),
                pickUpChild = r.GetBoolean(4)
            });
        }

        await using (var updCmd = new NpgsqlCommand("""
            UPDATE people.student_guardians
               SET see_results = @res,
                   see_attendance = @att,
                   see_fees_and_pay = @fee,
                   get_sms = @sms,
                   pick_up_child = @pick
             WHERE id = @lid;
            """, conn, tx))
        {
            updCmd.Parameters.AddWithValue("res", request.SeeResults);
            updCmd.Parameters.AddWithValue("att", request.SeeAttendance);
            updCmd.Parameters.AddWithValue("fee", request.SeeFeesAndPay);
            updCmd.Parameters.AddWithValue("sms", request.GetSms);
            updCmd.Parameters.AddWithValue("pick", request.PickUpChild);
            updCmd.Parameters.AddWithValue("lid", linkId);
            await updCmd.ExecuteNonQueryAsync(ct);
        }

        var newFlagsJson = JsonSerializer.Serialize(new
        {
            seeResults = request.SeeResults,
            seeAttendance = request.SeeAttendance,
            seeFeesAndPay = request.SeeFeesAndPay,
            getSms = request.GetSms,
            pickUpChild = request.PickUpChild
        });

        await using (var logCmd = new NpgsqlCommand("""
            INSERT INTO people.guardian_flag_changes (
                id, institution_id, student_guardian_id, changed_by_user_id, reason, old_flags_json, new_flags_json
            ) VALUES (
                @id, @inst, @lid, @actor, @reason, @old::jsonb, @new::jsonb
            );
            """, conn, tx))
        {
            logCmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
            logCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            logCmd.Parameters.AddWithValue("lid", linkId);
            logCmd.Parameters.AddWithValue("actor", currentUser.UserId);
            logCmd.Parameters.AddWithValue("reason", request.Reason.Trim());
            logCmd.Parameters.AddWithValue("old", oldFlagsJson);
            logCmd.Parameters.AddWithValue("new", newFlagsJson);
            await logCmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);

        var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vault.AppendAsync(conn, new VaultAuditEntryInput(
            currentUser.InstitutionId, null, currentUser.UserId, "GUARDIAN_FLAGS_UPDATED",
            "StudentGuardian", linkId.ToString(), currentUser.ClientIp, newFlagsJson), ct);

        var updatedGuardians = await LoadStudentGuardiansAsync(conn, studentId, ct);
        return updatedGuardians.Single(g => g.LinkId == linkId);
    }

    public async Task<EmployeeProfileDto> CreateEmployeeAsync(CreateEmployeeRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.AcademicsStructureManage);
        EnsureBranchAccess(request.BranchId);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        var personId = Guid.CreateVersion7();
        var nidEnc = string.IsNullOrWhiteSpace(request.NationalIdNumber) ? null : encryptionService.Encrypt(request.NationalIdNumber.Trim());
        var nidHash = string.IsNullOrWhiteSpace(request.NationalIdNumber) ? null : encryptionService.ComputeBlindHash(request.NationalIdNumber.Trim());

        var empId = Guid.CreateVersion7();
        var payoutEnc = string.IsNullOrWhiteSpace(request.PayoutDetailsJson) ? null : encryptionService.Encrypt(request.PayoutDetailsJson);

        try
        {
            await using (var pCmd = new NpgsqlCommand("""
                INSERT INTO people.persons (
                    id, institution_id, name_en, name_bn, date_of_birth, gender,
                    address_en, address_bn, phone_e164, national_id_encrypted, national_id_blind_hash
                ) VALUES (
                    @id, @inst, @nen, @nbn, @dob, @gen, @aen, @abn, @phone, @nenc, @nhash
                );
                """, conn, tx))
            {
                pCmd.Parameters.AddWithValue("id", personId);
                pCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
                pCmd.Parameters.AddWithValue("nen", request.NameEn.Trim());
                pCmd.Parameters.AddWithValue("nbn", request.NameBn.Trim());
                pCmd.Parameters.AddWithValue("dob", request.DateOfBirth);
                pCmd.Parameters.AddWithValue("gen", request.Gender.Trim());
                pCmd.Parameters.AddWithValue("aen", request.AddressEn.Trim());
                pCmd.Parameters.AddWithValue("abn", request.AddressBn.Trim());
                pCmd.Parameters.AddWithValue("phone", request.PhoneE164.Trim());
                pCmd.Parameters.AddWithValue("nenc", (object?)nidEnc ?? DBNull.Value);
                pCmd.Parameters.AddWithValue("nhash", (object?)nidHash ?? DBNull.Value);
                await pCmd.ExecuteNonQueryAsync(ct);
            }

            await using (var eCmd = new NpgsqlCommand("""
                INSERT INTO people.employees (
                    id, institution_id, branch_id, person_id, employee_code,
                    employment_category, department_name, designation_name, payout_details_encrypted
                ) VALUES (
                    @id, @inst, @branch, @pid, @code, @cat, @dept, @desig, @payout
                );
                """, conn, tx))
            {
                eCmd.Parameters.AddWithValue("id", empId);
                eCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
                eCmd.Parameters.AddWithValue("branch", request.BranchId);
                eCmd.Parameters.AddWithValue("pid", personId);
                eCmd.Parameters.AddWithValue("code", request.EmployeeCode.Trim().ToUpperInvariant());
                eCmd.Parameters.AddWithValue("cat", request.EmploymentCategory.Trim());
                eCmd.Parameters.AddWithValue("dept", request.DepartmentName.Trim());
                eCmd.Parameters.AddWithValue("desig", request.DesignationName.Trim());
                eCmd.Parameters.AddWithValue("payout", (object?)payoutEnc ?? DBNull.Value);
                await eCmd.ExecuteNonQueryAsync(ct);
            }
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            throw new ConflictDomainException("DUPLICATE_EMPLOYEE", "An employee with this code or national ID already exists.");
        }

        await tx.CommitAsync(ct);

        return new EmployeeProfileDto(
            empId, personId, request.BranchId, request.EmployeeCode.Trim().ToUpperInvariant(),
            request.NameEn.Trim(), request.NameBn.Trim(), request.EmploymentCategory.Trim(),
            request.DepartmentName.Trim(), request.DesignationName.Trim(), "Active");
    }

    public async Task<IReadOnlyList<EmployeeProfileDto>> ListEmployeesAsync(Guid? branchId = null, CancellationToken ct = default)
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");

        var canListEmployees =
            currentUser.HasPermission(PermissionCodes.AcademicsStructureManage) ||
            currentUser.HasPermission(PermissionCodes.HrManage) ||
            currentUser.HasPermission(PermissionCodes.PayrollManage) ||
            currentUser.HasPermission(PermissionCodes.AttendanceStaffManage) ||
            currentUser.HasPermission(PermissionCodes.TimetableManage) ||
            currentUser.HasPermission(PermissionCodes.TransportManage) ||
            currentUser.HasPermission(PermissionCodes.ReportsView);

        if (!canListEmployees)
        {
            throw new ForbiddenDomainException("PERMISSION_DENIED", $"Missing permission: {PermissionCodes.AcademicsStructureManage}");
        }

        if (branchId.HasValue)
            EnsureBranchAccess(branchId.Value);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var allowed = currentUser.AllowedBranchIds.ToArray();
        var allowedFilter = allowed.Length > 0 ? "AND e.branch_id = ANY(@allowed)" : string.Empty;

        var list = new List<EmployeeProfileDto>();
        await using var cmd = new NpgsqlCommand($"""
            SELECT e.id, e.person_id, e.branch_id, e.employee_code,
                   p.name_en, p.name_bn, e.employment_category, e.department_name, e.designation_name, e.status
              FROM people.employees e
              JOIN people.persons p ON p.id = e.person_id
             WHERE e.institution_id = @inst
               AND (CAST(@branch AS uuid) IS NULL OR e.branch_id = CAST(@branch AS uuid))
               {allowedFilter}
             ORDER BY e.created_at DESC
             LIMIT 100;
            """, conn);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        cmd.Parameters.Add(new NpgsqlParameter("branch", NpgsqlTypes.NpgsqlDbType.Uuid) { Value = (object?)branchId ?? DBNull.Value });
        if (allowed.Length > 0)
        {
            cmd.Parameters.Add(new NpgsqlParameter("allowed", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Uuid) { Value = allowed });
        }

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new EmployeeProfileDto(
                r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetString(3),
                r.GetString(4), r.GetString(5), r.GetString(6), r.GetString(7),
                r.GetString(8), r.GetString(9)));
        }

        return list;
    }

    public async Task<StoredDocumentDto> UploadPersonDocumentAsync(
        Guid branchId, Guid personId, string documentType, string originalFilename, Stream fileStream, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.AcademicsStructureManage);
        EnsureBranchAccess(branchId);

        using var ms = new MemoryStream();
        await fileStream.CopyToAsync(ms, ct);
        var bytes = ms.ToArray();

        var (isAllowed, detectedMime) = SafeFileSignatureInspector.Inspect(bytes, bytes.Length);
        if (!isAllowed || detectedMime is null)
        {
            throw new DomainRuleException("INVALID_FILE_SIGNATURE", "Uploaded file content failed magic-byte security verification (only valid PDF, JPEG, or PNG allowed).");
        }

        var storageRoot = configuration["PRIVATE_STORAGE_PATH"] ?? Path.Combine(Path.GetTempPath(), "sms-private-files");
        Directory.CreateDirectory(storageRoot);

        var storageKey = $"{Guid.CreateVersion7():N}.bin";
        var fullPath = Path.Combine(storageRoot, storageKey);
        await File.WriteAllBytesAsync(fullPath, bytes, ct);

        var sha256Hex = Convert.ToHexStringLower(SHA256.HashData(bytes));
        var safeName = Path.GetFileName(originalFilename).Replace(' ', '_');
        var docId = Guid.CreateVersion7();

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand("""
            INSERT INTO people.stored_documents (
                id, institution_id, branch_id, owner_person_id, document_type,
                sanitized_filename, detected_mime_type, byte_size, storage_key, sha256_hex, uploaded_by
            ) VALUES (
                @id, @inst, @branch, @pid, @dtype, @fname, @mime, @size, @skey, @sha, @actor
            );
            """, conn);
        cmd.Parameters.AddWithValue("id", docId);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        cmd.Parameters.AddWithValue("branch", branchId);
        cmd.Parameters.AddWithValue("pid", personId);
        cmd.Parameters.AddWithValue("dtype", documentType.Trim());
        cmd.Parameters.AddWithValue("fname", safeName);
        cmd.Parameters.AddWithValue("mime", detectedMime);
        cmd.Parameters.AddWithValue("size", (long)bytes.Length);
        cmd.Parameters.AddWithValue("skey", storageKey);
        cmd.Parameters.AddWithValue("sha", sha256Hex);
        cmd.Parameters.AddWithValue("actor", currentUser.UserId);
        await cmd.ExecuteNonQueryAsync(ct);

        return new StoredDocumentDto(docId, documentType.Trim(), safeName, detectedMime, bytes.Length);
    }

    public async Task<(byte[] Bytes, string MimeType, string FileName)?> DownloadDocumentAsync(Guid documentId, CancellationToken ct = default)
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        string storageKey;
        string mimeType;
        string fileName;

        await using (var cmd = new NpgsqlCommand("""
            SELECT storage_key, detected_mime_type, sanitized_filename
              FROM people.stored_documents
             WHERE id = @id
               AND institution_id = @inst
               AND (COALESCE(array_length(@allowed, 1), 0) = 0 OR branch_id = ANY(@allowed));
            """, conn))
        {
            cmd.Parameters.AddWithValue("id", documentId);
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.AddWithValue("allowed", currentUser.AllowedBranchIds.ToArray());

            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                return null;

            storageKey = r.GetString(0);
            mimeType = r.GetString(1);
            fileName = r.GetString(2);
        }

        var storageRoot = configuration["PRIVATE_STORAGE_PATH"] ?? Path.Combine(Path.GetTempPath(), "sms-private-files");
        var fullPath = Path.Combine(storageRoot, storageKey);
        if (!File.Exists(fullPath))
            return null;

        var bytes = await File.ReadAllBytesAsync(fullPath, ct);
        return (bytes, mimeType, fileName);
    }

    private static async Task<List<GuardianLinkDto>> LoadStudentGuardiansAsync(NpgsqlConnection conn, Guid studentId, CancellationToken ct)
    {
        var list = new List<GuardianLinkDto>();
        await using var cmd = new NpgsqlCommand("""
            SELECT sg.id, sg.guardian_id, p.name_en, p.name_bn, p.phone_e164,
                   sg.relationship, sg.is_legal_guardian,
                   sg.see_results, sg.see_attendance, sg.see_fees_and_pay, sg.get_sms, sg.pick_up_child
              FROM people.student_guardians sg
              JOIN people.guardians g ON g.id = sg.guardian_id
              JOIN people.persons p ON p.id = g.person_id
             WHERE sg.student_id = @sid AND sg.is_active = TRUE
             ORDER BY sg.created_at;
            """, conn);
        cmd.Parameters.AddWithValue("sid", studentId);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new GuardianLinkDto(
                r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetString(3), r.GetString(4),
                r.GetString(5), r.GetBoolean(6), r.GetBoolean(7), r.GetBoolean(8),
                r.GetBoolean(9), r.GetBoolean(10), r.GetBoolean(11)));
        }
        return list;
    }

    private void RequirePermission(string permissionCode)
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");
        if (!currentUser.HasPermission(permissionCode))
            throw new ForbiddenDomainException("PERMISSION_DENIED", $"Missing permission: {permissionCode}");
    }

    private void EnsureBranchAccess(Guid branchId)
    {
        if (!currentUser.CanAccessBranch(branchId))
            throw new DomainRuleException("NOT_FOUND", "Requested branch resource was not found.", 404);
    }

    public async Task<byte[]> GenerateStudentIdCardPdfAsync(Guid studentId, CancellationToken ct = default)
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand("""
            SELECT i.name_bn, i.name_en, b.branch_code || ' — ' || b.name_en,
                   st.student_code, p.name_bn, p.name_en,
                   COALESCE(cls.name_en, 'Unassigned'), COALESCE(sec.name, '—'),
                   COALESCE(e.roll_number, 0), COALESCE(p.blood_group, 'N/A')
              FROM people.students st
              JOIN core.institutions i ON i.id = st.institution_id
              JOIN core.branches b ON b.id = st.branch_id
              JOIN people.persons p ON p.id = st.person_id
              LEFT JOIN academics.enrollments e ON e.student_id = st.id AND e.status = 'Active'
              LEFT JOIN academics.academic_classes cls ON cls.id = e.class_id
              LEFT JOIN academics.sections sec ON sec.id = e.section_id
             WHERE st.id = @sid AND st.institution_id = @inst
             LIMIT 1;
            """, conn);
        cmd.Parameters.AddWithValue("sid", studentId);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct))
            throw new DomainRuleException("NOT_FOUND", "Student not found.", 404);

        var generator = new BanglaExamDocumentPdfGenerator(encryptionService.BlindIndexKey);
        return generator.GenerateStudentIdCardPdf(new StudentIdCardPdfModel(
            r.GetString(0), r.GetString(1), r.GetString(2),
            r.GetString(3), r.GetString(4), r.GetString(5),
            r.GetString(6), r.GetString(7), r.GetInt32(8), r.GetString(9)));
    }
}
