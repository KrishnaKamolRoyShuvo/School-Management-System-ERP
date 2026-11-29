using Sms.Contracts.Lifecycle;

namespace Sms.Application.Lifecycle;

public interface IStudentLifecycleService
{
    Task<StudentIdConfigDto> ConfigureStudentIdAsync(ConfigureStudentIdRequest request, CancellationToken ct = default);
    Task<AllocatedStudentIdDto> AllocateNextStudentIdAsync(AllocateStudentIdRequest request, CancellationToken ct = default);
    Task<PromotionBatchResultDto> ExecuteSessionRolloverAsync(ExecuteSessionRolloverRequest request, CancellationToken ct = default);
    Task<StudentTransferResultDto> TransferSectionAsync(SectionTransferRequest request, CancellationToken ct = default);
    Task<StudentTransferResultDto> TransferBranchAsync(BranchTransferRequest request, CancellationToken ct = default);
    Task<TcWithdrawalDto> IssueTcWithdrawalAsync(IssueTcWithdrawalRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<DuplicatePersonMatchDto>> ScanDuplicatePersonsAsync(DuplicateScanRequest request, CancellationToken ct = default);
    Task<BulkImportResultDto> DryRunImportAsync(BulkImportStudentsRequest request, CancellationToken ct = default);
    Task<BulkImportResultDto> CommitImportAsync(BulkImportStudentsRequest request, CancellationToken ct = default);
}
