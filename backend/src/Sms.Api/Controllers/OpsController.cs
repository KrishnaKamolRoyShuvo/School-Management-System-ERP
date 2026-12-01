using Microsoft.AspNetCore.Mvc;
using Sms.Application.Ops;
using Sms.Contracts.Ops;

namespace Sms.Api.Controllers;

[ApiController]
[Route("api/v1/ops")]
public sealed class OpsController(IOpsAndDrService opsService) : ControllerBase
{
    [HttpGet("health-overview")]
    public async Task<ActionResult<OpsHealthOverviewDto>> GetHealthOverview(CancellationToken ct)
        => Ok(await opsService.GetHealthOverviewAsync(ct));

    [HttpGet("backups")]
    public async Task<ActionResult<IReadOnlyList<BackupSnapshotDto>>> ListBackups(CancellationToken ct)
        => Ok(await opsService.ListBackupsAsync(ct));

    [HttpPost("backups")]
    public async Task<ActionResult<BackupSnapshotDto>> CreateBackup(
        [FromBody] CreateBackupRequest request,
        CancellationToken ct)
        => Ok(await opsService.CreateEncryptedBackupAsync(request, ct));

    [HttpPost("drills/restore")]
    public async Task<ActionResult<RestoreDrillDto>> RunRestoreDrill(
        [FromBody] RunRestoreDrillRequest request,
        CancellationToken ct)
        => Ok(await opsService.RunRestoreAndCounterJumpDrillAsync(request, ct));

    [HttpPost("drills/upgrade")]
    public async Task<ActionResult<UpgradeDrillDto>> RunUpgradeDrill(
        [FromBody] RunUpgradeDrillRequest request,
        CancellationToken ct)
        => Ok(await opsService.RunCentralFirstUpgradeDrillAsync(request, ct));

    [HttpPost("retention/chat-purge")]
    public async Task<ActionResult<ChatRetentionRunDto>> RunChatRetentionPurge(CancellationToken ct)
        => Ok(await opsService.RunChatRetentionPurgeAsync(ct));
}
