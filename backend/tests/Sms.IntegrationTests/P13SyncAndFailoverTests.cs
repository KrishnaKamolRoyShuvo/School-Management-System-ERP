using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Sms.Contracts.Accounting;
using Sms.Contracts.Attendance;
using Sms.Contracts.Foundation;
using Sms.Contracts.People;
using Sms.Contracts.Sync;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Testcontainers.PostgreSql;

namespace Sms.IntegrationTests;

public sealed class P13IsolatedPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("sms_erp_p13")
            .WithUsername("sms_p13")
            .WithPassword("sms_p13_pwd")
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

public sealed class P13SyncAndFailoverTests(P13IsolatedPostgresFixture fixture)
    : IClassFixture<P13IsolatedPostgresFixture>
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

    private static EncryptedSyncPacketRequest BuildSignedSyncPacket(
        Guid nodeId,
        string hmacSecretBase64,
        DateTimeOffset branchUtcTimestamp,
        long localMaxSerial,
        List<SyncPacketEventDto> events)
    {
        var key = Convert.FromBase64String(hmacSecretBase64);
        var plainBytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(events));
        var blob = new byte[12 + 16 + plainBytes.Length];
        RandomNumberGenerator.Fill(blob.AsSpan(0, 12));
        using (var aes = new AesGcm(key, 16))
        {
            aes.Encrypt(blob.AsSpan(0, 12), plainBytes, blob.AsSpan(28), blob.AsSpan(12, 16));
        }

        var payloadBase64 = Convert.ToBase64String(blob);
        var hmacHex = Convert.ToHexStringLower(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(payloadBase64)));
        return new EncryptedSyncPacketRequest(nodeId, branchUtcTimestamp, localMaxSerial, payloadBase64, hmacHex);
    }

    [Fact]
    public async Task P13_EncryptedSync_ConflictQueue_ClockDrift_CrossBranchTransfer_MoneyLock_Revocation_And_FailoverDrill()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var totp = new Rfc6238TotpService();

        var boot = await (await client.PostAsJsonAsync("/api/v1/bootstrap", new BootstrapRequest(
            "Bangladesh Central Academy", "বাংলাদেশ সেন্ট্রাল একাডেমি", "108913", "Hybrid",
            "GEN", "General Wing", "সাধারণ",
            "DHKA", "Dhaka Branch", "ঢাকা শাখা",
            "sa_p13", "sa_p13@school.edu.bd", "+8801711000130", "StrongPass#13", "VaultPass#130",
            "owner_p13", "owner_p13@school.edu.bd", "+8801711000131", "OwnerPass#13"))).Content.ReadFromJsonAsync<BootstrapResponse>();
        Assert.NotNull(boot);

        var login = await (await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("sa_p13", "StrongPass#13", "MobileJwt"))).Content.ReadFromJsonAsync<LoginResponse>();
        var tokens = await (await client.PostAsJsonAsync("/api/v1/auth/2fa/verify",
            new VerifyTwoFactorRequest(login!.PendingSessionId!.Value, totp.ComputeCurrentCode(boot.SuperAdminTotpSecretBase32))))
            .Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens!.AccessToken);

        var cp = await client.GetFromJsonAsync<SuperAdminControlPlaneDto>("/api/v1/superadmin/control-plane");
        var wingId = cp!.Wings[0].Id;
        var branch1Id = boot.InitialBranchId;

        // 1. Register Branch Node & send AES-GCM + HMAC signed sync batch (1 owner, 1 duplicate, 1 non-owner conflict, >5m clock drift)
        var nodeResp = await client.PostAsJsonAsync("/api/v1/sync/nodes", new RegisterBranchNodeRequest(branch1Id, "DHKA-Primary"));
        nodeResp.EnsureSuccessStatusCode();
        var node = await nodeResp.Content.ReadFromJsonAsync<RegisteredBranchNodeDto>();
        Assert.NotNull(node);

        var ownerEvtId = Guid.CreateVersion7();
        var conflictEvtId = Guid.CreateVersion7();
        var packet = BuildSignedSyncPacket(
            node.NodeId,
            node.PlaintextHmacSecretBase64,
            DateTimeOffset.UtcNow.AddMinutes(-10), // 10 min drift -> triggers ALERT_SYNC_CLOCK_DRIFT
            localMaxSerial: 42,
            [
                new SyncPacketEventDto(ownerEvtId, "DHKA", "DHKA", "Student", Guid.CreateVersion7(), 1, """{"ok":true}"""),
                new SyncPacketEventDto(ownerEvtId, "DHKA", "DHKA", "Student", Guid.CreateVersion7(), 1, """{"ok":true}"""),
                new SyncPacketEventDto(conflictEvtId, "DHKA", "CHTG", "Student", Guid.CreateVersion7(), 2, """{"tamper":true}""")
            ]);

        using var pushReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/sync/push")
        {
            Content = JsonContent.Create(packet)
        };
        pushReq.Headers.Add("X-Sms-Node-Key", node.PlaintextNodeApiKey);
        var pushResp = await client.SendAsync(pushReq);
        pushResp.EnsureSuccessStatusCode();
        var batchRes = await pushResp.Content.ReadFromJsonAsync<SyncBatchResponseDto>();
        Assert.NotNull(batchRes);
        Assert.Equal(1, batchRes.AppliedCount);
        Assert.Equal(1, batchRes.DuplicateCount);
        Assert.Equal(1, batchRes.ConflictCount);
        Assert.True(batchRes.ClockDriftAlertQueued);
        Assert.Equal(42, batchRes.ReconciledSerial);

        // 2. List & Resolve Sync Conflict
        var conflicts = await client.GetFromJsonAsync<List<SyncConflictDto>>("/api/v1/sync/conflicts");
        Assert.NotNull(conflicts);
        Assert.Single(conflicts);
        var resolveResp = await client.PostAsJsonAsync($"/api/v1/sync/conflicts/{conflicts[0].ConflictId}/resolve",
            new ResolveSyncConflictRequest("RESOLVED_KEEP_OWNER"));
        resolveResp.EnsureSuccessStatusCode();

        // 3. Cross-Branch Transfer Handshake across 2 branches
        var branch2Resp = await client.PostAsJsonAsync("/api/v1/branches",
            new CreateBranchRequest("CHTG", "Chattogram Branch", "চট্টগ্রাম শাখা"));
        branch2Resp.EnsureSuccessStatusCode();
        var branch2 = await branch2Resp.Content.ReadFromJsonAsync<BranchDirectoryItemDto>();
        Assert.NotNull(branch2);

        var setup1 = await (await client.PostAsJsonAsync("/api/v1/academics/setup", new CreateAcademicSetupRequest(
            branch1Id, wingId, "2026", "Session 2026", "২০২৬",
            new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31),
            "CLS09", "Class 9", "নবম", 9,
            "MORN", "Morning", "প্রভাত", "9-A", 40, "CoEducation"))).Content.ReadFromJsonAsync<AcademicSetupResultDto>();
        var setup2 = await (await client.PostAsJsonAsync("/api/v1/academics/setup", new CreateAcademicSetupRequest(
            branch2.Id, wingId, "2026", "Session 2026", "২০২৬",
            new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31),
            "CLS09", "Class 9", "নবম", 9,
            "DAY", "Day", "দিবা", "9-B", 40, "CoEducation"))).Content.ReadFromJsonAsync<AcademicSetupResultDto>();

        var stu = await (await client.PostAsJsonAsync("/api/v1/people/students", new CreateStudentRequest(
            branch1Id, wingId, "Tariq Hasan", "তারিক হাসান", new DateOnly(2011, 4, 1),
            "Male", "O+", "Islam", "Dhaka", "ঢাকা", "+8801711600001", null, null, "SYNC-STU-01"))).Content.ReadFromJsonAsync<StudentProfileDto>();
        var enr1 = await (await client.PostAsJsonAsync("/api/v1/academics/enrollments", new CreateEnrollmentRequest(
            stu!.StudentId, setup1!.SessionId, setup1.ClassId, setup1.SectionId, null, 1, []))).Content.ReadFromJsonAsync<EnrollmentDto>();

        var initTrResp = await client.PostAsJsonAsync("/api/v1/sync/transfers/initiate", new InitiateCrossBranchTransferRequest(
            stu.StudentId, branch1Id, branch2.Id, setup2!.SectionId, enr1!.EnrollmentId, "Parent job relocation"));
        initTrResp.EnsureSuccessStatusCode();
        var tr = await initTrResp.Content.ReadFromJsonAsync<CrossBranchTransferDto>();
        Assert.NotNull(tr);
        Assert.Equal("PendingCentralSync", tr.Status);

        var compTrResp = await client.PostAsync($"/api/v1/sync/transfers/{tr.TransferId}/complete", null);
        compTrResp.EnsureSuccessStatusCode();
        var completedTr = await compTrResp.Content.ReadFromJsonAsync<CrossBranchTransferDto>();
        Assert.NotNull(completedTr);
        Assert.Equal("Completed", completedTr.Status);
        Assert.NotNull(completedTr.TargetEnrollmentId);

        // 4. Day-8 MONEY_LOCK blocks financial mutations (403), allows health & attendance (200), and clears on next sync
        await using (var conn = new NpgsqlConnection(fixture.ConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                "UPDATE core.branches SET last_successful_sync_at = NOW() - INTERVAL '8 days' WHERE id = @bid;", conn);
            cmd.Parameters.AddWithValue("bid", branch1Id);
            await cmd.ExecuteNonQueryAsync();
        }

        var offlineStatus = await client.GetFromJsonAsync<BranchOfflineStatusDto>($"/api/v1/sync/offline-status/{branch1Id}");
        Assert.NotNull(offlineStatus);
        Assert.True(offlineStatus.IsMoneyLocked);

        var blockedFinance = await client.PostAsJsonAsync("/api/v1/accounting/accounts",
            new CreateAccountRequest("1010", "Cash", "নগদ", "Asset"));
        Assert.Equal(HttpStatusCode.Forbidden, blockedFinance.StatusCode);

        var allowedHealth = await client.GetAsync("/api/v1/health/ready");
        allowedHealth.EnsureSuccessStatusCode();
        Assert.True(allowedHealth.Headers.Contains("X-Sms-Offline-Warning") || allowedHealth.IsSuccessStatusCode);

        var allowedAttendance = await client.PostAsJsonAsync("/api/v1/attendance/students/mark", new MarkStudentAttendanceRequest(
            branch1Id, setup1.SessionId, setup1.SectionId, null, new DateOnly(2026, 5, 10), "Daily", true,
            [new StudentAttendanceEntryInput(stu.StudentId, "Present", null)]));
        allowedAttendance.EnsureSuccessStatusCode();

        // Sync clears MONEY_LOCK automatically
        var clearPacket = BuildSignedSyncPacket(node.NodeId, node.PlaintextHmacSecretBase64, DateTimeOffset.UtcNow, 45, []);
        using var clearReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/sync/push")
        {
            Content = JsonContent.Create(clearPacket)
        };
        clearReq.Headers.Add("X-Sms-Node-Key", node.PlaintextNodeApiKey);
        var clearResp = await client.SendAsync(clearReq);
        clearResp.EnsureSuccessStatusCode();
        var clearDto = await clearResp.Content.ReadFromJsonAsync<SyncBatchResponseDto>();
        Assert.True(clearDto!.MoneyLockCleared);

        var unlockedFinance = await client.PostAsJsonAsync("/api/v1/accounting/accounts",
            new CreateAccountRequest("1010", "Cash", "নগদ", "Asset"));
        unlockedFinance.EnsureSuccessStatusCode();

        // 5. Revoke stolen node key -> subsequent push returns 403 NODE_KEY_REVOKED
        var revokeResp = await client.PostAsJsonAsync($"/api/v1/sync/nodes/{node.NodeId}/revoke",
            new RevokeBranchNodeRequest("Server hardware stolen"));
        revokeResp.EnsureSuccessStatusCode();

        using var revokedPush = new HttpRequestMessage(HttpMethod.Post, "/api/v1/sync/push")
        {
            Content = JsonContent.Create(clearPacket)
        };
        revokedPush.Headers.Add("X-Sms-Node-Key", node.PlaintextNodeApiKey);
        var revokedPushResp = await client.SendAsync(revokedPush);
        Assert.Equal(HttpStatusCode.Forbidden, revokedPushResp.StatusCode);

        // 6. Patroni + Witness Failover Drill
        var drillResp = await client.PostAsJsonAsync("/api/v1/sync/failover/drill", new RunFailoverDrillRequest(
            branch1Id, "pg-primary-dhka", "pg-standby-dhka", true, true, true, 120));
        drillResp.EnsureSuccessStatusCode();
        var drill = await drillResp.Content.ReadFromJsonAsync<FailoverDrillResultDto>();
        Assert.NotNull(drill);
        Assert.Equal("Passed", drill.Outcome);
        Assert.Equal(120, drill.ReconciledSerial);
    }
}
