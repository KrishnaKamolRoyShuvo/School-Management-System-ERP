namespace Sms.Domain.Transport;

public static class TransportFareAndCapacityEvaluator
{
    public static decimal ResolveEffectiveMonthlyFee(decimal routeFeeBdt, decimal? stopOverrideBdt)
    {
        var fee = stopOverrideBdt ?? routeFeeBdt;
        if (fee < 0m)
            throw new ArgumentOutOfRangeException(nameof(routeFeeBdt), "Transport fee cannot be negative.");
        return Math.Round(fee, 2, MidpointRounding.AwayFromZero);
    }

    public static bool HasAvailableSeat(int activeRiders, int seatCapacity)
    {
        if (seatCapacity <= 0)
            return false;
        return activeRiders < seatCapacity;
    }

    public static decimal CalculateFuelEfficiencyKmPerLiter(
        int previousOdometerKm,
        int currentOdometerKm,
        decimal liters)
    {
        if (currentOdometerKm < previousOdometerKm || liters <= 0m)
            throw new ArgumentOutOfRangeException(nameof(liters), "Invalid odometer reading or fuel liters.");

        return Math.Round((currentOdometerKm - previousOdometerKm) / liters, 2, MidpointRounding.AwayFromZero);
    }
}
