using Microsoft.AspNetCore.Mvc;
using Sms.Application.Security;
using Sms.Contracts.Portal;

namespace Sms.Api.Controllers;

[ApiController]
[Route("api/v1/demo")]
public sealed class DemoWorkspaceController(IDemoWorkspaceService demoService) : ControllerBase
{
    [HttpGet("status")]
    public async Task<ActionResult<DemoModeStatusDto>> GetStatus(CancellationToken ct)
        => Ok(await demoService.GetDemoStatusAsync(ct));

    [HttpPost("workspace/init")]
    public async Task<ActionResult<DemoWorkspaceInfoDto>> InitWorkspace(
        [FromBody] InitDemoWorkspaceRequest? request,
        CancellationToken ct)
        => Ok(await demoService.InitOrGetWorkspaceAsync(request?.WorkspaceCode, ct));

    [HttpPost("workspace/reset")]
    public async Task<ActionResult<DemoWorkspaceInfoDto>> ResetWorkspace(
        [FromBody] InitDemoWorkspaceRequest? request,
        CancellationToken ct)
        => Ok(await demoService.ResetWorkspaceAsync(request?.WorkspaceCode, ct));

    [HttpPost("signup")]
    public async Task<ActionResult<DemoSignUpResponse>> SignUp(
        [FromBody] DemoSignUpRequest request,
        CancellationToken ct)
        => Ok(await demoService.SignUpInWorkspaceAsync(request, ct));
}

[ApiController]
[Route("api/v1/portal")]
public sealed class RolePortalController(IRolePortalService portalService) : ControllerBase
{
    [HttpGet("parent")]
    public async Task<ActionResult<ParentPortalWorkspaceDto>> GetParentPortal(CancellationToken ct)
        => Ok(await portalService.GetParentPortalAsync(ct));

    [HttpPost("parent/pay-fee")]
    public async Task<ActionResult<PayStudentFeeFromPortalResponse>> PayFeeFromParentPortal(
        [FromBody] PayStudentFeeFromPortalRequest request,
        CancellationToken ct)
        => Ok(await portalService.PayFeeFromParentPortalAsync(request, ct));

    [HttpGet("student")]
    public async Task<ActionResult<ParentPortalWorkspaceDto>> GetStudentPortal(CancellationToken ct)
        => Ok(await portalService.GetStudentPortalAsync(ct));

    [HttpGet("teacher")]
    public async Task<ActionResult<TeacherPortalWorkspaceDto>> GetTeacherPortal(CancellationToken ct)
        => Ok(await portalService.GetTeacherPortalAsync(ct));
}
