using System.Text;
using System.Text.RegularExpressions;

namespace Sms.Domain.Lifecycle;

public sealed record StudentIdPatternInput(
    string PatternTemplate,
    string Prefix,
    string BranchCode,
    string WingCode,
    int AcademicYear,
    long SequenceNumber,
    int SequencePadding);

/// <summary>
/// Renders school-configured Student IDs using strictly Latin uppercase/numeric identifiers (D-004).
/// Supported tokens: {PREFIX}, {BRANCH}, {WING}, {YEAR}, {YY}, {SEQ}, {SEQ:N}
/// </summary>
public static partial class StudentIdFormatter
{
    public static string Format(StudentIdPatternInput input)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(input.SequenceNumber, 1);
        var padding = Math.Clamp(input.SequencePadding, 3, 8);
        var template = string.IsNullOrWhiteSpace(input.PatternTemplate)
            ? "{PREFIX}-{BRANCH}-{YEAR}-{SEQ}"
            : input.PatternTemplate.Trim();

        var prefix = SanitizeToken(input.Prefix, "STU");
        var branch = SanitizeToken(input.BranchCode, "MAIN");
        var wing = SanitizeToken(input.WingCode, "GEN");
        var yearFull = input.AcademicYear.ToString("D4");
        var yearShort = (input.AcademicYear % 100).ToString("D2");

        var rendered = template
            .Replace("{PREFIX}", prefix, StringComparison.OrdinalIgnoreCase)
            .Replace("{BRANCH}", branch, StringComparison.OrdinalIgnoreCase)
            .Replace("{WING}", wing, StringComparison.OrdinalIgnoreCase)
            .Replace("{YEAR}", yearFull, StringComparison.OrdinalIgnoreCase)
            .Replace("{YY}", yearShort, StringComparison.OrdinalIgnoreCase);

        // Support both {SEQ} and {SEQ:N}
        rendered = SeqTokenRegex().Replace(rendered, m =>
        {
            var customPad = m.Groups["pad"].Success && int.TryParse(m.Groups["pad"].Value, out var p)
                ? Math.Clamp(p, 3, 8)
                : padding;
            return input.SequenceNumber.ToString().PadLeft(customPad, '0');
        });

        // Strip any non-ASCII or unsupported characters to guarantee strict Latin uppercase IDs
        var cleanRendered = AllowedRenderedCharsRegex().Replace(rendered.ToUpperInvariant(), string.Empty);
        return string.IsNullOrWhiteSpace(cleanRendered)
            ? $"{prefix}-{branch}-{yearFull}-{input.SequenceNumber.ToString().PadLeft(padding, '0')}"
            : cleanRendered;
    }

    private static string SanitizeToken(string? raw, string fallback)
    {
        if (string.IsNullOrWhiteSpace(raw)) return fallback;
        var clean = NonAlnumRegex().Replace(raw.Trim().ToUpperInvariant(), string.Empty);
        return string.IsNullOrEmpty(clean) ? fallback : clean;
    }

    [GeneratedRegex(@"\{SEQ(?::(?<pad>\d+))?\}", RegexOptions.IgnoreCase)]
    private static partial Regex SeqTokenRegex();

    [GeneratedRegex(@"[^A-Z0-9]")]
    private static partial Regex NonAlnumRegex();

    [GeneratedRegex(@"[^A-Z0-9\-_/]")]
    private static partial Regex AllowedRenderedCharsRegex();
}

public sealed record TcClearanceInput(
    decimal OutstandingDuesBdt,
    bool LibraryCleared,
    bool AssetCleared,
    string? PrincipalOverrideReason);

public sealed record TcClearanceResult(
    bool IsCleared,
    bool UsedOverride,
    IReadOnlyList<string> BlockingReasons);

public static class TcClearanceEvaluator
{
    public static TcClearanceResult Evaluate(TcClearanceInput input)
    {
        var blockers = new List<string>();
        if (input.OutstandingDuesBdt > 0m)
            blockers.Add($"Outstanding dues of BDT {input.OutstandingDuesBdt:F2} must be settled.");
        if (!input.LibraryCleared)
            blockers.Add("Library books or fines are not cleared.");
        if (!input.AssetCleared)
            blockers.Add("Lab / hostel / ID assets are not cleared.");

        if (blockers.Count == 0)
            return new TcClearanceResult(true, false, blockers);

        if (!string.IsNullOrWhiteSpace(input.PrincipalOverrideReason) &&
            input.PrincipalOverrideReason.Trim().Length >= 10)
        {
            return new TcClearanceResult(true, true, blockers);
        }

        return new TcClearanceResult(false, false, blockers);
    }
}

