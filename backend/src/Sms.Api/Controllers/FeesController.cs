using Microsoft.AspNetCore.Mvc;
using Sms.Application.Fees;
using Sms.Contracts.Fees;

namespace Sms.Api.Controllers;

[ApiController]
[Route("api/v1/fees")]
public sealed class FeesController(IFeeService feeService) : ControllerBase
{
    [HttpGet("overview")]
    public async Task<ActionResult<FeesOverviewDto>> GetOverview([FromQuery] Guid? branchId, CancellationToken ct)
        => Ok(await feeService.GetOverviewAsync(branchId, ct));

    [HttpPost("forms")]
    public async Task<ActionResult<FeeFormTemplateDto>> CreateAndPublishForm(
        [FromBody] CreateFeeFormTemplateRequest request,
        CancellationToken ct)
        => Ok(await feeService.CreateAndPublishFeeFormAsync(request, ct));

    [HttpPost("schedules/generate")]
    public async Task<ActionResult<IReadOnlyList<FeeScheduleItemDto>>> GenerateSchedule(
        [FromBody] GenerateStudentFeeScheduleRequest request,
        CancellationToken ct)
        => Ok(await feeService.GenerateStudentFeeScheduleAsync(request, ct));

    [HttpPost("checkout")]
    public async Task<ActionResult<FeeCheckoutResultDto>> Checkout(
        [FromBody] CheckoutFeesRequest request,
        CancellationToken ct)
        => Ok(await feeService.CheckoutFeesAsync(request, ct));

    [HttpGet("payments/{paymentId:guid}/receipt.pdf")]
    public async Task<IActionResult> DownloadReceipt(
        [FromRoute] Guid paymentId,
        CancellationToken ct)
    {
        var pdf = await feeService.DownloadReceiptPdfAsync(paymentId, ct);
        return File(pdf, "application/pdf", $"receipt-{paymentId}.pdf");
    }

    [HttpPost("double-payments")]
    public async Task<ActionResult<DoublePaymentCaseDto>> CreateDoublePayment(
        [FromBody] CreateDoublePaymentCaseRequest request,
        CancellationToken ct)
        => Ok(await feeService.CreateDoublePaymentCaseAsync(request, ct));

    [HttpPost("double-payments/{caseId:guid}/resolve")]
    public async Task<ActionResult<DoublePaymentResolutionDto>> ResolveDoublePayment(
        [FromRoute] Guid caseId,
        [FromBody] ResolveDoublePaymentRequest request,
        CancellationToken ct)
        => Ok(await feeService.ResolveDoublePaymentAsync(caseId, request, ct));

    [HttpPost("double-payments/{caseId:guid}/verify-cashback")]
    public async Task<ActionResult<DoublePaymentResolutionDto>> VerifyCashback(
        [FromRoute] Guid caseId,
        [FromBody] VerifyOfflineCashbackRequest request,
        CancellationToken ct)
        => Ok(await feeService.VerifyOfflineCashbackCodeAsync(caseId, request, ct));

    [HttpPost("schedules/{scheduleId:guid}/adjustment")]
    public async Task<ActionResult<FeeScheduleAdjustmentResultDto>> AdjustSchedule(
        [FromRoute] Guid scheduleId,
        [FromBody] AdjustFeeScheduleRequest request,
        CancellationToken ct)
        => Ok(await feeService.AdjustScheduleAsync(scheduleId, request, ct));

    [HttpGet("aging")]
    public async Task<ActionResult<FeeAgingReportDto>> GetAging(
        [FromQuery] Guid? branchId,
        CancellationToken ct)
        => Ok(await feeService.GetAgingReportAsync(branchId, ct));

    [HttpPost("defaulters/remind")]
    public async Task<ActionResult<SendFeeRemindersResponse>> SendReminders(
        [FromBody] SendFeeRemindersRequest request,
        CancellationToken ct)
        => Ok(await feeService.SendDefaulterRemindersAsync(request, ct));
}
