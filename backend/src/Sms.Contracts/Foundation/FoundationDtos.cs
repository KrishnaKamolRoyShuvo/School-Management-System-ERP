namespace Sms.Contracts.Foundation;

public sealed record BootstrapStatusResponse(
    bool IsBootstrapped,
    string? InstitutionNameEn,
    string? InstitutionNameBn,
    string? TopologyMode,
    bool DemoModeEnabled = false);

public sealed record BootstrapRequest(
    string InstitutionNameEn,
    string InstitutionNameBn,
    string? Eiin,
    string TopologyMode,
    string InitialWingCode,
    string InitialWingNameEn,
    string InitialWingNameBn,
    string InitialBranchCode,
    string InitialBranchNameEn,
    string InitialBranchNameBn,
    string SuperAdminUsername,
    string SuperAdminEmail,
    string SuperAdminPhoneE164,
    string SuperAdminPassword,
    string SuperAdminVaultPassphrase,
    string OwnerUsername,
    string OwnerEmail,
    string OwnerPhoneE164,
    string OwnerPassword);

public sealed record BootstrapResponse(
    Guid InstitutionId,
    Guid InitialBranchId,
    string BranchCode,
    string SuperAdminTotpSecretBase32,
    string SuperAdminTotpUri,
    string OwnerTotpSecretBase32,
    string OwnerTotpUri,
    string? SuperAdminTotpQrDataUri = null,
    string? OwnerTotpQrDataUri = null);

public sealed record DevSeedResultDto(
    bool AlreadySeeded,
    int StudentsSeeded,
    int SectionsSeeded,
    int FeeSchedulesSeeded,
    int NoticesSeeded);

public sealed record LoginRequest(
    string UsernameOrEmail,
    string Password,
    string ClientType,
    string? WorkspaceCode = null,
    string? ExpectedRoleCode = null); // "WebCookie" | "MobileJwt"

public sealed record LoginResponse(
    bool RequiresTwoFactor,
    Guid? PendingSessionId,
    string? TwoFactorChannel,
    UserProfileDto? User,
    string? AccessToken,
    string? RefreshToken);

public sealed record VerifyTwoFactorRequest(
    Guid PendingSessionId,
    string TotpCode);

public sealed record RecoverPasswordWithTotpRequest(
    string UsernameOrEmail,
    string TotpCode,
    string NewPassword);

public sealed record AdminResetPasswordRequest(
    string NewPassword,
    string Reason);

public sealed record RefreshTokenRequest(
    string RefreshToken);

public sealed record UserProfileDto(
    Guid UserId,
    Guid InstitutionId,
    string Username,
    string FullNameEn,
    string FullNameBn,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions,
    IReadOnlyList<Guid> AllowedBranchIds,
    bool HasCompletedOnboardingTour,
    IReadOnlyList<string>? EnabledFeatures = null,
    string? WorkspaceCode = null,
    bool IsDemoWorkspace = false);

public sealed record BranchDirectoryItemDto(
    Guid Id,
    string BranchCode,
    string NameEn,
    string NameBn,
    bool IsActive,
    DateTimeOffset? LastSuccessfulSyncAt);

public sealed record CreateBranchRequest(
    string BranchCode,
    string NameEn,
    string NameBn);

public sealed record AcademicWingDto(
    Guid Id,
    string Code,
    string NameEn,
    string NameBn,
    string RollAssignmentMode,
    bool IsActive);

public sealed record CreateAcademicWingRequest(
    string Code,
    string NameEn,
    string NameBn,
    string RollAssignmentMode);

public sealed record FeatureFlagDto(
    string FeatureCode,
    string ModuleCode,
    bool IsEnabled,
    string ParametersJson);

public sealed record UpdateFeatureFlagRequest(
    string FeatureCode,
    string ModuleCode,
    bool IsEnabled,
    string? ParametersJson);

public sealed record ApprovalRuleDto(
    string ActionCode,
    string ApprovalMode,
    decimal? ThresholdAmountBdt,
    IReadOnlyList<string> AllowedApproverRoles);

public sealed record UpdateApprovalRuleRequest(
    string ActionCode,
    string ApprovalMode,
    decimal? ThresholdAmountBdt,
    IReadOnlyList<string> AllowedApproverRoles);

public sealed record IntegrationConfigDto(
    string ProviderCategory,
    string ProviderName,
    bool IsSimulated,
    bool IsActive,
    bool HasEncryptedCredentials,
    string NonSecretConfigJson);

public sealed record UpsertIntegrationConfigRequest(
    string ProviderCategory,
    string ProviderName,
    bool IsSimulated,
    bool IsActive,
    string? CredentialsJson,
    string? NonSecretConfigJson);

public sealed record SuperAdminControlPlaneDto(
    string TopologyMode,
    bool IsLiveProduction,
    string QuietHoursRule,
    IReadOnlyList<AcademicWingDto> Wings,
    IReadOnlyList<BranchDirectoryItemDto> Branches,
    IReadOnlyList<FeatureFlagDto> Features,
    IReadOnlyList<ApprovalRuleDto> ApprovalRules,
    IReadOnlyList<IntegrationConfigDto> Integrations);

public sealed record UpdateTopologyRequest(
    string TopologyMode,
    string QuietHoursRule);

public sealed record VaultUnlockRequest(
    string VaultPassphrase,
    string TotpCode,
    string InspectionReason);

public sealed record VaultUnlockResponse(
    DateTimeOffset UnlockedUntilUtc);

public sealed record VaultAuditEntryDto(
    long SequenceNo,
    Guid Id,
    string ActionCode,
    string EntityType,
    string EntityId,
    DateTimeOffset OccurredAt,
    bool IsDecrypted,
    string SensitivePayloadOrMask);

public sealed record VaultIntegrityResultDto(
    bool IsIntact,
    long VerifiedRowCount,
    long? FirstBrokenSequenceNo,
    string? FailureReason);

public sealed record HelpSearchItemDto(
    string Slug,
    string ModuleCode,
    string TitleEn,
    string TitleBn,
    string SummaryEn,
    string SummaryBn,
    string MatchTier); // "Exact" | "Close" | "Related"

public sealed record HelpSearchResponse(
    IReadOnlyList<HelpSearchItemDto> ExactMatches,
    IReadOnlyList<HelpSearchItemDto> CloseMatches,
    IReadOnlyList<HelpSearchItemDto> RelatedTopics);
