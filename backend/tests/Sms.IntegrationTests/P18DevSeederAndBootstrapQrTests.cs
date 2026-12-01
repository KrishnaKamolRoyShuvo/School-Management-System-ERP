using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Sms.Contracts.Admin;
using Sms.Contracts.Foundation;
using Sms.Contracts.Reports;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Testcontainers.PostgreSql;

namespace Sms.IntegrationTests;

public sealed class P18IsolatedPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("sms_erp_p18")
            .WithUsername("sms_p18")
            .WithPassword("sms_p18_pwd")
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

public sealed class P18DevSeederAndBootstrapQrTests(P18IsolatedPostgresFixture fixture)
    : IClassFixture<P18IsolatedPostgresFixture>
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
    public async Task Bootstrap_ReturnsQrDataUris_And_DevSeeder_IsIdempotent_And_RbacProtected()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var enc = factory.Services.GetRequiredService<AesGcmFieldEncryptionService>();

        var bootstrapResp = await client.PostAsJsonAsync("/api/v1/bootstrap", new BootstrapRequest(
            "Dhaka Model Academy", "ঢাকা মডেল একাডেমি", "108918",
            "Hybrid", "MAIN", "Main Wing", "মূল শাখা",
            "DHKM", "Main Branch", "প্রধান শাখা",
            "p18superadmin", "p18sa@school.edu.bd", "+8801718000001",
            "StrongPass#2026!", "VaultMasterPass#2026!",
            "p18owner", "p18owner@school.edu.bd", "+8801718000002",
            "OwnerPass#2026!"));
        bootstrapResp.EnsureSuccessStatusCode();
        var boot = await bootstrapResp.Content.ReadFromJsonAsync<BootstrapResponse>();
        Assert.NotNull(boot);
        Assert.StartsWith("data:image/png;base64,", boot!.SuperAdminTotpQrDataUri);
        Assert.StartsWith("data:image/png;base64,", boot.OwnerTotpQrDataUri);

        // Unauthenticated call to dev seeder must be 401
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsync("/api/v1/dev/seed-sample-data", null)).StatusCode);

        var adminToken = await LoginWithDecryptedTotpAsync(client, "p18superadmin", "StrongPass#2026!", enc);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        // First seed populates sample school data
        var seed1Resp = await client.PostAsync("/api/v1/dev/seed-sample-data", null);
        seed1Resp.EnsureSuccessStatusCode();
        var seed1 = await seed1Resp.Content.ReadFromJsonAsync<DevSeedResultDto>();
        Assert.NotNull(seed1);
        Assert.False(seed1!.AlreadySeeded);
        Assert.Equal(6, seed1.StudentsSeeded);
        Assert.Equal(2, seed1.SectionsSeeded);
        Assert.Equal(6, seed1.FeeSchedulesSeeded);
        Assert.Equal(2, seed1.NoticesSeeded);

        // Replay is idempotent
        var seed2Resp = await client.PostAsync("/api/v1/dev/seed-sample-data", null);
        seed2Resp.EnsureSuccessStatusCode();
        var seed2 = await seed2Resp.Content.ReadFromJsonAsync<DevSeedResultDto>();
        Assert.NotNull(seed2);
        Assert.True(seed2!.AlreadySeeded);

        // Executive dashboard reflects seeded students, capacity, collections, and surplus
        var dashResp = await client.GetAsync("/api/v1/reports/dashboard");
        dashResp.EnsureSuccessStatusCode();
        var dash = await dashResp.Content.ReadFromJsonAsync<ExecutiveDashboardDto>();
        Assert.NotNull(dash);
        Assert.Equal(6, dash!.Occupancy.ActiveEnrolled);
        Assert.Equal(80, dash.Occupancy.TotalCapacity);
        Assert.Equal(24000m, dash.Collection.TotalCollected);
        Assert.Equal(3000m, dash.Collection.TotalDue);
        Assert.Equal(14000m, dash.IncomeExpense.NetSurplus);

        // STUDENT role is strictly blocked (403 Forbidden) from dev seeder
        var createStu = await client.PostAsJsonAsync("/api/v1/admin/users", new CreateBasicAdminUserRequest(
            boot.InitialBranchId, "p18student", "p18stu@school.edu.bd", "+8801718000099",
            "Student User", "শিক্ষার্থী", "StudentPass#2026!", "STUDENT"));
        createStu.EnsureSuccessStatusCode();

        var stuToken = await LoginWithDecryptedTotpAsync(client, "p18student", "StudentPass#2026!", enc);
        using var stuClient = factory.CreateClient();
        stuClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", stuToken);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await stuClient.PostAsync("/api/v1/dev/seed-sample-data", null)).StatusCode);
    }
}
