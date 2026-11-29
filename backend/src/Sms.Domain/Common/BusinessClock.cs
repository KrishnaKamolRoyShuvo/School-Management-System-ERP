namespace Sms.Domain.Common;

/// <summary>
/// Evaluates calendar business dates in the institution's local timezone (Asia/Dhaka by default)
/// and calculates the remaining 7-day offline operating window for hybrid branch servers.
/// </summary>
public interface IBusinessClock
{
    DateTimeOffset UtcNow { get; }
    DateOnly GetBusinessDate(DateTimeOffset? utcTimestamp = null);
    OfflineWindowSnapshot EvaluateOfflineWindow(
        TopologyMode topology,
        DateTimeOffset? lastSuccessfulSyncUtc,
        int maxOfflineDays = 7,
        int warningStartDay = 5);
}

public sealed record OfflineWindowSnapshot(
    bool IsOfflineApplicable,
    bool IsWarningActive,
    bool IsMoneyLocked,
    int RemainingDays,
    int RemainingHours,
    int RemainingMinutes,
    double TotalRemainingSeconds);

public sealed class DhakaBusinessClock : IBusinessClock
{
    private static readonly TimeZoneInfo DhakaTimeZone = ResolveDhakaTimeZone();

    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;

    public DateOnly GetBusinessDate(DateTimeOffset? utcTimestamp = null)
    {
        var instant = (utcTimestamp ?? UtcNow).ToUniversalTime();
        var localTime = TimeZoneInfo.ConvertTime(instant, DhakaTimeZone);
        return DateOnly.FromDateTime(localTime.DateTime);
    }

    public OfflineWindowSnapshot EvaluateOfflineWindow(
        TopologyMode topology,
        DateTimeOffset? lastSuccessfulSyncUtc,
        int maxOfflineDays = 7,
        int warningStartDay = 5)
    {
        if (topology != TopologyMode.Hybrid || lastSuccessfulSyncUtc is null)
        {
            return new OfflineWindowSnapshot(
                IsOfflineApplicable: false,
                IsWarningActive: false,
                IsMoneyLocked: false,
                RemainingDays: maxOfflineDays,
                RemainingHours: 0,
                RemainingMinutes: 0,
                TotalRemainingSeconds: TimeSpan.FromDays(maxOfflineDays).TotalSeconds);
        }

        var now = UtcNow;
        var elapsed = now - lastSuccessfulSyncUtc.Value.ToUniversalTime();
        if (elapsed < TimeSpan.Zero)
        {
            elapsed = TimeSpan.Zero;
        }

        var maxAllowed = TimeSpan.FromDays(maxOfflineDays);
        var remaining = maxAllowed - elapsed;
        if (remaining <= TimeSpan.Zero)
        {
            return new OfflineWindowSnapshot(
                IsOfflineApplicable: true,
                IsWarningActive: true,
                IsMoneyLocked: true,
                RemainingDays: 0,
                RemainingHours: 0,
                RemainingMinutes: 0,
                TotalRemainingSeconds: 0);
        }

        var isWarning = elapsed >= TimeSpan.FromDays(warningStartDay);
        return new OfflineWindowSnapshot(
            IsOfflineApplicable: true,
            IsWarningActive: isWarning,
            IsMoneyLocked: false,
            RemainingDays: remaining.Days,
            RemainingHours: remaining.Hours,
            RemainingMinutes: remaining.Minutes,
            TotalRemainingSeconds: Math.Floor(remaining.TotalSeconds));
    }

    private static TimeZoneInfo ResolveDhakaTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Asia/Dhaka");
        }
        catch (TimeZoneNotFoundException)
        {
            // Windows fallback ID
            return TimeZoneInfo.FindSystemTimeZoneById("Bangladesh Standard Time");
        }
    }
}
