using System.Collections.Concurrent;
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
using Sms.Contracts.Foundation;
using Sms.Contracts.Sync;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Testcontainers.PostgreSql;

namespace Sms.ConcurrencyTests;

public sealed class P13ConcurrencyPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("sms_erp_p13_conc")
            .WithUsername("sms_p13_c")
            .WithPassword("sms_p13_c_pwd")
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

public sealed class P13SyncConcurrencyTests(P13ConcurrencyPostgresFixture fixture)
    : IClassFixture<P13ConcurrencyPostgresFixture>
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
    public async Task CON_20ParallelDuplicateSyncPushes_AppliedExactlyOnce()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var totp = new Rfc6238TotpService();

        var boot = await (await client.PostAsJsonAsync("/api/v1/bootstrap", new BootstrapRequest(
            "P13 Conc School", "পি১৩ সমান্তরাল স্কুল", "108914", "Hybrid",
            "GEN", "General", "সাধারণ", "DHKA", "Main", "মূল",
            "sa_p13c", "sa_p13c@school.edu.bd", "+8801711000140", "StrongPass#14", "VaultPass#140",
            "owner_p13c", "owner_p13c@school.edu.bd", "+8801711000141", "OwnerPass#14"))).Content.ReadFromJsonAsync<BootstrapResponse>();
        var login = await (await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("sa_p13c", "StrongPass#14", "MobileJwt"))).Content.ReadFromJsonAsync<LoginResponse>();
        var tokens = await (await client.PostAsJsonAsync("/api/v1/auth/2fa/verify",
            new VerifyTwoFactorRequest(login!.PendingSessionId!.Value, totp.ComputeCurrentCode(boot!.SuperAdminTotpSecretBase32))))
            .Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens!.AccessToken);

        var node = await (await client.PostAsJsonAsync("/api/v1/sync/nodes",
            new RegisterBranchNodeRequest(boot.InitialBranchId, "DHKA-Conc"))).Content.ReadFromJsonAsync<RegisteredBranchNodeDto>();
        Assert.NotNull(node);

        var evtId = Guid.CreateVersion7();
        var key = Convert.FromBase64String(node.PlaintextHmacSecretBase64);
        var plainBytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new[]
        {
            new SyncPacketEventDto(evtId, "DHKA", "DHKA", "Receipt", Guid.CreateVersion7(), 1, """{"amt":1500}""")
        }));
        var blob = new byte[12 + 16 + plainBytes.Length];
        RandomNumberGenerator.Fill(blob.AsSpan(0, 12));
        using (var aes = new AesGcm(key, 16))
            aes.Encrypt(blob.AsSpan(0, 12), plainBytes, blob.AsSpan(28), blob.AsSpan(12, 16));
        var payloadBase64 = Convert.ToBase64String(blob);
        var hmacHex = Convert.ToHexStringLower(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(payloadBase64)));
        var packet = new EncryptedSyncPacketRequest(node.NodeId, DateTimeOffset.UtcNow, 10, payloadBase64, hmacHex);

        var results = new ConcurrentBag<SyncBatchResponseDto>();
        using var gate = new ManualResetEventSlim(false);
        var tasks = Enumerable.Range(0, 20).Select(_ => Task.Run(async () =>
        {
            gate.Wait();
            using var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/sync/push")
            {
                Content = JsonContent.Create(packet)
            };
            req.Headers.Add("X-Sms-Node-Key", node.PlaintextNodeApiKey);
            var resp = await client.SendAsync(req);
            resp.EnsureSuccessStatusCode();
            results.Add((await resp.Content.ReadFromJsonAsync<SyncBatchResponseDto>())!);
        })).ToArray();

        gate.Set();
        await Task.WhenAll(tasks);

        Assert.Equal(1, results.Count(r => r.AppliedCount == 1));
        Assert.Equal(19, results.Count(r => r.DuplicateCount == 1));

        await using var conn = new NpgsqlConnection(fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cnt = new NpgsqlCommand("SELECT COUNT(*) FROM sync.sync_inbox_applied WHERE event_id = @id;", conn);
        cnt.Parameters.AddWithValue("id", evtId);
        Assert.Equal(1L, (long)(await cnt.ExecuteScalarAsync())!);
    }
}
