using Microsoft.AspNetCore.Mvc;
using Sms.Application.Common.Exceptions;
using Sms.Application.Foundation;
using Sms.Application.Security;
using Sms.Contracts.Foundation;
using Sms.Domain.Security;

namespace Sms.Api.Controllers;

[ApiController]
[Route("api/v1/dev")]
public sealed class DevToolsController(
    IHostEnvironment env,
    ICurrentUserContext currentUser,
    IDevSampleDataSeeder seeder) : ControllerBase
{
    [HttpPost("seed-sample-data")]
    public async Task<ActionResult<DevSeedResultDto>> SeedSampleData(CancellationToken ct)
    {
        if (!env.IsDevelopment() && !env.IsEnvironment("Testing"))
        {
            return NotFound();
        }

        if (!currentUser.IsAuthenticated)
        {
            return Unauthorized(new { code = "AUTH_REQUIRED", detail = "Sign in required." });
        }

        if (!currentUser.HasPermission(PermissionCodes.AcademicsStructureManage))
        {
            throw new ForbiddenDomainException("FORBIDDEN", $"Missing permission '{PermissionCodes.AcademicsStructureManage}'.");
        }

        return Ok(await seeder.SeedSampleDataAsync(ct));
    }
}
