using System.Collections.Concurrent;
using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Sms.Infrastructure.Persistence;
using Testcontainers.PostgreSql;

namespace Sms.ConcurrencyTests;

public sealed class ConcurrencyPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        var externalDb = Environment.GetEnvironmentVariable("TEST_DATABASE_URL");
        if (!string.IsNullOrWhiteSpace(externalDb))
        {
            ConnectionString = externalDb;
        }
        else
        {
            _container = new PostgreSqlBuilder()
                .WithImage("postgres:16-alpine")
                .WithDatabase("sms_erp_concurrency")
                .WithUsername("sms_conc")
                .WithPassword("sms_conc_pwd")
                .Build();

            await _container.StartAsync();
            ConnectionString = _container.GetConnectionString();
        }

        var options = new DbContextOptionsBuilder<SmsDbContext>()
            .UseNpgsql(ConnectionString)
            .Options;

        await using var db = new SmsDbContext(options);
        await db.EnsureBoundedSchemasCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }
}

public sealed class ParallelDatabaseConcurrencyTests(ConcurrencyPostgresFixture fixture)
    : IClassFixture<ConcurrencyPostgresFixture>
{
    [Fact]
    public async Task CON05_FiftySimultaneousBranchCounterRequests_AllocateStrictlyUniqueGaplessSerials()
    {
        await using (var setupConn = new NpgsqlConnection(fixture.ConnectionString))
        {
            await setupConn.OpenAsync();
            await using var cmd = setupConn.CreateCommand();
            cmd.CommandText = """
                CREATE TABLE IF NOT EXISTS finance.p0_number_counter_probe (
                    branch_code CHAR(4) PRIMARY KEY,
                    last_serial BIGINT NOT NULL
                );
                INSERT INTO finance.p0_number_counter_probe (branch_code, last_serial)
                VALUES ('DHKU', 0)
                ON CONFLICT (branch_code) DO UPDATE SET last_serial = 0;
                """;
            await cmd.ExecuteNonQueryAsync();
        }

        const int parallelCallers = 50;
        var allocatedSerials = new ConcurrentBag<long>();
        using var startGate = new ManualResetEventSlim(false);

        var tasks = Enumerable.Range(0, parallelCallers).Select(_ => Task.Run(async () =>
        {
            startGate.Wait();
            await using var conn = new NpgsqlConnection(fixture.ConnectionString);
            await conn.OpenAsync();
            await using var tx = await conn.BeginTransactionAsync();

            long nextSerial;
            await using (var lockCmd = conn.CreateCommand())
            {
                lockCmd.Transaction = tx;
                lockCmd.CommandText = """
                    UPDATE finance.p0_number_counter_probe
                    SET last_serial = last_serial + 1
                    WHERE branch_code = 'DHKU'
                    RETURNING last_serial;
                    """;
                nextSerial = (long)(await lockCmd.ExecuteScalarAsync())!;
            }

            await tx.CommitAsync();
            allocatedSerials.Add(nextSerial);
        })).ToArray();

        startGate.Set();
        await Task.WhenAll(tasks);

        var ordered = allocatedSerials.OrderBy(x => x).ToList();
        Assert.Equal(parallelCallers, ordered.Count);
        Assert.Equal(Enumerable.Range(1, parallelCallers).Select(i => (long)i), ordered);
    }

    [Fact]
    public async Task CON_FortySimultaneousReadinessProbes_AllReturn200WithoutPoolExhaustion()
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
        var responses = await Task.WhenAll(
            Enumerable.Range(0, 40).Select(_ => client.GetAsync("/api/v1/health/ready")));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
    }
}
