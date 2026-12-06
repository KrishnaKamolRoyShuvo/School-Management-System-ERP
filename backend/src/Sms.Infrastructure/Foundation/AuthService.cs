using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Sms.Application.Common.Exceptions;
using Sms.Application.Security;
using Sms.Contracts.Foundation;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Sms.Infrastructure.Vault;

namespace Sms.Infrastructure.Foundation;

public sealed class AuthService(
    SmsDbContext dbContext,
    IPasswordHasher passwordHasher,
    ITotpService totpService,
    AesGcmFieldEncryptionService encryptionService,
    JwtTokenService jwtTokenService,
    ICurrentUserContext currentUser,
    IConfiguration configuration,
    IRolePolicyService rolePolicyService) : IAuthService
{
    private const int MaxFailedAttempts = 5;

    public async Task<AuthIssueResult> LoginAsync(LoginRequest request, string? clientIp, CancellationToken ct = default)
    {
        var identifier = (request.UsernameOrEmail ?? string.Empty).Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(identifier) || string.IsNullOrEmpty(request.Password))
        {
            throw new UnauthorizedDomainException("INVALID_CREDENTIALS", "Invalid username or password.");
        }

        var clientType = request.ClientType == "MobileJwt" ? "MobileJwt" : "WebCookie";

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        Guid? scopedInstitutionId = null;
        if (!string.IsNullOrWhiteSpace(request.WorkspaceCode))
        {
            await using var wsCmd = new NpgsqlCommand(
                "SELECT institution_id FROM core.demo_workspaces WHERE workspace_code = @wcode;", conn);
            wsCmd.Parameters.AddWithValue("wcode", request.WorkspaceCode.Trim().ToUpperInvariant());
            var wsScalar = await wsCmd.ExecuteScalarAsync(ct);
            if (wsScalar is not Guid wsInst)
            {
                throw new UnauthorizedDomainException("WORKSPACE_NOT_FOUND", "Demo workspace not found. Please refresh to start a new demo session.");
            }
            scopedInstitutionId = wsInst;
        }

        Guid userId;
        Guid institutionId;
        string username;
        string pwHash;
        bool isActive;
        bool twoFactorEnabled;
        string twoFactorChannel;
        int failedCount;
        DateTimeOffset? lockoutUntil;

        await using (var userCmd = new NpgsqlCommand("""
            SELECT id, institution_id, username, password_hash, is_active,
                   two_factor_enabled, two_factor_channel, failed_login_attempts, lockout_until
              FROM security.user_accounts
             WHERE (username = @id OR email = @id)
               AND (@wsInst IS NULL OR institution_id = @wsInst)
             ORDER BY created_at DESC
             LIMIT 1;
            """, conn))
        {
            userCmd.Parameters.AddWithValue("id", identifier);
            userCmd.Parameters.Add(new NpgsqlParameter("wsInst", NpgsqlTypes.NpgsqlDbType.Uuid) { Value = (object?)scopedInstitutionId ?? DBNull.Value });
            await using var reader = await userCmd.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct))
            {
                await RecordVaultEventAsync(conn, Guid.Empty, null, "LOGIN_FAILED_UNKNOWN_USER", identifier, clientIp, ct);
                throw new UnauthorizedDomainException("INVALID_CREDENTIALS", "Invalid username or password.");
            }

            userId = reader.GetGuid(0);
            institutionId = reader.GetGuid(1);
            username = reader.GetString(2);
            pwHash = reader.GetString(3);
            isActive = reader.GetBoolean(4);
            twoFactorEnabled = reader.GetBoolean(5);
            twoFactorChannel = reader.GetString(6);
            failedCount = reader.GetInt32(7);
            lockoutUntil = reader.IsDBNull(8) ? null : reader.GetFieldValue<DateTimeOffset>(8);
        }

        if (!isActive)
        {
            throw new ForbiddenDomainException("ACCOUNT_DISABLED", "This account has been disabled by an administrator.");
        }

        if (lockoutUntil.HasValue && lockoutUntil.Value > DateTimeOffset.UtcNow)
        {
            throw new ForbiddenDomainException("ACCOUNT_LOCKED", "Account temporarily locked due to repeated failed attempts.");
        }

        if (!passwordHasher.VerifySecret(request.Password, pwHash))
        {
            var nextFailures = failedCount + 1;
            DateTimeOffset? nextLock = nextFailures >= MaxFailedAttempts ? DateTimeOffset.UtcNow.AddMinutes(15) : null;

            await using var failCmd = new NpgsqlCommand("""
                UPDATE security.user_accounts
                   SET failed_login_attempts = @cnt,
                       lockout_until = @lock
                 WHERE id = @uid;
                """, conn);
            failCmd.Parameters.AddWithValue("cnt", nextFailures);
            failCmd.Parameters.AddWithValue("lock", (object?)nextLock ?? DBNull.Value);
            failCmd.Parameters.AddWithValue("uid", userId);
            await failCmd.ExecuteNonQueryAsync(ct);

            await RecordVaultEventAsync(conn, institutionId, userId, "LOGIN_FAILED_BAD_PASSWORD", username, clientIp, ct);
            throw new UnauthorizedDomainException("INVALID_CREDENTIALS", "Invalid username or password.");
        }

        // Reset failure counters on valid password
        await using (var resetCmd = new NpgsqlCommand("""
            UPDATE security.user_accounts
               SET failed_login_attempts = 0,
                   lockout_until = NULL,
                   last_login_at = NOW()
             WHERE id = @uid;
            """, conn))
        {
            resetCmd.Parameters.AddWithValue("uid", userId);
            await resetCmd.ExecuteNonQueryAsync(ct);
        }

        // Enforce selected role portal match if ExpectedRoleCode is specified
        string? primaryRole = null;
        await using (var roleCmd = new NpgsqlCommand("""
            SELECT r.code
              FROM security.user_roles ur
              JOIN security.roles r ON r.id = ur.role_id
             WHERE ur.user_id = @uid;
            """, conn))
        {
            roleCmd.Parameters.AddWithValue("uid", userId);
            var userRoles = new List<string>();
            await using var rr = await roleCmd.ExecuteReaderAsync(ct);
            while (await rr.ReadAsync(ct))
                userRoles.Add(rr.GetString(0));
            primaryRole = userRoles.FirstOrDefault();

            if (!string.IsNullOrWhiteSpace(request.ExpectedRoleCode))
            {
                var expected = request.ExpectedRoleCode.Trim().ToUpperInvariant();
                if (!userRoles.Any(r => string.Equals(r, expected, StringComparison.OrdinalIgnoreCase)))
                {
                    throw new ForbiddenDomainException("ROLE_MISMATCH",
                        $"This account does not have the '{expected}' role. Please log in under your assigned role portal.");
                }
                primaryRole = expected;
            }
        }

        var effectiveRequire2Fa = twoFactorEnabled;
        if (effectiveRequire2Fa && !string.IsNullOrEmpty(primaryRole))
        {
            effectiveRequire2Fa = await rolePolicyService.IsTwoFactorRequiredForRoleAsync(institutionId, primaryRole, ct);
        }

        var sessionId = Guid.CreateVersion7();
        var familyId = Guid.CreateVersion7();
        var rawToken = JwtTokenService.GenerateOpaqueToken();
        var tokenHash = JwtTokenService.HashToken(rawToken);
        var expiresAt = DateTimeOffset.UtcNow.AddHours(effectiveRequire2Fa ? 0.25 : 12);
        var ipBlind = string.IsNullOrWhiteSpace(clientIp) ? null : encryptionService.ComputeBlindHash(clientIp);

        await using (var sessCmd = new NpgsqlCommand("""
            INSERT INTO security.user_sessions (
                id, family_id, institution_id, user_id, client_type,
                token_hash, is_2fa_verified, ip_blind_hash, expires_at
            ) VALUES (
                @id, @fam, @inst, @uid, @ctype,
                @thash, @is2fa, @ip, @exp
            );
            """, conn))
        {
            sessCmd.Parameters.AddWithValue("id", sessionId);
            sessCmd.Parameters.AddWithValue("fam", familyId);
            sessCmd.Parameters.AddWithValue("inst", institutionId);
            sessCmd.Parameters.AddWithValue("uid", userId);
            sessCmd.Parameters.AddWithValue("ctype", clientType);
            sessCmd.Parameters.AddWithValue("thash", tokenHash);
            sessCmd.Parameters.AddWithValue("is2fa", !effectiveRequire2Fa);
            sessCmd.Parameters.AddWithValue("ip", (object?)ipBlind ?? DBNull.Value);
            sessCmd.Parameters.AddWithValue("exp", expiresAt);
            await sessCmd.ExecuteNonQueryAsync(ct);
        }

        if (effectiveRequire2Fa)
        {
            return new AuthIssueResult(
                new LoginResponse(true, sessionId, twoFactorChannel, null, null, null),
                WebSessionCookieToken: null);
        }

        var profile = await LoadProfileByUserIdAsync(conn, userId, ct);
        if (clientType == "MobileJwt")
        {
            var accessJwt = jwtTokenService.IssueMobileAccessToken(userId, sessionId, institutionId, username);
            return new AuthIssueResult(
                new LoginResponse(false, sessionId, null, profile, accessJwt, rawToken),
                WebSessionCookieToken: null);
        }

        return new AuthIssueResult(
            new LoginResponse(false, sessionId, null, profile, null, null),
            WebSessionCookieToken: rawToken);
    }

    public async Task<AuthIssueResult> VerifyTwoFactorAsync(VerifyTwoFactorRequest request, string? clientIp, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        Guid userId;
        Guid institutionId;
        string clientType;
        byte[]? totpEncrypted;
        DateTimeOffset expiresAt;
        DateTimeOffset? revokedAt;

        await using (var cmd = new NpgsqlCommand("""
            SELECT s.user_id, s.institution_id, s.client_type, s.expires_at, s.revoked_at, u.totp_secret_encrypted
              FROM security.user_sessions s
              JOIN security.user_accounts u ON u.id = s.user_id
             WHERE s.id = @sid AND u.is_active = TRUE;
            """, conn))
        {
            cmd.Parameters.AddWithValue("sid", request.PendingSessionId);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct))
            {
                throw new UnauthorizedDomainException("INVALID_2FA_SESSION", "2FA session expired or invalid.");
            }

            userId = reader.GetGuid(0);
            institutionId = reader.GetGuid(1);
            clientType = reader.GetString(2);
            expiresAt = reader.GetFieldValue<DateTimeOffset>(3);
            revokedAt = reader.IsDBNull(4) ? null : reader.GetFieldValue<DateTimeOffset>(4);
            totpEncrypted = reader.IsDBNull(5) ? null : (byte[])reader[5];
        }

        if (revokedAt.HasValue || expiresAt <= DateTimeOffset.UtcNow || totpEncrypted is null)
        {
            throw new UnauthorizedDomainException("INVALID_2FA_SESSION", "2FA session expired or invalid.");
        }

        var secretBase32 = encryptionService.Decrypt(totpEncrypted);
        var isDemoMode = bool.TryParse(configuration["DEMO_MODE"], out var dm) && dm;
        var isDemoBypass = false;
        if (isDemoMode && string.Equals(request.TotpCode?.Trim(), DemoWorkspaceService.DemoBypassCode, StringComparison.Ordinal))
        {
            await using var wsChk = new NpgsqlCommand(
                "SELECT EXISTS (SELECT 1 FROM core.demo_workspaces WHERE institution_id = @inst);", conn);
            wsChk.Parameters.AddWithValue("inst", institutionId);
            isDemoBypass = Convert.ToBoolean(await wsChk.ExecuteScalarAsync(ct));
        }

        if (!isDemoBypass && !totpService.VerifyCode(secretBase32, request.TotpCode ?? string.Empty))
        {
            await RecordVaultEventAsync(conn, institutionId, userId, "LOGIN_2FA_FAILED", userId.ToString(), clientIp, ct);
            throw new UnauthorizedDomainException("INVALID_TOTP_CODE", "The 6-digit authenticator code is invalid.");
        }

        var rawToken = JwtTokenService.GenerateOpaqueToken();
        var tokenHash = JwtTokenService.HashToken(rawToken);
        var nextExpiry = DateTimeOffset.UtcNow.AddDays(clientType == "MobileJwt" ? 14 : 1);

        await using (var updateCmd = new NpgsqlCommand("""
            UPDATE security.user_sessions
               SET is_2fa_verified = TRUE,
                   token_hash = @thash,
                   expires_at = @exp
             WHERE id = @sid;
            """, conn))
        {
            updateCmd.Parameters.AddWithValue("thash", tokenHash);
            updateCmd.Parameters.AddWithValue("exp", nextExpiry);
            updateCmd.Parameters.AddWithValue("sid", request.PendingSessionId);
            await updateCmd.ExecuteNonQueryAsync(ct);
        }

        var profile = await LoadProfileByUserIdAsync(conn, userId, ct)
            ?? throw new UnauthorizedDomainException("USER_NOT_FOUND", "User not found.");

        await RecordVaultEventAsync(conn, institutionId, userId, "LOGIN_SUCCESS_2FA", profile.Username, clientIp, ct);

        if (clientType == "MobileJwt")
        {
            var accessJwt = jwtTokenService.IssueMobileAccessToken(userId, request.PendingSessionId, institutionId, profile.Username);
            return new AuthIssueResult(
                new LoginResponse(false, request.PendingSessionId, null, profile, accessJwt, rawToken),
                WebSessionCookieToken: null);
        }

        return new AuthIssueResult(
            new LoginResponse(false, request.PendingSessionId, null, profile, null, null),
            WebSessionCookieToken: rawToken);
    }

    public async Task<AuthIssueResult> RefreshMobileTokenAsync(RefreshTokenRequest request, string? clientIp, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            throw new UnauthorizedDomainException("INVALID_REFRESH_TOKEN", "Refresh token is required.");
        }

        var presentedHash = JwtTokenService.HashToken(request.RefreshToken.Trim());
        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        Guid sessionId;
        Guid familyId;
        Guid userId;
        Guid institutionId;
        DateTimeOffset expiresAt;
        DateTimeOffset? consumedAt;
        DateTimeOffset? revokedAt;

        await using (var findCmd = new NpgsqlCommand("""
            SELECT s.id, s.family_id, s.user_id, s.institution_id, s.expires_at, s.consumed_at, s.revoked_at
              FROM security.user_sessions s
              JOIN security.user_accounts u ON u.id = s.user_id
             WHERE s.token_hash = @hash
               AND s.client_type = 'MobileJwt'
               AND s.is_2fa_verified = TRUE
               AND u.is_active = TRUE
               FOR UPDATE OF s;
            """, conn, tx))
        {
            findCmd.Parameters.AddWithValue("hash", presentedHash);
            await using var reader = await findCmd.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct))
            {
                throw new UnauthorizedDomainException("INVALID_REFRESH_TOKEN", "Refresh token is invalid or revoked.");
            }

            sessionId = reader.GetGuid(0);
            familyId = reader.GetGuid(1);
            userId = reader.GetGuid(2);
            institutionId = reader.GetGuid(3);
            expiresAt = reader.GetFieldValue<DateTimeOffset>(4);
            consumedAt = reader.IsDBNull(5) ? null : reader.GetFieldValue<DateTimeOffset>(5);
            revokedAt = reader.IsDBNull(6) ? null : reader.GetFieldValue<DateTimeOffset>(6);
        }

        // Reuse detection: if an already-rotated refresh token is replayed, revoke the entire session family!
        if (consumedAt.HasValue || revokedAt.HasValue || expiresAt <= DateTimeOffset.UtcNow)
        {
            await using var revokeFamilyCmd = new NpgsqlCommand("""
                UPDATE security.user_sessions
                   SET revoked_at = NOW()
                 WHERE family_id = @fam AND revoked_at IS NULL;
                """, conn, tx);
            revokeFamilyCmd.Parameters.AddWithValue("fam", familyId);
            await revokeFamilyCmd.ExecuteNonQueryAsync(ct);
            await tx.CommitAsync(ct);

            await RecordVaultEventAsync(conn, institutionId, userId, "MOBILE_REFRESH_REUSE_REVOKED", familyId.ToString(), clientIp, ct);
            throw new UnauthorizedDomainException("REFRESH_TOKEN_REUSED", "Session revoked for security due to token reuse or expiration.");
        }

        await using (var markConsumedCmd = new NpgsqlCommand("""
            UPDATE security.user_sessions SET consumed_at = NOW() WHERE id = @sid;
            """, conn, tx))
        {
            markConsumedCmd.Parameters.AddWithValue("sid", sessionId);
            await markConsumedCmd.ExecuteNonQueryAsync(ct);
        }

        var nextSessionId = Guid.CreateVersion7();
        var nextRefreshToken = JwtTokenService.GenerateOpaqueToken();
        var nextHash = JwtTokenService.HashToken(nextRefreshToken);

        await using (var insertNextCmd = new NpgsqlCommand("""
            INSERT INTO security.user_sessions (
                id, family_id, institution_id, user_id, client_type,
                token_hash, is_2fa_verified, expires_at
            ) VALUES (
                @id, @fam, @inst, @uid, 'MobileJwt',
                @hash, TRUE, @exp
            );
            """, conn, tx))
        {
            insertNextCmd.Parameters.AddWithValue("id", nextSessionId);
            insertNextCmd.Parameters.AddWithValue("fam", familyId);
            insertNextCmd.Parameters.AddWithValue("inst", institutionId);
            insertNextCmd.Parameters.AddWithValue("uid", userId);
            insertNextCmd.Parameters.AddWithValue("hash", nextHash);
            insertNextCmd.Parameters.AddWithValue("exp", DateTimeOffset.UtcNow.AddDays(14));
            await insertNextCmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);

        var profile = await LoadProfileByUserIdAsync(conn, userId, ct)
            ?? throw new UnauthorizedDomainException("USER_NOT_FOUND", "User not found.");

        var accessJwt = jwtTokenService.IssueMobileAccessToken(userId, nextSessionId, institutionId, profile.Username);
        return new AuthIssueResult(
            new LoginResponse(false, nextSessionId, null, profile, accessJwt, nextRefreshToken),
            WebSessionCookieToken: null);
    }

    public async Task LogoutAsync(Guid sessionId, Guid userId, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand("""
            UPDATE security.user_sessions
               SET revoked_at = NOW()
             WHERE id = @sid AND user_id = @uid AND revoked_at IS NULL;
            """, conn);
        cmd.Parameters.AddWithValue("sid", sessionId);
        cmd.Parameters.AddWithValue("uid", userId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task DisableUserAsync(Guid targetUserId, string reason, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainRuleException("REASON_REQUIRED", "A reason is required to disable a user.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        await using (var disableCmd = new NpgsqlCommand("""
            UPDATE security.user_accounts
               SET is_active = FALSE, updated_at = NOW()
             WHERE id = @uid AND institution_id = @inst;
            UPDATE security.user_sessions
               SET revoked_at = NOW()
             WHERE user_id = @uid AND institution_id = @inst AND revoked_at IS NULL;
            """, conn, tx))
        {
            disableCmd.Parameters.AddWithValue("uid", targetUserId);
            disableCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await disableCmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
        await RecordVaultEventAsync(conn, currentUser.InstitutionId, currentUser.UserId, "USER_DISABLED", targetUserId.ToString(), currentUser.ClientIp, ct);
    }

    public async Task RecoverPasswordWithTotpAsync(RecoverPasswordWithTotpRequest request, string? clientIp, CancellationToken ct = default)
    {
        var identifier = (request.UsernameOrEmail ?? string.Empty).Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(identifier) || string.IsNullOrWhiteSpace(request.TotpCode))
            throw new UnauthorizedDomainException("RECOVERY_FAILED", "Invalid username/email or 2FA authenticator code.");

        if (string.IsNullOrEmpty(request.NewPassword) || request.NewPassword.Length < 10)
            throw new DomainRuleException("WEAK_PASSWORD", "Password must be at least 10 characters.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        Guid userId;
        Guid institutionId;
        string username;
        byte[]? totpEncrypted;

        await using (var cmd = new NpgsqlCommand("""
            SELECT id, institution_id, username, totp_secret_encrypted
              FROM security.user_accounts
             WHERE (username = @id OR email = @id) AND is_active = TRUE
             LIMIT 1;
            """, conn))
        {
            cmd.Parameters.AddWithValue("id", identifier);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct))
                throw new UnauthorizedDomainException("RECOVERY_FAILED", "Invalid username/email or 2FA authenticator code.");

            userId = reader.GetGuid(0);
            institutionId = reader.GetGuid(1);
            username = reader.GetString(2);
            totpEncrypted = reader.IsDBNull(3) ? null : (byte[])reader[3];
        }

        if (totpEncrypted is null)
            throw new UnauthorizedDomainException("RECOVERY_FAILED", "Invalid username/email or 2FA authenticator code.");

        var secretBase32 = encryptionService.Decrypt(totpEncrypted);
        if (!totpService.VerifyCode(secretBase32, request.TotpCode.Trim()))
        {
            await RecordVaultEventAsync(conn, institutionId, userId, "PASSWORD_RECOVERY_2FA_FAILED", username, clientIp, ct);
            throw new UnauthorizedDomainException("RECOVERY_FAILED", "Invalid username/email or 2FA authenticator code.");
        }

        var nextHash = passwordHasher.HashSecret(request.NewPassword);
        await using var tx = await conn.BeginTransactionAsync(ct);
        await using (var updCmd = new NpgsqlCommand("""
            UPDATE security.user_accounts
               SET password_hash = @hash,
                   failed_login_attempts = 0,
                   lockout_until = NULL,
                   updated_at = NOW()
             WHERE id = @uid;
            UPDATE security.user_sessions
               SET revoked_at = NOW()
             WHERE user_id = @uid AND revoked_at IS NULL;
            """, conn, tx))
        {
            updCmd.Parameters.AddWithValue("hash", nextHash);
            updCmd.Parameters.AddWithValue("uid", userId);
            await updCmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
        await RecordVaultEventAsync(conn, institutionId, userId, "PASSWORD_RECOVERED_VIA_2FA", username, clientIp, ct);
    }

    public async Task AdminResetPasswordAsync(Guid targetUserId, AdminResetPasswordRequest request, string? clientIp, CancellationToken ct = default)
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");
        if (!currentUser.HasPermission(Sms.Domain.Security.PermissionCodes.AdminUsersManage) &&
            !currentUser.HasPermission(Sms.Domain.Security.PermissionCodes.SecurityUsersDisableLocal))
        {
            throw new ForbiddenDomainException("PERMISSION_DENIED", "Missing permission to reset user passwords.");
        }

        if (string.IsNullOrEmpty(request.NewPassword) || request.NewPassword.Length < 10)
            throw new DomainRuleException("WEAK_PASSWORD", "Password must be at least 10 characters.");
        if (string.IsNullOrWhiteSpace(request.Reason))
            throw new DomainRuleException("REASON_REQUIRED", "A reason is required to reset a user password.");

        var nextHash = passwordHasher.HashSecret(request.NewPassword);
        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        int affected;
        await using (var updCmd = new NpgsqlCommand("""
            UPDATE security.user_accounts
               SET password_hash = @hash,
                   failed_login_attempts = 0,
                   lockout_until = NULL,
                   updated_at = NOW()
             WHERE id = @uid AND institution_id = @inst;
            """, conn, tx))
        {
            updCmd.Parameters.AddWithValue("hash", nextHash);
            updCmd.Parameters.AddWithValue("uid", targetUserId);
            updCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            affected = await updCmd.ExecuteNonQueryAsync(ct);
        }

        if (affected == 0)
            throw new DomainRuleException("USER_NOT_FOUND", "Target user not found.", 404);

        await using (var revCmd = new NpgsqlCommand("""
            UPDATE security.user_sessions
               SET revoked_at = NOW()
             WHERE user_id = @uid AND institution_id = @inst AND revoked_at IS NULL;
            """, conn, tx))
        {
            revCmd.Parameters.AddWithValue("uid", targetUserId);
            revCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await revCmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
        await RecordVaultEventAsync(conn, currentUser.InstitutionId, currentUser.UserId, "ADMIN_PASSWORD_RESET", $"{targetUserId}:{request.Reason.Trim()}", clientIp, ct);
    }

    public async Task<UserProfileDto?> ResolveSessionProfileAsync(string rawSessionToken, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(rawSessionToken))
            return null;

        var hash = JwtTokenService.HashToken(rawSessionToken);
        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        Guid userId;
        await using (var cmd = new NpgsqlCommand("""
            SELECT s.user_id
              FROM security.user_sessions s
              JOIN security.user_accounts u ON u.id = s.user_id
             WHERE s.token_hash = @hash
               AND s.client_type = 'WebCookie'
               AND s.is_2fa_verified = TRUE
               AND s.revoked_at IS NULL
               AND s.expires_at > NOW()
               AND u.is_active = TRUE
             LIMIT 1;
            """, conn))
        {
            cmd.Parameters.AddWithValue("hash", hash);
            var scalar = await cmd.ExecuteScalarAsync(ct);
            if (scalar is not Guid uid)
                return null;
            userId = uid;
        }

        return await LoadProfileByUserIdAsync(conn, userId, ct);
    }

    public async Task<UserProfileDto?> ResolveJwtProfileAsync(Guid userId, Guid sessionId, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using (var cmd = new NpgsqlCommand("""
            SELECT 1
              FROM security.user_sessions s
              JOIN security.user_accounts u ON u.id = s.user_id
             WHERE s.id = @sid
               AND s.user_id = @uid
               AND s.client_type = 'MobileJwt'
               AND s.is_2fa_verified = TRUE
               AND s.consumed_at IS NULL
               AND s.revoked_at IS NULL
               AND s.expires_at > NOW()
               AND u.is_active = TRUE;
            """, conn))
        {
            cmd.Parameters.AddWithValue("sid", sessionId);
            cmd.Parameters.AddWithValue("uid", userId);
            if (await cmd.ExecuteScalarAsync(ct) is null)
                return null;
        }

        return await LoadProfileByUserIdAsync(conn, userId, ct);
    }

    public async Task<Guid?> ResolveWebSessionIdAsync(string rawSessionToken, CancellationToken ct = default)
    {
        var hash = JwtTokenService.HashToken(rawSessionToken);
        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            "SELECT id FROM security.user_sessions WHERE token_hash = @hash AND revoked_at IS NULL AND expires_at > NOW() LIMIT 1;", conn);
        cmd.Parameters.AddWithValue("hash", hash);
        return await cmd.ExecuteScalarAsync(ct) as Guid?;
    }

    private async Task<UserProfileDto?> LoadProfileByUserIdAsync(NpgsqlConnection conn, Guid userId, CancellationToken ct)
    {
        Guid instId;
        string uname;
        string nameEn;
        string nameBn;
        bool toured = false;

        await using (var uCmd = new NpgsqlCommand("""
            SELECT u.institution_id, u.username, u.full_name_en, u.full_name_bn,
                   COALESCE(o.has_completed_tour, FALSE)
              FROM security.user_accounts u
              LEFT JOIN comms.user_onboarding_states o ON o.user_id = u.id
             WHERE u.id = @uid;
            """, conn))
        {
            uCmd.Parameters.AddWithValue("uid", userId);
            await using var reader = await uCmd.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct))
                return null;

            instId = reader.GetGuid(0);
            uname = reader.GetString(1);
            nameEn = reader.GetString(2);
            nameBn = reader.GetString(3);
            toured = reader.GetBoolean(4);
        }

        var roles = new List<string>();
        await using (var rCmd = new NpgsqlCommand("""
            SELECT r.code
              FROM security.user_roles ur
              JOIN security.roles r ON r.id = ur.role_id
             WHERE ur.user_id = @uid;
            """, conn))
        {
            rCmd.Parameters.AddWithValue("uid", userId);
            await using var reader = await rCmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                roles.Add(reader.GetString(0));
        }

        var permissions = new List<string>();
        await using (var pCmd = new NpgsqlCommand("""
            SELECT DISTINCT rp.permission_code
              FROM security.user_roles ur
              JOIN security.role_permissions rp ON rp.role_id = ur.role_id
             WHERE ur.user_id = @uid;
            """, conn))
        {
            pCmd.Parameters.AddWithValue("uid", userId);
            await using var reader = await pCmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                permissions.Add(reader.GetString(0));
        }

        var branches = new List<Guid>();
        await using (var bCmd = new NpgsqlCommand(
            "SELECT branch_id FROM security.user_branch_scopes WHERE user_id = @uid;", conn))
        {
            bCmd.Parameters.AddWithValue("uid", userId);
            await using var reader = await bCmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                branches.Add(reader.GetGuid(0));
        }

        string? workspaceCode = null;
        await using (var wsCmd = new NpgsqlCommand(
            "SELECT workspace_code FROM core.demo_workspaces WHERE institution_id = @inst LIMIT 1;", conn))
        {
            wsCmd.Parameters.AddWithValue("inst", instId);
            workspaceCode = (await wsCmd.ExecuteScalarAsync(ct))?.ToString();
        }

        var enabledFeatures = await rolePolicyService.GetEffectiveEnabledFeaturesForUserAsync(instId, roles, ct);
        return new UserProfileDto(
            userId, instId, uname, nameEn, nameBn, roles, permissions, branches, toured,
            EnabledFeatures: enabledFeatures,
            WorkspaceCode: workspaceCode,
            IsDemoWorkspace: !string.IsNullOrEmpty(workspaceCode));
    }

    private async Task RecordVaultEventAsync(
        NpgsqlConnection conn,
        Guid institutionId,
        Guid? actorId,
        string actionCode,
        string entityId,
        string? clientIp,
        CancellationToken ct)
    {
        if (institutionId == Guid.Empty)
            return;

        var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vault.AppendAsync(conn, new VaultAuditEntryInput(
            InstitutionId: institutionId,
            BranchId: null,
            ActorUserId: actorId,
            ActionCode: actionCode,
            EntityType: "AuthSession",
            EntityId: entityId,
            ClientIpPlaintext: clientIp,
            SensitiveJsonPayload: $$"""{"clientIp":"{{clientIp ?? "unknown"}}","action":"{{actionCode}}"}"""), ct);
    }
}
