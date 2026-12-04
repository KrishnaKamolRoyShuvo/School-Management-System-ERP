namespace Sms.Contracts.Admin;

public sealed record LicensePayloadDto(
    Guid InstitutionId,
    string KeyId,
    IReadOnlyList<string> EnabledModules,
    int MaxBranches,
    int MaxStudents,
    DateTimeOffset IssuedAtUtc,
    DateTimeOffset ExpiresAtUtc);

public sealed record IssueSignedLicenseRequest(
    IReadOnlyList<string> EnabledModules,
    int MaxBranches,
    int MaxStudents,
    DateTimeOffset ExpiresAtUtc);

public sealed record SignedLicenseBundleDto(
    string PayloadJson,
    string SignatureBase64,
    string KeyId,
    LicensePayloadDto Payload);

public sealed record InstallLicenseRequest(
    string PayloadJson,
    string SignatureBase64,
    string KeyId);

public sealed record LicenseStatusDto(
    bool HasInstalledLicense,
    bool IsSignatureValid,
    bool IsExpired,
    int MaxBranches,
    int MaxStudents,
    DateTimeOffset? ExpiresAtUtc,
    IReadOnlyList<string> EnabledModules);

public sealed record BasicAdminModuleItemDto(
    string ModuleCode,
    bool IsEnabledByAdmin,
    string SettingsJson);

public sealed record AdminBranchOptionDto(
    Guid Id,
    string BranchCode,
    string NameEn,
    string NameBn);

public sealed record BasicAdminWorkspaceDto(
    string InstitutionNameEn,
    string InstitutionNameBn,
    string QuietHoursRule,
    LicenseStatusDto License,
    IReadOnlyList<BasicAdminModuleItemDto> EntitledModules,
    int PendingOrFailedJobsCount,
    IReadOnlyList<AdminBranchOptionDto>? AccessibleBranches = null);

public sealed record UpdateBasicAdminModuleSettingsRequest(
    Guid? BranchId,
    bool IsEnabledByAdmin,
    string SettingsJson);

public sealed record CreateBasicAdminUserRequest(
    Guid BranchId,
    string Username,
    string Email,
    string PhoneE164,
    string FullNameEn,
    string FullNameBn,
    string Password,
    string RoleCode);

public sealed record BasicAdminUserDto(
    Guid UserId,
    string Username,
    string RoleCode,
    Guid BranchId,
    bool IsActive,
    string? FullNameEn = null,
    string? FullNameBn = null,
    string? Email = null,
    string? BranchCode = null,
    string? TotpSecretBase32 = null,
    string? TotpQrDataUri = null);

public sealed record TroubleshootingJobDto(
    Guid JobId,
    Guid? BranchId,
    string JobType,
    string Status,
    int AttemptCount,
    int MaxAttempts,
    DateTimeOffset NextRunAt);
