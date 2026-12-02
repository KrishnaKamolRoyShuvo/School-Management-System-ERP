using Sms.Contracts.Accounting;

namespace Sms.Application.Accounting;

public interface IAccountingService
{
    Task<AccountingOverviewDto> GetOverviewAsync(Guid? branchId = null, CancellationToken ct = default);
    Task<FinancialYearDto> CreateFinancialYearAsync(CreateFinancialYearRequest request, CancellationToken ct = default);
    Task<FinancialYearDto> CloseFinancialYearAsync(Guid financialYearId, CancellationToken ct = default);
    Task<AccountDto> CreateAccountAsync(CreateAccountRequest request, CancellationToken ct = default);
    Task<JournalEntryDto> PostJournalEntryAsync(PostJournalEntryRequest request, CancellationToken ct = default);
    Task<CashCloseDto> CloseCashDayAsync(CloseCashDayRequest request, CancellationToken ct = default);
    Task<DeletionRequestDto> RequestJournalDeletionAsync(RequestJournalDeletionRequest request, CancellationToken ct = default);
    Task<DeletionRequestDto> ApproveJournalDeletionAsync(Guid requestId, ApproveJournalDeletionRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<DeletionArchiveEntryDto>> ListDeletionArchiveAsync(Guid? branchId, CancellationToken ct = default);
    Task<ExpenseVoucherDto> CreateExpenseVoucherAsync(CreateExpenseVoucherRequest request, CancellationToken ct = default);
    Task<ExpenseVoucherDto> ApproveExpenseVoucherAsync(Guid voucherId, bool approve, CancellationToken ct = default);
    Task<IReadOnlyList<TrialBalanceLineDto>> GetTrialBalanceAsync(Guid branchId, CancellationToken ct = default);
}
