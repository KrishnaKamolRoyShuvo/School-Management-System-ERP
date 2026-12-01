using Microsoft.AspNetCore.Mvc;
using Sms.Application.Sync;
using Sms.Contracts.Sync;

namespace Sms.Api.Controllers;

[ApiController]
[Route("api/v1/sync")]
public sealed class SyncController(ISyncService syncService) : ControllerBase
{
    [HttpPost("nodes")]
    public async Task<ActionResult<RegisteredBranchNodeDto>> RegisterNode(
        [FromBody] RegisterBranchNodeRequest request,
        CancellationToken ct)
        => Ok(await syncService.RegisterBranchNodeAsync(request, ct));

    [HttpPost("nodes/{nodeId:guid}/revoke")]
    public async Task<ActionResult<BranchNodeStatusDto>> RevokeNode(
        [FromRoute] Guid nodeId,
        [FromBody] RevokeBranchNodeRequest request,
        CancellationToken ct)
        => Ok(await syncService.RevokeBranchNodeAsync(nodeId, request, ct));

    [HttpGet("offline-status/{branchId:guid}")]
    public async Task<ActionResult<BranchOfflineStatusDto>> GetOfflineStatus(
        [FromRoute] Guid branchId,
        CancellationToken ct)
        => Ok(await syncService.GetBranchOfflineStatusAsync(branchId, ct));

    [HttpPost("push")]
    public async Task<ActionResult<SyncBatchResponseDto>> PushSyncPacket(
        [FromHeader(Name = "X-Sms-Node-Key")] string? nodeApiKey,
        [FromBody] EncryptedSyncPacketRequest request,
        CancellationToken ct)
        => Ok(await syncService.ProcessSignedSyncBatchAsync(nodeApiKey ?? string.Empty, request, ct));

    [HttpGet("conflicts")]
    public async Task<ActionResult<IReadOnlyList<SyncConflictDto>>> ListConflicts(CancellationToken ct)
        => Ok(await syncService.ListConflictsAsync(ct));

    [HttpPost("conflicts/{conflictId:guid}/resolve")]
    public async Task<ActionResult<SyncConflictDto>> ResolveConflict(
        [FromRoute] Guid conflictId,
        [FromBody] ResolveSyncConflictRequest request,
        CancellationToken ct)
        => Ok(await syncService.ResolveConflictAsync(conflictId, request, ct));

    [HttpPost("transfers/initiate")]
    public async Task<ActionResult<CrossBranchTransferDto>> InitiateCrossBranchTransfer(
        [FromBody] InitiateCrossBranchTransferRequest request,
        CancellationToken ct)
        => Ok(await syncService.InitiateCrossBranchTransferAsync(request, ct));

    [HttpPost("transfers/{transferId:guid}/complete")]
    public async Task<ActionResult<CrossBranchTransferDto>> CompleteCrossBranchTransfer(
        [FromRoute] Guid transferId,
        CancellationToken ct)
        => Ok(await syncService.CompleteCrossBranchTransferAsync(transferId, ct));

    [HttpPost("failover/drill")]
    public async Task<ActionResult<FailoverDrillResultDto>> RunFailoverDrill(
        [FromBody] RunFailoverDrillRequest request,
        CancellationToken ct)
        => Ok(await syncService.ExecuteFailoverDrillAsync(request, ct));
}
