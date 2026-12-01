namespace Sms.Domain.Sync;

public static class MoneyLockPolicy
{
    private static readonly string[] SafePrefixes =
    [
        "/api/v1/health",
        "/api/v1/auth",
        "/api/v1/sync",
        "/api/v1/attendance",
        "/api/v1/help",
        "/api/v1/exams",
        "/api/v1/timetable"
    ];

    private static readonly string[] BlockedMutationPrefixes =
    [
        "/api/v1/fees",
        "/api/v1/accounting",
        "/api/v1/hr/payroll-items",
        "/api/v1/hr/payroll-runs",
        "/api/v1/transport/expenses",
        "/api/v1/transport/invoices",
        "/api/v1/admin/users",
        "/api/v1/superadmin/features",
        "/api/v1/superadmin/approval-matrix"
    ];

    public static bool IsRouteBlockedByMoneyLock(string? path, string? httpMethod)
    {
        if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(httpMethod))
            return false;

        var method = httpMethod.Trim().ToUpperInvariant();
        if (method is "GET" or "HEAD" or "OPTIONS")
            return false;

        var normalizedPath = path.Trim().ToLowerInvariant();
        if (SafePrefixes.Any(p => normalizedPath.StartsWith(p, StringComparison.Ordinal)))
            return false;

        return BlockedMutationPrefixes.Any(p => normalizedPath.StartsWith(p, StringComparison.Ordinal));
    }
}

public static class ClockDriftPolicy
{
    public static (int DriftSeconds, bool ExceedsThreshold) EvaluateClockDrift(
        DateTimeOffset branchUtc,
        DateTimeOffset centralUtc,
        int maxAllowedSeconds = 300)
    {
        var driftSeconds = (int)Math.Round(Math.Abs((centralUtc.ToUniversalTime() - branchUtc.ToUniversalTime()).TotalSeconds));
        return (driftSeconds, driftSeconds > maxAllowedSeconds);
    }
}

public static class PatroniFailoverEvaluator
{
    public static (string Outcome, string Summary) Evaluate(
        bool witnessQuorumOk,
        bool oldPrimaryFenced,
        bool standbyLsnCaughtUp)
    {
        if (witnessQuorumOk && oldPrimaryFenced && standbyLsnCaughtUp)
            return ("Passed", "Witness quorum verified, old primary fenced, zero RPO confirmed.");

        return ("Failed", "Failover safety check failed: quorum, fencing, or zero-RPO LSN check missing.");
    }
}
