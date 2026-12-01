using FsCheck.Xunit;
using Sms.Domain.Common;
using Sms.Domain.Sync;

namespace Sms.UnitTests;

public sealed class SyncAndOfflineDomainTests
{
    [Property(MaxTest = 100)]
    public bool SYNC_MoneyLockPolicy_NeverBlocksGetRequestsOrAttendance(string randomMethodSuffix)
    {
        _ = randomMethodSuffix;
        return !MoneyLockPolicy.IsRouteBlockedByMoneyLock("/api/v1/fees/checkout", "GET") &&
               !MoneyLockPolicy.IsRouteBlockedByMoneyLock("/api/v1/attendance/daily", "POST") &&
               !MoneyLockPolicy.IsRouteBlockedByMoneyLock("/api/v1/health/ready", "GET") &&
               MoneyLockPolicy.IsRouteBlockedByMoneyLock("/api/v1/fees/checkout", "POST") &&
               MoneyLockPolicy.IsRouteBlockedByMoneyLock("/api/v1/accounting/accounts", "POST");
    }

    [Fact]
    public void SYNC_OfflineWindow_Day4Normal_Day5Warning_Day7MoneyLock()
    {
        var clock = new DhakaBusinessClock();
        var now = clock.UtcNow;

        var day4 = clock.EvaluateOfflineWindow(TopologyMode.Hybrid, now.AddDays(-4));
        Assert.True(day4.IsOfflineApplicable);
        Assert.False(day4.IsWarningActive);
        Assert.False(day4.IsMoneyLocked);

        var day5 = clock.EvaluateOfflineWindow(TopologyMode.Hybrid, now.AddDays(-5).AddMinutes(-5));
        Assert.True(day5.IsWarningActive);
        Assert.False(day5.IsMoneyLocked);

        var day7 = clock.EvaluateOfflineWindow(TopologyMode.Hybrid, now.AddDays(-7).AddMinutes(-1));
        Assert.True(day7.IsWarningActive);
        Assert.True(day7.IsMoneyLocked);
    }

    [Fact]
    public void SYNC_ClockDriftAndFailoverEvaluator_EnforceThresholds()
    {
        var now = DateTimeOffset.UtcNow;
        var (okDrift, okExceeded) = ClockDriftPolicy.EvaluateClockDrift(now.AddSeconds(-120), now);
        Assert.Equal(120, okDrift);
        Assert.False(okExceeded);

        var (badDrift, badExceeded) = ClockDriftPolicy.EvaluateClockDrift(now.AddMinutes(-10), now);
        Assert.True(badDrift >= 600);
        Assert.True(badExceeded);

        Assert.Equal("Passed", PatroniFailoverEvaluator.Evaluate(true, true, true).Outcome);
        Assert.Equal("Failed", PatroniFailoverEvaluator.Evaluate(true, false, true).Outcome);
    }
}
