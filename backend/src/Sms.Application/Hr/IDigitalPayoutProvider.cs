namespace Sms.Application.Hr;

public sealed record DigitalDisbursementResult(
    string ProviderCode,
    string ProviderReference,
    bool IsSimulated);

public interface IDigitalPayoutProvider
{
    Task<DigitalDisbursementResult> DisburseAsync(
        string providerCode,
        Guid employeeId,
        decimal amountBdt,
        string voucherNumber,
        CancellationToken ct = default);
}
