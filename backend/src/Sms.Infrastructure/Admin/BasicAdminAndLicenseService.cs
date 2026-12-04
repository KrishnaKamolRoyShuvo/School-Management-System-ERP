using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using QRCoder;
using Sms.Application.Admin;
using Sms.Application.Common.Exceptions;
using Sms.Application.Security;
using Sms.Contracts.Admin;
using Sms.Domain.Common;
using Sms.Domain.Licensing;
using Sms.Domain.Security;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Sms.Infrastructure.Vault;

namespace Sms.Infrastructure.Admin;

public sealed class BasicAdminAndLicenseService(
    SmsDbContext dbContext,
    ICurrentUserContext currentUser,
    ILicenseCryptoService licenseCrypto,
    IPasswordHasher passwordHasher,
    ITotpService totpService,
    AesGcmFieldEncryptionService encryptionService) : IBasicAdminService
{
    private static readonly JsonSerializerOptions CanonicalJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    public Task<SignedLicenseBundleDto> IssueSignedLicenseAsync(IssueSignedLicenseRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.SuperAdminFeaturesManage);

        var normalizedModules = request.EnabledModules
            .Select(m => m.Trim().ToUpperInvariant())
            .Where(m => !string.IsNullOrEmpty(m))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(m => m, StringComparer.Ordinal)
            .ToList();

        if (request.MaxBranches <= 0 || request.MaxStudents <= 0)
            throw new DomainRuleException("INVALID_LICENSE_LIMITS", "MaxBranches and MaxStudents must be positive.");

        var payload = new LicensePayloadDto(
            currentUser.InstitutionId,
            licenseCrypto.KeyId,
            normalizedModules,
            request.MaxBranches,
            request.MaxStudents,
            DateTimeOffset.UtcNow,
            request.ExpiresAtUtc);

        var payloadJson = JsonSerializer.Serialize(payload, CanonicalJsonOptions);
        var signature = licenseCrypto.SignPayload(payloadJson);

        return Task.FromResult(new SignedLicenseBundleDto(payloadJson, signature, licenseCrypto.KeyId, payload));
    }

    public async Task<LicenseStatusDto> InstallLicenseAsync(InstallLicenseRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.SuperAdminFeaturesManage);

        if (!licenseCrypto.VerifyPayload(request.PayloadJson, request.SignatureBase64))
            throw new DomainRuleException("INVALID_LICENSE_SIGNATURE", "License cryptographic signature verification failed.");

        LicensePayloadDto? payload;
        try
        {
            payload = JsonSerializer.Deserialize<LicensePayloadDto>(request.PayloadJson, CanonicalJsonOptions);
        }
        catch (JsonException)
        {
            throw new DomainRuleException("INVALID_LICENSE_PAYLOAD", "License payload JSON is malformed.");
        }

        if (payload is null || payload.InstitutionId != currentUser.InstitutionId)
            throw new DomainRuleException("LICENSE_INSTITUTION_MISMATCH", "License does not belong to this institution.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using (var cmd = new NpgsqlCommand("""
            INSERT INTO core.license_entitlements (
                id, institution_id, payload_json, signature_base64, key_id, installed_by_user_id
            ) VALUES (
                @id, @inst, @payload, @sig, @kid, @actor
            )
            ON CONFLICT (institution_id) DO UPDATE SET
                payload_json = EXCLUDED.payload_json,
                signature_base64 = EXCLUDED.signature_base64,
                key_id = EXCLUDED.key_id,
                installed_by_user_id = EXCLUDED.installed_by_user_id,
                updated_at = NOW();
            """, conn))
        {
            cmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.AddWithValue("payload", request.PayloadJson);
            cmd.Parameters.AddWithValue("sig", request.SignatureBase64.Trim());
            cmd.Parameters.AddWithValue("kid", request.KeyId.Trim());
            cmd.Parameters.AddWithValue("actor", currentUser.UserId);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vault.AppendAsync(conn, new VaultAuditEntryInput(
            currentUser.InstitutionId, null, currentUser.UserId, "LICENSE_INSTALLED_OR_UPGRADED",
            "LicenseEntitlement", currentUser.InstitutionId.ToString(), currentUser.ClientIp,
            $$"""{"modules":{{payload.EnabledModules.Count}},"maxBranches":{{payload.MaxBranches}}}"""), ct);

        return await EvaluateInstitutionLicenseAsync(currentUser.InstitutionId, ct);
    }

    public async Task<LicenseStatusDto> EvaluateInstitutionLicenseAsync(Guid institutionId, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        string? payloadJson = null;
        string? signatureBase64 = null;

        await using (var cmd = new NpgsqlCommand("""
            SELECT payload_json, signature_base64
              FROM core.license_entitlements
             WHERE institution_id = @inst;
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", institutionId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct))
            {
                payloadJson = r.GetString(0);
                signatureBase64 = r.GetString(1);
            }
        }

        if (payloadJson is null || signatureBase64 is null)
        {
            return new LicenseStatusDto(
                HasInstalledLicense: false,
                IsSignatureValid: true,
                IsExpired: false,
                MaxBranches: int.MaxValue,
                MaxStudents: int.MaxValue,
                ExpiresAtUtc: null,
                EnabledModules: ModuleCatalog.AllOptionalModules);
        }

        var isSigValid = licenseCrypto.VerifyPayload(payloadJson, signatureBase64);
        if (!isSigValid)
        {
            return new LicenseStatusDto(
                HasInstalledLicense: true,
                IsSignatureValid: false,
                IsExpired: false,
                MaxBranches: 0,
                MaxStudents: 0,
                ExpiresAtUtc: null,
                EnabledModules: []);
        }

        var payload = JsonSerializer.Deserialize<LicensePayloadDto>(payloadJson, CanonicalJsonOptions)!;
        var isExpired = payload.ExpiresAtUtc <= DateTimeOffset.UtcNow;

        return new LicenseStatusDto(
            HasInstalledLicense: true,
            IsSignatureValid: true,
            IsExpired: isExpired,
            MaxBranches: payload.MaxBranches,
            MaxStudents: payload.MaxStudents,
            ExpiresAtUtc: payload.ExpiresAtUtc,
            EnabledModules: isExpired ? [] : payload.EnabledModules);
    }

    public async Task<BasicAdminWorkspaceDto> GetWorkspaceAsync(CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.AdminSettingsManage);

        var license = await EvaluateInstitutionLicenseAsync(currentUser.InstitutionId, ct);
        if (license.HasInstalledLicense && !license.IsSignatureValid)
            throw new ForbiddenDomainException("LICENSE_TAMPERED", "License signature verification failed.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        string instEn = string.Empty, instBn = string.Empty, quietHours = string.Empty;
        await using (var instCmd = new NpgsqlCommand("""
            SELECT name_en, name_bn, quiet_hours_rule
              FROM core.institutions
             WHERE id = @inst;
            """, conn))
        {
            instCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await instCmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct))
            {
                instEn = r.GetString(0);
                instBn = r.GetString(1);
                quietHours = r.GetString(2);
            }
        }

        var entitledCodes = await LoadEntitledModulesAsync(conn, license, ct);
        var savedSettings = new Dictionary<string, (bool Enabled, string Json)>(StringComparer.OrdinalIgnoreCase);

        await using (var setCmd = new NpgsqlCommand("""
            SELECT module_code, is_enabled_by_admin, settings_json::text
              FROM core.basic_admin_module_settings
             WHERE institution_id = @inst AND branch_id IS NULL;
            """, conn))
        {
            setCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var sr = await setCmd.ExecuteReaderAsync(ct);
            while (await sr.ReadAsync(ct))
                savedSettings[sr.GetString(0)] = (sr.GetBoolean(1), sr.GetString(2));
        }

        var moduleItems = entitledCodes
            .Select(code => savedSettings.TryGetValue(code, out var s)
                ? new BasicAdminModuleItemDto(code, s.Enabled, s.Json)
                : new BasicAdminModuleItemDto(code, true, "{}"))
            .ToList();

        var pendingJobsCount = 0;
        await using (var jobCmd = new NpgsqlCommand("""
            SELECT COUNT(*)
              FROM core.job_records
             WHERE institution_id = @inst
               AND status IN ('Pending', 'Failed')
               AND (branch_id IS NULL OR @hasAllBranches OR branch_id = ANY(@branches));
            """, conn))
        {
            jobCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            jobCmd.Parameters.AddWithValue("hasAllBranches", currentUser.AllowedBranchIds.Count == 0);
            jobCmd.Parameters.AddWithValue("branches", currentUser.AllowedBranchIds.ToArray());
            pendingJobsCount = Convert.ToInt32(await jobCmd.ExecuteScalarAsync(ct));
        }

        var accessibleBranches = new List<AdminBranchOptionDto>();
        await using (var brCmd = new NpgsqlCommand("""
            SELECT id, branch_code, name_en, name_bn
              FROM core.branches
             WHERE institution_id = @inst AND is_active = TRUE
             ORDER BY created_at ASC;
            """, conn))
        {
            brCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var br = await brCmd.ExecuteReaderAsync(ct);
            while (await br.ReadAsync(ct))
            {
                var bid = br.GetGuid(0);
                if (currentUser.CanAccessBranch(bid))
                {
                    accessibleBranches.Add(new AdminBranchOptionDto(
                        bid, br.GetString(1), br.GetString(2), br.GetString(3)));
                }
            }
        }

        return new BasicAdminWorkspaceDto(
            instEn, instBn, quietHours, license, moduleItems, pendingJobsCount, accessibleBranches);
    }

    public async Task<BasicAdminModuleItemDto> UpdateModuleSettingsAsync(
        string moduleCode,
        UpdateBasicAdminModuleSettingsRequest request,
        CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.AdminSettingsManage);

        if (request.BranchId.HasValue && !currentUser.CanAccessBranch(request.BranchId.Value))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        var normalizedCode = (moduleCode ?? string.Empty).Trim().ToUpperInvariant();
        var license = await EvaluateInstitutionLicenseAsync(currentUser.InstitutionId, ct);
        if (license.HasInstalledLicense && !license.IsSignatureValid)
            throw new ForbiddenDomainException("LICENSE_TAMPERED", "License signature verification failed.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var entitled = await LoadEntitledModulesAsync(conn, license, ct);
        if (!entitled.Contains(normalizedCode, StringComparer.OrdinalIgnoreCase))
            throw new ForbiddenDomainException("MODULE_NOT_ENTITLED", $"Module '{normalizedCode}' is not licensed or enabled by Super Admin.");

        try
        {
            using var _ = JsonDocument.Parse(string.IsNullOrWhiteSpace(request.SettingsJson) ? "{}" : request.SettingsJson);
        }
        catch (JsonException)
        {
            throw new DomainRuleException("INVALID_SETTINGS_JSON", "SettingsJson must be valid JSON.");
        }

        var jsonText = string.IsNullOrWhiteSpace(request.SettingsJson) ? "{}" : request.SettingsJson.Trim();

        await using (var cmd = new NpgsqlCommand("""
            INSERT INTO core.basic_admin_module_settings (
                id, institution_id, branch_id, module_code, is_enabled_by_admin, settings_json, updated_by_user_id
            ) VALUES (
                @id, @inst, CAST(@branch AS uuid), @mod, @en, @json::jsonb, @actor
            )
            ON CONFLICT (
                institution_id,
                COALESCE(branch_id, '00000000-0000-0000-0000-000000000000'::uuid),
                module_code
            ) DO UPDATE SET
                is_enabled_by_admin = EXCLUDED.is_enabled_by_admin,
                settings_json = EXCLUDED.settings_json,
                updated_by_user_id = EXCLUDED.updated_by_user_id,
                updated_at = NOW();
            """, conn))
        {
            cmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.Add(new NpgsqlParameter("branch", NpgsqlDbType.Uuid) { Value = (object?)request.BranchId ?? DBNull.Value });
            cmd.Parameters.AddWithValue("mod", normalizedCode);
            cmd.Parameters.AddWithValue("en", request.IsEnabledByAdmin);
            cmd.Parameters.AddWithValue("json", jsonText);
            cmd.Parameters.AddWithValue("actor", currentUser.UserId);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vault.AppendAsync(conn, new VaultAuditEntryInput(
            currentUser.InstitutionId, request.BranchId, currentUser.UserId, "BASIC_ADMIN_MODULE_UPDATED",
            "BasicAdminModuleSettings", normalizedCode, currentUser.ClientIp,
            $$"""{"module":"{{normalizedCode}}","enabled":{{request.IsEnabledByAdmin.ToString().ToLowerInvariant()}}}"""), ct);

        return new BasicAdminModuleItemDto(normalizedCode, request.IsEnabledByAdmin, jsonText);
    }

    public async Task<IReadOnlyList<BasicAdminUserDto>> ListSchoolUsersAsync(CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.AdminUsersManage);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var users = new List<BasicAdminUserDto>();
        await using var cmd = new NpgsqlCommand("""
            SELECT u.id, u.username, r.code, ubs.branch_id, u.is_active,
                   u.full_name_en, u.full_name_bn, u.email, b.branch_code
              FROM security.user_accounts u
              JOIN security.user_roles ur ON ur.user_id = u.id
              JOIN security.roles r ON r.id = ur.role_id
              LEFT JOIN security.user_branch_scopes ubs ON ubs.user_id = u.id
              LEFT JOIN core.branches b ON b.id = ubs.branch_id
             WHERE u.institution_id = @inst
             ORDER BY u.created_at DESC
             LIMIT 200;
            """, conn);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var branchId = r.IsDBNull(3) ? Guid.Empty : r.GetGuid(3);
            if (branchId != Guid.Empty && !currentUser.CanAccessBranch(branchId))
                continue;

            users.Add(new BasicAdminUserDto(
                UserId: r.GetGuid(0),
                Username: r.GetString(1),
                RoleCode: r.GetString(2),
                BranchId: branchId,
                IsActive: r.GetBoolean(4),
                FullNameEn: r.GetString(5),
                FullNameBn: r.GetString(6),
                Email: r.GetString(7),
                BranchCode: r.IsDBNull(8) ? null : r.GetString(8),
                TotpSecretBase32: null,
                TotpQrDataUri: null));
        }

        return users;
    }

    public async Task<BasicAdminUserDto> CreateSchoolUserAsync(CreateBasicAdminUserRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.AdminUsersManage);
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        var roleCode = (request.RoleCode ?? string.Empty).Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < 10)
            throw new DomainRuleException("WEAK_SECRET", "Password must be at least 10 characters.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        if (!LicenseEntitlementEvaluator.ValidateNonSuperAdminRoleAssignment([roleCode]))
        {
            var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
            await vault.AppendAsync(conn, new VaultAuditEntryInput(
                currentUser.InstitutionId, request.BranchId, currentUser.UserId, "PRIVILEGE_ESCALATION_ATTEMPT",
                "UserAccount", request.Username.Trim(), currentUser.ClientIp,
                $$"""{"attemptedRole":"{{roleCode}}"}"""), ct);

            throw new ForbiddenDomainException("PRIVILEGE_ESCALATION_BLOCKED",
                "Basic Admin cannot assign SUPER_ADMIN or elevated vendor roles.");
        }

        Guid roleId;
        await using (var roleCmd = new NpgsqlCommand("""
            SELECT r.id,
                   EXISTS (
                       SELECT 1 FROM security.role_permissions rp
                        WHERE rp.role_id = r.id AND rp.permission_code LIKE 'superadmin.%'
                   )
              FROM security.roles r
             WHERE r.institution_id = @inst AND r.code = @code;
            """, conn))
        {
            roleCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            roleCmd.Parameters.AddWithValue("code", roleCode);
            await using var rr = await roleCmd.ExecuteReaderAsync(ct);
            if (!await rr.ReadAsync(ct))
                throw new DomainRuleException("ROLE_NOT_FOUND", $"Role '{roleCode}' not found.", 404);
            roleId = rr.GetGuid(0);
            if (rr.GetBoolean(1))
                throw new ForbiddenDomainException("PRIVILEGE_ESCALATION_BLOCKED",
                    "Basic Admin cannot assign a role containing superadmin.* permissions.");
        }

        var userId = Guid.CreateVersion7();
        var passwordHash = passwordHasher.HashSecret(request.Password);
        var rawTotp = totpService.GenerateBase32Secret();
        var totpEncrypted = encryptionService.Encrypt(rawTotp);
        var normalizedUsername = request.Username.Trim().ToLowerInvariant();
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var fullNameEn = request.FullNameEn.Trim();
        var fullNameBn = request.FullNameBn.Trim();

        string? branchCode = null;
        await using (var bcCmd = new NpgsqlCommand("SELECT branch_code FROM core.branches WHERE id = @bid;", conn))
        {
            bcCmd.Parameters.AddWithValue("bid", request.BranchId);
            branchCode = (await bcCmd.ExecuteScalarAsync(ct))?.ToString();
        }

        await using var tx = await conn.BeginTransactionAsync(ct);
        try
        {
            await using var userCmd = new NpgsqlCommand("""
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
                INSERT INTO security.user_branch_scopes (user_id, branch_id) VALUES (@id, @bid);
                """, conn, tx);
            userCmd.Parameters.AddWithValue("id", userId);
            userCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            userCmd.Parameters.AddWithValue("uname", normalizedUsername);
            userCmd.Parameters.AddWithValue("email", normalizedEmail);
            userCmd.Parameters.AddWithValue("phone", request.PhoneE164.Trim());
            userCmd.Parameters.AddWithValue("en", fullNameEn);
            userCmd.Parameters.AddWithValue("bn", fullNameBn);
            userCmd.Parameters.AddWithValue("pwd", passwordHash);
            userCmd.Parameters.AddWithValue("totp", totpEncrypted);
            userCmd.Parameters.AddWithValue("rid", roleId);
            userCmd.Parameters.AddWithValue("bid", request.BranchId);
            await userCmd.ExecuteNonQueryAsync(ct);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            throw new ConflictDomainException("USER_ALREADY_EXISTS", "Username or email already exists.");
        }

        await tx.CommitAsync(ct);
        var totpUri = totpService.BuildOtpAuthUri("SchoolManagementERP", normalizedEmail, rawTotp);
        return new BasicAdminUserDto(
            UserId: userId,
            Username: normalizedUsername,
            RoleCode: roleCode,
            BranchId: request.BranchId,
            IsActive: true,
            FullNameEn: fullNameEn,
            FullNameBn: fullNameBn,
            Email: normalizedEmail,
            BranchCode: branchCode,
            TotpSecretBase32: rawTotp,
            TotpQrDataUri: RenderQrDataUri(totpUri));
    }

    private static string RenderQrDataUri(string payload)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
        using var pngQr = new PngByteQRCode(data);
        var bytes = pngQr.GetGraphic(5);
        return $"data:image/png;base64,{Convert.ToBase64String(bytes)}";
    }

    public async Task<IReadOnlyList<TroubleshootingJobDto>> ListTroubleshootingJobsAsync(CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.AdminSettingsManage);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var jobs = new List<TroubleshootingJobDto>();
        await using var cmd = new NpgsqlCommand("""
            SELECT id, branch_id, job_type, status, attempt_count, max_attempts, next_run_at
              FROM core.job_records
             WHERE institution_id = @inst
               AND (branch_id IS NULL OR @hasAllBranches OR branch_id = ANY(@branches))
             ORDER BY created_at DESC
             LIMIT 50;
            """, conn);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        cmd.Parameters.AddWithValue("hasAllBranches", currentUser.AllowedBranchIds.Count == 0);
        cmd.Parameters.AddWithValue("branches", currentUser.AllowedBranchIds.ToArray());

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            jobs.Add(new TroubleshootingJobDto(
                r.GetGuid(0),
                r.IsDBNull(1) ? null : r.GetGuid(1),
                r.GetString(2),
                r.GetString(3),
                r.GetInt32(4),
                r.GetInt32(5),
                r.GetFieldValue<DateTimeOffset>(6)));
        }

        return jobs;
    }

    public async Task<TroubleshootingJobDto> RetryJobAsync(Guid jobId, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.AdminSettingsManage);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand("""
            UPDATE core.job_records
               SET status = 'Pending',
                   next_run_at = NOW(),
                   updated_at = NOW()
             WHERE id = @jid
               AND institution_id = @inst
               AND (branch_id IS NULL OR @hasAllBranches OR branch_id = ANY(@branches))
            RETURNING branch_id, job_type, status, attempt_count, max_attempts, next_run_at;
            """, conn);
        cmd.Parameters.AddWithValue("jid", jobId);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        cmd.Parameters.AddWithValue("hasAllBranches", currentUser.AllowedBranchIds.Count == 0);
        cmd.Parameters.AddWithValue("branches", currentUser.AllowedBranchIds.ToArray());

        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct))
            throw new DomainRuleException("JOB_NOT_FOUND", "Troubleshooting job not found in your branch scope.", 404);

        return new TroubleshootingJobDto(
            jobId,
            r.IsDBNull(0) ? null : r.GetGuid(0),
            r.GetString(1),
            r.GetString(2),
            r.GetInt32(3),
            r.GetInt32(4),
            r.GetFieldValue<DateTimeOffset>(5));
    }

    private async Task<IReadOnlyList<string>> LoadEntitledModulesAsync(
        NpgsqlConnection conn,
        LicenseStatusDto license,
        CancellationToken ct)
    {
        var disabledBySuperAdmin = new List<string>();
        await using (var cmd = new NpgsqlCommand("""
            SELECT module_code
              FROM core.feature_flags
             WHERE institution_id = @inst AND branch_id IS NULL AND is_enabled = FALSE;
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                disabledBySuperAdmin.Add(r.GetString(0));
        }

        return LicenseEntitlementEvaluator.IntersectBasicAdminModules(license.EnabledModules, disabledBySuperAdmin);
    }

    private void RequirePermission(string permissionCode)
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");
        if (!currentUser.HasPermission(permissionCode))
            throw new ForbiddenDomainException("PERMISSION_DENIED", $"Missing permission: {permissionCode}");
    }
}
