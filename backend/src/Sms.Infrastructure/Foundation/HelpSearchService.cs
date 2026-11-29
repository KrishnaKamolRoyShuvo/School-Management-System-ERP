using Microsoft.EntityFrameworkCore;
using Npgsql;
using Sms.Application.Security;
using Sms.Contracts.Foundation;
using Sms.Infrastructure.Persistence;

namespace Sms.Infrastructure.Foundation;

public sealed class HelpSearchService(SmsDbContext dbContext) : IHelpSearchService
{
    public async Task<HelpSearchResponse> SearchAsync(string query, CancellationToken ct = default)
    {
        var clean = (query ?? string.Empty).Trim();
        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        if (string.IsNullOrEmpty(clean))
        {
            var all = new List<HelpSearchItemDto>();
            await using var listCmd = new NpgsqlCommand(
                "SELECT slug, module_code, title_en, title_bn, summary_en, summary_bn FROM comms.help_articles ORDER BY module_code, slug;", conn);
            await using var reader = await listCmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                all.Add(new HelpSearchItemDto(
                    reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
                    reader.GetString(4), reader.GetString(5), "Exact"));
            }
            return new HelpSearchResponse(all, [], []);
        }

        var exact = new List<HelpSearchItemDto>();
        var close = new List<HelpSearchItemDto>();
        var relatedSlugs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenSlugs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        await using (var searchCmd = new NpgsqlCommand("""
            SELECT slug, module_code, title_en, title_bn, summary_en, summary_bn, related_slugs,
                   (title_en ILIKE '%' || @q || '%' OR title_bn ILIKE '%' || @q || '%') AS is_exact,
                   word_similarity(@q, title_en || ' ' || title_bn || ' ' || keywords_search) AS score
              FROM comms.help_articles
             WHERE title_en ILIKE '%' || @q || '%'
                OR title_bn ILIKE '%' || @q || '%'
                OR keywords_search ILIKE '%' || @q || '%'
                OR word_similarity(@q, title_en || ' ' || title_bn || ' ' || keywords_search) > 0.25
             ORDER BY is_exact DESC, score DESC
             LIMIT 12;
            """, conn))
        {
            searchCmd.Parameters.AddWithValue("q", clean);
            await using var reader = await searchCmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var slug = reader.GetString(0);
                var isExact = reader.GetBoolean(7);
                var dto = new HelpSearchItemDto(
                    slug, reader.GetString(1), reader.GetString(2), reader.GetString(3),
                    reader.GetString(4), reader.GetString(5), isExact ? "Exact" : "Close");

                seenSlugs.Add(slug);
                if (isExact)
                    exact.Add(dto);
                else
                    close.Add(dto);

                foreach (var rel in (string[])reader[6])
                    relatedSlugs.Add(rel);
            }
        }

        relatedSlugs.ExceptWith(seenSlugs);
        var related = new List<HelpSearchItemDto>();

        if (relatedSlugs.Count > 0)
        {
            await using var relCmd = new NpgsqlCommand("""
                SELECT slug, module_code, title_en, title_bn, summary_en, summary_bn
                  FROM comms.help_articles
                 WHERE slug = ANY(@slugs);
                """, conn);
            relCmd.Parameters.AddWithValue("slugs", relatedSlugs.ToArray());
            await using var reader = await relCmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                related.Add(new HelpSearchItemDto(
                    reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
                    reader.GetString(4), reader.GetString(5), "Related"));
            }
        }

        return new HelpSearchResponse(exact, close, related);
    }

    public async Task CompleteOnboardingAsync(Guid userId, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand("""
            INSERT INTO comms.user_onboarding_states (user_id, has_completed_tour, completed_at)
            VALUES (@uid, TRUE, NOW())
            ON CONFLICT (user_id) DO UPDATE SET
                has_completed_tour = TRUE,
                completed_at = NOW();
            """, conn);
        cmd.Parameters.AddWithValue("uid", userId);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
