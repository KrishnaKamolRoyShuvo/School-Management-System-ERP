using Sms.Contracts.Admin;

namespace Sms.Application.Admin;

public interface IBasicAdminService
{
    Task<SignedLicenseBundleDto> IssueSignedLicenseAsync(IssueSignedLicenseRequest request, CancellationToken ct = default);
    Task<LicenseStatusDto> InstallLicenseAsync(InstallLicenseRequest request, CancellationToken ct = default);
    Task<LicenseStatusDto> EvaluateInstitutionLicenseAsync(Guid institutionId, CancellationToken ct = default);

    Task<BasicAdminWorkspaceDto> GetWorkspaceAsync(CancellationToken ct = default);
    Task<BasicAdminModuleItemDto> UpdateModuleSettingsAsync(string moduleCode, UpdateBasicAdminModuleSettingsRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<BasicAdminUserDto>> ListSchoolUsersAsync(CancellationToken ct = default);
    Task<BasicAdminUserDto> CreateSchoolUserAsync(CreateBasicAdminUserRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<TroubleshootingJobDto>> ListTroubleshootingJobsAsync(CancellationToken ct = default);
    Task<TroubleshootingJobDto> RetryJobAsync(Guid jobId, CancellationToken ct = default);
}
