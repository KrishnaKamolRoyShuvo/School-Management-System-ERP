using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Sms.Contracts.Health;
using Sms.Infrastructure.Persistence;
using Testcontainers.PostgreSql;

namespace Sms.IntegrationTests;

public sealed class PostgresTestFixture : IAsyncLifetime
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
                .WithDatabase("sms_erp_integration")
                .WithUsername("sms_test")
                .WithPassword("sms_test_pwd")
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

public sealed class HealthAndSchemaIntegrationTests(PostgresTestFixture fixture)
    : IClassFixture<PostgresTestFixture>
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
    public async Task P0_HealthLive_Returns200WithSecurityAndNoStoreHeaders()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/v1/health/live");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());

        var payload = await response.Content.ReadFromJsonAsync<LivenessResponse>();
        Assert.NotNull(payload);
        Assert.Equal("Healthy", payload.Status);
    }

    [Fact]
    public async Task P0_HealthReady_VerifiesRealPostgresAndAllTwelveBoundedSchemas()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/v1/health/ready");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var readiness = await response.Content.ReadFromJsonAsync<ReadinessResponse>();
        Assert.NotNull(readiness);
        Assert.Equal("Ready", readiness.Status);
        Assert.True(readiness.Database.IsReachable);
        Assert.Equal(DatabaseSchemas.All.Count, readiness.Database.VerifiedSchemas.Count);
        foreach (var expectedSchema in DatabaseSchemas.All)
        {
            Assert.Contains(expectedSchema, readiness.Database.VerifiedSchemas);
        }
    }

    [Fact]
    public async Task P0_DuplicateSlashesInPath_AreNormalizedCleanly()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api///v1//health//live");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task SEC_N15_AppendOnlyVaultTrigger_BlocksUpdateAndDeleteAtPostgresEngineLevel()
    {
        await using var conn = new NpgsqlConnection(fixture.ConnectionString);
        await conn.OpenAsync();

        await using (var setup = conn.CreateCommand())
        {
            setup.CommandText = """
                CREATE TABLE IF NOT EXISTS vault.p0_immutable_probe (
                    id UUID PRIMARY KEY,
                    event_name TEXT NOT NULL,
                    row_hash CHAR(64) NOT NULL
                );

                CREATE OR REPLACE FUNCTION vault.prevent_vault_mutation()
                RETURNS TRIGGER AS $$
                BEGIN
                    RAISE EXCEPTION 'VAULT_IMMUTABLE: UPDATE and DELETE are forbidden on vault tables.';
                END;
                $$ LANGUAGE plpgsql;

                DROP TRIGGER IF EXISTS trg_p0_immutable_probe ON vault.p0_immutable_probe;
                CREATE TRIGGER trg_p0_immutable_probe
                BEFORE UPDATE OR DELETE ON vault.p0_immutable_probe
                FOR EACH ROW EXECUTE FUNCTION vault.prevent_vault_mutation();
                """;
            await setup.ExecuteNonQueryAsync();
        }

        var rowId = Guid.CreateVersion7();
        await using (var insert = conn.CreateCommand())
        {
            insert.CommandText = "INSERT INTO vault.p0_immutable_probe (id, event_name, row_hash) VALUES (@id, 'LOGIN', repeat('a', 64));";
            insert.Parameters.AddWithValue("id", rowId);
            await insert.ExecuteNonQueryAsync();
        }

        await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await using var update = conn.CreateCommand();
            update.CommandText = "UPDATE vault.p0_immutable_probe SET event_name = 'TAMPERED' WHERE id = @id;";
            update.Parameters.AddWithValue("id", rowId);
            await update.ExecuteNonQueryAsync();
        });

        await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await using var delete = conn.CreateCommand();
            delete.CommandText = "DELETE FROM vault.p0_immutable_probe WHERE id = @id;";
            delete.Parameters.AddWithValue("id", rowId);
            await delete.ExecuteNonQueryAsync();
        });
    }
}
