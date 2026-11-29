using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Sms.Application.Common.Interfaces;
using Sms.Domain.Common;

namespace Sms.Infrastructure.Persistence;

public sealed class PostgresReadinessProbe(
    SmsDbContext dbContext,
    ILogger<PostgresReadinessProbe> logger) : IDatabaseReadinessProbe
{
    public async Task<DatabaseReadinessResult> CheckAsync(CancellationToken cancellationToken = default)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            await dbContext.Database.OpenConnectionAsync(cancellationToken);
            try
            {
                var verifiedSchemas = await dbContext.Database
                    .SqlQueryRaw<string>(
                        "SELECT schema_name FROM information_schema.schemata WHERE schema_name = ANY({0}) ORDER BY schema_name",
                        [DatabaseSchemas.All.ToArray()])
                    .ToListAsync(cancellationToken);

                sw.Stop();
                return new DatabaseReadinessResult(
                    IsReachable: true,
                    LatencyMs: sw.ElapsedMilliseconds,
                    VerifiedSchemas: verifiedSchemas);
            }
            finally
            {
                await dbContext.Database.CloseConnectionAsync();
            }
        }
        catch (Exception ex)
        {
            sw.Stop();
            logger.LogWarning(ex, "PostgreSQL readiness probe failed after {ElapsedMs}ms.", sw.ElapsedMilliseconds);
            return new DatabaseReadinessResult(
                IsReachable: false,
                LatencyMs: sw.ElapsedMilliseconds,
                VerifiedSchemas: [],
                ErrorCode: "DATABASE_UNREACHABLE");
        }
    }
}

public sealed class EnvironmentNodeConfiguration(IConfiguration configuration) : INodeConfiguration
{
    public TopologyMode Topology => ParseTopology(configuration["NODE_TYPE"]);

    public Guid NodeId =>
        Guid.TryParse(configuration["NODE_ID"], out var parsed) && parsed != Guid.Empty
            ? parsed
            : Guid.Parse("01937a00-0000-7000-8000-000000000001");

    public string BranchCode
    {
        get
        {
            if (Topology == TopologyMode.CloudOnly)
                return "ONLN";

            var raw = (configuration["BRANCH_CODE"] ?? "DHKU").Trim().ToUpperInvariant();
            return raw.Length == 4 && raw.All(char.IsAsciiLetterUpper) ? raw : "DHKU";
        }
    }

    public int MaxOfflineDays =>
        int.TryParse(configuration["MAX_OFFLINE_DAYS"], out var days) && days > 0 ? days : 7;

    public bool SimulationConsoleEnabled =>
        bool.TryParse(configuration["ENABLE_SIMULATION_CONSOLE"], out var enabled) && enabled;

    private static TopologyMode ParseTopology(string? value)
    {
        return (value ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "cloud" or "cloud_only" or "cloudonly" or "central" => TopologyMode.CloudOnly,
            "local" or "local_only" or "localonly" => TopologyMode.LocalOnly,
            "hybrid" or "branch" => TopologyMode.Hybrid,
            _ => TopologyMode.Standalone
        };
    }
}
