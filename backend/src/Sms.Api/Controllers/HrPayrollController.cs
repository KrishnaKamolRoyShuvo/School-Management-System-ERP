using Microsoft.AspNetCore.Mvc;
using Sms.Application.Hr;
using Sms.Contracts.Hr;

namespace Sms.Api.Controllers;

[ApiController]
[Route("api/v1/hr")]
public sealed class HrPayrollController(IHrPayrollService hrService) : ControllerBase
{
    [HttpGet("overview")]
    public async Task<ActionResult<HrOverviewDto>> GetOverview([FromQuery] Guid? branchId, CancellationToken ct)
        => Ok(await hrService.GetOverviewAsync(branchId, ct));

    [HttpPost("contracts")]
    public async Task<ActionResult<EmploymentContractDto>> CreateContract(
        [FromBody] CreateEmploymentContractRequest request,
        CancellationToken ct)
        => Ok(await hrService.CreateContractAsync(request, ct));

    [HttpPost("leave-types")]
    public async Task<ActionResult<LeaveTypeDto>> CreateLeaveType(
        [FromBody] CreateLeaveTypeRequest request,
        CancellationToken ct)
        => Ok(await hrService.CreateLeaveTypeAsync(request, ct));

    [HttpPost("leave-balances")]
    public async Task<ActionResult<LeaveBalanceDto>> AllocateLeaveBalance(
        [FromBody] AllocateLeaveBalanceRequest request,
        CancellationToken ct)
        => Ok(await hrService.AllocateLeaveBalanceAsync(request, ct));

    [HttpPost("leaves")]
    public async Task<ActionResult<LeaveRequestDto>> CreateLeave(
        [FromBody] CreateLeaveRequest request,
        CancellationToken ct)
        => Ok(await hrService.CreateLeaveRequestAsync(request, ct));

    [HttpPost("leaves/{leaveRequestId:guid}/decision")]
    public async Task<ActionResult<LeaveRequestDto>> DecideLeave(
        [FromRoute] Guid leaveRequestId,
        [FromBody] LeaveDecisionRequest request,
        CancellationToken ct)
        => Ok(await hrService.DecideLeaveRequestAsync(leaveRequestId, request, ct));

    [HttpPost("employees/{employeeId:guid}/payout-pin")]
    public async Task<ActionResult<PayoutPinStatusDto>> SetPayoutPin(
        [FromRoute] Guid employeeId,
        [FromBody] SetPayoutPinRequest request,
        CancellationToken ct)
        => Ok(await hrService.SetPayoutPinAsync(employeeId, request, ct));

    [HttpPost("employees/{employeeId:guid}/payout-pin/reset")]
    public async Task<ActionResult<PayoutPinStatusDto>> ResetPayoutPin(
        [FromRoute] Guid employeeId,
        [FromBody] ResetPayoutPinRequest request,
        CancellationToken ct)
        => Ok(await hrService.ResetPayoutPinAsync(employeeId, request, ct));

    [HttpPost("incentives")]
    public async Task<ActionResult<IncentiveDto>> CreateIncentive(
        [FromBody] CreateIncentiveRequest request,
        CancellationToken ct)
        => Ok(await hrService.CreateIncentiveAsync(request, ct));

    [HttpPost("payroll-runs")]
    public async Task<ActionResult<PayrollRunDto>> CreatePayrollRun(
        [FromBody] CreatePayrollRunRequest request,
        CancellationToken ct)
        => Ok(await hrService.CreatePayrollRunAsync(request, ct));

    [HttpPost("payroll-runs/{runId:guid}/approve")]
    public async Task<ActionResult<PayrollRunDto>> ApprovePayrollRun(
        [FromRoute] Guid runId,
        CancellationToken ct)
        => Ok(await hrService.ApprovePayrollRunAsync(runId, ct));

    [HttpPost("payroll-runs/{runId:guid}/bulk-request")]
    public async Task<ActionResult<PayrollRunDto>> RequestBulkPay(
        [FromRoute] Guid runId,
        CancellationToken ct)
        => Ok(await hrService.RequestBulkPayAsync(runId, ct));

    [HttpPost("payroll-runs/{runId:guid}/bulk-approve")]
    public async Task<ActionResult<BulkPayrollResultDto>> ApproveBulkPay(
        [FromRoute] Guid runId,
        [FromBody] BulkApprovePayrollRequest request,
        CancellationToken ct)
        => Ok(await hrService.ApproveAndExecuteBulkPayAsync(runId, request, ct));

    [HttpPost("payroll-items/{itemId:guid}/pay-cash")]
    public async Task<ActionResult<SalaryPaymentDto>> PayCash(
        [FromRoute] Guid itemId,
        [FromBody] PaySalaryCashRequest request,
        CancellationToken ct)
        => Ok(await hrService.PaySalaryCashAsync(itemId, request, ct));

    [HttpPost("payroll-items/{itemId:guid}/pay-digital")]
    public async Task<ActionResult<SalaryPaymentDto>> PayDigital(
        [FromRoute] Guid itemId,
        [FromBody] PaySalaryDigitalRequest request,
        CancellationToken ct)
        => Ok(await hrService.PaySalaryDigitalAsync(itemId, request, ct));

    [HttpGet("salary-payments/{paymentId:guid}/payslip.pdf")]
    public async Task<IActionResult> DownloadPayslip(
        [FromRoute] Guid paymentId,
        CancellationToken ct)
    {
        var pdf = await hrService.DownloadPayslipPdfAsync(paymentId, ct);
        return File(pdf, "application/pdf", $"payslip-{paymentId}.pdf");
    }

    [HttpGet("payroll/attendance-preview")]
    public async Task<ActionResult<AttendancePayrollPreviewDto>> GetAttendancePreview(
        [FromQuery] Guid branchId,
        [FromQuery] int year,
        [FromQuery] int month,
        CancellationToken ct)
        => Ok(await hrService.GetAttendancePayrollPreviewAsync(branchId, year, month, ct));

    [HttpPost("loans")]
    public async Task<ActionResult<StaffLoanDto>> CreateStaffLoan(
        [FromBody] CreateStaffLoanRequest request,
        CancellationToken ct)
        => Ok(await hrService.CreateStaffLoanAsync(request, ct));

    [HttpGet("payroll-runs/{runId:guid}/mpo-split.csv")]
    public async Task<IActionResult> ExportMpoSplitCsv(
        [FromRoute] Guid runId,
        CancellationToken ct)
    {
        var csv = await hrService.ExportMpoSplitCsvAsync(runId, ct);
        return File(System.Text.Encoding.UTF8.GetBytes(csv), "text/csv; charset=utf-8", $"mpo-split-{runId}.csv");
    }

    [HttpGet("my-leave-types")]
    public async Task<ActionResult<IReadOnlyList<LeaveTypeDto>>> GetMyLeaveTypes(CancellationToken ct)
        => Ok(await hrService.GetMyLeaveTypesAsync(ct));

    [HttpGet("my-leaves")]
    public async Task<ActionResult<IReadOnlyList<LeaveRequestListItemDto>>> GetMyLeaves(CancellationToken ct)
        => Ok(await hrService.GetMyLeavesAsync(ct));

    [HttpPost("my-leaves")]
    public async Task<ActionResult<LeaveRequestDto>> SubmitMyLeave(
        [FromBody] CreateMyLeaveRequest request,
        CancellationToken ct)
        => Ok(await hrService.SubmitMyLeaveAsync(request, ct));
}
