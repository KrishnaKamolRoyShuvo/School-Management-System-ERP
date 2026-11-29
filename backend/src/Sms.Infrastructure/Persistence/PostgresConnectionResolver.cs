using Microsoft.Extensions.Configuration;

namespace Sms.Infrastructure.Persistence;

/// <summary>
/// Converts either an Npgsql key-value connection string or a standard postgres:// URI
/// (Neon, RDS, Render, Docker) into a valid Npgsql connection string.
/// </summary>
public static class PostgresConnectionResolver
{
    public static string Resolve(IConfiguration configuration)
    {
        var raw = Environment.GetEnvironmentVariable("DATABASE_URL")
                  ?? configuration["DATABASE_URL"]
                  ?? configuration.GetConnectionString("DefaultConnection");

        if (string.IsNullOrWhiteSpace(raw))
        {
            return "Host=localhost;Port=5432;Database=sms_erp_dev;Username=sms_user;Password=sms_dev_password_change_me";
        }

        if (raw.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) ||
            raw.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
        {
            var uri = new Uri(raw);
            var userParts = uri.UserInfo.Split(':', 2);
            var username = Uri.UnescapeDataString(userParts[0]);
            var password = userParts.Length > 1 ? Uri.UnescapeDataString(userParts[1]) : string.Empty;
            var host = uri.Host;
            var port = uri.Port > 0 ? uri.Port : 5432;
            var db = uri.AbsolutePath.TrimStart('/');

            var requireSsl = uri.Query.Contains("sslmode=require", StringComparison.OrdinalIgnoreCase)
                             || host.EndsWith("neon.tech", StringComparison.OrdinalIgnoreCase);
            var sslSegment = requireSsl ? ";SSL Mode=Require;Trust Server Certificate=true" : string.Empty;

            return $"Host={host};Port={port};Database={db};Username={username};Password={password}{sslSegment}";
        }

        return raw;
    }
}
