using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Sms.Contracts.Accounting;
using Sms.Contracts.Foundation;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Testcontainers.PostgreSql;

namespace Sms.ConcurrencyTests;

public sealed class P9ConcurrencyPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("sms_erp_p9_conc")
            .WithUsername("sms_p9_c")
            .WithPassword("sms_p9_c_pwd")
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

public sealed class P9AccountingConcurrencyTests(P9ConcurrencyPostgresFixture fixture)
    : IClassFixture<P9ConcurrencyPostgresFixture>
{
    private WebApplicationFactory<Program> CreateFactory()
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<SmsDbContext>>();
                services.AddDbContext<SmsDbContext>(opts => opts.UseNpgsql(fixture.ConnectionString));
            });
        });
    }

    [Fact]
    public async Task CON_ThirtyParallelJournalPostings_ProduceGaplessSerialsUsedHoldsAndBalancedLedger()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var totp = new Rfc6238TotpService();

        var boot = await (await client.PostAsJsonAsync("/api/v1/bootstrap", new BootstrapRequest(
            "Ledger Race School", "লেজার রেস স্কুল", "108901", "CloudOnly",
            "GEN", "General", "সাধারণ",
            "DHKL", "Main", "মূল",
            "sa_p9c", "sa_p9c@school.edu.bd", "+8801711000098", "StrongPass#98", "VaultPass#988",
            "owner_p9c", "owner_p9c@school.edu.bd", "+8801711000099", "OwnerPass#98"))).Content.ReadFromJsonAsync<BootstrapResponse>();

        var login = await (await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("sa_p9c", "StrongPass#98", "MobileJwt"))).Content.ReadFromJsonAsync<LoginResponse>();
        var tokens = await (await client.PostAsJsonAsync("/api/v1/auth/2fa/verify",
            new VerifyTwoFactorRequest(login!.PendingSessionId!.Value, totp.ComputeCurrentCode(boot!.SuperAdminTotpSecretBase32))))
            .Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens!.AccessToken);

        var accCash = await (await client.PostAsJsonAsync("/api/v1/accounting/accounts",
            new CreateAccountRequest("1010", "Cash in Hand", "নগদ", "Asset"))).Content.ReadFromJsonAsync<AccountDto>();
        var accInc = await (await client.PostAsJsonAsync("/api/v1/accounting/accounts",
            new CreateAccountRequest("4010", "Tuition", "টিউশন", "Income"))).Content.ReadFromJsonAsync<AccountDto>();

        var date = new DateOnly(2026, 3, 1);
        using var gate = new ManualResetEventSlim(false);
        var refs = new ConcurrentBag<string>();
        var tasks = Enumerable.Range(0, 30).Select(i => Task.Run(async () =>
        {
            gate.Wait();
            var res = await client.PostAsJsonAsync("/api/v1/accounting/journals", new PostJournalEntryRequest(
                boot.InitialBranchId, null, "FEE_PAYMENT", Guid.CreateVersion7(), date, false,
                [new JournalLineInput(accCash!.AccountId, 1000m, 0m), new JournalLineInput(accInc!.AccountId, 0m, 1000m)]));
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            var dto = await res.Content.ReadFromJsonAsync<JournalEntryDto>();
            refs.Add(dto!.ReferenceNumber);
        })).ToArray();

        gate.Set();
        await Task.WhenAll(tasks);

        Assert.Equal(30, refs.Count);
        Assert.Equal(30, refs.Distinct().Count());
        Assert.Contains("DHKL-000001", refs);
        Assert.Contains("DHKL-000030", refs);

        await using var conn = new NpgsqlConnection(fixture.ConnectionString);
        await conn.OpenAsync();
        await using (var holdCmd = new NpgsqlCommand("SELECT COUNT(*) FROM finance.number_holds WHERE status = 'USED';", conn))
            Assert.Equal(30L, (long)(await holdCmd.ExecuteScalarAsync())!);

        await using (var sumCmd = new NpgsqlCommand("SELECT COALESCE(SUM(debit) - SUM(credit), 0) FROM finance.journal_lines;", conn))
            Assert.Equal(0m, (decimal)(await sumCmd.ExecuteScalarAsync())!);
    }
}
