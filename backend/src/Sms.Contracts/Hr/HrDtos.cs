namespace Sms.Contracts.Hr;

public sealed record CreateEmploymentContractRequest(
    Guid BranchId,
    Guid EmployeeId,
    DateOnly EffectiveFrom,
    decimal BasicSalaryBdt,
    decimal MpoShareBdt,
    decimal InstitutionalShareBdt,
    decimal HouseRentBdt,
    decimal MedicalAllowanceBdt,
    decimal ProvidentFundBdt,
    decimal LoanInstallmentBdt,
    string DefaultPayoutMethod,
    string PayoutChannel,
    string? PayoutAccountNumber);

public sealed record EmploymentContractDto(
    Guid Id,
    Guid EmployeeId,
    decimal BasicSalaryBdt,
    decimal MpoShareBdt,
    decimal InstitutionalShareBdt,
    decimal HouseRentBdt,
    decimal MedicalAllowanceBdt,
    decimal ProvidentFundBdt,
    decimal LoanInstallmentBdt,
    string DefaultPayoutMethod,
    string PayoutChannel,
    string PayoutAccountMasked,
    string Status);

public sealed record CreateLeaveTypeRequest(
    string Code,
    string NameEn,
    string NameBn,
    int AnnualQuotaDays,
    bool IsPaid = true);

public sealed record LeaveTypeDto(
    Guid Id,
    string Code,
    string NameEn,
    string NameBn,
    int AnnualQuotaDays,
    bool IsPaid);

public sealed record AllocateLeaveBalanceRequest(
    Guid EmployeeId,
    Guid LeaveTypeId,
    int YearNumber,
    decimal AllocatedDays);

public sealed record LeaveBalanceDto(
    Guid Id,
    Guid EmployeeId,
    Guid LeaveTypeId,
    int YearNumber,
    decimal AllocatedDays,
    decimal UsedDays,
    decimal RemainingDays);

public sealed record CreateLeaveRequest(
    Guid BranchId,
    Guid EmployeeId,
    Guid LeaveTypeId,
    DateOnly FromDate,
    DateOnly ToDate,
    decimal TotalDays,
    string Reason);

public sealed record LeaveDecisionRequest(bool Approve);

public sealed record LeaveRequestDto(
    Guid Id,
    Guid EmployeeId,
    Guid LeaveTypeId,
    DateOnly FromDate,
    DateOnly ToDate,
    decimal TotalDays,
    string Status);

public sealed record SetPayoutPinRequest(string Pin);

public sealed record ResetPayoutPinRequest(string NewPin);

public sealed record PayoutPinStatusDto(
    Guid EmployeeId,
    bool IsPinSet,
    bool IsLocked,
    int FailedAttempts,
    int MaxAttempts);

public sealed record CreateIncentiveRequest(
    Guid BranchId,
    Guid EmployeeId,
    string IncentiveType,
    string Description,
    decimal AmountBdt);

public sealed record IncentiveDto(
    Guid Id,
    Guid EmployeeId,
    string IncentiveType,
    decimal AmountBdt,
    string Status,
    Guid? PayrollItemId);

public sealed record PayrollEmployeeWorkInput(
    Guid EmployeeId,
    int WorkedDays,
    decimal ExtraClassAllowanceBdt = 0m,
    decimal LatePenaltyDeductionBdt = 0m,
    string? PayoutMethodOverride = null);

public sealed record CreatePayrollRunRequest(
    Guid BranchId,
    int PayrollYear,
    int PayrollMonth,
    int TotalMonthDays,
    IReadOnlyList<PayrollEmployeeWorkInput> Employees);

public sealed record PayrollItemDto(
    Guid Id,
    Guid EmployeeId,
    int WorkedDays,
    int TotalMonthDays,
    decimal FixedSalaryBdt,
    decimal AllowancesBdt,
    decimal DeductionsBdt,
    decimal IncentivesTotalBdt,
    decimal NetPayableBdt,
    string PayoutMethod,
    string Status);

public sealed record PayrollRunDto(
    Guid Id,
    Guid BranchId,
    int PayrollYear,
    int PayrollMonth,
    string Status,
    IReadOnlyList<PayrollItemDto> Items);

public sealed record PaySalaryCashRequest(
    string EmployeePin,
    string? IdempotencyKey = null);

public sealed record PaySalaryDigitalRequest(
    string ProviderCode,
    string? IdempotencyKey = null);

