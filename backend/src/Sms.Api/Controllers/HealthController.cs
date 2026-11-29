using Microsoft.AspNetCore.Mvc;
using Sms.Application.Health;
using Sms.Contracts.Health;

namespace Sms.Api.Controllers;

[ApiController]
[Route("api/v1/health")]
public sealed class HealthController(ISystemHealthService healthService) : ControllerBase
{
    [HttpGet("live")]
    [ProducesResponseType(typeof(LivenessResponse), StatusCodes.Status200OK)]
    public ActionResult<LivenessResponse> GetLiveness()
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(healthService.GetLiveness());
    }

    [HttpGet("ready")]
    [ProducesResponseType(typeof(ReadinessResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ReadinessResponse), StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ReadinessResponse>> GetReadiness(CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var readiness = await healthService.GetReadinessAsync(cancellationToken);

        return readiness.Database.IsReachable
            ? Ok(readiness)
            : StatusCode(StatusCodes.Status503ServiceUnavailable, readiness);
    }
}
