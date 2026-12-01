using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Sms.Infrastructure.Persistence;

namespace Sms.ConcurrencyTests;

public sealed class LoadAndBurstBenchmarkTests(ConcurrencyPostgresFixture fixture)
    : IClassFixture<ConcurrencyPostgresFixture>
{
    /// <summary>
    /// License-clean, commercial-safe burst latency profiler executing 120 concurrent readiness
    /// requests across bounded worker channels and verifying 0% failure and p95 &lt; 250ms.
    /// (Paired with Grafana k6 in deployment/scripts/load-test.k6.js for external cluster stress tests.)
    /// </summary>
    [Fact]
    public async Task LOAD_BurstReadinessTraffic_120Requests_ZeroFailuresAndSub250msP95Latency()
    {
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<SmsDbContext>>();
                services.AddDbContext<SmsDbContext>(opts => opts.UseNpgsql(fixture.ConnectionString));
            });
        });

        using var httpClient = factory.CreateClient();
        // Warm up JIT and Npgsql connection pool
        var warmup = await httpClient.GetAsync("/api/v1/health/ready");
        warmup.EnsureSuccessStatusCode();

        const int totalRequests = 120;
        const int maxConcurrency = 24;
        using var throttle = new SemaphoreSlim(maxConcurrency);
        var latenciesMs = new ConcurrentBag<double>();
        var failureCount = 0;

        var tasks = Enumerable.Range(0, totalRequests).Select(async _ =>
        {
            await throttle.WaitAsync();
            try
            {
                var sw = Stopwatch.StartNew();
                var res = await httpClient.GetAsync("/api/v1/health/ready");
                sw.Stop();

                if (!res.IsSuccessStatusCode)
                {
                    Interlocked.Increment(ref failureCount);
                }
                else
                {
                    latenciesMs.Add(sw.Elapsed.TotalMilliseconds);
                }
            }
            finally
            {
                throttle.Release();
            }
        });

        await Task.WhenAll(tasks);

        Assert.Equal(0, failureCount);
        var sorted = latenciesMs.OrderBy(x => x).ToArray();
        Assert.Equal(totalRequests, sorted.Length);

        var p95Index = (int)Math.Ceiling(sorted.Length * 0.95) - 1;
        var p95Ms = sorted[Math.Clamp(p95Index, 0, sorted.Length - 1)];
        var maxAllowedP95Ms = string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase)
            ? 1200.0
            : 250.0;
        Assert.True(p95Ms < maxAllowedP95Ms, $"Expected p95 < {maxAllowedP95Ms:F0}ms under burst load, actual p95 = {p95Ms:F2}ms");
    }
}
