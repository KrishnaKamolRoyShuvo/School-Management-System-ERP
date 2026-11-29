namespace Sms.Contracts.Health;

public sealed record LivenessResponse(
    string Status,
    string Service,
    string Version,
    DateTimeOffset TimestampUtc);

public sealed record DatabaseProbeDto(
    bool IsReachable,
    long LatencyMs,
    IReadOnlyList<string> VerifiedSchemas,
    string? ErrorCode = null);

public sealed record OfflineWindowDto(
    bool IsOfflineApplicable,
    bool IsWarningActive,
    bool IsMoneyLocked,
    int RemainingDays,
    int RemainingHours,
    int RemainingMinutes);

public sealed record ReadinessResponse(
    string Status,
    string TopologyMode,
    string BranchCode,
    string BusinessDateDhaka,
    bool SimulationConsoleEnabled,
    DatabaseProbeDto Database,
    OfflineWindowDto OfflineWindow,
    DateTimeOffset TimestampUtc);
