namespace Sms.Contracts.Fees;

public sealed record DynamicFormFieldDto(
    string Key,
    string LabelEn,
    string LabelBn,
    string FieldType,
    bool Required,
    IReadOnlyList<string>? Options);

public sealed record CreateFeeFormTemplateRequest(
    Guid BranchId,
    Guid WingId,
    string Code,
    string TitleEn,
    string TitleBn,
    string FeeType,
    Guid CoaAccountId,
    decimal MinAmountBdt,
    decimal MaxAmountBdt,
    DateOnly ValidFrom,
    DateOnly ValidTo,
    IReadOnlyList<DynamicFormFieldDto> Fields);

public sealed record FeeFormTemplateDto(
    Guid FormId,
    string Code,
    string TitleEn,
    string TitleBn,
    string FeeType,
    string Status);

public sealed record GenerateStudentFeeScheduleRequest(
    Guid BranchId,
    Guid EnrollmentId,
    string CohortCode,
    int SessionYear,
    int SessionStartMonth,
    int SessionEndMonth,
    int AdmissionMonth,
    string MidYearBillingMode,
    decimal AdmissionFeeBdt,
    decimal MonthlyTuitionBdt);

public sealed record FeeScheduleItemDto(
    Guid ScheduleId,
    string FeeType,
    string? BillingYearMonth,
    decimal NetAmountBdt,
    string Status);

public sealed record CheckoutFeesRequest(
    Guid BranchId,
    Guid StudentId,
    Guid EnrollmentId,
    string IdempotencyKey,
    string PaymentChannel,
    IReadOnlyList<Guid> ScheduleIds,
    decimal AdvanceTopUpBdt,
    bool IsSimulated);

public sealed record FeeCheckoutResultDto(
    Guid PaymentId,
    string ReceiptNumber,
    decimal TotalPaidBdt,
    decimal AdvanceCreditBdt,
    Guid JournalEntryId,
    bool IsIdempotentReplay);

public sealed record CreateDoublePaymentCaseRequest(
    Guid BranchId,
    Guid StudentId,
    Guid EnrollmentId,
    string OriginalReceiptNumber,
    decimal OverpaymentAmountBdt);

public sealed record DoublePaymentCaseDto(
    Guid CaseId,
    Guid StudentId,
    string OriginalReceiptNumber,
    decimal OverpaymentAmountBdt,
    string ResolutionMode,
    string Status);

public sealed record ResolveDoublePaymentRequest(string ResolutionMode, bool IsBranchOffline);

public sealed record DoublePaymentResolutionDto(
    Guid CaseId,
    string ResolutionMode,
    string Status,
    string? OneTimeFourDigitCode,
    string? NoticeMessage);

public sealed record VerifyOfflineCashbackRequest(string FourDigitCode);

public sealed record FeeScheduleListItemDto(
    Guid ScheduleId,
    Guid BranchId,
    Guid EnrollmentId,
    Guid StudentId,
    string StudentCode,
    string StudentNameEn,
    string CohortCode,
    string FeeType,
    string? BillingYearMonth,
    decimal NetAmountBdt,
    decimal PaidAmountBdt,
    string Status,
    string? PaidReceiptNumber);

public sealed record FeePaymentListItemDto(
    Guid PaymentId,
    Guid BranchId,
    Guid StudentId,
    string StudentCode,
    string StudentNameEn,
    string ReceiptNumber,
    string PaymentChannel,
    decimal TotalPaidBdt,
    decimal AdvanceCreditBdt,
    DateTimeOffset PaidAtUtc);

public sealed record FeesOverviewDto(
    IReadOnlyList<FeeFormTemplateDto> FormTemplates,
    IReadOnlyList<FeeScheduleListItemDto> Schedules,
    IReadOnlyList<FeePaymentListItemDto> Payments,
    IReadOnlyList<DoublePaymentCaseDto> DoublePaymentCases);

public sealed record AdjustFeeScheduleRequest(
    string AdjustmentType,
    decimal AmountBdt,
    string Reason);

public sealed record FeeScheduleAdjustmentResultDto(
    Guid ScheduleId,
    decimal NetAmountBdt,
    decimal PaidAmountBdt,
    decimal DiscountAmountBdt,
    decimal LateFineBdt,
    string Status,
    string? DiscountReason);

public sealed record FeeAgingBucketDto(
    string BucketLabel,
    int Count,
    decimal TotalDueBdt);

public sealed record FeeDefaulterItemDto(
    Guid ScheduleId,
    Guid BranchId,
    Guid StudentId,
    string StudentCode,
    string StudentNameEn,
    string FeeType,
    string? BillingYearMonth,
    DateOnly EffectiveDueDate,
    int DaysOverdue,
    string BucketLabel,
    decimal NetAmountBdt,
    decimal PaidAmountBdt,
    decimal DueAmountBdt,
    DateTimeOffset? ReminderSentAt);

public sealed record FeeAgingReportDto(
    IReadOnlyList<FeeAgingBucketDto> Buckets,
    IReadOnlyList<FeeDefaulterItemDto> Defaulters,
    decimal TotalOutstandingBdt);

public sealed record SendFeeRemindersRequest(
    Guid BranchId,
    IReadOnlyList<Guid>? ScheduleIds,
    string? CustomMessage);

public sealed record SendFeeRemindersResponse(
    int RemindedCount,
    Guid NoticeId);
