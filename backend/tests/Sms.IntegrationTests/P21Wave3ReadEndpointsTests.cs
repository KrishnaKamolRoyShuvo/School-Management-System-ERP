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
using Sms.Contracts.Admin;
using Sms.Contracts.Fees;
using Sms.Contracts.Foundation;
using Sms.Contracts.Hr;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Testcontainers.PostgreSql;

namespace Sms.IntegrationTests;

public sealed class P21IsolatedPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("sms_erp_p21")
            .WithUsername("sms_p21")
            .WithPassword("sms_p21_pwd")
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

public sealed class P21Wave3ReadEndpointsTests(P21IsolatedPostgresFixture fixture)
    : IClassFixture<P21IsolatedPostgresFixture>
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

    private async Task<string> LoginWithDecryptedTotpAsync(
        HttpClient client,
        string username,
        string password,
        AesGcmFieldEncryptionService enc)
    {
        var loginResp = await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest(username, password, "MobileJwt"));
        loginResp.EnsureSuccessStatusCode();
        var login = await loginResp.Content.ReadFromJsonAsync<LoginResponse>();

        string totpSecret;
        await using (var conn = new NpgsqlConnection(fixture.ConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                "SELECT totp_secret_encrypted FROM security.user_accounts WHERE username = @u;", conn);
            cmd.Parameters.AddWithValue("u", username);
            var cipher = (byte[])(await cmd.ExecuteScalarAsync())!;
            totpSecret = enc.Decrypt(cipher);
        }

        var code = new Rfc6238TotpService().ComputeCurrentCode(totpSecret);
        var twoFa = await client.PostAsJsonAsync("/api/v1/auth/2fa/verify",
            new VerifyTwoFactorRequest(login!.PendingSessionId!.Value, code));
        twoFa.EnsureSuccessStatusCode();
        var tokenResp = await twoFa.Content.ReadFromJsonAsync<LoginResponse>();
        return tokenResp!.AccessToken!;
    }

    [Fact]
    public async Task Wave3OverviewEndpoints_ReturnSeededAndCreatedData_And_BlockStudentRole()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var enc = factory.Services.GetRequiredService<AesGcmFieldEncryptionService>();

        var bootstrapResp = await client.PostAsJsonAsync("/api/v1/bootstrap", new BootstrapRequest(
            "Dhaka Wave3 School", "ঢাকা ওয়েভ৩ স্কুল", "108921",
            "Hybrid", "MAIN", "Main Wing", "মূল শাখা",
            "DHKF", "Main Branch", "প্রধান শাখা",
            "p21superadmin", "p21sa@school.edu.bd", "+8801721000001",
            "StrongPass#2026!", "VaultMasterPass#2026!",
            "p21owner", "p21owner@school.edu.bd", "+8801721000002",
            "OwnerPass#2026!"));
        bootstrapResp.EnsureSuccessStatusCode();
        var boot = await bootstrapResp.Content.ReadFromJsonAsync<BootstrapResponse>();

        var adminToken = await LoginWithDecryptedTotpAsync(client, "p21superadmin", "StrongPass#2026!", enc);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        (await client.PostAsync("/api/v1/dev/seed-sample-data", null)).EnsureSuccessStatusCode();

        // Create leave type to verify HR overview
        (await client.PostAsJsonAsync("/api/v1/hr/leave-types",
            new CreateLeaveTypeRequest("CL", "Casual Leave", "নৈমিত্তিক ছুটি", 10, true))).EnsureSuccessStatusCode();

        var accOv = await client.GetFromJsonAsync<AccountingOverviewDto>("/api/v1/accounting/overview");
        Assert.NotNull(accOv);
        Assert.True(accOv!.Accounts.Count >= 3);
        Assert.True(accOv.RecentJournals.Count >= 2);
        Assert.NotEmpty(accOv.TrialBalance);

        var feeOv = await client.GetFromJsonAsync<FeesOverviewDto>("/api/v1/fees/overview");
        Assert.NotNull(feeOv);
        Assert.Equal(6, feeOv!.Schedules.Count);

        var hrOv = await client.GetFromJsonAsync<HrOverviewDto>("/api/v1/hr/overview");
        Assert.NotNull(hrOv);
        Assert.Single(hrOv!.LeaveTypes);
        Assert.Equal("CL", hrOv.LeaveTypes[0].Code);

        // STUDENT role is strictly blocked (403 Forbidden)
        var createStu = await client.PostAsJsonAsync("/api/v1/admin/users", new CreateBasicAdminUserRequest(
            boot!.InitialBranchId, "p21student", "p21stu@school.edu.bd", "+8801721000099",
            "Student User", "শিক্ষার্থী", "StudentPass#2026!", "STUDENT"));
        createStu.EnsureSuccessStatusCode();

        var stuToken = await LoginWithDecryptedTotpAsync(client, "p21student", "StudentPass#2026!", enc);
        using var stuClient = factory.CreateClient();
        stuClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", stuToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await stuClient.GetAsync("/api/v1/accounting/overview")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await stuClient.GetAsync("/api/v1/fees/overview")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await stuClient.GetAsync("/api/v1/hr/overview")).StatusCode);
    }
}
