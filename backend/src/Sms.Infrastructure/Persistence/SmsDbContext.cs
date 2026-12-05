using Microsoft.EntityFrameworkCore;

namespace Sms.Infrastructure.Persistence;

/// <summary>
/// Canonical PostgreSQL 16 schema boundaries for the modular monolith.
/// </summary>
public static class DatabaseSchemas
{
    public const string Core = "core";
    public const string Security = "security";
    public const string People = "people";
    public const string Academics = "academics";
    public const string Admission = "admission";
    public const string Attendance = "attendance";
    public const string Exams = "exams";
    public const string Finance = "finance";
    public const string Hr = "hr";
    public const string Comms = "comms";
    public const string Sync = "sync";
    public const string Vault = "vault";

    public static readonly IReadOnlyList<string> All =
    [
        Core, Security, People, Academics, Admission, Attendance,
        Exams, Finance, Hr, Comms, Sync, Vault
    ];
}

public sealed class SmsDbContext(DbContextOptions<SmsDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(DatabaseSchemas.Core);
        base.OnModelCreating(modelBuilder);
    }

    /// <summary>
    /// Ensures all 12 bounded PostgreSQL schemas and Stage-1/P2/P3+ DDL invariants exist.
    /// Serialized with a PostgreSQL session advisory lock so multiple API instances booting
    /// concurrently against a shared database never collide on DDL statements.
    /// </summary>
    public async Task EnsureBoundedSchemasCreatedAsync(CancellationToken cancellationToken = default)
    {
        await using var conn = new Npgsql.NpgsqlConnection(Database.GetConnectionString());
        await conn.OpenAsync(cancellationToken);

        await using (var lockCmd = new Npgsql.NpgsqlCommand(
            "SELECT pg_advisory_lock(hashtext('sms_erp_schema_bootstrap_v1'));", conn))
        {
            await lockCmd.ExecuteNonQueryAsync(cancellationToken);
        }

        try
        {
            foreach (var schema in DatabaseSchemas.All)
            {
                // Schema names come strictly from the compile-time DatabaseSchemas.All whitelist
                await using var schemaCmd = new Npgsql.NpgsqlCommand(
                    $"CREATE SCHEMA IF NOT EXISTS \"{schema}\";", conn);
                await schemaCmd.ExecuteNonQueryAsync(cancellationToken);
            }

            await ApplyEmbeddedSchemaScriptsIfPresentAsync(conn, cancellationToken);
        }
        finally
        {
            await using var unlockCmd = new Npgsql.NpgsqlCommand(
                "SELECT pg_advisory_unlock(hashtext('sms_erp_schema_bootstrap_v1'));", conn);
            await unlockCmd.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    private static async Task ApplyEmbeddedSchemaScriptsIfPresentAsync(
        Npgsql.NpgsqlConnection conn,
        CancellationToken cancellationToken)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "database", "schema")))
        {
            dir = dir.Parent;
        }

        if (dir is not null)
        {
            var schemaDir = Path.Combine(dir.FullName, "database", "schema");
            var diskFiles = Directory.GetFiles(schemaDir, "*.sql").OrderBy(f => f, StringComparer.Ordinal).ToArray();
            if (diskFiles.Length > 0)
            {
                foreach (var file in diskFiles)
                {
                    var ddl = await File.ReadAllTextAsync(file, cancellationToken);
                    await using var cmd = new Npgsql.NpgsqlCommand(ddl, conn);
                    await cmd.ExecuteNonQueryAsync(cancellationToken);
                }
                return;
            }
        }

        var assembly = typeof(SmsDbContext).Assembly;
        var resourceNames = assembly.GetManifestResourceNames()
            .Where(name => name.Contains(".Persistence.SchemaScripts.", StringComparison.Ordinal) &&
                           name.EndsWith(".sql", StringComparison.OrdinalIgnoreCase))
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        if (resourceNames.Length == 0)
        {
            throw new InvalidOperationException("No database schema SQL scripts found on disk or in embedded resources.");
        }

        foreach (var resourceName in resourceNames)
        {
            await using var stream = assembly.GetManifestResourceStream(resourceName)
                ?? throw new InvalidOperationException($"Missing embedded schema resource: {resourceName}");
            using var reader = new StreamReader(stream);
            var ddl = await reader.ReadToEndAsync(cancellationToken);
            await using var cmd = new Npgsql.NpgsqlCommand(ddl, conn);
            await cmd.ExecuteNonQueryAsync(cancellationToken);
        }
    }
}