public sealed record SalaryPaymentDto(
    Guid Id,
    Guid PayrollItemId,
    Guid EmployeeId,
    string PaymentMethod,
    string ProviderCode,
    string ProviderReference,
    decimal FixedAndAllowancesBdt,
    decimal IncentivesBdt,
    decimal DeductionsBdt,
    decimal NetPaidBdt,
    string VoucherNumber,
    Guid JournalEntryId,
    bool PinVerified,
    bool IsSimulated);

public sealed record BulkApprovePayrollRequest(string ProviderCode);

public sealed record BulkPayrollResultDto(
    Guid PayrollRunId,
    int PaidDigitalCount,
    int SkippedCashCount,
    decimal TotalDisbursedBdt,
    IReadOnlyList<SalaryPaymentDto> Payments);

public sealed record ContractListItemDto(
    Guid ContractId,
    Guid BranchId,
    Guid EmployeeId,
    string EmployeeCode,
    string EmployeeNameEn,
    DateOnly EffectiveFrom,
    decimal BasicSalaryBdt,
    decimal HouseRentBdt,
    decimal MedicalAllowanceBdt,
    decimal ProvidentFundBdt,
    string DefaultPayoutMethod,
    string PayoutChannel,
    string PayoutAccountMasked,
    string Status);

public sealed record LeaveRequestListItemDto(
    Guid Id,
    Guid BranchId,
    Guid EmployeeId,
    string EmployeeCode,
    string EmployeeNameEn,
    Guid LeaveTypeId,
    string LeaveTypeNameEn,
    DateOnly FromDate,
    DateOnly ToDate,
    decimal TotalDays,
    string Reason,
    string Status);

public sealed record IncentiveListItemDto(
    Guid Id,
    Guid BranchId,
    Guid EmployeeId,
    string EmployeeCode,
    string EmployeeNameEn,
    string IncentiveType,
    string Description,
    decimal AmountBdt,
    string Status);

public sealed record PayrollRunSummaryDto(
    Guid Id,
    Guid BranchId,
    int PayrollYear,
    int PayrollMonth,
    string Status,
    Guid? BulkRequestedByUserId,
    IReadOnlyList<PayrollItemDto> Items);

public sealed record SalaryPaymentListItemDto(
    Guid PaymentId,
    Guid PayrollItemId,
    Guid EmployeeId,
    string EmployeeCode,
    string EmployeeNameEn,
    string PaymentMethod,
    string ProviderCode,
    decimal NetDisbursedBdt,
    DateTimeOffset PaidAtUtc);

public sealed record SalaryRevisionDto(
    Guid Id,
    Guid BranchId,
    Guid EmployeeId,
    string EmployeeCode,
    string EmployeeNameEn,
    decimal PreviousBasicBdt,
    decimal NewBasicBdt,
    string Reason,
    DateTimeOffset RevisedAt);

public sealed record StaffLoanDto(
    Guid Id,
    Guid BranchId,
    Guid EmployeeId,
    string EmployeeCode,
    string EmployeeNameEn,
    decimal PrincipalBdt,
    decimal MonthlyInstallmentBdt,
    decimal RemainingBalanceBdt,
    string Reason,
    string Status,
    DateTimeOffset CreatedAt);

public sealed record CreateStaffLoanRequest(
    Guid BranchId,
    Guid EmployeeId,
    decimal PrincipalBdt,
    decimal MonthlyInstallmentBdt,
    string Reason);

public sealed record AttendancePayrollPreviewItemDto(
    Guid EmployeeId,
    string EmployeeCode,
    string EmployeeNameEn,
    decimal BasicSalaryBdt,
    int StaffPresentDays,
    int StaffAbsentDays,
    decimal UnpaidLeaveDays,
    decimal ActiveLoanInstallmentBdt,
    decimal EstimatedDeductionBdt,
    decimal EstimatedNetPayableBdt);

public sealed record AttendancePayrollPreviewDto(
    Guid BranchId,
    int Year,
    int Month,
    IReadOnlyList<AttendancePayrollPreviewItemDto> Items);

public sealed record CreateMyLeaveRequest(
    Guid LeaveTypeId,
    DateOnly FromDate,
    DateOnly ToDate,
    string Reason);

public sealed record HrOverviewDto(
    IReadOnlyList<ContractListItemDto> Contracts,
    IReadOnlyList<LeaveTypeDto> LeaveTypes,
    IReadOnlyList<LeaveRequestListItemDto> LeaveRequests,
    IReadOnlyList<IncentiveListItemDto> Incentives,
    IReadOnlyList<PayrollRunSummaryDto> PayrollRuns,
    IReadOnlyList<SalaryPaymentListItemDto> SalaryPayments,
    IReadOnlyList<SalaryRevisionDto> SalaryRevisions,
    IReadOnlyList<StaffLoanDto> StaffLoans);
