using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;
using QRCoder;
using Sms.Application.Common.Exceptions;
using Sms.Application.Common.Interfaces;
using Sms.Application.Security;
using Sms.Contracts.Foundation;
using Sms.Domain.Common;
using Sms.Domain.Security;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Sms.Infrastructure.Vault;

namespace Sms.Infrastructure.Foundation;

public sealed partial class FoundationBootstrapService(
    SmsDbContext dbContext,
    INodeConfiguration nodeConfig,
    IPasswordHasher passwordHasher,
    ITotpService totpService,
    AesGcmFieldEncryptionService encryptionService,
    IConfiguration configuration) : IBootstrapService
{
    [GeneratedRegex("^[A-Z]{4}$")]
    private static partial Regex BranchCodeRegex();

    public async Task<BootstrapStatusResponse> GetStatusAsync(CancellationToken ct = default)
    {
        var demoMode = bool.TryParse(configuration["DEMO_MODE"], out var d) && d;
        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand(
            "SELECT name_en, name_bn, topology_mode FROM core.institutions LIMIT 1;", conn);
        await using var reader = await cmd.ExecuteReaderAsync(ct);

        if (!await reader.ReadAsync(ct))
        {
            return new BootstrapStatusResponse(false, null, null, null, demoMode);
        }

        return new BootstrapStatusResponse(
            IsBootstrapped: true,
            InstitutionNameEn: reader.GetString(0),
            InstitutionNameBn: reader.GetString(1),
            TopologyMode: reader.GetString(2),
            DemoModeEnabled: demoMode);
    }

    public async Task<BootstrapResponse> InitializeAsync(BootstrapRequest request, CancellationToken ct = default)
    {
        var branchCode = (request.InitialBranchCode ?? string.Empty).Trim().ToUpperInvariant();
        if (!BranchCodeRegex().IsMatch(branchCode) || branchCode == "ONLN")
        {
            throw new DomainRuleException("INVALID_BRANCH_CODE", "Branch code must be 4 uppercase letters and cannot be ONLN.");
        }

        if (string.IsNullOrWhiteSpace(request.InstitutionNameEn) || string.IsNullOrWhiteSpace(request.InstitutionNameBn))
        {
            throw new DomainRuleException("INSTITUTION_NAME_REQUIRED", "Both English and Bangla institution names are required.");
        }

        if (request.SuperAdminPassword.Length < 10 || request.OwnerPassword.Length < 10 || request.SuperAdminVaultPassphrase.Length < 10)
        {
            throw new DomainRuleException("WEAK_SECRET", "Passwords and Vault Passphrase must be at least 10 characters.");
        }

        if (!Enum.TryParse<TopologyMode>(request.TopologyMode, ignoreCase: true, out var parsedTopology))
        {
            throw new DomainRuleException("INVALID_TOPOLOGY_MODE", "TopologyMode must be Standalone, CloudOnly, LocalOnly, or Hybrid.");
        }

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        // Serialize concurrent bootstrap attempts using an advisory lock
        await using (var lockCmd = new NpgsqlCommand("SELECT pg_advisory_xact_lock(900001);", conn, tx))
        {
            await lockCmd.ExecuteNonQueryAsync(ct);
        }

        await using (var existsCmd = new NpgsqlCommand("SELECT COUNT(*) FROM core.institutions;", conn, tx))
        {
            var count = (long)(await existsCmd.ExecuteScalarAsync(ct))!;
            if (count > 0)
            {
                throw new ConflictDomainException("BOOTSTRAP_ALREADY_COMPLETED", "System bootstrap has already been completed.");
            }
        }

        var institutionId = Guid.CreateVersion7();
        var wingId = Guid.CreateVersion7();
        var branchId = Guid.CreateVersion7();
        var nodeId = nodeConfig.NodeId;

        await using (var instCmd = new NpgsqlCommand("""
            INSERT INTO core.institutions (id, name_en, name_bn, eiin, topology_mode, origin_node_id)
            VALUES (@id, @en, @bn, @eiin, @topo, @node);
            """, conn, tx))
        {
            instCmd.Parameters.AddWithValue("id", institutionId);
            instCmd.Parameters.AddWithValue("en", request.InstitutionNameEn.Trim());
            instCmd.Parameters.AddWithValue("bn", request.InstitutionNameBn.Trim());
            instCmd.Parameters.AddWithValue("eiin", (object?)request.Eiin?.Trim() ?? DBNull.Value);
            instCmd.Parameters.AddWithValue("topo", request.TopologyMode.ToString());
            instCmd.Parameters.AddWithValue("node", nodeId);
            await instCmd.ExecuteNonQueryAsync(ct);
        }

        await using (var wingCmd = new NpgsqlCommand("""
            INSERT INTO core.academic_wings (id, institution_id, code, name_en, name_bn, origin_node_id)
            VALUES (@id, @inst, @code, @en, @bn, @node);
            """, conn, tx))
        {
            wingCmd.Parameters.AddWithValue("id", wingId);
            wingCmd.Parameters.AddWithValue("inst", institutionId);
            wingCmd.Parameters.AddWithValue("code", request.InitialWingCode.Trim().ToUpperInvariant());
            wingCmd.Parameters.AddWithValue("en", request.InitialWingNameEn.Trim());
            wingCmd.Parameters.AddWithValue("bn", request.InitialWingNameBn.Trim());
            wingCmd.Parameters.AddWithValue("node", nodeId);
            await wingCmd.ExecuteNonQueryAsync(ct);
        }

        await using (var branchCmd = new NpgsqlCommand("""
            INSERT INTO core.branches (id, institution_id, branch_code, name_en, name_bn, origin_node_id)
            VALUES (@id, @inst, @code, @en, @bn, @node);
            """, conn, tx))
        {
            branchCmd.Parameters.AddWithValue("id", branchId);
            branchCmd.Parameters.AddWithValue("inst", institutionId);
            branchCmd.Parameters.AddWithValue("code", branchCode);
            branchCmd.Parameters.AddWithValue("en", request.InitialBranchNameEn.Trim());
            branchCmd.Parameters.AddWithValue("bn", request.InitialBranchNameBn.Trim());
            branchCmd.Parameters.AddWithValue("node", nodeId);
            await branchCmd.ExecuteNonQueryAsync(ct);
        }

        // Seed counters for both the branch code and ONLN
        await using (var counterCmd = new NpgsqlCommand("""
            INSERT INTO finance.number_counters (branch_code, last_serial)
            VALUES (@bcode, 0), ('ONLN', 0)
            ON CONFLICT (branch_code) DO NOTHING;
            """, conn, tx))
        {
            counterCmd.Parameters.AddWithValue("bcode", branchCode);
            await counterCmd.ExecuteNonQueryAsync(ct);
        }

        // Seed core roles & permissions
        var superAdminRoleId = await SeedRoleAsync(conn, tx, institutionId, RoleCodes.SuperAdmin, "Super Admin", "সুপার অ্যাডমিন",
        [
            PermissionCodes.SuperAdminTopologyManage,
            PermissionCodes.SuperAdminFeaturesManage,
            PermissionCodes.SuperAdminIntegrationsManage,
            PermissionCodes.SecurityVaultUnlock,
            PermissionCodes.SecurityUsersManage2Fa,
            PermissionCodes.SecurityUsersDisableLocal,
            PermissionCodes.BranchesCreateAndCode,
            PermissionCodes.AcademicsStructureManage,
            PermissionCodes.AdmissionManage,
            PermissionCodes.StudentsLifecycleManage,
            PermissionCodes.AttendanceMark,
            PermissionCodes.AttendanceApproveCorrection,
            PermissionCodes.AttendanceStaffManage,
            PermissionCodes.ExamsManage,
            PermissionCodes.ExamsVerify,
            PermissionCodes.ExamsApprovePublish,
            PermissionCodes.TimetableManage,
            PermissionCodes.FinanceLedgerPost,
            PermissionCodes.FinanceCashClose,
            PermissionCodes.FinanceApproveReversal,
            PermissionCodes.FinanceFormsManage,
            PermissionCodes.FinanceArchiveView,
            PermissionCodes.HrManage,
            PermissionCodes.PayrollManage,
            PermissionCodes.PayrollApproveBulk,
            PermissionCodes.HrPinReset,
            PermissionCodes.AdminSettingsManage,
            PermissionCodes.AdminUsersManage,
            PermissionCodes.TransportManage,
            PermissionCodes.SyncManage,
            PermissionCodes.SyncConflictsResolve,
            PermissionCodes.CommsNoticesManage,
            PermissionCodes.CommsNotificationsSend,
            PermissionCodes.PortalAccess,
            PermissionCodes.ChatbotUse,
            PermissionCodes.ReportsView,
            PermissionCodes.ReportsExport,
            PermissionCodes.OpsView,
            PermissionCodes.OpsManage,
            PermissionCodes.HelpRead
        ], ct);

        var ownerRoleId = await SeedRoleAsync(conn, tx, institutionId, RoleCodes.Owner, "Owner", "প্রতিষ্ঠাতা / মালিক",
        [
            PermissionCodes.SecurityVaultUnlock,
            PermissionCodes.SecurityUsersDisableLocal,
            PermissionCodes.BranchesCreateAndCode,
            PermissionCodes.AcademicsStructureManage,
            PermissionCodes.AdmissionManage,
            PermissionCodes.StudentsLifecycleManage,
            PermissionCodes.AttendanceMark,
            PermissionCodes.AttendanceApproveCorrection,
            PermissionCodes.AttendanceStaffManage,
            PermissionCodes.ExamsManage,
            PermissionCodes.ExamsVerify,
            PermissionCodes.ExamsApprovePublish,
            PermissionCodes.TimetableManage,
            PermissionCodes.FinanceLedgerPost,
            PermissionCodes.FinanceCashClose,
            PermissionCodes.FinanceApproveReversal,
            PermissionCodes.FinanceArchiveView,
            PermissionCodes.HrManage,
            PermissionCodes.PayrollManage,
            PermissionCodes.PayrollApproveBulk,
            PermissionCodes.HrPinReset,
            PermissionCodes.AdminSettingsManage,
            PermissionCodes.AdminUsersManage,
            PermissionCodes.TransportManage,
            PermissionCodes.SyncManage,
            PermissionCodes.SyncConflictsResolve,
            PermissionCodes.CommsNoticesManage,
            PermissionCodes.CommsNotificationsSend,
            PermissionCodes.PortalAccess,
            PermissionCodes.ChatbotUse,
            PermissionCodes.ReportsView,
            PermissionCodes.ReportsExport,
            PermissionCodes.OpsView,
            PermissionCodes.OpsManage,
            PermissionCodes.HelpRead
        ], ct);

        await SeedRoleAsync(conn, tx, institutionId, RoleCodes.InstitutionAdmin, "Institution Admin", "প্রতিষ্ঠান অ্যাডমিন",
        [
            PermissionCodes.SecurityUsersDisableLocal,
            PermissionCodes.AcademicsStructureManage,
            PermissionCodes.AdmissionManage,
            PermissionCodes.StudentsLifecycleManage,
            PermissionCodes.AttendanceMark,
            PermissionCodes.AttendanceApproveCorrection,
            PermissionCodes.AttendanceStaffManage,
            PermissionCodes.ExamsManage,
            PermissionCodes.ExamsVerify,
            PermissionCodes.ExamsApprovePublish,
            PermissionCodes.TimetableManage,
            PermissionCodes.FinanceLedgerPost,
            PermissionCodes.FinanceCashClose,
            PermissionCodes.FinanceApproveReversal,
            PermissionCodes.FinanceFormsManage,
            PermissionCodes.FinanceArchiveView,
            PermissionCodes.HrManage,
            PermissionCodes.PayrollManage,
            PermissionCodes.PayrollApproveBulk,
            PermissionCodes.HrPinReset,
            PermissionCodes.AdminSettingsManage,
            PermissionCodes.AdminUsersManage,
            PermissionCodes.TransportManage,
            PermissionCodes.SyncManage,
            PermissionCodes.SyncConflictsResolve,
            PermissionCodes.CommsNoticesManage,
            PermissionCodes.CommsNotificationsSend,
            PermissionCodes.PortalAccess,
            PermissionCodes.ChatbotUse,
            PermissionCodes.ReportsView,
            PermissionCodes.ReportsExport,
            PermissionCodes.OpsView,
            PermissionCodes.OpsManage,
            PermissionCodes.HelpRead
        ], ct);

        await SeedRoleAsync(conn, tx, institutionId, RoleCodes.BranchAdmin, "Branch Admin", "শাখা অ্যাডমিন",
        [
            PermissionCodes.SecurityUsersDisableLocal,
            PermissionCodes.AcademicsStructureManage,
            PermissionCodes.AdmissionManage,
            PermissionCodes.StudentsLifecycleManage,
            PermissionCodes.AttendanceMark,
            PermissionCodes.AttendanceApproveCorrection,
            PermissionCodes.AttendanceStaffManage,
            PermissionCodes.ExamsManage,
            PermissionCodes.ExamsVerify,
            PermissionCodes.TimetableManage,
            PermissionCodes.FinanceLedgerPost,
            PermissionCodes.FinanceCashClose,
            PermissionCodes.FinanceApproveReversal,
            PermissionCodes.HrManage,
            PermissionCodes.PayrollManage,
            PermissionCodes.PayrollApproveBulk,
            PermissionCodes.HrPinReset,
            PermissionCodes.AdminSettingsManage,
            PermissionCodes.AdminUsersManage,
            PermissionCodes.TransportManage,
            PermissionCodes.SyncManage,
            PermissionCodes.SyncConflictsResolve,
            PermissionCodes.CommsNoticesManage,
            PermissionCodes.CommsNotificationsSend,
            PermissionCodes.PortalAccess,
            PermissionCodes.ChatbotUse,
            PermissionCodes.ReportsView,
            PermissionCodes.ReportsExport,
            PermissionCodes.OpsView,
            PermissionCodes.HelpRead
        ], ct);

        await SeedRoleAsync(conn, tx, institutionId, RoleCodes.Teacher, "Teacher", "শিক্ষক",
        [
            PermissionCodes.AttendanceMark,
            PermissionCodes.ExamsManage,
            PermissionCodes.TimetableManage,
            PermissionCodes.PortalAccess,
            PermissionCodes.ChatbotUse,
            PermissionCodes.HelpRead
        ], ct);
        await SeedRoleAsync(conn, tx, institutionId, RoleCodes.Student, "Student", "শিক্ষার্থী",
        [PermissionCodes.PortalAccess, PermissionCodes.ChatbotUse, PermissionCodes.HelpRead], ct);
        await SeedRoleAsync(conn, tx, institutionId, RoleCodes.Guardian, "Guardian", "অভিভাবক",
        [PermissionCodes.PortalAccess, PermissionCodes.ChatbotUse, PermissionCodes.HelpRead], ct);
        await SeedRoleAsync(conn, tx, institutionId, RoleCodes.Staff, "Staff", "কর্মচারী",
        [
            PermissionCodes.TransportManage,
            PermissionCodes.PortalAccess,
            PermissionCodes.ChatbotUse,
            PermissionCodes.HelpRead
        ], ct);
        await SeedRoleAsync(conn, tx, institutionId, RoleCodes.Accountant, "Accountant", "হিসাবরক্ষক",
        [
            PermissionCodes.FinanceLedgerPost,
            PermissionCodes.FinanceCashClose,
            PermissionCodes.FinanceFormsManage,
            PermissionCodes.FinanceArchiveView,
            PermissionCodes.ReportsView,
            PermissionCodes.ReportsExport,
            PermissionCodes.PortalAccess,
            PermissionCodes.ChatbotUse,
            PermissionCodes.HelpRead
        ], ct);
        await SeedRoleAsync(conn, tx, institutionId, RoleCodes.HrManager, "HR Manager", "এইচআর ম্যানেজার",
        [
            PermissionCodes.HrManage,
            PermissionCodes.PayrollManage,
            PermissionCodes.HrPinReset,
            PermissionCodes.AttendanceStaffManage,
            PermissionCodes.ReportsView,
            PermissionCodes.PortalAccess,
            PermissionCodes.ChatbotUse,
            PermissionCodes.HelpRead
        ], ct);
        await SeedRoleAsync(conn, tx, institutionId, RoleCodes.Auditor, "Auditor", "নিরীক্ষক",
        [
            PermissionCodes.ReportsView,
            PermissionCodes.ReportsExport,
            PermissionCodes.FinanceArchiveView,
            PermissionCodes.OpsView,
            PermissionCodes.PortalAccess,
            PermissionCodes.ChatbotUse,
            PermissionCodes.HelpRead
        ], ct);

        // Seed default Super Admin feature switches, approval rules & simulated integrations
        await SeedDefaultControlPlaneAsync(conn, tx, institutionId, ct);
        await SeedDefaultHelpArticlesAsync(conn, tx, ct);

        // Create Super Admin + Owner users with mandatory 2FA TOTP secrets
        var superAdminTotp = totpService.GenerateBase32Secret();
        var ownerTotp = totpService.GenerateBase32Secret();

        var saId = await CreateUserAsync(
            conn, tx, institutionId,
            request.SuperAdminUsername, request.SuperAdminEmail, request.SuperAdminPhoneE164,
            "Platform Super Admin", "প্ল্যাটফর্ম সুপার অ্যাডমিন",
            request.SuperAdminPassword, request.SuperAdminVaultPassphrase, superAdminTotp, superAdminRoleId, ct);

        await CreateUserAsync(
            conn, tx, institutionId,
            request.OwnerUsername, request.OwnerEmail, request.OwnerPhoneE164,
            "Institution Owner", "প্রতিষ্ঠানের মালিক",
            request.OwnerPassword, null, ownerTotp, ownerRoleId, ct);

        await tx.CommitAsync(ct);

        // Record bootstrap event in tamper-evident vault
        var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vault.AppendAsync(conn, new VaultAuditEntryInput(
            InstitutionId: institutionId,
            BranchId: branchId,
            ActorUserId: saId,
            ActionCode: "SYSTEM_BOOTSTRAP_COMPLETED",
            EntityType: "Institution",
            EntityId: institutionId.ToString(),
            ClientIpPlaintext: "127.0.0.1",
            SensitiveJsonPayload: $$"""{"branchCode":"{{branchCode}}","topology":"{{request.TopologyMode}}"}"""), ct);

        var saUri = totpService.BuildOtpAuthUri("SchoolManagementERP", request.SuperAdminEmail, superAdminTotp);
        var ownerUri = totpService.BuildOtpAuthUri("SchoolManagementERP", request.OwnerEmail, ownerTotp);

        return new BootstrapResponse(
            InstitutionId: institutionId,
            InitialBranchId: branchId,
            BranchCode: branchCode,
            SuperAdminTotpSecretBase32: superAdminTotp,
            SuperAdminTotpUri: saUri,
            OwnerTotpSecretBase32: ownerTotp,
            OwnerTotpUri: ownerUri,
            SuperAdminTotpQrDataUri: RenderQrDataUri(saUri),
            OwnerTotpQrDataUri: RenderQrDataUri(ownerUri));
    }

    private static string RenderQrDataUri(string payload)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
        using var pngQr = new PngByteQRCode(data);
        var bytes = pngQr.GetGraphic(5);
        return $"data:image/png;base64,{Convert.ToBase64String(bytes)}";
    }

    private async Task<Guid> CreateUserAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        Guid institutionId,
        string username,
        string email,
        string phoneE164,
        string nameEn,
        string nameBn,
        string password,
        string? vaultPassphrase,
        string totpSecretBase32,
        Guid roleId,
        CancellationToken ct)
    {
        var userId = Guid.CreateVersion7();
        await using var cmd = new NpgsqlCommand("""
            INSERT INTO security.user_accounts (
                id, institution_id, username, email, phone_e164,
                full_name_en, full_name_bn, password_hash, vault_passphrase_hash,
                is_active, two_factor_enabled, two_factor_channel, totp_secret_encrypted
            ) VALUES (
                @id, @inst, @uname, @email, @phone,
                @nameEn, @nameBn, @pwHash, @vaultHash,
                TRUE, TRUE, 'AuthenticatorTotp', @totpEnc
            );
            INSERT INTO security.user_roles (user_id, role_id) VALUES (@id, @roleId);
            INSERT INTO comms.user_onboarding_states (user_id, has_completed_tour) VALUES (@id, FALSE);
            """, conn, tx);

        cmd.Parameters.AddWithValue("id", userId);
        cmd.Parameters.AddWithValue("inst", institutionId);
        cmd.Parameters.AddWithValue("uname", username.Trim().ToLowerInvariant());
        cmd.Parameters.AddWithValue("email", email.Trim().ToLowerInvariant());
        cmd.Parameters.AddWithValue("phone", phoneE164.Trim());
        cmd.Parameters.AddWithValue("nameEn", nameEn);
        cmd.Parameters.AddWithValue("nameBn", nameBn);
        cmd.Parameters.AddWithValue("pwHash", passwordHasher.HashSecret(password));
        cmd.Parameters.AddWithValue("vaultHash",
            string.IsNullOrWhiteSpace(vaultPassphrase) ? DBNull.Value : passwordHasher.HashSecret(vaultPassphrase));
        cmd.Parameters.AddWithValue("totpEnc", encryptionService.Encrypt(totpSecretBase32));
        cmd.Parameters.AddWithValue("roleId", roleId);
        await cmd.ExecuteNonQueryAsync(ct);
        return userId;
    }

    private static async Task<Guid> SeedRoleAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        Guid institutionId,
        string code,
        string nameEn,
        string nameBn,
        string[] permissions,
        CancellationToken ct)
    {
        var roleId = Guid.CreateVersion7();
        await using (var roleCmd = new NpgsqlCommand("""
            INSERT INTO security.roles (id, institution_id, code, name_en, name_bn, is_system_role)
            VALUES (@id, @inst, @code, @en, @bn, TRUE);
            """, conn, tx))
        {
            roleCmd.Parameters.AddWithValue("id", roleId);
            roleCmd.Parameters.AddWithValue("inst", institutionId);
            roleCmd.Parameters.AddWithValue("code", code);
            roleCmd.Parameters.AddWithValue("en", nameEn);
            roleCmd.Parameters.AddWithValue("bn", nameBn);
            await roleCmd.ExecuteNonQueryAsync(ct);
        }

        foreach (var perm in permissions)
        {
            await using var permCmd = new NpgsqlCommand("""
                INSERT INTO security.role_permissions (role_id, permission_code)
                VALUES (@rid, @perm) ON CONFLICT DO NOTHING;
                """, conn, tx);
            permCmd.Parameters.AddWithValue("rid", roleId);
            permCmd.Parameters.AddWithValue("perm", perm);
            await permCmd.ExecuteNonQueryAsync(ct);
        }

        return roleId;
    }

    private async Task SeedDefaultControlPlaneAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        Guid institutionId,
        CancellationToken ct)
    {
        var defaultFeatures = new (string Code, string Module, bool Enabled, string ParamsJson)[]
        {
            ("academics.multi_wing", "ACADEMICS", true, "{}"),
            ("academics.group_change", "ACADEMICS", true, "{\"cutoffDays\":60}"),
            ("attendance.sms_grace_window", "ATTENDANCE", true, "{\"graceMinutes\":15}"),
            ("exams.grace_marks", "EXAMS", true, "{\"maxGraceMarks\":5}"),
            ("exams.seat_plan_generator", "EXAMS", true, "{}"),
            ("finance.dynamic_form_builder", "FINANCE", true, "{}"),
            ("finance.manual_mfs_trxid", "FINANCE", true, "{}"),
            ("hr.payroll", "HR", true, "{\"proRataDivisor\":\"CalendarDays\"}"),
            ("comms.chatbot_v1", "COMMS", true, "{\"retentionDays\":120}")
        };

        foreach (var (code, mod, enabled, paramsJson) in defaultFeatures)
        {
            await using var cmd = new NpgsqlCommand("""
                INSERT INTO core.feature_flags (id, institution_id, feature_code, module_code, is_enabled, parameters_json)
                VALUES (@id, @inst, @code, @mod, @en, @params::jsonb);
                """, conn, tx);
            cmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
            cmd.Parameters.AddWithValue("inst", institutionId);
            cmd.Parameters.AddWithValue("code", code);
            cmd.Parameters.AddWithValue("mod", mod);
            cmd.Parameters.AddWithValue("en", enabled);
            cmd.Parameters.AddWithValue("params", paramsJson);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        var defaultRules = new (string Action, string Mode, decimal? Threshold, string[] Roles)[]
        {
            ("finance.payment.delete", "AlwaysTwoPerson", 0m, [RoleCodes.Owner, RoleCodes.BranchAdmin]),
            ("payroll.bulk_pay", "AlwaysTwoPerson", 0m, [RoleCodes.Owner, RoleCodes.BranchAdmin]),
            ("certificates.issue", "AlwaysTwoPerson", 0m, [RoleCodes.Owner, RoleCodes.BranchAdmin]),
            ("finance.fee_waiver", "TwoPersonAboveThreshold", 1000m, [RoleCodes.Owner, RoleCodes.BranchAdmin])
        };

        foreach (var (action, mode, threshold, roles) in defaultRules)
        {
            await using var cmd = new NpgsqlCommand("""
                INSERT INTO core.approval_rules (id, institution_id, action_code, approval_mode, threshold_amount_bdt, allowed_approver_roles)
                VALUES (@id, @inst, @action, @mode, @thresh, @roles);
                """, conn, tx);
            cmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
            cmd.Parameters.AddWithValue("inst", institutionId);
            cmd.Parameters.AddWithValue("action", action);
            cmd.Parameters.AddWithValue("mode", mode);
            cmd.Parameters.AddWithValue("thresh", (object?)threshold ?? DBNull.Value);
            cmd.Parameters.AddWithValue("roles", roles);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        var providers = new (string Cat, string Name)[]
        {
            ("SMS", "SimulatedSmsSender"),
            ("PAYMENT", "SimulatedPaymentGateway"),
            ("PAYOUT", "SimulatedPayoutProvider"),
            ("EMAIL", "SimulatedEmailSender"),
            ("STORAGE", "LocalPrivateVolume")
        };

        foreach (var (cat, name) in providers)
        {
            await using var cmd = new NpgsqlCommand("""
                INSERT INTO core.integration_configs (id, institution_id, provider_category, provider_name, is_simulated, is_active, encrypted_credentials)
                VALUES (@id, @inst, @cat, @name, TRUE, TRUE, @creds);
                """, conn, tx);
            cmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
            cmd.Parameters.AddWithValue("inst", institutionId);
            cmd.Parameters.AddWithValue("cat", cat);
            cmd.Parameters.AddWithValue("name", name);
            cmd.Parameters.AddWithValue("creds", encryptionService.Encrypt("{}"));
            await cmd.ExecuteNonQueryAsync(ct);
        }

        await using var coaCmd = new NpgsqlCommand("""
            INSERT INTO finance.accounts (id, institution_id, code, name_en, name_bn, account_type, is_active)
            VALUES
                (gen_random_uuid(), @inst, '1010', 'Cash in Hand', 'নগদ তহবিল', 'Asset', TRUE),
                (gen_random_uuid(), @inst, '4010', 'Tuition Revenue', 'টিউশন ফি রাজস্ব', 'Income', TRUE),
                (gen_random_uuid(), @inst, '5010', 'Salary Expense', 'বেতন ব্যয়', 'Expense', TRUE)
            ON CONFLICT (institution_id, code) DO NOTHING;
            """, conn, tx);
        coaCmd.Parameters.AddWithValue("inst", institutionId);
        await coaCmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task SeedDefaultHelpArticlesAsync(NpgsqlConnection conn, NpgsqlTransaction tx, CancellationToken ct)
    {
        var articles = new (string Slug, string Module, string TitleEn, string TitleBn, string Keywords, string SumEn, string SumBn, string[] Related)[]
        {
            (
                "pay-whole-year-fee",
                "FINANCE",
                "How to Pay Monthly or Whole-Year School Fees",
                "মাসিক বা পুরো বছরের স্কুল বেতন পরিশোধের নিয়ম",
                "beton tuition fee payment admission whole year বেতন ফি পরিশোধ ভর্তি",
                "Select one or more unpaid months (or the full year) and confirm via online checkout or counter cash.",
                "এক বা একাধিক অপরিশোধিত মাস (অথবা পুরো বছর) নির্বাচন করে অনলাইন বা কাউন্টারে নগদ পরিশোধ করুন।",
                ["double-payment-cashback", "branch-code-directory"]
            ),
            (
                "double-payment-cashback",
                "FINANCE",
                "Double Payment Resolution & 4-Digit Cashback Code",
                "ডাবল পেমেন্ট সমাধান ও ৪ সংখ্যার ক্যাশব্যাক কোড",
                "refund cashback duplicate double payment code ৪ সংখ্যার কোড ক্যাশব্যাক রিফান্ড",
                "Choose Next-Month Credit, Online Cashback, or Offline Counter Cashback using your secret 4-digit SMS/App code.",
                "পরবর্তী মাসের ফি সমন্বয়, অনলাইন ক্যাশব্যাক অথবা এসএমএস/অ্যাপের ৪ সংখ্যার কোড দিয়ে কাউন্টার থেকে নগদ ক্যাশব্যাক নিন।",
                ["pay-whole-year-fee"]
            ),
            (
                "branch-code-directory",
                "FOUNDATION",
                "Understanding 4-Letter Branch Codes & Receipt Lookup",
                "৪ অক্ষরের শাখা কোড ও রসিদ যাচাই নির্দেশিকা",
                "branch code receipt invoice lookup DHKU ONLN শাখা কোড রসিদ",
                "Every branch has a 4-letter code (e.g. DHKU) while online payments use ONLN. Use the Branch Directory to look up any code.",
                "প্রতিটি শাখার ৪ অক্ষরের কোড থাকে (যেমন DHKU) এবং অনলাইন পেমেন্টে ONLN ব্যবহৃত হয়।",
                ["pay-whole-year-fee", "security-2fa-setup"]
            ),
            (
                "security-2fa-setup",
                "SECURITY",
                "Setting Up Two-Factor Authentication (2FA) & Vault Access",
                "টু-ফ্যাক্টর অথেনটিকেশন (2FA) ও সিকিউরিটি ভল্ট ব্যবহার",
                "2fa totp authenticator password security vault টু-ফ্যাক্টর ভল্ট নিরাপত্তা",
                "Employees and Owners use offline-compatible 6-digit Authenticator TOTP codes on login.",
                "কর্মকর্তা ও মালিক লগইনের সময় অফলাইনেও কাজ করা ৬ সংখ্যার অথেনটিকেশন কোড ব্যবহার করেন।",
                ["branch-code-directory"]
            )
        };

        foreach (var a in articles)
        {
            await using var cmd = new NpgsqlCommand("""
                INSERT INTO comms.help_articles (id, slug, module_code, title_en, title_bn, keywords_search, summary_en, summary_bn, related_slugs)
                VALUES (@id, @slug, @mod, @ten, @tbn, @kw, @sen, @sbn, @rel)
                ON CONFLICT (slug) DO NOTHING;
                """, conn, tx);
            cmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
            cmd.Parameters.AddWithValue("slug", a.Slug);
            cmd.Parameters.AddWithValue("mod", a.Module);
            cmd.Parameters.AddWithValue("ten", a.TitleEn);
            cmd.Parameters.AddWithValue("tbn", a.TitleBn);
            cmd.Parameters.AddWithValue("kw", a.Keywords);
            cmd.Parameters.AddWithValue("sen", a.SumEn);
            cmd.Parameters.AddWithValue("sbn", a.SumBn);
            cmd.Parameters.AddWithValue("rel", a.Related);
            await cmd.ExecuteNonQueryAsync(ct);
        }
    }
}
