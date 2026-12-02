using Microsoft.AspNetCore.Mvc;
using Sms.Application.Accounting;
using Sms.Contracts.Accounting;

namespace Sms.Api.Controllers;

[ApiController]
[Route("api/v1/accounting")]
public sealed class AccountingController(IAccountingService accountingService) : ControllerBase
{
    [HttpGet("overview")]
    public async Task<ActionResult<AccountingOverviewDto>> GetOverview([FromQuery] Guid? branchId, CancellationToken ct)
        => Ok(await accountingService.GetOverviewAsync(branchId, ct));

    [HttpPost("financial-years")]
    public async Task<ActionResult<FinancialYearDto>> CreateFinancialYear(
        [FromBody] CreateFinancialYearRequest request,
        CancellationToken ct)
        => Ok(await accountingService.CreateFinancialYearAsync(request, ct));

    [HttpPost("financial-years/{financialYearId:guid}/close")]
    public async Task<ActionResult<FinancialYearDto>> CloseFinancialYear(
        [FromRoute] Guid financialYearId,
        CancellationToken ct)
        => Ok(await accountingService.CloseFinancialYearAsync(financialYearId, ct));

    [HttpPost("accounts")]
    public async Task<ActionResult<AccountDto>> CreateAccount(
        [FromBody] CreateAccountRequest request,
        CancellationToken ct)
        => Ok(await accountingService.CreateAccountAsync(request, ct));

    [HttpPost("journals")]
    public async Task<ActionResult<JournalEntryDto>> PostJournal(
        [FromBody] PostJournalEntryRequest request,
        CancellationToken ct)
        => Ok(await accountingService.PostJournalEntryAsync(request, ct));

    [HttpPost("cash-close")]
    public async Task<ActionResult<CashCloseDto>> CloseCashDay(
        [FromBody] CloseCashDayRequest request,
        CancellationToken ct)
        => Ok(await accountingService.CloseCashDayAsync(request, ct));

    [HttpPost("deletion-requests")]
    public async Task<ActionResult<DeletionRequestDto>> RequestDeletion(
        [FromBody] RequestJournalDeletionRequest request,
        CancellationToken ct)
        => Ok(await accountingService.RequestJournalDeletionAsync(request, ct));

    [HttpPost("deletion-requests/{requestId:guid}/approve")]
    public async Task<ActionResult<DeletionRequestDto>> ApproveDeletion(
        [FromRoute] Guid requestId,
        [FromBody] ApproveJournalDeletionRequest request,
        CancellationToken ct)
        => Ok(await accountingService.ApproveJournalDeletionAsync(requestId, request, ct));

    [HttpGet("deletion-archive")]
    public async Task<ActionResult<IReadOnlyList<DeletionArchiveEntryDto>>> ListDeletionArchive(
        [FromQuery] Guid? branchId,
        CancellationToken ct)
        => Ok(await accountingService.ListDeletionArchiveAsync(branchId, ct));

    [HttpPost("expenses")]
    public async Task<ActionResult<ExpenseVoucherDto>> CreateExpense(
        [FromBody] CreateExpenseVoucherRequest request,
        CancellationToken ct)
        => Ok(await accountingService.CreateExpenseVoucherAsync(request, ct));

    [HttpPost("expenses/{voucherId:guid}/approve")]
    public async Task<ActionResult<ExpenseVoucherDto>> ApproveExpense(
        [FromRoute] Guid voucherId,
        [FromQuery] bool approve = true,
        CancellationToken ct = default)
        => Ok(await accountingService.ApproveExpenseVoucherAsync(voucherId, approve, ct));

    [HttpGet("trial-balance")]
    public async Task<ActionResult<IReadOnlyList<TrialBalanceLineDto>>> GetTrialBalance(
        [FromQuery] Guid branchId,
        CancellationToken ct)
        => Ok(await accountingService.GetTrialBalanceAsync(branchId, ct));
}
