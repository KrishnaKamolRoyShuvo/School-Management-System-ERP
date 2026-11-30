using FsCheck.Xunit;
using Sms.Domain.Hr;

namespace Sms.UnitTests;

public sealed class HrPayrollDomainTests
{
    [Property(MaxTest = 100)]
    public bool HRP_ProRataSalary_NeverExceedsMonthlyAndIsNonNegative(int rawSalary, int rawWorked, int rawMonthDays)
    {
        var monthly = Math.Abs(rawSalary % 200_000) + 1000m;
        var totalDays = 28 + Math.Abs(rawMonthDays % 4);
        var worked = 1 + Math.Abs(rawWorked % totalDays);

        var proRata = PayrollCalculationEngine.CalculateProRata(monthly, worked, totalDays);
        return proRata > 0m && proRata <= monthly;
    }

    [Property(MaxTest = 100)]
    public bool HRP_NetPayable_IsAlwaysNonNegative(int f, int a, int inc, int ded)
    {
        var fixedSal = Math.Abs(f % 100_000);
        var allow = Math.Abs(a % 20_000);
        var incentive = Math.Abs(inc % 15_000);
        var deduction = Math.Abs(ded % 200_000);

        var net = PayrollCalculationEngine.CalculateNetPayable(fixedSal, allow, incentive, deduction);
        return net >= 0m;
    }

    [Fact]
    public void HRP_LatePenaltyAndFullAndFinal_ComputeAccurately()
    {
        Assert.Equal(2, PayrollCalculationEngine.CalculateLatePenaltyDays(7, 3));
        Assert.Equal(0, PayrollCalculationEngine.CalculateLatePenaltyDays(5, 0));

        var fnf = PayrollCalculationEngine.CalculateFullAndFinalSettlement(
            proRataSalary: 25000m,
            pendingIncentives: 3000m,
            unusedLeaveEncashment: 2000m,
            loanBalance: 5000m,
            clearanceDues: 1500m);
        Assert.Equal(23500m, fnf);
    }

    [Fact]
    public void HRP_PayoutPinPolicy_RejectsTrivialPinsAndAcceptsStrongPins()
    {
        Assert.False(PayoutPinPolicy.ValidatePin("1234").IsValid);
        Assert.False(PayoutPinPolicy.ValidatePin("1111").IsValid);
        Assert.False(PayoutPinPolicy.ValidatePin("123").IsValid);
        Assert.False(PayoutPinPolicy.ValidatePin("12ab").IsValid);

        Assert.True(PayoutPinPolicy.ValidatePin("4829").IsValid);
        Assert.True(PayoutPinPolicy.ValidatePin("839201").IsValid);
        Assert.Equal("****6789", PayoutPinPolicy.MaskAccountNumber("DBBL-0101-12346789"));
    }
}
