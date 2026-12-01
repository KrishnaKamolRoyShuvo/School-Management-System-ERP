namespace Sms.Contracts.Sync;

public sealed record RegisterBranchNodeRequest(
    Guid BranchId,
    string NodeName);

public sealed record RegisteredBranchNodeDto(
    Guid NodeId,
    Guid BranchId,
    string BranchCode,
    string NodeName,
    string PlaintextNodeApiKey,
    string PlaintextHmacSecretBase64,
    string Status);

public sealed record RevokeBranchNodeRequest(string Reason);

public sealed record BranchNodeStatusDto(
    Guid NodeId,
    Guid BranchId,
    string BranchCode,
    string NodeName,
    string Status,
    string? RevokedReason,
    DateTimeOffset? LastHeartbeatAt,
    int LastClockDriftSeconds);

public sealed record SyncPacketEventDto(
    Guid EventId,
    string SenderBranchCode,
    string ExpectedOwnerBranchCode,
    string EntityType,
    Guid EntityId,
    long RowVersion,
    string PayloadJson);

public sealed record EncryptedSyncPacketRequest(
    Guid NodeId,
    DateTimeOffset BranchUtcTimestamp,
    long LocalMaxSerial,
    string EncryptedPayloadBase64,
    string HmacSignatureHex);

public sealed record SyncBatchResponseDto(
    Guid NodeId,
    int AppliedCount,
    int DuplicateCount,
    int ConflictCount,
    int ClockDriftSeconds,
    bool ClockDriftAlertQueued,
    long ReconciledSerial,
    bool MoneyLockCleared);

public sealed record SyncConflictDto(
    Guid ConflictId,
    Guid EventId,
    string ExpectedOwnerBranch,
    string SenderBranch,
    string EntityType,
    Guid EntityId,
    string ConflictReason,
    string Status,
    DateTimeOffset DetectedAt);

public sealed record ResolveSyncConflictRequest(string ResolutionStatus);

public sealed record InitiateCrossBranchTransferRequest(
    Guid StudentId,
    Guid FromBranchId,
    Guid ToBranchId,
    Guid TargetSectionId,
    Guid SourceEnrollmentId,
    string Reason);

public sealed record CrossBranchTransferDto(
    Guid TransferId,
    Guid StudentId,
    Guid FromBranchId,
    Guid ToBranchId,
    Guid TargetSectionId,
    string Status,
    Guid? TargetEnrollmentId);

public sealed record RunFailoverDrillRequest(
    Guid BranchId,
    string OldPrimaryNode,
    string PromotedStandbyNode,
    bool WitnessQuorumOk,
    bool OldPrimaryFenced,
    bool StandbyLsnCaughtUp,
    long CentralMaxSerial);

public sealed record FailoverDrillResultDto(
    Guid DrillId,
    Guid BranchId,
    string Outcome,
    string Summary,
    long ReconciledSerial,
    DateTimeOffset ExecutedAt);

public sealed record BranchOfflineStatusDto(
    Guid BranchId,
    string BranchCode,
    bool IsOfflineApplicable,
    bool IsWarningActive,
    bool IsMoneyLocked,
    int RemainingDays,
    int RemainingHours,
    int RemainingMinutes,
    DateTimeOffset? LastSuccessfulSyncAt);
