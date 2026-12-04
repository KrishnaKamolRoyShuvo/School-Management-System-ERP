using Microsoft.AspNetCore.Mvc;
using Sms.Application.Admin;
using Sms.Contracts.Admin;

namespace Sms.Api.Controllers;

[ApiController]
[Route("api/v1/admin")]
public sealed class BasicAdminController(IBasicAdminService basicAdminService) : ControllerBase
{
    [HttpGet("workspace")]
    public async Task<ActionResult<BasicAdminWorkspaceDto>> GetWorkspace(CancellationToken ct)
        => Ok(await basicAdminService.GetWorkspaceAsync(ct));

    [HttpPut("modules/{moduleCode}/settings")]
    public async Task<ActionResult<BasicAdminModuleItemDto>> UpdateModuleSettings(
        [FromRoute] string moduleCode,
        [FromBody] UpdateBasicAdminModuleSettingsRequest request,
        CancellationToken ct)
        => Ok(await basicAdminService.UpdateModuleSettingsAsync(moduleCode, request, ct));

    [HttpGet("users")]
    public async Task<ActionResult<IReadOnlyList<BasicAdminUserDto>>> ListUsers(CancellationToken ct)
        => Ok(await basicAdminService.ListSchoolUsersAsync(ct));

    [HttpPost("users")]
    public async Task<ActionResult<BasicAdminUserDto>> CreateUser(
        [FromBody] CreateBasicAdminUserRequest request,
        CancellationToken ct)
        => Ok(await basicAdminService.CreateSchoolUserAsync(request, ct));

    [HttpGet("troubleshooting/jobs")]
    public async Task<ActionResult<IReadOnlyList<TroubleshootingJobDto>>> ListJobs(CancellationToken ct)
        => Ok(await basicAdminService.ListTroubleshootingJobsAsync(ct));

    [HttpPost("troubleshooting/jobs/{jobId:guid}/retry")]
    public async Task<ActionResult<TroubleshootingJobDto>> RetryJob(
        [FromRoute] Guid jobId,
        CancellationToken ct)
        => Ok(await basicAdminService.RetryJobAsync(jobId, ct));
}
