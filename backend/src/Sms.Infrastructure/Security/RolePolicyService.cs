using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Sms.Application.Admin;
using Sms.Application.Common.Exceptions;
using Sms.Application.Security;
using Sms.Contracts.Portal;
using Sms.Domain.Security;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Vault;

namespace Sms.Infrastructure.Security;

public sealed class RolePolicyService(
    SmsDbContext dbContext,
    ICurrentUserContext currentUser,
    ILicenseCryptoService licenseCrypto,
    AesGcmFieldEncryptionService encryptionService) : IRolePolicyService
{
    private static readonly JsonSerializerOptions CanonicalJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    public async Task<RolePolicyMatrixDto> GetRolePolicyMatrixAsync(CancellationToken ct = default)
    {
        RequireSuperAdmin();

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var overrides = await LoadPolicyOverridesAsync(conn, currentUser.InstitutionId, ct);
        var lockState = await LoadAndVerifyLockAsync(conn, currentUser.InstitutionId, throwOnTamper: false, ct);
        return BuildMatrix(currentUser.InstitutionId, lockState, overrides);
    }

    public async Task<RolePolicyMatrixDto> ToggleFeatureAsync(UpdateRoleFeatureToggleRequest request, CancellationToken ct = default)
    {
        RequireSuperAdmin();

        var feature = RoleFeatureCatalog.Features.FirstOrDefault(f =>
            string.Equals(f.RoleCode, request.RoleCode, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(f.FeatureCode, request.FeatureCode, StringComparison.OrdinalIgnoreCase))
            ?? throw new DomainRuleException("UNKNOWN_ROLE_FEATURE", $"Feature '{request.FeatureCode}' is not defined for role '{request.RoleCode}'.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        await UpsertToggleAsync(conn, tx, currentUser.InstitutionId, feature.RoleCode, feature.FeatureCode, request.IsEnabled, ct);

        var lockState = await LoadAndVerifyLockAsync(conn, currentUser.InstitutionId, throwOnTamper: true, ct);
        if (lockState.IsLocked)
        {
            var overrides = await LoadPolicyOverridesAsync(conn, currentUser.InstitutionId, ct, tx);
            await WriteSignedLockAsync(conn, tx, currentUser.InstitutionId, overrides, isLocked: true, ct);
        }

        await tx.CommitAsync(ct);

        var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vault.AppendAsync(conn, new VaultAuditEntryInput(
            currentUser.InstitutionId, null, currentUser.UserId, "ROLE_FEATURE_POLICY_UPDATED",
            "RoleFeaturePolicy", $"{feature.RoleCode}:{feature.FeatureCode}", currentUser.ClientIp,
            $$"""{"role":"{{feature.RoleCode}}","feature":"{{feature.FeatureCode}}","enabled":{{request.IsEnabled.ToString().ToLowerInvariant()}}}"""), ct);

        var finalOverrides = await LoadPolicyOverridesAsync(conn, currentUser.InstitutionId, ct);
        var finalLock = await LoadAndVerifyLockAsync(conn, currentUser.InstitutionId, throwOnTamper: false, ct);
        return BuildMatrix(currentUser.InstitutionId, finalLock, finalOverrides);
    }

    public async Task<RolePolicyMatrixDto> BatchUpdatePolicyAsync(BatchUpdateRolePolicyRequest request, CancellationToken ct = default)
    {
        RequireSuperAdmin();

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        foreach (var item in request.Toggles)
        {
            var feature = RoleFeatureCatalog.Features.FirstOrDefault(f =>
                string.Equals(f.RoleCode, item.RoleCode, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(f.FeatureCode, item.FeatureCode, StringComparison.OrdinalIgnoreCase))
                ?? throw new DomainRuleException("UNKNOWN_ROLE_FEATURE", $"Feature '{item.FeatureCode}' is not defined for role '{item.RoleCode}'.");

            await UpsertToggleAsync(conn, tx, currentUser.InstitutionId, feature.RoleCode, feature.FeatureCode, item.IsEnabled, ct);
        }

        var lockState = await LoadAndVerifyLockAsync(conn, currentUser.InstitutionId, throwOnTamper: true, ct);
        if (lockState.IsLocked)
        {
            var overrides = await LoadPolicyOverridesAsync(conn, currentUser.InstitutionId, ct, tx);
            await WriteSignedLockAsync(conn, tx, currentUser.InstitutionId, overrides, isLocked: true, ct);
        }

        await tx.CommitAsync(ct);

        var finalOverrides = await LoadPolicyOverridesAsync(conn, currentUser.InstitutionId, ct);
        var finalLock = await LoadAndVerifyLockAsync(conn, currentUser.InstitutionId, throwOnTamper: false, ct);
        return BuildMatrix(currentUser.InstitutionId, finalLock, finalOverrides);
    }

    public async Task<SignedPolicyLockDto> LockAndSignPolicyAsync(CancellationToken ct = default)
    {
        RequireSuperAdmin();

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        var overrides = await LoadPolicyOverridesAsync(conn, currentUser.InstitutionId, ct, tx);
        var lockDto = await WriteSignedLockAsync(conn, tx, currentUser.InstitutionId, overrides, isLocked: true, ct);
        await tx.CommitAsync(ct);

        var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vault.AppendAsync(conn, new VaultAuditEntryInput(
            currentUser.InstitutionId, null, currentUser.UserId, "ROLE_POLICY_LOCKED_AND_SIGNED",
            "SignedPolicyLock", currentUser.InstitutionId.ToString(), currentUser.ClientIp,
            $$"""{"keyId":"{{lockDto.KeyId}}","locked":true}"""), ct);

        return lockDto;
    }

    public async Task<SignedPolicyLockDto> UnlockPolicyAsync(CancellationToken ct = default)
    {
        RequireSuperAdmin();

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        var overrides = await LoadPolicyOverridesAsync(conn, currentUser.InstitutionId, ct, tx);
        var lockDto = await WriteSignedLockAsync(conn, tx, currentUser.InstitutionId, overrides, isLocked: false, ct);
        await tx.CommitAsync(ct);

        var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vault.AppendAsync(conn, new VaultAuditEntryInput(
            currentUser.InstitutionId, null, currentUser.UserId, "ROLE_POLICY_UNLOCKED",
            "SignedPolicyLock", currentUser.InstitutionId.ToString(), currentUser.ClientIp,
            """{"locked":false}"""), ct);

        return lockDto;
    }

    public async Task<bool> IsFeatureEnabledAsync(
        Guid institutionId,
        IReadOnlyList<string> roles,
        string featureCode,
        CancellationToken ct = default)
    {
        if (roles.Any(r => string.Equals(r, RoleCodes.SuperAdmin, StringComparison.OrdinalIgnoreCase)) &&
            featureCode.StartsWith("superadmin.", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var enabled = await GetEffectiveEnabledFeaturesForUserAsync(institutionId, roles, ct);
        return enabled.Contains(featureCode, StringComparer.OrdinalIgnoreCase);
    }

    public async Task<bool> IsSelfSignupEnabledForRoleAsync(Guid institutionId, string roleCode, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await LoadAndVerifyLockAsync(conn, institutionId, throwOnTamper: true, ct);

        var overrides = await LoadPolicyOverridesAsync(conn, institutionId, ct);
        var signupFeature = RoleFeatureCatalog.Features.FirstOrDefault(f =>
            string.Equals(f.RoleCode, roleCode, StringComparison.OrdinalIgnoreCase) &&
            f.FeatureCode.EndsWith(".self_signup", StringComparison.OrdinalIgnoreCase));

        if (signupFeature is null)
            return false;

        return overrides.TryGetValue((signupFeature.RoleCode, signupFeature.FeatureCode), out var val)
            ? val
            : signupFeature.DefaultEnabled;
    }

    public async Task<bool> IsTwoFactorRequiredForRoleAsync(Guid institutionId, string roleCode, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await LoadAndVerifyLockAsync(conn, institutionId, throwOnTamper: true, ct);

        var overrides = await LoadPolicyOverridesAsync(conn, institutionId, ct);
        var tfaFeature = RoleFeatureCatalog.Features.FirstOrDefault(f =>
            string.Equals(f.RoleCode, roleCode, StringComparison.OrdinalIgnoreCase) &&
            f.FeatureCode.EndsWith(".require_2fa", StringComparison.OrdinalIgnoreCase));

        if (tfaFeature is null)
            return true;

        return overrides.TryGetValue((tfaFeature.RoleCode, tfaFeature.FeatureCode), out var val)
            ? val
            : tfaFeature.DefaultEnabled;
    }

    public async Task<IReadOnlyList<string>> GetEffectiveEnabledFeaturesForUserAsync(
        Guid institutionId,
        IReadOnlyList<string> roles,
        CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await LoadAndVerifyLockAsync(conn, institutionId, throwOnTamper: true, ct);
        var overrides = await LoadPolicyOverridesAsync(conn, institutionId, ct);

        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var def in RoleFeatureCatalog.Features)
        {
            if (!roles.Any(r => string.Equals(r, def.RoleCode, StringComparison.OrdinalIgnoreCase)))
                continue;

            var enabled = overrides.TryGetValue((def.RoleCode, def.FeatureCode), out var val)
                ? val
                : def.DefaultEnabled;

            if (enabled || (string.Equals(def.RoleCode, RoleCodes.SuperAdmin, StringComparison.OrdinalIgnoreCase) &&
                            def.FeatureCode is "superadmin.control_plane" or "superadmin.policy_lock"))
            {
                result.Add(def.FeatureCode);
            }
        }

        return result.OrderBy(x => x, StringComparer.Ordinal).ToList();
    }

    private void RequireSuperAdmin()
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");

        if (!currentUser.HasPermission(PermissionCodes.SuperAdminFeaturesManage) &&
            !currentUser.Roles.Contains(RoleCodes.SuperAdmin, StringComparer.OrdinalIgnoreCase))
        {
            throw new ForbiddenDomainException("FORBIDDEN", "Only Super Admin may configure the role feature matrix.");
        }
    }

    private static async Task UpsertToggleAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        Guid institutionId,
        string roleCode,
        string featureCode,
        bool isEnabled,
        CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("""
            INSERT INTO security.role_feature_policies (id, institution_id, role_code, feature_code, is_enabled)
            VALUES (@id, @inst, @role, @feat, @en)
            ON CONFLICT (institution_id, role_code, feature_code) DO UPDATE SET
                is_enabled = EXCLUDED.is_enabled,
                updated_at = NOW();
            """, conn, tx);
        cmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
        cmd.Parameters.AddWithValue("inst", institutionId);
        cmd.Parameters.AddWithValue("role", roleCode);
        cmd.Parameters.AddWithValue("feat", featureCode);
        cmd.Parameters.AddWithValue("en", isEnabled);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<Dictionary<(string Role, string Feature), bool>> LoadPolicyOverridesAsync(
        NpgsqlConnection conn,
        Guid institutionId,
        CancellationToken ct,
        NpgsqlTransaction? tx = null)
    {
        var map = new Dictionary<(string, string), bool>();
        await using var cmd = new NpgsqlCommand("""
            SELECT role_code, feature_code, is_enabled
              FROM security.role_feature_policies
             WHERE institution_id = @inst;
            """, conn, tx);
        cmd.Parameters.AddWithValue("inst", institutionId);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            map[(r.GetString(0), r.GetString(1))] = r.GetBoolean(2);
        }
        return map;
    }

    private async Task<SignedPolicyLockDto> LoadAndVerifyLockAsync(
        NpgsqlConnection conn,
        Guid institutionId,
        bool throwOnTamper,
        CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("""
            SELECT is_locked, policy_payload_json, signature_base64, key_id, locked_at
              FROM security.signed_policy_locks
             WHERE institution_id = @inst;
            """, conn);
        cmd.Parameters.AddWithValue("inst", institutionId);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct))
        {
            return new SignedPolicyLockDto(false, true, null, null);
        }

        var isLocked = r.GetBoolean(0);
        var payloadJson = r.GetString(1);
        var sig = r.GetString(2);
        var keyId = r.GetString(3);
        var lockedAt = r.GetFieldValue<DateTimeOffset>(4);

        var isValid = !isLocked || licenseCrypto.VerifyPayload(payloadJson, sig);
        if (isLocked && !isValid && throwOnTamper)
        {
            throw new ForbiddenDomainException("POLICY_TAMPERED", "Role policy lock signature verification failed.");
        }

        return new SignedPolicyLockDto(isLocked, isValid, keyId, lockedAt);
    }

    private async Task<SignedPolicyLockDto> WriteSignedLockAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        Guid institutionId,
        IReadOnlyDictionary<(string Role, string Feature), bool> overrides,
        bool isLocked,
        CancellationToken ct)
    {
        var canonicalMap = RoleFeatureCatalog.Features
            .OrderBy(f => f.RoleCode, StringComparer.Ordinal)
            .ThenBy(f => f.FeatureCode, StringComparer.Ordinal)
            .Select(f => new
            {
                f.RoleCode,
                f.FeatureCode,
                Enabled = overrides.TryGetValue((f.RoleCode, f.FeatureCode), out var val) ? val : f.DefaultEnabled
            })
            .ToList();

        var payloadJson = JsonSerializer.Serialize(new { institutionId, features = canonicalMap }, CanonicalJsonOptions);
        var signature = licenseCrypto.SignPayload(payloadJson);
        var now = DateTimeOffset.UtcNow;

        await using var cmd = new NpgsqlCommand("""
            INSERT INTO security.signed_policy_locks (
                institution_id, is_locked, policy_payload_json, signature_base64, key_id, locked_by_user_id, locked_at
            ) VALUES (
                @inst, @locked, @payload, @sig, @kid, @actor, @now
            )
            ON CONFLICT (institution_id) DO UPDATE SET
                is_locked = EXCLUDED.is_locked,
                policy_payload_json = EXCLUDED.policy_payload_json,
                signature_base64 = EXCLUDED.signature_base64,
                key_id = EXCLUDED.key_id,
                locked_by_user_id = EXCLUDED.locked_by_user_id,
                locked_at = EXCLUDED.locked_at;
            """, conn, tx);
        cmd.Parameters.AddWithValue("inst", institutionId);
        cmd.Parameters.AddWithValue("locked", isLocked);
        cmd.Parameters.AddWithValue("payload", payloadJson);
        cmd.Parameters.AddWithValue("sig", signature);
        cmd.Parameters.AddWithValue("kid", licenseCrypto.KeyId);
        cmd.Parameters.AddWithValue("actor", currentUser.UserId);
        cmd.Parameters.AddWithValue("now", now);
        await cmd.ExecuteNonQueryAsync(ct);

        return new SignedPolicyLockDto(isLocked, true, licenseCrypto.KeyId, now);
    }

    private static RolePolicyMatrixDto BuildMatrix(
        Guid institutionId,
        SignedPolicyLockDto lockState,
        IReadOnlyDictionary<(string Role, string Feature), bool> overrides)
    {
        var groups = RoleFeatureCatalog.Roles.Select(role =>
        {
            var items = RoleFeatureCatalog.Features
                .Where(f => string.Equals(f.RoleCode, role.RoleCode, StringComparison.OrdinalIgnoreCase))
                .Select(f => new RoleFeatureItemDto(
                    f.FeatureCode,
                    f.RoleCode,
                    f.Category,
                    f.LabelEn,
                    f.LabelBn,
                    overrides.TryGetValue((f.RoleCode, f.FeatureCode), out var val) ? val : f.DefaultEnabled))
                .ToList();

            return new RolePolicyGroupDto(
                role.RoleCode,
                role.LabelEn,
                role.LabelBn,
                role.SummaryEn,
                role.SummaryBn,
                items);
        }).ToList();

        return new RolePolicyMatrixDto(institutionId, lockState, groups);
    }
}
