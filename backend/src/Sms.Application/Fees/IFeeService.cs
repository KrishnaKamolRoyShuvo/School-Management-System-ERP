using Sms.Contracts.Fees;

namespace Sms.Application.Fees;

public interface IFeeService
{
    Task<FeesOverviewDto> GetOverviewAsync(Guid? branchId = null, CancellationToken ct = default);
    Task<FeeFormTemplateDto> CreateAndPublishFeeFormAsync(CreateFeeFormTemplateRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<FeeScheduleItemDto>> GenerateStudentFeeScheduleAsync(GenerateStudentFeeScheduleRequest request, CancellationToken ct = default);
    Task<FeeCheckoutResultDto> CheckoutFeesAsync(CheckoutFeesRequest request, CancellationToken ct = default);
    Task<byte[]> DownloadReceiptPdfAsync(Guid paymentId, CancellationToken ct = default);
    Task<DoublePaymentCaseDto> CreateDoublePaymentCaseAsync(CreateDoublePaymentCaseRequest request, CancellationToken ct = default);
    Task<DoublePaymentResolutionDto> ResolveDoublePaymentAsync(Guid caseId, ResolveDoublePaymentRequest request, CancellationToken ct = default);
    Task<DoublePaymentResolutionDto> VerifyOfflineCashbackCodeAsync(Guid caseId, VerifyOfflineCashbackRequest request, CancellationToken ct = default);
    Task<FeeScheduleAdjustmentResultDto> AdjustScheduleAsync(Guid scheduleId, AdjustFeeScheduleRequest request, CancellationToken ct = default);
    Task<FeeAgingReportDto> GetAgingReportAsync(Guid? branchId = null, CancellationToken ct = default);
    Task<SendFeeRemindersResponse> SendDefaulterRemindersAsync(SendFeeRemindersRequest request, CancellationToken ct = default);
}
