using FsCheck.Xunit;
using Sms.Domain.Transport;

namespace Sms.UnitTests;

public sealed class TransportDomainTests
{
    [Property(MaxTest = 100)]
    public bool TRN_EffectiveMonthlyFee_UsesStopOverrideWhenPresent(int rawRouteFee, int rawStopFee, bool useOverride)
    {
        var routeFee = Math.Abs(rawRouteFee % 10_000) + 500m;
        decimal? stopFee = useOverride ? Math.Abs(rawStopFee % 10_000) + 200m : null;

        var effective = TransportFareAndCapacityEvaluator.ResolveEffectiveMonthlyFee(routeFee, stopFee);
        return effective == (stopFee ?? routeFee);
    }

    [Fact]
    public void TRN_CapacityAndFuelEfficiency_EvaluateAccurately()
    {
        Assert.True(TransportFareAndCapacityEvaluator.HasAvailableSeat(2, 3));
        Assert.False(TransportFareAndCapacityEvaluator.HasAvailableSeat(3, 3));
        Assert.False(TransportFareAndCapacityEvaluator.HasAvailableSeat(0, 0));

        var kmPerLiter = TransportFareAndCapacityEvaluator.CalculateFuelEfficiencyKmPerLiter(12000, 12360, 30m);
        Assert.Equal(12.00m, kmPerLiter);
    }
}
