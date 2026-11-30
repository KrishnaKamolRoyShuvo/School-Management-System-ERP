namespace Sms.Domain.Hr;

public static class PayrollCalculationEngine
{
    public static decimal CalculateProRata(decimal monthlyAmount, int workedDays, int totalMonthDays)
    {
        if (monthlyAmount < 0)
            throw new ArgumentOutOfRangeException(nameof(monthlyAmount), "Monthly amount cannot be negative.");
        if (totalMonthDays is < 28 or > 31)
            throw new ArgumentOutOfRangeException(nameof(totalMonthDays), "Total month days must be between 28 and 31.");
        if (workedDays <= 0 || workedDays > totalMonthDays)
            throw new ArgumentOutOfRangeException(nameof(workedDays), "Worked days must be between 1 and total month days.");

        if (workedDays == totalMonthDays)
            return Math.Round(monthlyAmount, 2, MidpointRounding.AwayFromZero);

        return Math.Round(monthlyAmount * workedDays / totalMonthDays, 2, MidpointRounding.AwayFromZero);
    }

    public static decimal CalculateNetPayable(
        decimal fixedSalary,
        decimal allowances,
        decimal incentives,
        decimal deductions)
    {
        if (fixedSalary < 0 || allowances < 0 || incentives < 0 || deductions < 0)
            throw new ArgumentOutOfRangeException(nameof(fixedSalary), "Payroll components cannot be negative.");

        return Math.Max(0m, Math.Round(fixedSalary + allowances + incentives - deductions, 2, MidpointRounding.AwayFromZero));
    }

    public static int CalculateLatePenaltyDays(int lateCount, int latesPerPenaltyDay)
    {
        if (lateCount < 0)
            throw new ArgumentOutOfRangeException(nameof(lateCount));
        if (latesPerPenaltyDay <= 0)
            return 0;

        return lateCount / latesPerPenaltyDay;
    }

    public static decimal CalculateFullAndFinalSettlement(
        decimal proRataSalary,
        decimal pendingIncentives,
        decimal unusedLeaveEncashment,
        decimal loanBalance,
        decimal clearanceDues)
    {
        var gross = Math.Max(0m, proRataSalary) + Math.Max(0m, pendingIncentives) + Math.Max(0m, unusedLeaveEncashment);
        var deductions = Math.Max(0m, loanBalance) + Math.Max(0m, clearanceDues);
        return Math.Max(0m, Math.Round(gross - deductions, 2, MidpointRounding.AwayFromZero));
    }
}

public static class PayoutPinPolicy
{
    private static readonly HashSet<string> TrivialPins =
    [
        "1234", "12345", "123456", "4321", "54321", "654321", "0123", "01234", "012345"
    ];

    public static (bool IsValid, string? ErrorMessage) ValidatePin(string pin)
    {
        if (string.IsNullOrWhiteSpace(pin))
            return (false, "Payout PIN is required.");

        var trimmed = pin.Trim();
        if (trimmed.Length is < 4 or > 6 || !trimmed.All(char.IsAsciiDigit))
            return (false, "Payout PIN must be 4 to 6 digits.");

        if (trimmed.Distinct().Count() == 1 || TrivialPins.Contains(trimmed))
            return (false, "Payout PIN is too predictable. Choose a non-sequential PIN.");

        return (true, null);
    }

    public static string MaskAccountNumber(string? accountNumber)
    {
        if (string.IsNullOrWhiteSpace(accountNumber))
            return "CASH";

        var trimmed = accountNumber.Trim();
        return trimmed.Length <= 4
            ? "****"
            : "****" + trimmed[^4..];
    }
}
