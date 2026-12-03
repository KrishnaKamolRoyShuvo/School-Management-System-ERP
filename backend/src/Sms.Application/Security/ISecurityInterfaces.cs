using Sms.Contracts.Foundation;

namespace Sms.Application.Security;

public interface IPasswordHasher
{
    string HashSecret(string plaintext);
    bool VerifySecret(string plaintext, string storedHash);
}

public interface ITotpService
{
    string GenerateBase32Secret();
    string BuildOtpAuthUri(string issuer, string accountEmail, string base32Secret);
    bool VerifyCode(string base32Secret, string sixDigitCode, DateTimeOffset? utcNow = null);
    string ComputeCurrentCode(string base32Secret, DateTimeOffset? utcNow = null);
}

public interface IFieldEncryptionService
{
    byte[] Encrypt(string plaintext);
    string Decrypt(byte[] ciphertextBlob);
    string ComputeBlindHash(string normalizedValue);
}

public interface ICurrentUserContext
{
    bool IsAuthenticated { get; }
    Guid UserId { get; }
    Guid SessionId { get; }
    Guid InstitutionId { get; }
    string Username { get; }
    string? ClientIp { get; }
    IReadOnlySet<string> Roles { get; }
    IReadOnlySet<string> Permissions { get; }
    IReadOnlySet<Guid> AllowedBranchIds { get; }
    bool HasPermission(string permissionCode);
    bool CanAccessBranch(Guid branchId);
}

public interface IBootstrapService
{
    Task<BootstrapStatusResponse> GetStatusAsync(CancellationToken ct = default);
    Task<BootstrapResponse> InitializeAsync(BootstrapRequest request, CancellationToken ct = default);
}

public sealed record AuthIssueResult(
    LoginResponse Response,
    string? WebSessionCookieToken);

public interface IAuthService
{
    Task<AuthIssueResult> LoginAsync(LoginRequest request, string? clientIp, CancellationToken ct = default);
    Task<AuthIssueResult> VerifyTwoFactorAsync(VerifyTwoFactorRequest request, string? clientIp, CancellationToken ct = default);
    Task<AuthIssueResult> RefreshMobileTokenAsync(RefreshTokenRequest request, string? clientIp, CancellationToken ct = default);
    Task LogoutAsync(Guid sessionId, Guid userId, CancellationToken ct = default);
    Task DisableUserAsync(Guid targetUserId, string reason, CancellationToken ct = default);
    Task RecoverPasswordWithTotpAsync(RecoverPasswordWithTotpRequest request, string? clientIp, CancellationToken ct = default);
    Task AdminResetPasswordAsync(Guid targetUserId, AdminResetPasswordRequest request, string? clientIp, CancellationToken ct = default);
    Task<UserProfileDto?> ResolveSessionProfileAsync(string rawSessionToken, CancellationToken ct = default);
    Task<UserProfileDto?> ResolveJwtProfileAsync(Guid userId, Guid sessionId, CancellationToken ct = default);
}

public interface ISuperAdminService
{
    Task<SuperAdminControlPlaneDto> GetControlPlaneAsync(CancellationToken ct = default);
    Task UpdateTopologyAsync(UpdateTopologyRequest request, CancellationToken ct = default);
    Task UpsertFeatureFlagAsync(UpdateFeatureFlagRequest request, CancellationToken ct = default);
    Task<bool> IsFeatureEnabledAsync(Guid institutionId, string featureCode, Guid? branchId = null, CancellationToken ct = default);
    Task UpsertApprovalRuleAsync(UpdateApprovalRuleRequest request, CancellationToken ct = default);
    Task UpsertIntegrationAsync(UpsertIntegrationConfigRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<BranchDirectoryItemDto>> GetBranchDirectoryAsync(CancellationToken ct = default);
    Task<BranchDirectoryItemDto> CreateBranchAsync(CreateBranchRequest request, CancellationToken ct = default);
    Task<AcademicWingDto> CreateWingAsync(CreateAcademicWingRequest request, CancellationToken ct = default);
    Task<VaultUnlockResponse> UnlockVaultAsync(VaultUnlockRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<VaultAuditEntryDto>> GetVaultLogsAsync(int limit = 50, CancellationToken ct = default);
    Task<VaultIntegrityResultDto> VerifyVaultIntegrityAsync(CancellationToken ct = default);
}

public interface IHelpSearchService
{
    Task<HelpSearchResponse> SearchAsync(string query, CancellationToken ct = default);
    Task CompleteOnboardingAsync(Guid userId, CancellationToken ct = default);
}
