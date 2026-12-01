using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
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

public sealed partial class SuperAdminControlPlaneService(
    SmsDbContext dbContext,
    ICurrentUserContext currentUser,
    INodeConfiguration nodeConfig,
    IPasswordHasher passwordHasher,
    ITotpService totpService,
    AesGcmFieldEncryptionService encryptionService) : ISuperAdminService
{
    [GeneratedRegex("^[A-Z]{4}$")]
    private static partial Regex BranchCodeRegex();

    public async Task<SuperAdminControlPlaneDto> GetControlPlaneAsync(CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.SuperAdminFeaturesManage);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        string topology = "Standalone";
        bool isLive = false;
        string quietHours = "OneHourBeforeEarliestShift";

        await using (var instCmd = new NpgsqlCommand("""
            SELECT topology_mode, is_live_production, quiet_hours_rule
              FROM core.institutions WHERE id = @inst;
            """, conn))
        {
            instCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var reader = await instCmd.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct))
            {
                topology = reader.GetString(0);
                isLive = reader.GetBoolean(1);
                quietHours = reader.GetString(2);
            }
        }

        var wings = await LoadWingsAsync(conn, ct);
        var branches = await LoadBranchesAsync(conn, ct);
        var features = await LoadFeaturesAsync(conn, ct);
        var rules = await LoadApprovalRulesAsync(conn, ct);
        var integrations = await LoadIntegrationsAsync(conn, ct);

        return new SuperAdminControlPlaneDto(topology, isLive, quietHours, wings, branches, features, rules, integrations);
    }

    public async Task UpdateTopologyAsync(UpdateTopologyRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.SuperAdminTopologyManage);

        if (!Enum.TryParse<TopologyMode>(request.TopologyMode, ignoreCase: true, out var parsedTopology))
            throw new DomainRuleException("INVALID_TOPOLOGY_MODE", "Invalid topology mode.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand("""
            UPDATE core.institutions
               SET topology_mode = @topo,
                   quiet_hours_rule = @quiet,
                   updated_at = NOW()
             WHERE id = @inst;
            """, conn);
        cmd.Parameters.AddWithValue("topo", parsedTopology.ToString());
        cmd.Parameters.AddWithValue("quiet", request.QuietHoursRule.Trim());
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        await cmd.ExecuteNonQueryAsync(ct);

        await AppendVaultAsync(conn, "SUPERADMIN_TOPOLOGY_UPDATED", "Institution", currentUser.InstitutionId.ToString(),
            $$"""{"topology":"{{request.TopologyMode}}","quietHours":"{{request.QuietHoursRule}}"}""", ct);
    }

    public async Task UpsertFeatureFlagAsync(UpdateFeatureFlagRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.SuperAdminFeaturesManage);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand("""
            INSERT INTO core.feature_flags (id, institution_id, feature_code, module_code, is_enabled, parameters_json, updated_by)
            VALUES (@id, @inst, @code, @mod, @en, @params::jsonb, @actor)
            ON CONFLICT (institution_id, COALESCE(branch_id, '00000000-0000-0000-0000-000000000000'::uuid), feature_code)
            DO UPDATE SET
                is_enabled = EXCLUDED.is_enabled,
                parameters_json = EXCLUDED.parameters_json,
                updated_at = NOW(),
                updated_by = EXCLUDED.updated_by;
            """, conn);

        cmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        cmd.Parameters.AddWithValue("code", request.FeatureCode.Trim().ToLowerInvariant());
        cmd.Parameters.AddWithValue("mod", request.ModuleCode.Trim().ToUpperInvariant());
        cmd.Parameters.AddWithValue("en", request.IsEnabled);
        cmd.Parameters.AddWithValue("params", string.IsNullOrWhiteSpace(request.ParametersJson) ? "{}" : request.ParametersJson);
        cmd.Parameters.AddWithValue("actor", currentUser.UserId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<bool> IsFeatureEnabledAsync(Guid institutionId, string featureCode, Guid? branchId = null, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand("""
            SELECT is_enabled
              FROM core.feature_flags
             WHERE institution_id = @inst
               AND feature_code = @code
               AND (branch_id = CAST(@branch AS uuid) OR branch_id IS NULL)
             ORDER BY branch_id NULLS LAST
             LIMIT 1;
            """, conn);
        cmd.Parameters.AddWithValue("inst", institutionId);
        cmd.Parameters.AddWithValue("code", featureCode.Trim().ToLowerInvariant());
        cmd.Parameters.Add(new NpgsqlParameter("branch", NpgsqlTypes.NpgsqlDbType.Uuid) { Value = (object?)branchId ?? DBNull.Value });

        var scalar = await cmd.ExecuteScalarAsync(ct);
        return scalar is not bool enabled || enabled;
    }

    public async Task UpsertApprovalRuleAsync(UpdateApprovalRuleRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.SuperAdminFeaturesManage);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand("""
            INSERT INTO core.approval_rules (id, institution_id, action_code, approval_mode, threshold_amount_bdt, allowed_approver_roles)
            VALUES (@id, @inst, @action, @mode, @thresh, @roles)
            ON CONFLICT (institution_id, action_code) DO UPDATE SET
                approval_mode = EXCLUDED.approval_mode,
                threshold_amount_bdt = EXCLUDED.threshold_amount_bdt,
                allowed_approver_roles = EXCLUDED.allowed_approver_roles,
                updated_at = NOW();
            """, conn);
        cmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        cmd.Parameters.AddWithValue("action", request.ActionCode.Trim());
        cmd.Parameters.AddWithValue("mode", request.ApprovalMode.Trim());
        cmd.Parameters.AddWithValue("thresh", (object?)request.ThresholdAmountBdt ?? DBNull.Value);
        cmd.Parameters.AddWithValue("roles", request.AllowedApproverRoles.ToArray());
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task UpsertIntegrationAsync(UpsertIntegrationConfigRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.SuperAdminIntegrationsManage);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var encryptedCreds = encryptionService.Encrypt(string.IsNullOrWhiteSpace(request.CredentialsJson) ? "{}" : request.CredentialsJson);

        await using var cmd = new NpgsqlCommand("""
            INSERT INTO core.integration_configs (
                id, institution_id, provider_category, provider_name, is_simulated, is_active, encrypted_credentials, non_secret_config_json
            ) VALUES (
                @id, @inst, @cat, @name, @sim, @act, @creds, @nonsec::jsonb
            )
            ON CONFLICT (institution_id, provider_category) DO UPDATE SET
                provider_name = EXCLUDED.provider_name,
                is_simulated = EXCLUDED.is_simulated,
                is_active = EXCLUDED.is_active,
                encrypted_credentials = EXCLUDED.encrypted_credentials,
                non_secret_config_json = EXCLUDED.non_secret_config_json,
                updated_at = NOW();
            """, conn);

        cmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        cmd.Parameters.AddWithValue("cat", request.ProviderCategory.Trim().ToUpperInvariant());
        cmd.Parameters.AddWithValue("name", request.ProviderName.Trim());
        cmd.Parameters.AddWithValue("sim", request.IsSimulated);
        cmd.Parameters.AddWithValue("act", request.IsActive);
        cmd.Parameters.AddWithValue("creds", encryptedCreds);
        cmd.Parameters.AddWithValue("nonsec", string.IsNullOrWhiteSpace(request.NonSecretConfigJson) ? "{}" : request.NonSecretConfigJson);
        await cmd.ExecuteNonQueryAsync(ct);

        await AppendVaultAsync(conn, "INTEGRATION_CONFIG_UPDATED", "Integration", request.ProviderCategory,
            $$"""{"provider":"{{request.ProviderName}}","simulated":{{request.IsSimulated.ToString().ToLowerInvariant()}}}""", ct);
    }

    public async Task<IReadOnlyList<BranchDirectoryItemDto>> GetBranchDirectoryAsync(CancellationToken ct = default)
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        return await LoadBranchesAsync(conn, ct);
    }

    public async Task<BranchDirectoryItemDto> CreateBranchAsync(CreateBranchRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.BranchesCreateAndCode);

        var code = (request.BranchCode ?? string.Empty).Trim().ToUpperInvariant();
        if (!BranchCodeRegex().IsMatch(code) || code == "ONLN")
        {
            throw new DomainRuleException("INVALID_BRANCH_CODE", "Branch code must be 4 uppercase letters and cannot be ONLN.");
        }

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using (var dupCmd = new NpgsqlCommand(
            "SELECT 1 FROM core.branches WHERE institution_id = @inst AND branch_code = @code;", conn))
        {
            dupCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            dupCmd.Parameters.AddWithValue("code", code);
            if (await dupCmd.ExecuteScalarAsync(ct) is not null)
            {
                throw new ConflictDomainException("BRANCH_CODE_EXISTS", $"Branch code {code} already exists.");
            }
        }

        var branchId = Guid.CreateVersion7();
        await using (var insertCmd = new NpgsqlCommand("""
            INSERT INTO core.branches (id, institution_id, branch_code, name_en, name_bn, origin_node_id)
            VALUES (@id, @inst, @code, @en, @bn, @node);
            INSERT INTO finance.number_counters (branch_code, last_serial) VALUES (@code, 0) ON CONFLICT DO NOTHING;
            """, conn))
        {
            insertCmd.Parameters.AddWithValue("id", branchId);
            insertCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            insertCmd.Parameters.AddWithValue("code", code);
            insertCmd.Parameters.AddWithValue("en", request.NameEn.Trim());
            insertCmd.Parameters.AddWithValue("bn", request.NameBn.Trim());
            insertCmd.Parameters.AddWithValue("node", nodeConfig.NodeId);
            await insertCmd.ExecuteNonQueryAsync(ct);
        }

        return new BranchDirectoryItemDto(branchId, code, request.NameEn.Trim(), request.NameBn.Trim(), true, null);
    }

    public async Task<AcademicWingDto> CreateWingAsync(CreateAcademicWingRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.AcademicsStructureManage);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var wingId = Guid.CreateVersion7();
        var code = request.Code.Trim().ToUpperInvariant();
        await using var cmd = new NpgsqlCommand("""
            INSERT INTO core.academic_wings (id, institution_id, code, name_en, name_bn, roll_assignment_mode, origin_node_id)
            VALUES (@id, @inst, @code, @en, @bn, @roll, @node);
            """, conn);
        cmd.Parameters.AddWithValue("id", wingId);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        cmd.Parameters.AddWithValue("code", code);
        cmd.Parameters.AddWithValue("en", request.NameEn.Trim());
        cmd.Parameters.AddWithValue("bn", request.NameBn.Trim());
        cmd.Parameters.AddWithValue("roll", request.RollAssignmentMode.Trim());
        cmd.Parameters.AddWithValue("node", nodeConfig.NodeId);
        await cmd.ExecuteNonQueryAsync(ct);

        return new AcademicWingDto(wingId, code, request.NameEn.Trim(), request.NameBn.Trim(), request.RollAssignmentMode.Trim(), true);
    }

    public async Task<VaultUnlockResponse> UnlockVaultAsync(VaultUnlockRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.SecurityVaultUnlock);

        if (string.IsNullOrWhiteSpace(request.InspectionReason) || request.InspectionReason.Trim().Length < 5)
        {
            throw new DomainRuleException("INSPECTION_REASON_REQUIRED", "A mandatory reason (min 5 chars) is required to unlock the Security Vault.");
        }

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        string? vaultHash;
        byte[]? totpEncrypted;
        await using (var userCmd = new NpgsqlCommand(
            "SELECT vault_passphrase_hash, totp_secret_encrypted FROM security.user_accounts WHERE id = @uid;", conn))
        {
            userCmd.Parameters.AddWithValue("uid", currentUser.UserId);
            await using var reader = await userCmd.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct))
                throw new ForbiddenDomainException("VAULT_UNLOCK_DENIED", "Vault unlock denied.");

            vaultHash = reader.IsDBNull(0) ? null : reader.GetString(0);
            totpEncrypted = reader.IsDBNull(1) ? null : (byte[])reader[1];
        }

        if (string.IsNullOrEmpty(vaultHash) || totpEncrypted is null ||
            !passwordHasher.VerifySecret(request.VaultPassphrase, vaultHash) ||
            !totpService.VerifyCode(encryptionService.Decrypt(totpEncrypted), request.TotpCode))
        {
            await AppendVaultAsync(conn, "VAULT_UNLOCK_FAILED", "SecurityVault", currentUser.UserId.ToString(),
                $$"""{"reason":"{{request.InspectionReason}}","ip":"{{currentUser.ClientIp}}"}""", ct);
            throw new ForbiddenDomainException("INVALID_VAULT_CREDENTIALS", "Invalid Vault passphrase or 2FA code.");
        }

        var unlockedUntil = DateTimeOffset.UtcNow.AddMinutes(10);
        await using (var sessCmd = new NpgsqlCommand(
            "UPDATE security.user_sessions SET vault_unlocked_until = @until WHERE id = @sid;", conn))
        {
            sessCmd.Parameters.AddWithValue("until", unlockedUntil);
            sessCmd.Parameters.AddWithValue("sid", currentUser.SessionId);
            await sessCmd.ExecuteNonQueryAsync(ct);
        }

        await AppendVaultAsync(conn, "VAULT_UNLOCKED_FOR_INSPECTION", "SecurityVault", currentUser.UserId.ToString(),
            $$"""{"reason":"{{request.InspectionReason}}","unlockedUntil":"{{unlockedUntil:O}}"}""", ct);

        return new VaultUnlockResponse(unlockedUntil);
    }

    public async Task<IReadOnlyList<VaultAuditEntryDto>> GetVaultLogsAsync(int limit = 50, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.SecurityVaultUnlock);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var isUnlocked = false;
        await using (var checkCmd = new NpgsqlCommand(
            "SELECT vault_unlocked_until FROM security.user_sessions WHERE id = @sid;", conn))
        {
            checkCmd.Parameters.AddWithValue("sid", currentUser.SessionId);
            await using var r = await checkCmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct) && !r.IsDBNull(0))
            {
                var until = r.GetFieldValue<DateTimeOffset>(0);
                if (until > DateTimeOffset.UtcNow)
                    isUnlocked = true;
            }
        }

        var vaultService = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        var list = new List<VaultAuditEntryDto>();

        await using var cmd = new NpgsqlCommand("""
            SELECT sequence_no, id, action_code, entity_type, entity_id, occurred_at, encrypted_sensitive_payload
              FROM vault.security_audit_logs
             WHERE institution_id = @inst
             ORDER BY sequence_no DESC
             LIMIT @lim;
            """, conn);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        cmd.Parameters.AddWithValue("lim", Math.Clamp(limit, 1, 200));

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var rawPayload = (byte[])reader[6];
            var display = isUnlocked
                ? vaultService.DecryptPayload(rawPayload)
                : "[ENCRYPTED — Step-Up Vault Passphrase + 2FA Required]";

            list.Add(new VaultAuditEntryDto(
                SequenceNo: reader.GetInt64(0),
                Id: reader.GetGuid(1),
                ActionCode: reader.GetString(2),
                EntityType: reader.GetString(3),
                EntityId: reader.GetString(4),
                OccurredAt: reader.GetFieldValue<DateTimeOffset>(5),
                IsDecrypted: isUnlocked,
                SensitivePayloadOrMask: display));
        }

        return list;
    }

    public async Task<VaultIntegrityResultDto> VerifyVaultIntegrityAsync(CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.SecurityVaultUnlock);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var vaultService = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        var report = await vaultService.VerifyChainIntegrityAsync(conn, currentUser.InstitutionId, ct);

        return new VaultIntegrityResultDto(report.IsIntact, report.VerifiedRowCount, report.FirstBrokenSequenceNo, report.FailureReason);
    }

    private void RequirePermission(string permissionCode)
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");
        if (!currentUser.HasPermission(permissionCode))
            throw new ForbiddenDomainException("PERMISSION_DENIED", $"Missing required permission: {permissionCode}");
    }

    private async Task AppendVaultAsync(NpgsqlConnection conn, string action, string entityType, string entityId, string payload, CancellationToken ct)
    {
        var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vault.AppendAsync(conn, new VaultAuditEntryInput(
            currentUser.InstitutionId, null, currentUser.UserId, action, entityType, entityId, currentUser.ClientIp, payload), ct);
    }

    private async Task<List<AcademicWingDto>> LoadWingsAsync(NpgsqlConnection conn, CancellationToken ct)
    {
        var list = new List<AcademicWingDto>();
        await using var cmd = new NpgsqlCommand(
            "SELECT id, code, name_en, name_bn, roll_assignment_mode, is_active FROM core.academic_wings WHERE institution_id = @inst ORDER BY code;", conn);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            list.Add(new AcademicWingDto(r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetBoolean(5)));
        return list;
    }

    private async Task<List<BranchDirectoryItemDto>> LoadBranchesAsync(NpgsqlConnection conn, CancellationToken ct)
    {
        var list = new List<BranchDirectoryItemDto>();
        await using var cmd = new NpgsqlCommand("""
            SELECT id, branch_code, name_en, name_bn, is_active, last_successful_sync_at
              FROM core.branches
             WHERE institution_id = @inst
               AND (COALESCE(array_length(@allowed, 1), 0) = 0 OR id = ANY(@allowed))
             ORDER BY branch_code;
            """, conn);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        cmd.Parameters.AddWithValue("allowed", currentUser.AllowedBranchIds.ToArray());
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new BranchDirectoryItemDto(
                r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetBoolean(4),
                r.IsDBNull(5) ? null : r.GetFieldValue<DateTimeOffset>(5)));
        }
        return list;
    }

    private async Task<List<FeatureFlagDto>> LoadFeaturesAsync(NpgsqlConnection conn, CancellationToken ct)
    {
        var list = new List<FeatureFlagDto>();
        await using var cmd = new NpgsqlCommand(
            "SELECT feature_code, module_code, is_enabled, parameters_json::text FROM core.feature_flags WHERE institution_id = @inst ORDER BY module_code, feature_code;", conn);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            list.Add(new FeatureFlagDto(r.GetString(0), r.GetString(1), r.GetBoolean(2), r.GetString(3)));
        return list;
    }

    private async Task<List<ApprovalRuleDto>> LoadApprovalRulesAsync(NpgsqlConnection conn, CancellationToken ct)
    {
        var list = new List<ApprovalRuleDto>();
        await using var cmd = new NpgsqlCommand(
            "SELECT action_code, approval_mode, threshold_amount_bdt, allowed_approver_roles FROM core.approval_rules WHERE institution_id = @inst ORDER BY action_code;", conn);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new ApprovalRuleDto(
                r.GetString(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetDecimal(2), (string[])r[3]));
        }
        return list;
    }

    private async Task<List<IntegrationConfigDto>> LoadIntegrationsAsync(NpgsqlConnection conn, CancellationToken ct)
    {
        var list = new List<IntegrationConfigDto>();
        await using var cmd = new NpgsqlCommand(
            "SELECT provider_category, provider_name, is_simulated, is_active, non_secret_config_json::text FROM core.integration_configs WHERE institution_id = @inst ORDER BY provider_category;", conn);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            list.Add(new IntegrationConfigDto(r.GetString(0), r.GetString(1), r.GetBoolean(2), r.GetBoolean(3), true, r.GetString(4)));
        return list;
    }
}
