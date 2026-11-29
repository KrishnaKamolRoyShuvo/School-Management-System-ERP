using Sms.Application.Common.Interfaces;
using Sms.Contracts.Health;
using Sms.Domain.Common;

namespace Sms.Application.Health;

public interface ISystemHealthService
{
    LivenessResponse GetLiveness();
    Task<ReadinessResponse> GetReadinessAsync(CancellationToken cancellationToken = default);
}

public sealed class SystemHealthService(
    INodeConfiguration nodeConfig,
    IBusinessClock clock,
    IDatabaseReadinessProbe dbProbe) : ISystemHealthService
{
    public LivenessResponse GetLiveness()
    {
        return new LivenessResponse(
            Status: "Healthy",
            Service: "School Management System ERP API",
            Version: "0.1.0-p0",
            TimestampUtc: clock.UtcNow);
    }

    public async Task<ReadinessResponse> GetReadinessAsync(CancellationToken cancellationToken = default)
    {
        var dbResult = await dbProbe.CheckAsync(cancellationToken);
        var businessDate = clock.GetBusinessDate();
        var offline = clock.EvaluateOfflineWindow(
            nodeConfig.Topology,
            lastSuccessfulSyncUtc: null,
            maxOfflineDays: nodeConfig.MaxOfflineDays);

        return new ReadinessResponse(
            Status: dbResult.IsReachable ? "Ready" : "Degraded",
            TopologyMode: nodeConfig.Topology.ToString(),
            BranchCode: nodeConfig.BranchCode,
            BusinessDateDhaka: businessDate.ToString("yyyy-MM-dd"),
            SimulationConsoleEnabled: nodeConfig.SimulationConsoleEnabled,
            Database: new DatabaseProbeDto(
                dbResult.IsReachable,
                dbResult.LatencyMs,
                dbResult.VerifiedSchemas,
                dbResult.ErrorCode),
            OfflineWindow: new OfflineWindowDto(
                offline.IsOfflineApplicable,
                offline.IsWarningActive,
                offline.IsMoneyLocked,
                offline.RemainingDays,
                offline.RemainingHours,
                offline.RemainingMinutes),
            TimestampUtc: clock.UtcNow);
    }
}
