using Microsoft.AspNetCore.Mvc;
using Sms.Application.Admin;
using Sms.Application.Common.Exceptions;
using Sms.Application.Security;
using Sms.Contracts.Admin;
using Sms.Contracts.Foundation;
using Sms.Contracts.Portal;

namespace Sms.Api.Controllers;

[ApiController]
[Route("api/v1/superadmin")]
public sealed class SuperAdminController(
    ISuperAdminService superAdminService,
    IBasicAdminService basicAdminService,
    IRolePolicyService rolePolicyService) : ControllerBase
{
    [HttpGet("control-plane")]
    public async Task<ActionResult<SuperAdminControlPlaneDto>> GetControlPlane(CancellationToken ct)
        => Ok(await superAdminService.GetControlPlaneAsync(ct));

    [HttpPut("topology")]
    public async Task<IActionResult> UpdateTopology([FromBody] UpdateTopologyRequest request, CancellationToken ct)
    {
        await superAdminService.UpdateTopologyAsync(request, ct);
        return NoContent();
    }

    [HttpPut("features")]
    public async Task<IActionResult> UpsertFeature([FromBody] UpdateFeatureFlagRequest request, CancellationToken ct)
    {
        await superAdminService.UpsertFeatureFlagAsync(request, ct);
        return NoContent();
    }

    [HttpPut("approval-matrix")]
    public async Task<IActionResult> UpsertApprovalRule([FromBody] UpdateApprovalRuleRequest request, CancellationToken ct)
    {
        await superAdminService.UpsertApprovalRuleAsync(request, ct);
        return NoContent();
    }

    [HttpPut("integrations")]
    public async Task<IActionResult> UpsertIntegration([FromBody] UpsertIntegrationConfigRequest request, CancellationToken ct)
    {
        await superAdminService.UpsertIntegrationAsync(request, ct);
        return NoContent();
    }

    [HttpPost("vault/unlock")]
    public async Task<ActionResult<VaultUnlockResponse>> UnlockVault([FromBody] VaultUnlockRequest request, CancellationToken ct)
        => Ok(await superAdminService.UnlockVaultAsync(request, ct));

    [HttpGet("vault/logs")]
    public async Task<ActionResult<IReadOnlyList<VaultAuditEntryDto>>> GetVaultLogs([FromQuery] int limit = 50, CancellationToken ct = default)
        => Ok(await superAdminService.GetVaultLogsAsync(limit, ct));

    [HttpPost("integrity/verify")]
    public async Task<ActionResult<VaultIntegrityResultDto>> VerifyIntegrity(CancellationToken ct)
        => Ok(await superAdminService.VerifyVaultIntegrityAsync(ct));

    [HttpPost("license/issue-signed")]
    public async Task<ActionResult<SignedLicenseBundleDto>> IssueSignedLicense(
        [FromBody] IssueSignedLicenseRequest request,
        CancellationToken ct)
        => Ok(await basicAdminService.IssueSignedLicenseAsync(request, ct));

    [HttpPut("license")]
    public async Task<ActionResult<LicenseStatusDto>> InstallLicense(
        [FromBody] InstallLicenseRequest request,
        CancellationToken ct)
        => Ok(await basicAdminService.InstallLicenseAsync(request, ct));

    [HttpGet("role-policy")]
    public async Task<ActionResult<RolePolicyMatrixDto>> GetRolePolicyMatrix(CancellationToken ct)
        => Ok(await rolePolicyService.GetRolePolicyMatrixAsync(ct));

    [HttpPut("role-policy/feature")]
    public async Task<ActionResult<RolePolicyMatrixDto>> ToggleRoleFeature(
        [FromBody] UpdateRoleFeatureToggleRequest request,
        CancellationToken ct)
        => Ok(await rolePolicyService.ToggleFeatureAsync(request, ct));

    [HttpPut("role-policy/batch")]
    public async Task<ActionResult<RolePolicyMatrixDto>> BatchUpdateRolePolicy(
        [FromBody] BatchUpdateRolePolicyRequest request,
        CancellationToken ct)
        => Ok(await rolePolicyService.BatchUpdatePolicyAsync(request, ct));

    [HttpPost("role-policy/lock")]
    public async Task<ActionResult<SignedPolicyLockDto>> LockRolePolicy(CancellationToken ct)
        => Ok(await rolePolicyService.LockAndSignPolicyAsync(ct));

    [HttpPost("role-policy/unlock")]
    public async Task<ActionResult<SignedPolicyLockDto>> UnlockRolePolicy(CancellationToken ct)
        => Ok(await rolePolicyService.UnlockPolicyAsync(ct));
}

[ApiController]
[Route("api/v1/branches")]
public sealed class BranchesController(ISuperAdminService superAdminService) : ControllerBase
{
    [HttpGet("directory")]
    public async Task<ActionResult<IReadOnlyList<BranchDirectoryItemDto>>> GetDirectory(CancellationToken ct)
        => Ok(await superAdminService.GetBranchDirectoryAsync(ct));

    [HttpPost]
    public async Task<ActionResult<BranchDirectoryItemDto>> CreateBranch([FromBody] CreateBranchRequest request, CancellationToken ct)
        => Ok(await superAdminService.CreateBranchAsync(request, ct));
}

[ApiController]
[Route("api/v1/wings")]
public sealed class WingsController(ISuperAdminService superAdminService) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<AcademicWingDto>> CreateWing([FromBody] CreateAcademicWingRequest request, CancellationToken ct)
        => Ok(await superAdminService.CreateWingAsync(request, ct));
}

[ApiController]
[Route("api/v1/help")]
public sealed class HelpController(
    IHelpSearchService helpService,
    ISuperAdminService superAdminService,
    ICurrentUserContext currentUser) : ControllerBase
{
    [HttpGet("search")]
    public async Task<ActionResult<HelpSearchResponse>> Search([FromQuery] string q = "", CancellationToken ct = default)
        => Ok(await helpService.SearchAsync(q, ct));

    [HttpPost("onboarding/complete")]
    public async Task<IActionResult> CompleteOnboarding(CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated)
            return Unauthorized();
        await helpService.CompleteOnboardingAsync(currentUser.UserId, ct);
        return NoContent();
    }

    /// <summary>
    /// Example sub-feature-gated endpoint proving Super Admin feature switches enforce 403 at backend API level (FND-005).
    /// </summary>
    [HttpGet("feature-probe/{featureCode}")]
    public async Task<IActionResult> FeatureProbe(string featureCode, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated)
            return Unauthorized();

        var enabled = await superAdminService.IsFeatureEnabledAsync(currentUser.InstitutionId, featureCode, null, ct);
        if (!enabled)
        {
            throw new DomainRuleException(
                "NOT_FOUND",
                "The requested resource was not found.",
                StatusCodes.Status404NotFound);
        }

        return Ok(new { featureCode, enabled = true });
    }
}
