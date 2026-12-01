namespace Sms.Domain.Reports;

/// <summary>
/// Neutralizes CSV formula injection (OWASP CSV Injection defense) and applies RFC-4180 quoting.
/// </summary>
public static class CsvFormulaSanitizer
{
    private static readonly char[] FormulaTriggers = ['=', '+', '-', '@', '\t', '\r'];

    public static string SanitizeCell(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var normalized = value;
        var first = normalized[0];
        var trimmedStart = normalized.TrimStart(' ', '\t', '\r', '\n');
        var startsWithFormula = FormulaTriggers.Contains(first)
            || (trimmedStart.Length > 0 && FormulaTriggers.Contains(trimmedStart[0]));

        if (startsWithFormula)
        {
            normalized = "'" + normalized;
        }

        if (normalized.IndexOfAny([',', '"', '\r', '\n']) >= 0)
        {
            normalized = "\"" + normalized.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
        }

        return normalized;
    }
}

/// <summary>
/// Pure dashboard KPI calculation helpers with zero-denominator guards.
/// </summary>
public static class DashboardMetricsCalculator
{
    public static decimal CalculateRatePercent(decimal numerator, decimal denominator)
    {
        if (denominator <= 0m)
        {
            return 0m;
        }

        var clamped = Math.Clamp(numerator / denominator, 0m, 1m);
        return Math.Round(clamped * 100m, 2, MidpointRounding.AwayFromZero);
    }

    public static decimal CalculateOccupancyPercent(int enrolled, int capacity)
    {
        if (capacity <= 0 || enrolled <= 0)
        {
            return 0m;
        }

        return Math.Round((decimal)enrolled / capacity * 100m, 2, MidpointRounding.AwayFromZero);
    }

    public static decimal CalculateNetSurplus(decimal totalIncome, decimal totalExpense)
        => Math.Round(totalIncome - totalExpense, 2, MidpointRounding.AwayFromZero);
}
