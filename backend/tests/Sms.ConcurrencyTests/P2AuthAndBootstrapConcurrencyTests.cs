using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Sms.Contracts.Foundation;
using Sms.Infrastructure.Persistence;
using Testcontainers.PostgreSql;

namespace Sms.ConcurrencyTests;

public sealed class P2ConcurrencyPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("sms_erp_p2_conc")
            .WithUsername("sms_p2c")
            .WithPassword("sms_p2c_pwd")
            .Build();

        await _container.StartAsync();
        ConnectionString = _container.GetConnectionString();

        var options = new DbContextOptionsBuilder<SmsDbContext>()
            .UseNpgsql(ConnectionString)
            .Options;

        await using var db = new SmsDbContext(options);
        await db.EnsureBoundedSchemasCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        if (_container is not null)
            await _container.DisposeAsync();
    }
}

public sealed class P2AuthAndBootstrapConcurrencyTests(P2ConcurrencyPostgresFixture fixture)
    : IClassFixture<P2ConcurrencyPostgresFixture>
{
    [Fact]
    public async Task CON_BootstrapRace_TenParallelRequests_ExactlyOneSucceedsAndNineGetConflict()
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

        using var client = factory.CreateClient();
        var req = new BootstrapRequest(
            InstitutionNameEn: "Race Test School",
            InstitutionNameBn: "রেস টেস্ট স্কুল",
            Eiin: "100001",
            TopologyMode: "CloudOnly",
            InitialWingCode: "EV",
            InitialWingNameEn: "English Version",
            InitialWingNameBn: "ইংলিশ ভার্সন",
            InitialBranchCode: "DHKU",
            InitialBranchNameEn: "Uttara",
            InitialBranchNameBn: "উত্তরা",
            SuperAdminUsername: "sa_race",
            SuperAdminEmail: "sa_race@school.edu.bd",
            SuperAdminPhoneE164: "+8801700000001",
            SuperAdminPassword: "StrongPassword#123",
            SuperAdminVaultPassphrase: "VaultPassword#123",
            OwnerUsername: "owner_race",
            OwnerEmail: "owner_race@school.edu.bd",
            OwnerPhoneE164: "+8801700000002",
            OwnerPassword: "OwnerPassword#123");

        using var gate = new ManualResetEventSlim(false);
        var tasks = Enumerable.Range(0, 10).Select(_ => Task.Run(async () =>
        {
            gate.Wait();
            return await client.PostAsJsonAsync("/api/v1/bootstrap", req);
        })).ToArray();

        gate.Set();
        var responses = await Task.WhenAll(tasks);

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(9, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
    }
}
