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
using Sms.Contracts.Ops;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Testcontainers.PostgreSql;

namespace Sms.IntegrationTests;

public sealed class P16IsolatedPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("sms_erp_p16")
            .WithUsername("sms_p16")
            .WithPassword("sms_p16_pwd")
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

public sealed class P16OpsAndDrTests(P16IsolatedPostgresFixture fixture)
    : IClassFixture<P16IsolatedPostgresFixture>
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
    public async Task Ops_EncryptedBackup_RestoreCounterJump_CentralFirstUpgrade_120DayPurge_And_PeopleRegression()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var enc = factory.Services.GetRequiredService<AesGcmFieldEncryptionService>();

        var bootstrapResp = await client.PostAsJsonAsync("/api/v1/bootstrap", new BootstrapRequest(
            "Dhaka Ops Academy", "ঢাকা অপস একাডেমি", "108916",
            "Hybrid", "MAIN", "Main Wing", "মূল শাখা",
            "DHKA", "Main Branch", "প্রধান শাখা",
            "p16superadmin", "p16sa@school.edu.bd", "+8801716000001",
            "StrongPass#2026!", "VaultMasterPass#2026!",
            "p16owner", "p16owner@school.edu.bd", "+8801716000002",
            "OwnerPass#2026!"));
        bootstrapResp.EnsureSuccessStatusCode();
        var boot = await bootstrapResp.Content.ReadFromJsonAsync<BootstrapResponse>();

        var adminToken = await LoginWithDecryptedTotpAsync(client, "p16superadmin", "StrongPass#2026!", enc);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        // Regression guard: GET /api/v1/people/students with null branchId must return 200 OK (never PG 42P18 500)
        var studentsResp = await client.GetAsync("/api/v1/people/students");
        Assert.Equal(HttpStatusCode.OK, studentsResp.StatusCode);

        // 1. Create AES-256-GCM encrypted cloud-synced backup snapshot
        var backupResp = await client.PostAsJsonAsync("/api/v1/ops/backups",
            new CreateBackupRequest(null, "CentralFull", true));
        backupResp.EnsureSuccessStatusCode();
        var backup = await backupResp.Content.ReadFromJsonAsync<BackupSnapshotDto>();
        Assert.NotNull(backup);
        Assert.Equal("AES-256-GCM", backup!.EncryptionAlgorithm);
        Assert.Equal("SyncedToCloud", backup.CloudSyncStatus);
        Assert.Equal(64, backup.PayloadSha256Hex.Length);

        // 2. Reject unsafe counter jump < 1000
        var badDrillResp = await client.PostAsJsonAsync("/api/v1/ops/drills/restore",
            new RunRestoreDrillRequest(backup.Id, "DHKA", 500));
        Assert.Equal(HttpStatusCode.BadRequest, badDrillResp.StatusCode);

        // 3. Execute valid restore drill (+1000 NumberCounter jump)
        var drillResp = await client.PostAsJsonAsync("/api/v1/ops/drills/restore",
            new RunRestoreDrillRequest(backup.Id, "DHKA", 1000));
        drillResp.EnsureSuccessStatusCode();
        var drill = await drillResp.Content.ReadFromJsonAsync<RestoreDrillDto>();
        Assert.NotNull(drill);
        Assert.Equal("Passed", drill!.Status);
        Assert.True(drill.ChecksumVerified);
        Assert.Equal(drill.SerialBefore + 1000, drill.SerialAfterJump);

        // 4. Central-first upgrade drill: Branch ahead of Central must be blocked; Central >= Target passes
        var blockedUpgrade = await (await client.PostAsJsonAsync("/api/v1/ops/drills/upgrade",
            new RunUpgradeDrillRequest("Branch", "1.15.0", "1.16.0"))).Content.ReadFromJsonAsync<UpgradeDrillDto>();
        Assert.Equal("BlockedCentralNotUpgraded", blockedUpgrade!.Status);
        Assert.False(blockedUpgrade.CentralUpgradedFirst);

        var passedUpgrade = await (await client.PostAsJsonAsync("/api/v1/ops/drills/upgrade",
            new RunUpgradeDrillRequest("Central", "1.15.0", "1.16.0"))).Content.ReadFromJsonAsync<UpgradeDrillDto>();
        Assert.Equal("Passed", passedUpgrade!.Status);
        Assert.True(passedUpgrade.CentralUpgradedFirst);
        Assert.True(passedUpgrade.SchemaMigrationsApplied >= 16);

        // 5. Seed one stale (>120d) and one active chat thread, then run 120d retention purge
        var staleThreadId = Guid.CreateVersion7();
        var activeThreadId = Guid.CreateVersion7();
        await using (var conn = new NpgsqlConnection(fixture.ConnectionString))
        {
            await conn.OpenAsync();
            Guid saId;
            await using (var uCmd = new NpgsqlCommand("SELECT id FROM security.user_accounts WHERE username = 'p16superadmin';", conn))
            {
                saId = (Guid)(await uCmd.ExecuteScalarAsync())!;
            }

            await using var seedCmd = new NpgsqlCommand("""
                INSERT INTO comms.chat_threads (id, institution_id, owner_user_id, title, last_interaction_at, created_at)
                VALUES
                    (@staleId, @inst, @uid, 'Old Thread', NOW() - INTERVAL '125 days', NOW() - INTERVAL '130 days'),
                    (@activeId, @inst, @uid, 'Active Thread', NOW(), NOW());
                """, conn);
            seedCmd.Parameters.AddWithValue("staleId", staleThreadId);
            seedCmd.Parameters.AddWithValue("activeId", activeThreadId);
            seedCmd.Parameters.AddWithValue("inst", boot!.InstitutionId);
            seedCmd.Parameters.AddWithValue("uid", saId);
            await seedCmd.ExecuteNonQueryAsync();
        }

        var purgeResp = await client.PostAsync("/api/v1/ops/retention/chat-purge", null);
        purgeResp.EnsureSuccessStatusCode();
        var purge = await purgeResp.Content.ReadFromJsonAsync<ChatRetentionRunDto>();
        Assert.Equal(1, purge!.PurgedThreadCount);

        // 6. Health overview reports backup count >= 1 and passed restore drill timestamp
        var health = await client.GetFromJsonAsync<OpsHealthOverviewDto>("/api/v1/ops/health-overview");
        Assert.NotNull(health);
        Assert.Equal("Healthy", health!.DatabaseStatus);
        Assert.True(health.BackupCount >= 1);
        Assert.NotNull(health.LastPassedRestoreDrillAtUtc);

        // 7. STUDENT role is strictly blocked (403 Forbidden)
        var createStu = await client.PostAsJsonAsync("/api/v1/admin/users", new CreateBasicAdminUserRequest(
            boot!.InitialBranchId, "p16student", "p16stu@school.edu.bd", "+8801716000099",
            "Student User", "শিক্ষার্থী", "StudentPass#2026!", "STUDENT"));
        createStu.EnsureSuccessStatusCode();

        var stuToken = await LoginWithDecryptedTotpAsync(client, "p16student", "StudentPass#2026!", enc);
        using var stuClient = factory.CreateClient();
        stuClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", stuToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await stuClient.GetAsync("/api/v1/ops/health-overview")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await stuClient.PostAsJsonAsync("/api/v1/ops/backups", new CreateBackupRequest(null, "CentralFull", false))).StatusCode);
    }
}
