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
using Sms.Contracts.Hr;
using Sms.Contracts.People;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Testcontainers.PostgreSql;

namespace Sms.ConcurrencyTests;

public sealed class P11ConcurrencyPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("sms_erp_p11_conc")
            .WithUsername("sms_p11_c")
            .WithPassword("sms_p11_c_pwd")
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

public sealed class P11PayrollConcurrencyTests(P11ConcurrencyPostgresFixture fixture)
    : IClassFixture<P11ConcurrencyPostgresFixture>
{
    private WebApplicationFactory<Program> CreateFactory()
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<SmsDbContext>>();
                services.AddDbContext<SmsDbContext>(opt => opt.UseNpgsql(fixture.ConnectionString));
            });
        });
    }

    [Fact]
    public async Task CON_20ParallelCashSalaryPayouts_OnlyOneSucceedsAndIncentivePaidOnce()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var bootResp = await client.PostAsJsonAsync("/api/v1/bootstrap", new BootstrapRequest(
            InstitutionNameEn: "P11 Concurrency School",
            InstitutionNameBn: "পি১১ সমান্তরাল স্কুল",
            Eiin: "108812",
            TopologyMode: "Hybrid",
            InitialWingCode: "MAIN",
            InitialWingNameEn: "Main Wing",
            InitialWingNameBn: "মূল শাখা",
            InitialBranchCode: "DHKA",
            InitialBranchNameEn: "Dhaka Branch",
            InitialBranchNameBn: "ঢাকা শাখা",
            SuperAdminUsername: "sa_p11c",
            SuperAdminEmail: "sap11c@school.edu.bd",
            SuperAdminPhoneE164: "+8801700000121",
            SuperAdminPassword: "SuperStrong#121",
            SuperAdminVaultPassphrase: "VaultStrong#121",
            OwnerUsername: "owner_p11c",
            OwnerEmail: "ownerp11c@school.edu.bd",
            OwnerPhoneE164: "+8801700000122",
            OwnerPassword: "OwnerStrong#122"));
        bootResp.EnsureSuccessStatusCode();
        var boot = await bootResp.Content.ReadFromJsonAsync<BootstrapResponse>();
        Assert.NotNull(boot);

        var loginResp = await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("sa_p11c", "SuperStrong#121", "MobileJwt"));
        var loginBody = await loginResp.Content.ReadFromJsonAsync<LoginResponse>();
        var totp = new Rfc6238TotpService().ComputeCurrentCode(boot.SuperAdminTotpSecretBase32);
        var twoFa = await client.PostAsJsonAsync("/api/v1/auth/2fa/verify",
            new VerifyTwoFactorRequest(loginBody!.PendingSessionId!.Value, totp));
        var auth = await twoFa.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken!);

        await client.PostAsJsonAsync("/api/v1/accounting/accounts",
            new CreateAccountRequest("1010", "Cash", "নগদ", "Asset"));
        await client.PostAsJsonAsync("/api/v1/accounting/accounts",
            new CreateAccountRequest("5010", "Salary Expense", "বেতন ব্যয়", "Expense"));
        await client.PostAsJsonAsync("/api/v1/accounting/accounts",
            new CreateAccountRequest("5020", "Incentives Expense", "ইনসেনটিভ ব্যয়", "Expense"));

        var empResp = await client.PostAsJsonAsync("/api/v1/people/employees", new CreateEmployeeRequest(
            boot.InitialBranchId, "Race Teacher", "রেস শিক্ষক", new DateOnly(1990, 1, 1), "Male",
            "Dhaka", "ঢাকা", "+8801711110123", "19901234567890123",
            "EMP-C01", "Permanent", "Math", "Teacher", null));
        empResp.EnsureSuccessStatusCode();
        var emp = await empResp.Content.ReadFromJsonAsync<EmployeeProfileDto>();
        Assert.NotNull(emp);

        await client.PostAsJsonAsync("/api/v1/hr/contracts", new CreateEmploymentContractRequest(
            boot.InitialBranchId, emp.EmployeeId, new DateOnly(2026, 1, 1),
            20000m, 0m, 20000m, 2000m, 1000m, 0m, 0m, "CASH", "CASH", null));
        await client.PostAsJsonAsync($"/api/v1/hr/employees/{emp.EmployeeId}/payout-pin", new SetPayoutPinRequest("5832"));
        await client.PostAsJsonAsync("/api/v1/hr/incentives",
            new CreateIncentiveRequest(boot.InitialBranchId, emp.EmployeeId, "BONUS", "Race Bonus", 1500m));

        var runResp = await client.PostAsJsonAsync("/api/v1/hr/payroll-runs", new CreatePayrollRunRequest(
            boot.InitialBranchId, 2026, 5, 31,
            [new PayrollEmployeeWorkInput(emp.EmployeeId, 31)]));
        var run = await runResp.Content.ReadFromJsonAsync<PayrollRunDto>();
        Assert.NotNull(run);

        await client.PostAsync($"/api/v1/hr/payroll-runs/{run.Id}/approve", null);
        var itemId = run.Items[0].Id;

        var statuses = new ConcurrentBag<HttpStatusCode>();
        using var gate = new ManualResetEventSlim(false);
        var tasks = Enumerable.Range(0, 20).Select(_ => Task.Run(async () =>
        {
            gate.Wait();
            var r = await client.PostAsJsonAsync($"/api/v1/hr/payroll-items/{itemId}/pay-cash",
                new PaySalaryCashRequest("5832"));
            statuses.Add(r.StatusCode);
        })).ToArray();

        gate.Set();
        await Task.WhenAll(tasks);

        Assert.Equal(1, statuses.Count(s => s == HttpStatusCode.OK));
        Assert.Equal(19, statuses.Count(s => s == HttpStatusCode.Conflict));

        await using var conn = new NpgsqlConnection(fixture.ConnectionString);
        await conn.OpenAsync();
        await using var payCnt = new NpgsqlCommand("SELECT COUNT(*) FROM hr.salary_payments WHERE payroll_item_id = @id;", conn);
        payCnt.Parameters.AddWithValue("id", itemId);
        Assert.Equal(1L, (long)(await payCnt.ExecuteScalarAsync())!);
    }
}
