using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;
using QRCoder;
using Sms.Application.Common.Exceptions;
using Sms.Application.Security;
using Sms.Contracts.Portal;
using Sms.Domain.Security;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;

namespace Sms.Infrastructure.Foundation;

public sealed class DemoWorkspaceService(
    SmsDbContext dbContext,
    IConfiguration configuration,
    IPasswordHasher passwordHasher,
    ITotpService totpService,
    AesGcmFieldEncryptionService encryptionService,
    IRolePolicyService rolePolicyService) : IDemoWorkspaceService
{
    public const string DemoPasswordDefault = "DemoPass#2026!";
    public const string DemoBypassCode = "000000";

    public bool IsDemoModeEnabled()
        => bool.TryParse(configuration["DEMO_MODE"], out var enabled) && enabled;

    public async Task<DemoModeStatusDto> GetDemoStatusAsync(CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM core.institutions LIMIT 1);", conn);
        var isBootstrapped = Convert.ToBoolean(await cmd.ExecuteScalarAsync(ct));
        return new DemoModeStatusDto(IsDemoModeEnabled(), isBootstrapped);
    }

    public async Task<DemoWorkspaceInfoDto> InitOrGetWorkspaceAsync(string? existingWorkspaceCode = null, CancellationToken ct = default)
    {
        if (!IsDemoModeEnabled())
            throw new ForbiddenDomainException("DEMO_MODE_DISABLED", "Demo workspace provisioning is disabled in Production mode.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        if (!string.IsNullOrWhiteSpace(existingWorkspaceCode))
        {
            var normalized = existingWorkspaceCode.Trim().ToUpperInvariant();
            var existing = await TryLoadWorkspaceAsync(conn, normalized, ct);
            if (existing is not null)
            {
                await using var touchCmd = new NpgsqlCommand(
                    "UPDATE core.demo_workspaces SET last_accessed_at = NOW() WHERE workspace_code = @code;", conn);
                touchCmd.Parameters.AddWithValue("code", normalized);
                await touchCmd.ExecuteNonQueryAsync(ct);
                return existing;
            }
        }

        return await CreateFreshDemoWorkspaceAsync(conn, ct);
    }

    public async Task<DemoWorkspaceInfoDto> ResetWorkspaceAsync(string? existingWorkspaceCode = null, CancellationToken ct = default)
    {
        if (!IsDemoModeEnabled())
            throw new ForbiddenDomainException("DEMO_MODE_DISABLED", "Demo workspace reset is disabled in Production mode.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        return await CreateFreshDemoWorkspaceAsync(conn, ct);
    }

    public async Task<DemoSignUpResponse> SignUpInWorkspaceAsync(DemoSignUpRequest request, CancellationToken ct = default)
    {
        var roleCode = (request.RoleCode ?? string.Empty).Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(roleCode) || !RoleFeatureCatalog.Roles.Any(r => r.RoleCode == roleCode))
            throw new DomainRuleException("INVALID_ROLE", "Selected role does not exist.");

        if (string.IsNullOrWhiteSpace(request.Username) || request.Username.Trim().Length < 3)
            throw new DomainRuleException("INVALID_USERNAME", "Username must be at least 3 characters.");

        if (string.IsNullOrWhiteSpace(request.Email) || !request.Email.Contains('@'))
            throw new DomainRuleException("INVALID_EMAIL", "Valid email address is required.");

        if (string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < 10)
            throw new DomainRuleException("WEAK_SECRET", "Password must be at least 10 characters.");

        var demoMode = IsDemoModeEnabled();

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        Guid institutionId;
        Guid branchId;
        string workspaceCode;

        if (demoMode)
        {
            var ws = await InitOrGetWorkspaceAsync(request.WorkspaceCode, ct);
            institutionId = ws.InstitutionId;
            branchId = ws.BranchId;
            workspaceCode = ws.WorkspaceCode;
        }
        else
        {
            if (string.Equals(roleCode, RoleCodes.SuperAdmin, StringComparison.OrdinalIgnoreCase))
                throw new ForbiddenDomainException("SELF_SIGNUP_DISABLED", "Super Admin self sign-up is disabled in Production mode.");

            await using var instCmd = new NpgsqlCommand("""
                SELECT i.id, b.id
                  FROM core.institutions i
                  JOIN core.branches b ON b.institution_id = i.id
                 ORDER BY i.created_at ASC, b.created_at ASC
                 LIMIT 1;
                """, conn);
            await using var ir = await instCmd.ExecuteReaderAsync(ct);
            if (!await ir.ReadAsync(ct))
                throw new DomainRuleException("NOT_BOOTSTRAPPED", "Institution is not initialized yet.");
            institutionId = ir.GetGuid(0);
            branchId = ir.GetGuid(1);
            workspaceCode = "PROD";
        }

        // Enforce Super Admin per-role self_signup policy switch
        if (!await rolePolicyService.IsSelfSignupEnabledForRoleAsync(institutionId, roleCode, ct))
        {
            throw new ForbiddenDomainException("SELF_SIGNUP_DISABLED",
                $"Self sign-up for {roleCode} has been disabled by the Super Admin.");
        }

        Guid roleId;
        await using (var roleCmd = new NpgsqlCommand(
            "SELECT id FROM security.roles WHERE institution_id = @inst AND code = @code;", conn))
        {
            roleCmd.Parameters.AddWithValue("inst", institutionId);
            roleCmd.Parameters.AddWithValue("code", roleCode);
            var scalar = await roleCmd.ExecuteScalarAsync(ct);
            if (scalar is not Guid rid)
                throw new DomainRuleException("ROLE_NOT_FOUND", $"Role '{roleCode}' not found.");
            roleId = rid;
        }

        var userId = Guid.CreateVersion7();
        var uname = request.Username.Trim().ToLowerInvariant();
        var email = request.Email.Trim().ToLowerInvariant();
        var phone = string.IsNullOrWhiteSpace(request.PhoneE164) ? "+8801711000999" : request.PhoneE164.Trim();
        var nameEn = string.IsNullOrWhiteSpace(request.FullNameEn) ? uname : request.FullNameEn.Trim();
        var nameBn = string.IsNullOrWhiteSpace(request.FullNameBn) ? nameEn : request.FullNameBn.Trim();
        var pwHash = passwordHasher.HashSecret(request.Password);
        var rawTotp = totpService.GenerateBase32Secret();
        var encTotp = encryptionService.Encrypt(rawTotp);

        await using var tx = await conn.BeginTransactionAsync(ct);
        try
        {
            await using var insCmd = new NpgsqlCommand("""
                INSERT INTO security.user_accounts (
                    id, institution_id, username, email, phone_e164,
                    full_name_en, full_name_bn, password_hash,
                    is_active, two_factor_enabled, two_factor_channel, totp_secret_encrypted
                ) VALUES (
                    @id, @inst, @uname, @email, @phone,
                    @en, @bn, @pwd,
                    TRUE, TRUE, 'AuthenticatorTotp', @totp
                );
                INSERT INTO security.user_roles (user_id, role_id) VALUES (@id, @rid);
                """, conn, tx);
            insCmd.Parameters.AddWithValue("id", userId);
            insCmd.Parameters.AddWithValue("inst", institutionId);
            insCmd.Parameters.AddWithValue("uname", uname);
            insCmd.Parameters.AddWithValue("email", email);
            insCmd.Parameters.AddWithValue("phone", phone);
            insCmd.Parameters.AddWithValue("en", nameEn);
            insCmd.Parameters.AddWithValue("bn", nameBn);
            insCmd.Parameters.AddWithValue("pwd", pwHash);
            insCmd.Parameters.AddWithValue("totp", encTotp);
            insCmd.Parameters.AddWithValue("rid", roleId);
            await insCmd.ExecuteNonQueryAsync(ct);

            if (!string.Equals(roleCode, RoleCodes.SuperAdmin, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(roleCode, RoleCodes.Owner, StringComparison.OrdinalIgnoreCase))
            {
                await using var scopeCmd = new NpgsqlCommand(
                    "INSERT INTO security.user_branch_scopes (user_id, branch_id) VALUES (@id, @bid);", conn, tx);
                scopeCmd.Parameters.AddWithValue("id", userId);
                scopeCmd.Parameters.AddWithValue("bid", branchId);
                await scopeCmd.ExecuteNonQueryAsync(ct);
            }
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            throw new ConflictDomainException("USER_ALREADY_EXISTS", "This username or email is already registered in this workspace.");
        }

        await tx.CommitAsync(ct);

        var otpUri = totpService.BuildOtpAuthUri("SchoolManagementERP", email, rawTotp);
        return new DemoSignUpResponse(
            WorkspaceCode: workspaceCode,
            UserId: userId,
            Username: uname,
            RoleCode: roleCode,
            TotpSecretBase32: rawTotp,
            TotpQrDataUri: RenderQrDataUri(otpUri),
            DemoBypassCode: demoMode ? DemoBypassCode : null,
            IsDemoSimulation: demoMode);
    }

    private async Task<DemoWorkspaceInfoDto?> TryLoadWorkspaceAsync(NpgsqlConnection conn, string workspaceCode, CancellationToken ct)
    {
        Guid institutionId, branchId;
        string branchCode, instEn, instBn;

        await using (var cmd = new NpgsqlCommand("""
            SELECT w.institution_id, w.branch_id, w.branch_code, i.name_en, i.name_bn
              FROM core.demo_workspaces w
              JOIN core.institutions i ON i.id = w.institution_id
             WHERE w.workspace_code = @code;
            """, conn))
        {
            cmd.Parameters.AddWithValue("code", workspaceCode);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                return null;
            institutionId = r.GetGuid(0);
            branchId = r.GetGuid(1);
            branchCode = r.GetString(2);
            instEn = r.GetString(3);
            instBn = r.GetString(4);
        }

        var creds = new List<DemoRoleCredentialDto>();
        await using (var uCmd = new NpgsqlCommand("""
            SELECT r.code, u.username, u.totp_secret_encrypted
              FROM security.user_accounts u
              JOIN security.user_roles ur ON ur.user_id = u.id
              JOIN security.roles r ON r.id = ur.role_id
             WHERE u.institution_id = @inst
               AND u.username LIKE 'demo_%';
            """, conn))
        {
            uCmd.Parameters.AddWithValue("inst", institutionId);
            await using var ur = await uCmd.ExecuteReaderAsync(ct);
            var byRole = new Dictionary<string, (string Username, string Secret)>(StringComparer.OrdinalIgnoreCase);
            while (await ur.ReadAsync(ct))
            {
                var rc = ur.GetString(0);
                var un = ur.GetString(1);
                var sec = ur.IsDBNull(2) ? string.Empty : encryptionService.Decrypt((byte[])ur[2]);
                byRole.TryAdd(rc, (un, sec));
            }

            foreach (var meta in RoleFeatureCatalog.Roles)
            {
                if (byRole.TryGetValue(meta.RoleCode, out var info))
                {
                    creds.Add(new DemoRoleCredentialDto(
                        meta.RoleCode, meta.LabelEn, meta.LabelBn,
                        info.Username, DemoPasswordDefault, DemoBypassCode, info.Secret));
                }
            }
        }

        return new DemoWorkspaceInfoDto(workspaceCode, institutionId, branchId, branchCode, instEn, instBn, creds);
    }

    private async Task<DemoWorkspaceInfoDto> CreateFreshDemoWorkspaceAsync(NpgsqlConnection conn, CancellationToken ct)
    {
        var workspaceCode = GenerateWorkspaceCode();
        var wsLower = workspaceCode.ToLowerInvariant();
        var branchCode = GenerateBranchCode();
        var institutionId = Guid.CreateVersion7();
        var wingId = Guid.CreateVersion7();
        var branchId = Guid.CreateVersion7();
        var nodeId = Guid.CreateVersion7();

        const string instEn = "Dhaka Model Academy (Live Demo)";
        const string instBn = "ঢাকা মডেল একাডেমি (লাইভ ডেমো)";

        await using var tx = await conn.BeginTransactionAsync(ct);

        await using (var coreCmd = new NpgsqlCommand("""
            INSERT INTO core.institutions (id, name_en, name_bn, eiin, topology_mode, currency_code, timezone_id, origin_node_id, quiet_hours_rule)
            VALUES (@inst, @en, @bn, '108950', 'Hybrid', 'BDT', 'Asia/Dhaka', @node, '22:00-07:00 Asia/Dhaka');

            INSERT INTO core.academic_wings (id, institution_id, code, name_en, name_bn, roll_assignment_mode, origin_node_id)
            VALUES (@wing, @inst, 'MAIN', 'Main Academic Wing', 'মূল একাডেমিক শাখা', 'MeritReshuffle', @node);

            INSERT INTO core.branches (id, institution_id, branch_code, name_en, name_bn, is_active, origin_node_id)
            VALUES (@branch, @inst, @bcode, 'Main Campus', 'প্রধান ক্যাম্পাস', TRUE, @node);

            INSERT INTO core.demo_workspaces (id, workspace_code, institution_id, branch_id, branch_code)
            VALUES (@wsId, @wsCode, @inst, @branch, @bcode);

            INSERT INTO finance.number_counters (branch_code, last_serial)
            VALUES (@bcode, 0), ('ONLN', 0)
            ON CONFLICT (branch_code) DO NOTHING;

            INSERT INTO finance.accounts (id, institution_id, code, name_en, name_bn, account_type)
            VALUES
                (gen_random_uuid(), @inst, '1010', 'Cash in Hand & Bank', 'নগদ ও ব্যাংক', 'Asset'),
                (gen_random_uuid(), @inst, '1100', 'Student Fee Receivable', 'প্রাপ্য শিক্ষার্থী ফি', 'Asset'),
                (gen_random_uuid(), @inst, '4010', 'Tuition Fee Income', 'টিউশন ফি আয়', 'Income'),
                (gen_random_uuid(), @inst, '4100', 'Admission & Other Income', 'ভর্তি ও অন্যান্য আয়', 'Income'),
                (gen_random_uuid(), @inst, '5010', 'General Operating Expense', 'সাধারণ পরিচালনা ব্যয়', 'Expense'),
                (gen_random_uuid(), @inst, '5100', 'Payroll & Staff Expense', 'বেতন ও কর্মচারী ব্যয়', 'Expense')
            ON CONFLICT (institution_id, code) DO NOTHING;
            """, conn, tx))
        {
            coreCmd.Parameters.AddWithValue("inst", institutionId);
            coreCmd.Parameters.AddWithValue("en", instEn);
            coreCmd.Parameters.AddWithValue("bn", instBn);
            coreCmd.Parameters.AddWithValue("node", nodeId);
            coreCmd.Parameters.AddWithValue("wing", wingId);
            coreCmd.Parameters.AddWithValue("branch", branchId);
            coreCmd.Parameters.AddWithValue("bcode", branchCode);
            coreCmd.Parameters.AddWithValue("wsId", Guid.CreateVersion7());
            coreCmd.Parameters.AddWithValue("wsCode", workspaceCode);
            await coreCmd.ExecuteNonQueryAsync(ct);
        }

        // Seed all 10 roles + AUDITOR
        var roleIds = await SeedAllRolesAsync(conn, tx, institutionId, ct);

        // Seed 10 demo user accounts (1 per role)
        var creds = new List<DemoRoleCredentialDto>();
        var pwHash = passwordHasher.HashSecret(DemoPasswordDefault);
        Guid teacherUserId = Guid.Empty;
        Guid guardianUserId = Guid.Empty;

        foreach (var meta in RoleFeatureCatalog.Roles)
        {
            var shortPrefix = meta.RoleCode.ToLowerInvariant().Replace("_", "");
            var uname = $"demo_{shortPrefix}_{wsLower}";
            var email = $"{uname}@demo.school.edu.bd";
            var userId = Guid.CreateVersion7();
            var rawSecret = totpService.GenerateBase32Secret();
            var encSecret = encryptionService.Encrypt(rawSecret);

            if (meta.RoleCode == RoleCodes.Teacher) teacherUserId = userId;
            if (meta.RoleCode == RoleCodes.Guardian) guardianUserId = userId;

            await using var uCmd = new NpgsqlCommand("""
                INSERT INTO security.user_accounts (
                    id, institution_id, username, email, phone_e164,
                    full_name_en, full_name_bn, password_hash, vault_passphrase_hash,
                    is_active, two_factor_enabled, two_factor_channel, totp_secret_encrypted
                ) VALUES (
                    @id, @inst, @uname, @email, '+8801711000100',
                    @en, @bn, @pwd, @vhash,
                    TRUE, TRUE, 'AuthenticatorTotp', @totp
                );
                INSERT INTO security.user_roles (user_id, role_id) VALUES (@id, @rid);
                """, conn, tx);
            uCmd.Parameters.AddWithValue("id", userId);
            uCmd.Parameters.AddWithValue("inst", institutionId);
            uCmd.Parameters.AddWithValue("uname", uname);
            uCmd.Parameters.AddWithValue("email", email);
            uCmd.Parameters.AddWithValue("en", $"{meta.LabelEn} (Demo)");
            uCmd.Parameters.AddWithValue("bn", $"{meta.LabelBn} (ডেমো)");
            uCmd.Parameters.AddWithValue("pwd", pwHash);
            uCmd.Parameters.AddWithValue("vhash", meta.RoleCode == RoleCodes.SuperAdmin ? pwHash : (object)DBNull.Value);
            uCmd.Parameters.AddWithValue("totp", encSecret);
            uCmd.Parameters.AddWithValue("rid", roleIds[meta.RoleCode]);
            await uCmd.ExecuteNonQueryAsync(ct);

            if (meta.RoleCode != RoleCodes.SuperAdmin && meta.RoleCode != RoleCodes.Owner)
            {
                await using var bScope = new NpgsqlCommand(
                    "INSERT INTO security.user_branch_scopes (user_id, branch_id) VALUES (@id, @bid);", conn, tx);
                bScope.Parameters.AddWithValue("id", userId);
                bScope.Parameters.AddWithValue("bid", branchId);
                await bScope.ExecuteNonQueryAsync(ct);
            }

            creds.Add(new DemoRoleCredentialDto(
                meta.RoleCode, meta.LabelEn, meta.LabelBn,
                uname, DemoPasswordDefault, DemoBypassCode, rawSecret));
        }

        await SeedRealisticDemoSchoolDataAsync(
            conn, tx, institutionId, branchId, wingId, nodeId, branchCode, teacherUserId, guardianUserId, ct);

        await tx.CommitAsync(ct);
        return new DemoWorkspaceInfoDto(workspaceCode, institutionId, branchId, branchCode, instEn, instBn, creds);
    }

    private static async Task<Dictionary<string, Guid>> SeedAllRolesAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, Guid institutionId, CancellationToken ct)
    {
        var roleDefs = new Dictionary<string, (string En, string Bn, string[] Perms)>
        {
            [RoleCodes.SuperAdmin] = ("Super Admin", "সুপার অ্যাডমিন",
            [
                PermissionCodes.SuperAdminTopologyManage, PermissionCodes.SuperAdminFeaturesManage,
                PermissionCodes.SuperAdminIntegrationsManage, PermissionCodes.SecurityVaultUnlock,
                PermissionCodes.SecurityUsersManage2Fa, PermissionCodes.SecurityUsersDisableLocal,
                PermissionCodes.BranchesCreateAndCode, PermissionCodes.AcademicsStructureManage,
                PermissionCodes.AdmissionManage, PermissionCodes.StudentsLifecycleManage,
                PermissionCodes.AttendanceMark, PermissionCodes.AttendanceApproveCorrection,
                PermissionCodes.AttendanceStaffManage, PermissionCodes.ExamsManage,
                PermissionCodes.ExamsVerify, PermissionCodes.ExamsApprovePublish,
                PermissionCodes.TimetableManage, PermissionCodes.FinanceLedgerPost,
                PermissionCodes.FinanceCashClose, PermissionCodes.FinanceApproveReversal,
                PermissionCodes.FinanceFormsManage, PermissionCodes.FinanceArchiveView,
                PermissionCodes.HrManage, PermissionCodes.PayrollManage,
                PermissionCodes.PayrollApproveBulk, PermissionCodes.HrPinReset,
                PermissionCodes.AdminSettingsManage, PermissionCodes.AdminUsersManage,
                PermissionCodes.TransportManage, PermissionCodes.SyncManage,
                PermissionCodes.SyncConflictsResolve, PermissionCodes.CommsNoticesManage,
                PermissionCodes.CommsNotificationsSend, PermissionCodes.PortalAccess,
                PermissionCodes.ChatbotUse, PermissionCodes.ReportsView,
                PermissionCodes.ReportsExport, PermissionCodes.OpsView,
                PermissionCodes.OpsManage, PermissionCodes.HelpRead
            ]),
            [RoleCodes.Owner] = ("Owner", "প্রতিষ্ঠাতা / মালিক",
            [
                PermissionCodes.SecurityVaultUnlock, PermissionCodes.SecurityUsersDisableLocal,
                PermissionCodes.BranchesCreateAndCode, PermissionCodes.AcademicsStructureManage,
                PermissionCodes.AdmissionManage, PermissionCodes.StudentsLifecycleManage,
                PermissionCodes.AttendanceMark, PermissionCodes.AttendanceApproveCorrection,
                PermissionCodes.AttendanceStaffManage, PermissionCodes.ExamsManage,
                PermissionCodes.ExamsVerify, PermissionCodes.ExamsApprovePublish,
                PermissionCodes.TimetableManage, PermissionCodes.FinanceLedgerPost,
                PermissionCodes.FinanceCashClose, PermissionCodes.FinanceApproveReversal,
                PermissionCodes.FinanceArchiveView, PermissionCodes.HrManage,
                PermissionCodes.PayrollManage, PermissionCodes.PayrollApproveBulk,
                PermissionCodes.HrPinReset, PermissionCodes.AdminSettingsManage,
                PermissionCodes.AdminUsersManage, PermissionCodes.TransportManage,
                PermissionCodes.SyncManage, PermissionCodes.SyncConflictsResolve,
                PermissionCodes.CommsNoticesManage, PermissionCodes.CommsNotificationsSend,
                PermissionCodes.PortalAccess, PermissionCodes.ChatbotUse,
                PermissionCodes.ReportsView, PermissionCodes.ReportsExport,
                PermissionCodes.OpsView, PermissionCodes.OpsManage, PermissionCodes.HelpRead
            ]),
            [RoleCodes.InstitutionAdmin] = ("Institution Admin", "প্রতিষ্ঠান অ্যাডমিন",
            [
                PermissionCodes.SecurityUsersDisableLocal, PermissionCodes.AcademicsStructureManage,
                PermissionCodes.AdmissionManage, PermissionCodes.StudentsLifecycleManage,
                PermissionCodes.AttendanceMark, PermissionCodes.AttendanceApproveCorrection,
                PermissionCodes.AttendanceStaffManage, PermissionCodes.ExamsManage,
                PermissionCodes.ExamsVerify, PermissionCodes.ExamsApprovePublish,
                PermissionCodes.TimetableManage, PermissionCodes.FinanceLedgerPost,
                PermissionCodes.FinanceCashClose, PermissionCodes.FinanceApproveReversal,
                PermissionCodes.FinanceFormsManage, PermissionCodes.FinanceArchiveView,
                PermissionCodes.HrManage, PermissionCodes.PayrollManage,
                PermissionCodes.PayrollApproveBulk, PermissionCodes.HrPinReset,
                PermissionCodes.AdminSettingsManage, PermissionCodes.AdminUsersManage,
                PermissionCodes.TransportManage, PermissionCodes.SyncManage,
                PermissionCodes.SyncConflictsResolve, PermissionCodes.CommsNoticesManage,
                PermissionCodes.CommsNotificationsSend, PermissionCodes.PortalAccess,
                PermissionCodes.ChatbotUse, PermissionCodes.ReportsView,
                PermissionCodes.ReportsExport, PermissionCodes.OpsView,
                PermissionCodes.OpsManage, PermissionCodes.HelpRead
            ]),
            [RoleCodes.BranchAdmin] = ("Branch Admin", "শাখা অ্যাডমিন",
            [
                PermissionCodes.SecurityUsersDisableLocal, PermissionCodes.AcademicsStructureManage,
                PermissionCodes.AdmissionManage, PermissionCodes.StudentsLifecycleManage,
                PermissionCodes.AttendanceMark, PermissionCodes.AttendanceApproveCorrection,
                PermissionCodes.AttendanceStaffManage, PermissionCodes.ExamsManage,
                PermissionCodes.ExamsVerify, PermissionCodes.TimetableManage,
                PermissionCodes.FinanceLedgerPost, PermissionCodes.FinanceCashClose,
                PermissionCodes.FinanceApproveReversal, PermissionCodes.HrManage,
                PermissionCodes.PayrollManage, PermissionCodes.PayrollApproveBulk,
                PermissionCodes.HrPinReset, PermissionCodes.AdminSettingsManage,
                PermissionCodes.AdminUsersManage, PermissionCodes.TransportManage,
                PermissionCodes.SyncManage, PermissionCodes.SyncConflictsResolve,
                PermissionCodes.CommsNoticesManage, PermissionCodes.CommsNotificationsSend,
                PermissionCodes.PortalAccess, PermissionCodes.ChatbotUse,
                PermissionCodes.ReportsView, PermissionCodes.ReportsExport,
                PermissionCodes.OpsView, PermissionCodes.HelpRead
            ]),
            [RoleCodes.Teacher] = ("Teacher", "শিক্ষক",
            [
                PermissionCodes.AttendanceMark, PermissionCodes.ExamsManage, PermissionCodes.TimetableManage,
                PermissionCodes.PortalAccess, PermissionCodes.ChatbotUse, PermissionCodes.HelpRead
            ]),
            [RoleCodes.Accountant] = ("Accountant", "হিসাবরক্ষক",
            [
                PermissionCodes.FinanceLedgerPost, PermissionCodes.FinanceCashClose,
                PermissionCodes.FinanceFormsManage, PermissionCodes.FinanceArchiveView,
                PermissionCodes.ReportsView, PermissionCodes.ReportsExport,
                PermissionCodes.PortalAccess, PermissionCodes.ChatbotUse, PermissionCodes.HelpRead
            ]),
            [RoleCodes.HrManager] = ("HR Manager", "এইচআর ম্যানেজার",
            [
                PermissionCodes.HrManage, PermissionCodes.PayrollManage,
                PermissionCodes.HrPinReset, PermissionCodes.AttendanceStaffManage,
                PermissionCodes.ReportsView, PermissionCodes.PortalAccess,
                PermissionCodes.ChatbotUse, PermissionCodes.HelpRead
            ]),
            [RoleCodes.Student] = ("Student", "শিক্ষার্থী",
            [PermissionCodes.PortalAccess, PermissionCodes.ChatbotUse, PermissionCodes.HelpRead]),
            [RoleCodes.Guardian] = ("Guardian", "অভিভাবক",
            [PermissionCodes.PortalAccess, PermissionCodes.ChatbotUse, PermissionCodes.HelpRead]),
            [RoleCodes.Staff] = ("Staff", "কর্মচারী",
            [PermissionCodes.TransportManage, PermissionCodes.PortalAccess, PermissionCodes.ChatbotUse, PermissionCodes.HelpRead]),
            [RoleCodes.Auditor] = ("Auditor", "নিরীক্ষক",
            [
                PermissionCodes.ReportsView, PermissionCodes.ReportsExport,
                PermissionCodes.FinanceArchiveView, PermissionCodes.OpsView,
                PermissionCodes.PortalAccess, PermissionCodes.ChatbotUse, PermissionCodes.HelpRead
            ])
        };

        var result = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        foreach (var (code, info) in roleDefs)
        {
            var rid = Guid.CreateVersion7();
            await using (var cmd = new NpgsqlCommand("""
                INSERT INTO security.roles (id, institution_id, code, name_en, name_bn, is_system_role)
                VALUES (@id, @inst, @code, @en, @bn, TRUE);
                """, conn, tx))
            {
                cmd.Parameters.AddWithValue("id", rid);
                cmd.Parameters.AddWithValue("inst", institutionId);
                cmd.Parameters.AddWithValue("code", code);
                cmd.Parameters.AddWithValue("en", info.En);
                cmd.Parameters.AddWithValue("bn", info.Bn);
                await cmd.ExecuteNonQueryAsync(ct);
            }

            foreach (var perm in info.Perms)
            {
                await using var pCmd = new NpgsqlCommand(
                    "INSERT INTO security.role_permissions (role_id, permission_code) VALUES (@rid, @p) ON CONFLICT DO NOTHING;", conn, tx);
                pCmd.Parameters.AddWithValue("rid", rid);
                pCmd.Parameters.AddWithValue("p", perm);
                await pCmd.ExecuteNonQueryAsync(ct);
            }

            result[code] = rid;
        }

        return result;
    }

    private static async Task SeedRealisticDemoSchoolDataAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        Guid institutionId,
        Guid branchId,
        Guid wingId,
        Guid nodeId,
        string branchCode,
        Guid teacherUserId,
        Guid guardianUserId,
        CancellationToken ct)
    {
        var sessionId = Guid.CreateVersion7();
        var class9Id = Guid.CreateVersion7();
        var class10Id = Guid.CreateVersion7();
        var shiftId = Guid.CreateVersion7();
        var secAId = Guid.CreateVersion7();
        var secBId = Guid.CreateVersion7();
        var groupId = Guid.CreateVersion7();
        var attSessionId = Guid.CreateVersion7();
        var scaleId = Guid.CreateVersion7();
        var midTermId = Guid.CreateVersion7();
        var finalTermId = Guid.CreateVersion7();

        var subIds = new[] { Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7() };
        var periodIds = new[] { Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7() };
        var roomAId = Guid.CreateVersion7();
        var roomBId = Guid.CreateVersion7();
        var empPersonId = Guid.CreateVersion7();
        var empId = Guid.CreateVersion7();

        await using (var cmd = new NpgsqlCommand("""
            INSERT INTO people.persons (id, institution_id, name_en, name_bn, date_of_birth, gender, blood_group, address_en, address_bn, phone_e164)
            VALUES (@epId, @inst, 'Karim Uddin', 'করিম উদ্দিন', '1986-05-10', 'Male', 'O+', 'Dhaka', 'ঢাকা', '+8801711900001');

            INSERT INTO people.employees (id, institution_id, branch_id, person_id, employee_code, employment_category, department_name, designation_name, user_account_id, status)
            VALUES (@empId, @inst, @branch, @epId, 'EMP-001', 'Permanent', 'Science', 'Senior Teacher', @tch, 'Active');

            INSERT INTO academics.academic_sessions (id, institution_id, wing_id, code, name_en, name_bn, start_date, end_date, is_active, is_closed)
            VALUES (@sess, @inst, @wing, '2026', 'Academic Year 2026', 'শিক্ষাবর্ষ ২০২৬', '2026-01-01', '2026-12-31', TRUE, FALSE);

            INSERT INTO academics.academic_classes (id, institution_id, code, name_en, name_bn, sort_order)
            VALUES
                (@cls9, @inst, 'CLS09', 'Class 9', 'নবম শ্রেণি', 9),
                (@cls10, @inst, 'CLS10', 'Class 10', 'দশম শ্রেণি', 10);

            INSERT INTO academics.shifts (id, institution_id, branch_id, code, name_en, name_bn, start_time, end_time)
            VALUES (@shift, @inst, @branch, 'MORN', 'Morning Shift', 'প্রভাতি শাখা', '08:00', '13:00');

            INSERT INTO academics.sections (id, institution_id, branch_id, wing_id, academic_session_id, class_id, shift_id, name, capacity)
            VALUES
                (@secA, @inst, @branch, @wing, @sess, @cls9, @shift, 'Section A', 40),
                (@secB, @inst, @branch, @wing, @sess, @cls10, @shift, 'Section B', 40);

            INSERT INTO academics.subject_groups (id, institution_id, code, name_en, name_bn)
            VALUES (@grp, @inst, 'SCI', 'Science', 'বিজ্ঞান');

            INSERT INTO academics.subjects (id, institution_id, code, name_en, name_bn, paper_type, evaluation_mode)
            VALUES
                (@sub0, @inst, 'BAN101', 'Bangla', 'বাংলা', 'SinglePaper', 'NumericMarks'),
                (@sub1, @inst, 'ENG101', 'English', 'ইংরেজি', 'SinglePaper', 'NumericMarks'),
                (@sub2, @inst, 'MAT101', 'Mathematics', 'গণিত', 'SinglePaper', 'NumericMarks'),
                (@sub3, @inst, 'PHY101', 'Physics', 'পদার্থবিজ্ঞান', 'SinglePaper', 'NumericMarks');

            INSERT INTO academics.shift_periods (id, institution_id, shift_id, period_number, label_en, start_time, end_time, is_break)
            VALUES
                (@p0, @inst, @shift, 1, '1st Period', '08:00'::time, '08:45'::time, FALSE),
                (@p1, @inst, @shift, 2, '2nd Period', '08:50'::time, '09:35'::time, FALSE),
                (@p2, @inst, @shift, 3, '3rd Period', '09:40'::time, '10:25'::time, FALSE);

            INSERT INTO academics.classrooms (id, institution_id, branch_id, building_name, room_code, room_type, capacity, is_active)
            VALUES
                (@rA, @inst, @branch, 'Main Building', 'R-101', 'Classroom', 45, TRUE),
                (@rB, @inst, @branch, 'Main Building', 'R-102', 'Classroom', 45, TRUE);

            INSERT INTO academics.timetable_slots (id, institution_id, branch_id, academic_session_id, day_of_week, period_id, section_id, subject_id, teacher_employee_id, room_id)
            VALUES
                (gen_random_uuid(), @inst, @branch, @sess, 0, @p0, @secA, @sub0, @empId, @rA),
                (gen_random_uuid(), @inst, @branch, @sess, 0, @p1, @secA, @sub2, @empId, @rA),
                (gen_random_uuid(), @inst, @branch, @sess, 1, @p0, @secA, @sub1, @empId, @rA),
                (gen_random_uuid(), @inst, @branch, @sess, 2, @p2, @secA, @sub3, @empId, @rA),
                (gen_random_uuid(), @inst, @branch, @sess, 0, @p2, @secB, @sub2, @empId, @rB);

            INSERT INTO attendance.student_attendance_sessions (id, institution_id, branch_id, academic_session_id, section_id, attendance_date, mode, taken_by_user_id, origin_node_id)
            VALUES (@attSess, @inst, @branch, @sess, @secA, CURRENT_DATE, 'Daily', @tch, @node);

            INSERT INTO exams.grading_scales (id, institution_id, wing_id, name_en, name_bn, max_gpa, fourth_subject_bonus_threshold, is_active)
            VALUES (@scale, @inst, @wing, 'NCTB GPA 5.0', 'এনসিটিবি জিপিএ ৫.০', 5.00, 2.00, TRUE);

            INSERT INTO exams.grading_scale_bands (id, grading_scale_id, letter_grade, grade_point, min_percentage, max_percentage, is_failing)
            VALUES
                (gen_random_uuid(), @scale, 'A+', 5.00, 80.00, 100.00, FALSE),
                (gen_random_uuid(), @scale, 'A', 4.00, 70.00, 79.99, FALSE),
                (gen_random_uuid(), @scale, 'A-', 3.50, 60.00, 69.99, FALSE),
                (gen_random_uuid(), @scale, 'B', 3.00, 50.00, 59.99, FALSE),
                (gen_random_uuid(), @scale, 'F', 0.00, 0.00, 49.99, TRUE);

            INSERT INTO exams.exam_terms (id, institution_id, branch_id, wing_id, academic_session_id, class_id, code, name_en, name_bn, status, published_at)
            VALUES
                (@mid, @inst, @branch, @wing, @sess, @cls9, 'MID-2026', 'Mid-Term Exam 2026', 'অর্ধ-বার্ষিক পরীক্ষা ২০২৬', 'Published', NOW() - INTERVAL '45 days'),
                (@fin, @inst, @branch, @wing, @sess, @cls9, 'FIN-2026', 'Final Assessment 2026', 'বার্ষিক মূল্যায়ন ২০২৬', 'Published', NOW() - INTERVAL '3 days');

            INSERT INTO exams.exam_subject_configs (id, exam_term_id, subject_id)
            VALUES
                (gen_random_uuid(), @mid, @sub0),
                (gen_random_uuid(), @mid, @sub1),
                (gen_random_uuid(), @mid, @sub2),
                (gen_random_uuid(), @mid, @sub3),
                (gen_random_uuid(), @fin, @sub0),
                (gen_random_uuid(), @fin, @sub1),
                (gen_random_uuid(), @fin, @sub2),
                (gen_random_uuid(), @fin, @sub3);

            INSERT INTO exams.exam_routine_entries (id, exam_term_id, subject_id, exam_date, start_time, end_time, room_label)
            VALUES
                (gen_random_uuid(), @fin, @sub0, CURRENT_DATE + INTERVAL '14 days', '10:00'::time, '13:00'::time, 'HALL-1'),
                (gen_random_uuid(), @fin, @sub2, CURRENT_DATE + INTERVAL '16 days', '10:00'::time, '13:00'::time, 'HALL-1');
            """, conn, tx))
        {
            cmd.Parameters.AddWithValue("epId", empPersonId);
            cmd.Parameters.AddWithValue("empId", empId);
            cmd.Parameters.AddWithValue("sess", sessionId);
            cmd.Parameters.AddWithValue("inst", institutionId);
            cmd.Parameters.AddWithValue("wing", wingId);
            cmd.Parameters.AddWithValue("cls9", class9Id);
            cmd.Parameters.AddWithValue("cls10", class10Id);
            cmd.Parameters.AddWithValue("shift", shiftId);
            cmd.Parameters.AddWithValue("branch", branchId);
            cmd.Parameters.AddWithValue("secA", secAId);
            cmd.Parameters.AddWithValue("secB", secBId);
            cmd.Parameters.AddWithValue("grp", groupId);
            cmd.Parameters.AddWithValue("sub0", subIds[0]);
            cmd.Parameters.AddWithValue("sub1", subIds[1]);
            cmd.Parameters.AddWithValue("sub2", subIds[2]);
            cmd.Parameters.AddWithValue("sub3", subIds[3]);
            cmd.Parameters.AddWithValue("p0", periodIds[0]);
            cmd.Parameters.AddWithValue("p1", periodIds[1]);
            cmd.Parameters.AddWithValue("p2", periodIds[2]);
            cmd.Parameters.AddWithValue("rA", roomAId);
            cmd.Parameters.AddWithValue("rB", roomBId);
            cmd.Parameters.AddWithValue("tch", teacherUserId);
            cmd.Parameters.AddWithValue("attSess", attSessionId);
            cmd.Parameters.AddWithValue("node", nodeId);
            cmd.Parameters.AddWithValue("scale", scaleId);
            cmd.Parameters.AddWithValue("mid", midTermId);
            cmd.Parameters.AddWithValue("fin", finalTermId);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        // Seed 6 sample students (first student linked with rich results + due fees for Parent/Student demo)
        (string NameEn, string NameBn, string Gender, string Blood, string Phone, decimal Paid)[] students =
        [
            ("Nadia Rahman", "নাদিয়া রহমান", "Female", "A+", "+8801711100001", 4500m),
            ("Tanvir Ahmed", "তানভীর আহমেদ", "Male", "B+", "+8801711100002", 4500m),
            ("Farhana Akter", "ফারহানা আক্তার", "Female", "O+", "+8801711100003", 4500m),
            ("Rafiqul Islam", "রফিকুল ইসলাম", "Male", "AB+", "+8801711100004", 4500m),
            ("Samira Chowdhury", "সামিরা চৌধুরী", "Female", "A+", "+8801711100005", 3000m),
            ("Mahmudul Hasan", "মাহমুদুল হাসান", "Male", "O+", "+8801711100006", 3000m),
        ];

        for (var i = 0; i < students.Length; i++)
        {
            var s = students[i];
            var personId = Guid.CreateVersion7();
            var studentId = Guid.CreateVersion7();
            var enrollmentId = Guid.CreateVersion7();
            var secId = i < 3 ? secAId : secBId;
            var clsId = i < 3 ? class9Id : class10Id;
            var attStatus = i == 5 ? "Late" : "Present";
            var feeStatus = s.Paid >= 4500m ? "PAID" : "PARTIALLY_PAID";

            await using var sCmd = new NpgsqlCommand("""
                INSERT INTO people.persons (id, institution_id, name_en, name_bn, date_of_birth, gender, blood_group, address_en, address_bn, phone_e164)
                VALUES (@pid, @inst, @nen, @nbn, '2011-04-15', @gen, @bg, 'Dhaka', 'ঢাকা', @phone);

                INSERT INTO people.students (id, institution_id, branch_id, wing_id, person_id, student_code, status, origin_node_id)
                VALUES (@sid, @inst, @branch, @wing, @pid, @scode, 'Active', @node);

                INSERT INTO academics.enrollments (id, institution_id, branch_id, wing_id, student_id, academic_session_id, class_id, section_id, subject_group_id, roll_number, status, origin_node_id)
                VALUES (@eid, @inst, @branch, @wing, @sid, @sess, @cls, @sec, @grp, @roll, 'Active', @node);

                INSERT INTO attendance.student_attendance_records (id, session_id, institution_id, branch_id, student_id, status, original_status)
                VALUES (gen_random_uuid(), @attSess, @inst, @branch, @sid, @attStatus, @attStatus);

                INSERT INTO finance.student_fee_schedules (id, institution_id, branch_id, enrollment_id, cohort_code, fee_type, billing_year_month, net_amount, paid_amount, status)
                VALUES (gen_random_uuid(), @inst, @branch, @eid, 'COH-2026', 'MONTHLY_TUITION', '2026-03', 4500.00, @paid, @feeStatus);
                """, conn, tx);
            sCmd.Parameters.AddWithValue("pid", personId);
            sCmd.Parameters.AddWithValue("inst", institutionId);
            sCmd.Parameters.AddWithValue("nen", s.NameEn);
            sCmd.Parameters.AddWithValue("nbn", s.NameBn);
            sCmd.Parameters.AddWithValue("gen", s.Gender);
            sCmd.Parameters.AddWithValue("bg", s.Blood);
            sCmd.Parameters.AddWithValue("phone", s.Phone);
            sCmd.Parameters.AddWithValue("sid", studentId);
            sCmd.Parameters.AddWithValue("branch", branchId);
            sCmd.Parameters.AddWithValue("wing", wingId);
            sCmd.Parameters.AddWithValue("scode", $"{branchCode}-2026-{i + 1:000}");
            sCmd.Parameters.AddWithValue("node", nodeId);
            sCmd.Parameters.AddWithValue("eid", enrollmentId);
            sCmd.Parameters.AddWithValue("sess", sessionId);
            sCmd.Parameters.AddWithValue("cls", clsId);
            sCmd.Parameters.AddWithValue("sec", secId);
            sCmd.Parameters.AddWithValue("grp", groupId);
            sCmd.Parameters.AddWithValue("roll", i + 1);
            sCmd.Parameters.AddWithValue("attSess", attSessionId);
            sCmd.Parameters.AddWithValue("attStatus", attStatus);
            sCmd.Parameters.AddWithValue("paid", s.Paid);
            sCmd.Parameters.AddWithValue("feeStatus", feeStatus);
            await sCmd.ExecuteNonQueryAsync(ct);

            if (i == 0)
            {
                // Add an UNPAID tuition fee + UNPAID exam fee + Mid-Term & Final marks for first student
                await using var extraCmd = new NpgsqlCommand("""
                    INSERT INTO finance.student_fee_schedules (id, institution_id, branch_id, enrollment_id, cohort_code, fee_type, billing_year_month, net_amount, paid_amount, status)
                    VALUES
                        (gen_random_uuid(), @inst, @branch, @eid, 'COH-2026', 'MONTHLY_TUITION', '2026-04', 4500.00, 0.00, 'BILLED'),
                        (gen_random_uuid(), @inst, @branch, @eid, 'COH-2026', 'BOARD_EXAM', '2026-04', 1500.00, 0.00, 'BILLED');

                    INSERT INTO exams.student_marks (id, exam_term_id, institution_id, branch_id, student_id, subject_id, is_absent, cq_obtained, mcq_obtained, practical_obtained, entered_by_user_id)
                    VALUES
                        (gen_random_uuid(), @mid, @inst, @branch, @sid, @sub0, FALSE, 54, 20, 0, @tch),
                        (gen_random_uuid(), @mid, @inst, @branch, @sid, @sub1, FALSE, 58, 20, 0, @tch),
                        (gen_random_uuid(), @mid, @inst, @branch, @sid, @sub2, FALSE, 60, 21, 0, @tch),
                        (gen_random_uuid(), @mid, @inst, @branch, @sid, @sub3, FALSE, 52, 20, 0, @tch),
                        (gen_random_uuid(), @fin, @inst, @branch, @sid, @sub0, FALSE, 62, 22, 0, @tch),
                        (gen_random_uuid(), @fin, @inst, @branch, @sid, @sub1, FALSE, 64, 22, 0, @tch),
                        (gen_random_uuid(), @fin, @inst, @branch, @sid, @sub2, FALSE, 66, 25, 0, @tch),
                        (gen_random_uuid(), @fin, @inst, @branch, @sid, @sub3, FALSE, 60, 22, 0, @tch);

                    INSERT INTO exams.published_results (id, exam_term_id, student_id, total_obtained, total_max, gpa, letter_grade, passed, failed_subjects_count, merit_position, result_json, published_at)
                    VALUES
                        (gen_random_uuid(), @mid, @sid, 305.00, 400.00, 4.25, 'A', TRUE, 0, 4, '{}'::jsonb, NOW() - INTERVAL '45 days'),
                        (gen_random_uuid(), @fin, @sid, 343.00, 400.00, 5.00, 'A+', TRUE, 0, 1, '{}'::jsonb, NOW() - INTERVAL '3 days');
                    """, conn, tx);
                extraCmd.Parameters.AddWithValue("inst", institutionId);
                extraCmd.Parameters.AddWithValue("branch", branchId);
                extraCmd.Parameters.AddWithValue("eid", enrollmentId);
                extraCmd.Parameters.AddWithValue("sid", studentId);
                extraCmd.Parameters.AddWithValue("mid", midTermId);
                extraCmd.Parameters.AddWithValue("fin", finalTermId);
                extraCmd.Parameters.AddWithValue("sub0", subIds[0]);
                extraCmd.Parameters.AddWithValue("sub1", subIds[1]);
                extraCmd.Parameters.AddWithValue("sub2", subIds[2]);
                extraCmd.Parameters.AddWithValue("sub3", subIds[3]);
                extraCmd.Parameters.AddWithValue("tch", teacherUserId);
                await extraCmd.ExecuteNonQueryAsync(ct);
            }
        }

        // Seed balanced opening accounting journal + notices + HR + transport
        var je1 = Guid.CreateVersion7();
        var je2 = Guid.CreateVersion7();
        var vehicleId = Guid.CreateVersion7();
        var driverId = Guid.CreateVersion7();
        var routeId = Guid.CreateVersion7();

        await using (var miscCmd = new NpgsqlCommand("""
            INSERT INTO finance.journal_entries (id, institution_id, branch_id, reference_code, reference_serial, source_type, source_id, business_date, status, origin_node_id)
            VALUES
                (@je1, @inst, @branch, @bcode, 1, 'FEE_COLLECTION', @je1, CURRENT_DATE, 'POSTED', @node),
                (@je2, @inst, @branch, @bcode, 2, 'EXPENSE_VOUCHER', @je2, CURRENT_DATE, 'POSTED', @node);

            INSERT INTO finance.journal_lines (id, journal_entry_id, institution_id, branch_id, account_id, debit, credit)
            SELECT gen_random_uuid(), @je1, @inst, @branch, id,
                   CASE WHEN code = '1010' THEN 24000.00 ELSE 0.00 END,
                   CASE WHEN code = '4010' THEN 24000.00 ELSE 0.00 END
              FROM finance.accounts WHERE institution_id = @inst AND code IN ('1010', '4010');

            INSERT INTO finance.journal_lines (id, journal_entry_id, institution_id, branch_id, account_id, debit, credit)
            SELECT gen_random_uuid(), @je2, @inst, @branch, id,
                   CASE WHEN code = '5010' THEN 10000.00 ELSE 0.00 END,
                   CASE WHEN code = '1010' THEN 10000.00 ELSE 0.00 END
              FROM finance.accounts WHERE institution_id = @inst AND code IN ('5010', '1010');

            INSERT INTO hr.leave_types (id, institution_id, code, name_en, name_bn, annual_quota_days)
            VALUES (gen_random_uuid(), @inst, 'CASUAL', 'Casual Leave', 'নৈমিত্তিক ছুটি', 14);

            INSERT INTO transport.vehicles (id, institution_id, branch_id, registration_no, vehicle_type, seat_capacity, fitness_expiry, status)
            VALUES (@vehId, @inst, @branch, 'DHK-METRO-11-4022', 'Bus', 40, CURRENT_DATE + INTERVAL '365 days', 'Active');

            INSERT INTO transport.drivers (id, institution_id, branch_id, full_name_en, full_name_bn, phone_e164, license_no, license_expiry, status)
            VALUES (@drvId, @inst, @branch, 'Kamal Mia', 'কামাল মিয়া', '+8801711800001', 'DL-DHK-9901', CURRENT_DATE + INTERVAL '365 days', 'Active');

            INSERT INTO transport.routes (id, institution_id, branch_id, code, name_en, name_bn, vehicle_id, driver_id, monthly_fee_bdt, is_active)
            VALUES (@rteId, @inst, @branch, 'RT-01', 'Uttara - Mirpur Shuttle', 'উত্তরা - মিরপুর রুট', @vehId, @drvId, 1800.00, TRUE);

            INSERT INTO comms.notices (id, institution_id, branch_id, title_en, title_bn, body_en, body_bn, audience_scope, is_pinned, published_by_user_id)
            VALUES
                (gen_random_uuid(), @inst, @branch, 'Final Assessment Schedule Published', 'বার্ষিক মূল্যায়নের রুটিন প্রকাশিত হয়েছে', 'Exam routine and admit cards are now live.', 'পরীক্ষার রুটিন ও প্রবেশপত্র পোর্টালে প্রকাশ করা হয়েছে।', 'General', TRUE, @tch),
                (gen_random_uuid(), @inst, @branch, 'Teachers Grading Deadline', 'শিক্ষকদের নম্বর এন্ট্রি সময়সীমা', 'Please submit all term marks by Thursday.', 'বৃহস্পতিবারের মধ্যে সকল নম্বর জমা দিন।', 'Teachers', FALSE, @tch),
                (gen_random_uuid(), @inst, @branch, 'Parent Fee Portal Active', 'অভিভাবক ফি পোর্টাল চালু হয়েছে', 'Guardians can now pay tuition fees directly from the Parent Dashboard.', 'অভিভাবকরা এখন ড্যাশবোর্ড থেকেই টিউশন ফি পরিশোধ করতে পারবেন।', 'Guardians', TRUE, @gua);
            """, conn, tx))
        {
            miscCmd.Parameters.AddWithValue("je1", je1);
            miscCmd.Parameters.AddWithValue("je2", je2);
            miscCmd.Parameters.AddWithValue("inst", institutionId);
            miscCmd.Parameters.AddWithValue("branch", branchId);
            miscCmd.Parameters.AddWithValue("bcode", branchCode);
            miscCmd.Parameters.AddWithValue("node", nodeId);
            miscCmd.Parameters.AddWithValue("vehId", vehicleId);
            miscCmd.Parameters.AddWithValue("drvId", driverId);
            miscCmd.Parameters.AddWithValue("rteId", routeId);
            miscCmd.Parameters.AddWithValue("tch", teacherUserId);
            miscCmd.Parameters.AddWithValue("gua", guardianUserId);
            await miscCmd.ExecuteNonQueryAsync(ct);
        }
    }

    private static string GenerateWorkspaceCode()
    {
        Span<byte> bytes = stackalloc byte[4];
        RandomNumberGenerator.Fill(bytes);
        return $"WS{Convert.ToHexString(bytes)[..6]}";
    }

    private static string GenerateBranchCode()
    {
        const string letters = "ABCDEFGHJKLMNPQRSTUVWXYZ";
        Span<char> chars = stackalloc char[4];
        for (var i = 0; i < 4; i++)
        {
            chars[i] = letters[RandomNumberGenerator.GetInt32(letters.Length)];
        }
        var code = new string(chars);
        return code == "ONLN" ? "DHKM" : code;
    }

    private static string RenderQrDataUri(string payload)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
        using var pngQr = new PngByteQRCode(data);
        var bytes = pngQr.GetGraphic(5);
        return $"data:image/png;base64,{Convert.ToBase64String(bytes)}";
    }
}
