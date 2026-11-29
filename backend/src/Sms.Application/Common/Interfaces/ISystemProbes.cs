using Sms.Domain.Common;

namespace Sms.Application.Common.Interfaces;

public interface INodeConfiguration
{
    TopologyMode Topology { get; }
    Guid NodeId { get; }
    string BranchCode { get; }
    int MaxOfflineDays { get; }
    bool SimulationConsoleEnabled { get; }
}

public sealed record DatabaseReadinessResult(
    bool IsReachable,
    long LatencyMs,
    IReadOnlyList<string> VerifiedSchemas,
    string? ErrorCode = null);

public interface IDatabaseReadinessProbe
{
    Task<DatabaseReadinessResult> CheckAsync(CancellationToken cancellationToken = default);
}