public sealed record DuplicateCandidate(
    string NameEn,
    DateOnly DateOfBirth,
    string PhoneE164,
    string? BirthRegBlindHash);

public sealed record DuplicateMatchScore(int ConfidencePercent, string MatchReason);

public static class DuplicatePersonDetector
{
    public static DuplicateMatchScore? EvaluateMatch(DuplicateCandidate incoming, DuplicateCandidate existing)
    {
        if (!string.IsNullOrWhiteSpace(incoming.BirthRegBlindHash) &&
            string.Equals(incoming.BirthRegBlindHash, existing.BirthRegBlindHash, StringComparison.OrdinalIgnoreCase))
        {
            return new DuplicateMatchScore(100, "EXACT_BIRTH_REGISTRATION_MATCH");
        }

        var sameDob = incoming.DateOfBirth == existing.DateOfBirth;
        var samePhone = NormalizePhone(incoming.PhoneE164) == NormalizePhone(existing.PhoneE164);
        var sameName = NormalizeName(incoming.NameEn) == NormalizeName(existing.NameEn);

        if (sameDob && samePhone && sameName)
            return new DuplicateMatchScore(95, "EXACT_NAME_DOB_PHONE_MATCH");

        if (sameDob && samePhone)
            return new DuplicateMatchScore(85, "SAME_DOB_AND_PHONE");

        if (sameDob && sameName)
            return new DuplicateMatchScore(80, "SAME_NAME_AND_DOB");

        return null;
    }

    public static string NormalizeName(string s) =>
        string.Join(' ', s.Trim().ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));

    public static string NormalizePhone(string s) =>
        new(s.Where(char.IsDigit).ToArray());
}

/// <summary>
/// RFC-4180 compliant CSV / Excel-export tabular parser supporting UTF-8 Bangla fields and quoted commas.
/// </summary>
public static class TabularImportParser
{
    public static IReadOnlyList<Dictionary<string, string>> ParseCsv(string rawContent)
    {
        if (string.IsNullOrWhiteSpace(rawContent))
            return [];

        var content = rawContent.TrimStart('\uFEFF');
        var rows = ParseRawRows(content);
        if (rows.Count < 2)
            return [];

        var headers = rows[0].Select(h => h.Trim().ToLowerInvariant()).ToList();
        var results = new List<Dictionary<string, string>>(rows.Count - 1);

        for (var i = 1; i < rows.Count; i++)
        {
            var values = rows[i];
            if (values.All(string.IsNullOrWhiteSpace))
                continue;

            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var c = 0; c < headers.Count; c++)
            {
                dict[headers[c]] = c < values.Count ? values[c].Trim() : string.Empty;
            }
            results.Add(dict);
        }

        return results;
    }

    private static List<List<string>> ParseRawRows(string content)
    {
        var rows = new List<List<string>>();
        var currentRow = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;

        for (var i = 0; i < content.Length; i++)
        {
            var ch = content[i];
            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (i + 1 < content.Length && content[i + 1] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    field.Append(ch);
                }
            }
            else
            {
                if (ch == '"')
                {
                    inQuotes = true;
                }
                else if (ch == ',')
                {
                    currentRow.Add(field.ToString());
                    field.Clear();
                }
                else if (ch == '\r' || ch == '\n')
                {
                    if (ch == '\r' && i + 1 < content.Length && content[i + 1] == '\n')
                        i++;
                    currentRow.Add(field.ToString());
                    field.Clear();
                    rows.Add(currentRow);
                    currentRow = [];
                }
                else
                {
                    field.Append(ch);
                }
            }
        }

        if (field.Length > 0 || currentRow.Count > 0)
        {
            currentRow.Add(field.ToString());
            rows.Add(currentRow);
        }

        return rows;
    }
}
