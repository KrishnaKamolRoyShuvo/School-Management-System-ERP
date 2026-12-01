using FsCheck;
using FsCheck.Xunit;
using Sms.Domain.Reports;

namespace Sms.UnitTests;

public sealed class ReportingDomainTests
{
    [Theory]
    [InlineData("=SUM(A1:A2)", "'=SUM(A1:A2)")]
    [InlineData("+1+1", "'+1+1")]
    [InlineData("-cmd|' /C calc'!A0", "'-cmd|' /C calc'!A0")]
    [InlineData("@SUM(1,1)", "\"'@SUM(1,1)\"")]
    [InlineData("\t=1", "'\t=1")]
    [InlineData("   =2+2", "'   =2+2")]
    [InlineData("Tuition, Grade 10", "\"Tuition, Grade 10\"")]
    [InlineData("Plain Account", "Plain Account")]
    [InlineData(null, "")]
    [InlineData("", "")]
    public void CsvFormulaSanitizer_NeutralizesInjectionAndQuotesRfc4180(string? input, string expected)
    {
        Assert.Equal(expected, CsvFormulaSanitizer.SanitizeCell(input));
    }

    [Property(MaxTest = 100)]
    public bool CsvFormulaSanitizer_NeverOutputsUnescapedFormulaTrigger(NonNull<string> raw)
    {
        var sanitized = CsvFormulaSanitizer.SanitizeCell(raw.Get);
        if (string.IsNullOrEmpty(sanitized))
        {
            return true;
        }

        // Strip outer RFC-4180 quotes if present to inspect the logical cell prefix
        var inner = sanitized.Length >= 2 && sanitized[0] == '"' && sanitized[^1] == '"'
            ? sanitized[1..^1]
            : sanitized;

        var trimmed = inner.TrimStart(' ', '\t', '\r', '\n');
        return trimmed.Length == 0 || trimmed[0] is not ('=' or '+' or '-' or '@');
    }

    [Fact]
    public void DashboardMetricsCalculator_HandlesZeroDenominatorSafely()
    {
        Assert.Equal(0m, DashboardMetricsCalculator.CalculateRatePercent(50m, 0m));
        Assert.Equal(0m, DashboardMetricsCalculator.CalculateOccupancyPercent(10, 0));
        Assert.Equal(84.5m, DashboardMetricsCalculator.CalculateRatePercent(845m, 1000m));
        Assert.Equal(1500.25m, DashboardMetricsCalculator.CalculateNetSurplus(5000.50m, 3500.25m));
    }
}
