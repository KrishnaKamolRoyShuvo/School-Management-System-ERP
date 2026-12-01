using Sms.Contracts.Sync;

namespace Sms.Application.Sync;

public interface ISyncService
{
    Task<RegisteredBranchNodeDto> RegisterBranchNodeAsync(RegisterBranchNodeRequest request, CancellationToken ct = default);
    Task<BranchNodeStatusDto> RevokeBranchNodeAsync(Guid nodeId, RevokeBranchNodeRequest request, CancellationToken ct = default);
    Task<SyncBatchResponseDto> ProcessSignedSyncBatchAsync(string nodeApiKey, EncryptedSyncPacketRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<SyncConflictDto>> ListConflictsAsync(CancellationToken ct = default);
    Task<SyncConflictDto> ResolveConflictAsync(Guid conflictId, ResolveSyncConflictRequest request, CancellationToken ct = default);
    Task<CrossBranchTransferDto> InitiateCrossBranchTransferAsync(InitiateCrossBranchTransferRequest request, CancellationToken ct = default);
    Task<CrossBranchTransferDto> CompleteCrossBranchTransferAsync(Guid transferId, CancellationToken ct = default);
    Task<BranchOfflineStatusDto> GetBranchOfflineStatusAsync(Guid branchId, CancellationToken ct = default);
    Task<(bool IsWarningActive, bool IsMoneyLocked)> EvaluateBranchMoneyLockAsync(Guid institutionId, IReadOnlyCollection<Guid> allowedBranchIds, CancellationToken ct = default);
    Task<FailoverDrillResultDto> ExecuteFailoverDrillAsync(RunFailoverDrillRequest request, CancellationToken ct = default);
}
