using Microsoft.AspNetCore.Mvc;
using Sms.Application.Admission;
using Sms.Contracts.Admission;

namespace Sms.Api.Controllers;

[ApiController]
[Route("api/v1/admissions")]
public sealed class AdmissionController(IAdmissionService admissionService) : ControllerBase
{
    [HttpPost("cycles")]
    public async Task<ActionResult<AdmissionCycleDto>> CreateCycle(
        [FromBody] CreateAdmissionCycleRequest request,
        CancellationToken ct)
    {
        return Ok(await admissionService.CreateCycleAsync(request, ct));
    }

    [HttpGet("cycles")]
    public async Task<ActionResult<IReadOnlyList<AdmissionCycleDto>>> ListOpenCycles(
        [FromQuery] Guid? branchId,
        CancellationToken ct)
    {
        return Ok(await admissionService.ListOpenCyclesAsync(branchId, ct));
    }

    [HttpPost("applications")]
    public async Task<ActionResult<AdmissionApplicationDto>> SubmitApplication(
        [FromBody] SubmitAdmissionApplicationRequest request,
        CancellationToken ct)
    {
        var headerKey = Request.Headers["Idempotency-Key"].FirstOrDefault();
        var effectiveRequest = string.IsNullOrWhiteSpace(request.IdempotencyKey) && !string.IsNullOrWhiteSpace(headerKey)
            ? request with { IdempotencyKey = headerKey }
            : request;

        return Ok(await admissionService.SubmitApplicationAsync(effectiveRequest, ct));
    }

    [HttpGet("cycles/{cycleId:guid}/applications")]
    public async Task<ActionResult<IReadOnlyList<AdmissionApplicationDto>>> ListCycleApplications(
        [FromRoute] Guid cycleId,
        CancellationToken ct)
    {
        return Ok(await admissionService.ListCycleApplicationsAsync(cycleId, ct));
    }

    [HttpPost("cycles/{cycleId:guid}/merit-list")]
    public async Task<ActionResult<MeritListPublishResultDto>> PublishMeritList(
        [FromRoute] Guid cycleId,
        [FromBody] PublishMeritListRequest request,
        CancellationToken ct)
    {
        return Ok(await admissionService.PublishMeritListAsync(cycleId, request, ct));
    }

    [HttpPost("applications/{applicationId:guid}/hold-seat")]
    public async Task<ActionResult<SeatHoldDto>> ReserveSeatHold(
        [FromRoute] Guid applicationId,
        [FromBody] ReserveSeatHoldRequest? request,
        CancellationToken ct)
    {
        return Ok(await admissionService.ReserveSeatHoldAsync(applicationId, request ?? new ReserveSeatHoldRequest(), ct));
    }

    [HttpPost("cycles/{cycleId:guid}/expire-and-promote")]
    public async Task<ActionResult<ExpireAndPromoteResultDto>> ExpireAndPromote(
        [FromRoute] Guid cycleId,
        CancellationToken ct)
    {
        return Ok(await admissionService.ExpireStaleHoldsAndPromoteWaitlistAsync(cycleId, ct));
    }

    [HttpPost("applications/{applicationId:guid}/confirm")]
    public async Task<ActionResult<AdmissionConfirmationDto>> ConfirmAdmission(
        [FromRoute] Guid applicationId,
        [FromBody] ConfirmAdmissionRequest? request,
        CancellationToken ct)
    {
        return Ok(await admissionService.ConfirmAdmissionAsync(applicationId, request ?? new ConfirmAdmissionRequest(), ct));
    }
}
