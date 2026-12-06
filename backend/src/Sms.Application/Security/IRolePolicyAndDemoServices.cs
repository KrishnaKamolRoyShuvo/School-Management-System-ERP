using Sms.Contracts.Portal;

namespace Sms.Application.Security;

public interface IRolePolicyService
{
    Task<RolePolicyMatrixDto> GetRolePolicyMatrixAsync(CancellationToken ct = default);
    Task<RolePolicyMatrixDto> ToggleFeatureAsync(UpdateRoleFeatureToggleRequest request, CancellationToken ct = default);
    Task<RolePolicyMatrixDto> BatchUpdatePolicyAsync(BatchUpdateRolePolicyRequest request, CancellationToken ct = default);
    Task<SignedPolicyLockDto> LockAndSignPolicyAsync(CancellationToken ct = default);
    Task<SignedPolicyLockDto> UnlockPolicyAsync(CancellationToken ct = default);
    Task<bool> IsFeatureEnabledAsync(Guid institutionId, IReadOnlyList<string> roles, string featureCode, CancellationToken ct = default);
    Task<bool> IsSelfSignupEnabledForRoleAsync(Guid institutionId, string roleCode, CancellationToken ct = default);
    Task<bool> IsTwoFactorRequiredForRoleAsync(Guid institutionId, string roleCode, CancellationToken ct = default);
    Task<IReadOnlyList<string>> GetEffectiveEnabledFeaturesForUserAsync(Guid institutionId, IReadOnlyList<string> roles, CancellationToken ct = default);
}

public interface IDemoWorkspaceService
{
    bool IsDemoModeEnabled();
    Task<DemoModeStatusDto> GetDemoStatusAsync(CancellationToken ct = default);
    Task<DemoWorkspaceInfoDto> InitOrGetWorkspaceAsync(string? existingWorkspaceCode = null, CancellationToken ct = default);
    Task<DemoWorkspaceInfoDto> ResetWorkspaceAsync(string? existingWorkspaceCode = null, CancellationToken ct = default);
    Task<DemoSignUpResponse> SignUpInWorkspaceAsync(DemoSignUpRequest request, CancellationToken ct = default);
}

public interface IRolePortalService
{
    Task<ParentPortalWorkspaceDto> GetParentPortalAsync(CancellationToken ct = default);
    Task<ParentPortalWorkspaceDto> GetStudentPortalAsync(CancellationToken ct = default);
    Task<PayStudentFeeFromPortalResponse> PayFeeFromParentPortalAsync(PayStudentFeeFromPortalRequest request, CancellationToken ct = default);
    Task<TeacherPortalWorkspaceDto> GetTeacherPortalAsync(CancellationToken ct = default);
}
