namespace Sms.Contracts.Ops;

public sealed record CreateBackupRequest(
    Guid? BranchId,
    string BackupScope,
    bool SyncToCloud);

public sealed record BackupSnapshotDto(
    Guid Id,
    Guid? BranchId,
    string BackupScope,
    string StorageLocation,
    string CloudSyncStatus,
    string EncryptionAlgorithm,
    string PayloadSha256Hex,
    long ByteSize,
    long MaxReceiptSerialBefore,
    DateTimeOffset CreatedAtUtc);

public sealed record RunRestoreDrillRequest(
    Guid BackupSnapshotId,
    string TargetBranchCode,
    int CounterJumpDelta = 1000);

public sealed record RestoreDrillDto(
    Guid Id,
    Guid BackupSnapshotId,
    string TargetBranchCode,
    long SerialBefore,
    long SerialAfterJump,
    int CounterJumpDelta,
    bool ChecksumVerified,
    string Status,
    string? Notes,
    DateTimeOffset ExecutedAtUtc);

public sealed record RunUpgradeDrillRequest(
    string NodeRole,
    string CentralVersion,
    string TargetVersion);

public sealed record UpgradeDrillDto(
    Guid Id,
    string TargetVersion,
    bool CentralUpgradedFirst,
    int SchemaMigrationsApplied,
    string Status,
    string Reason,
    DateTimeOffset ExecutedAtUtc);

public sealed record ChatRetentionRunDto(
    int PurgedThreadCount,
    DateTimeOffset CutoffUtc,
    DateTimeOffset ExecutedAtUtc);

public sealed record OpsHealthOverviewDto(
    DateTimeOffset CheckedAtUtc,
    string DatabaseStatus,
    long DatabaseSizeBytes,
    int PendingJobs,
    int FailedJobs,
    int DeadLetterJobs,
    int OpenSyncConflicts,
    int BackupCount,
    DateTimeOffset? LastBackupAtUtc,
    DateTimeOffset? LastPassedRestoreDrillAtUtc,
    int StaleChatThreadsEligibleForPurge);
