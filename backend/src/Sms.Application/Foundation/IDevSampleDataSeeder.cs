using Sms.Contracts.Foundation;

namespace Sms.Application.Foundation;

public interface IDevSampleDataSeeder
{
    Task<DevSeedResultDto> SeedSampleDataAsync(CancellationToken ct = default);
}
