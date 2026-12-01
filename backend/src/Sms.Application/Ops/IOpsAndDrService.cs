using Sms.Contracts.Ops;

namespace Sms.Application.Ops;

public interface IOpsAndDrService
{
    Task<OpsHealthOverviewDto> GetHealthOverviewAsync(CancellationToken ct = default);
    Task<IReadOnlyList<BackupSnapshotDto>> ListBackupsAsync(CancellationToken ct = default);
    Task<BackupSnapshotDto> CreateEncryptedBackupAsync(CreateBackupRequest request, CancellationToken ct = default);
    Task<RestoreDrillDto> RunRestoreAndCounterJumpDrillAsync(RunRestoreDrillRequest request, CancellationToken ct = default);
    Task<UpgradeDrillDto> RunCentralFirstUpgradeDrillAsync(RunUpgradeDrillRequest request, CancellationToken ct = default);
    Task<ChatRetentionRunDto> RunChatRetentionPurgeAsync(CancellationToken ct = default);
}
