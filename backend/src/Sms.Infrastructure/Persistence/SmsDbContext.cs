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
    /// Ensures all 12 bounded PostgreSQL schemas and Stage-1/P2 DDL invariants exist.
    /// </summary>
    public async Task EnsureBoundedSchemasCreatedAsync(CancellationToken cancellationToken = default)
    {
        foreach (var schema in DatabaseSchemas.All)
        {
            // Schema names come strictly from the compile-time DatabaseSchemas.All whitelist
            var sql = $"CREATE SCHEMA IF NOT EXISTS \"{schema}\";";
            await Database.ExecuteSqlRawAsync(sql, cancellationToken);
        }

        await ApplyEmbeddedSchemaScriptsIfPresentAsync(cancellationToken);
    }

    private async Task ApplyEmbeddedSchemaScriptsIfPresentAsync(CancellationToken cancellationToken)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "database", "schema")))
        {
            dir = dir.Parent;
        }

        if (dir is null)
            return;

        var schemaDir = Path.Combine(dir.FullName, "database", "schema");
        await using var conn = new Npgsql.NpgsqlConnection(Database.GetConnectionString());
        await conn.OpenAsync(cancellationToken);

        foreach (var file in Directory.GetFiles(schemaDir, "*.sql").OrderBy(f => f, StringComparer.Ordinal))
        {
            var ddl = await File.ReadAllTextAsync(file, cancellationToken);
            await using var cmd = new Npgsql.NpgsqlCommand(ddl, conn);
            await cmd.ExecuteNonQueryAsync(cancellationToken);
        }
    }
}
