using Sms.Application.Common.Exceptions;
using Sms.Application.Hr;

namespace Sms.Infrastructure.Hr;

public sealed class SimulatedDigitalPayoutProvider : IDigitalPayoutProvider
{
    private static readonly HashSet<string> SupportedProviders = ["SIM_BEFTN", "SIM_BKASH", "SIM_NAGAD"];

    public Task<DigitalDisbursementResult> DisburseAsync(
        string providerCode,
        Guid employeeId,
        decimal amountBdt,
        string voucherNumber,
        CancellationToken ct = default)
    {
        var normalized = (providerCode ?? string.Empty).Trim().ToUpperInvariant();
        if (!SupportedProviders.Contains(normalized))
            throw new DomainRuleException("UNSUPPORTED_PAYOUT_PROVIDER", $"Digital payout provider '{providerCode}' is not supported. Use SIM_BEFTN, SIM_BKASH, or SIM_NAGAD.");

        var reference = $"{normalized}-{Guid.CreateVersion7():N}"[..Math.Min(32, normalized.Length + 13)];
        return Task.FromResult(new DigitalDisbursementResult(normalized, reference, IsSimulated: true));
    }
}
