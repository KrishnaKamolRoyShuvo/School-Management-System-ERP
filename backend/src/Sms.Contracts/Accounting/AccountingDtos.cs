namespace Sms.Contracts.Accounting;

public sealed record CreateFinancialYearRequest(string Code, DateOnly StartDate, DateOnly EndDate);

public sealed record FinancialYearDto(Guid FinancialYearId, string Code, DateOnly StartDate, DateOnly EndDate, string Status);

public sealed record CreateAccountRequest(string Code, string NameEn, string NameBn, string AccountType);

public sealed record AccountDto(Guid AccountId, string Code, string NameEn, string NameBn, string AccountType);

public sealed record JournalLineInput(Guid AccountId, decimal Debit, decimal Credit);

public sealed record PostJournalEntryRequest(
    Guid BranchId,
    Guid? WingId,
    string SourceType,
    Guid SourceId,
    DateOnly? BusinessDate,
    bool IsSimulated,
    IReadOnlyList<JournalLineInput> Lines);

public sealed record JournalEntryDto(
    Guid EntryId,
    string ReferenceNumber,
    DateOnly BusinessDate,
    string SourceType,
    decimal TotalAmount,
    Guid? ReversalOfEntryId);

public sealed record CloseCashDayRequest(
    Guid BranchId,
    DateOnly BusinessDate,
    decimal CountedCashBdt,
    string? Notes);

public sealed record CashCloseDto(
    Guid CashCloseId,
    Guid BranchId,
    DateOnly BusinessDate,
    decimal ExpectedCashBdt,
    decimal CountedCashBdt,
    decimal VarianceBdt,
    string Status,
    int AlertJobsEnqueued);

public sealed record RequestJournalDeletionRequest(Guid JournalEntryId, string Reason);

public sealed record ApproveJournalDeletionRequest(bool Approve, string Note);

public sealed record DeletionRequestDto(
    Guid RequestId,
    Guid JournalEntryId,
    string Status,
    Guid? ReversalJournalEntryId);

public sealed record DeletionArchiveEntryDto(
    Guid ArchiveId,
    Guid OriginalJournalEntryId,
    Guid ReversalJournalEntryId,
    string Reason,
    DateTimeOffset ArchivedAtUtc,
    string SnapshotJson);

public sealed record CreateExpenseVoucherRequest(
    Guid BranchId,
    Guid ExpenseAccountId,
    Guid PaymentAccountId,
    decimal AmountBdt,
    string Description,
    DateOnly? BusinessDate);

public sealed record ExpenseVoucherDto(
    Guid VoucherId,
    Guid BranchId,
    decimal AmountBdt,
    string Status,
    Guid? PostedJournalEntryId);

public sealed record TrialBalanceLineDto(
    string AccountCode,
    string AccountNameEn,
    string AccountType,
    decimal TotalDebit,
    decimal TotalCredit);

public sealed record JournalEntryListItemDto(
    Guid EntryId,
    Guid BranchId,
    string ReferenceNumber,
    DateOnly BusinessDate,
    string SourceType,
    decimal TotalAmount,
    Guid? ReversalOfEntryId,
    DateTimeOffset PostedAtUtc);

public sealed record ExpenseVoucherListItemDto(
    Guid VoucherId,
    Guid BranchId,
    Guid ExpenseAccountId,
    string ExpenseAccountCode,
    Guid PaymentAccountId,
    string PaymentAccountCode,
    decimal AmountBdt,
    string Description,
    DateOnly BusinessDate,
    string Status,
    Guid RequestedByUserId,
    Guid? PostedJournalEntryId);

public sealed record AccountingOverviewDto(
    IReadOnlyList<FinancialYearDto> FinancialYears,
    IReadOnlyList<AccountDto> Accounts,
    IReadOnlyList<JournalEntryListItemDto> RecentJournals,
    IReadOnlyList<ExpenseVoucherListItemDto> ExpenseVouchers,
    IReadOnlyList<CashCloseDto> CashCloses,
    IReadOnlyList<TrialBalanceLineDto> TrialBalance);
