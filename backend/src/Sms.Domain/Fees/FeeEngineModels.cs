using System.Security.Cryptography;
using System.Text;

namespace Sms.Domain.Fees;

public sealed record DynamicFormFieldDraft(
    string Key,
    string LabelEn,
    string LabelBn,
    string FieldType,
    bool Required,
    IReadOnlyList<string>? Options);

public sealed record DynamicFeeFormDraft(
    string Code,
    string TitleEn,
    string TitleBn,
    string FeeType,
    decimal MinAmountBdt,
    decimal MaxAmountBdt,
    DateOnly ValidFrom,
    DateOnly ValidTo,
    IReadOnlyList<DynamicFormFieldDraft> Fields);

public sealed record FormValidationResult(bool IsValid, string? ErrorCode, string? ErrorMessage);

public static class DynamicFeeFormValidator
{
    private static readonly HashSet<string> AllowedFieldTypes = new(StringComparer.Ordinal)
    {
        "Text", "Number", "Dropdown", "Date", "AmountInWords"
    };

    public static FormValidationResult ValidateForPublish(DynamicFeeFormDraft draft)
    {
        if (string.IsNullOrWhiteSpace(draft.Code) || string.IsNullOrWhiteSpace(draft.TitleEn) || string.IsNullOrWhiteSpace(draft.TitleBn))
            return new FormValidationResult(false, "FORM_METADATA_REQUIRED", "Form code, English title, and Bangla title are required.");

        if (draft.MinAmountBdt < 0m || draft.MaxAmountBdt < draft.MinAmountBdt)
            return new FormValidationResult(false, "INVALID_AMOUNT_RANGE", "Max amount must be >= min amount and non-negative.");

        if (draft.ValidTo < draft.ValidFrom)
            return new FormValidationResult(false, "INVALID_VALIDITY_DATES", "ValidTo date must be on or after ValidFrom date.");

        if (draft.Fields.Count == 0)
            return new FormValidationResult(false, "FORM_FIELDS_REQUIRED", "At least one field must be configured before publishing.");

        var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in draft.Fields)
        {
            if (string.IsNullOrWhiteSpace(field.Key) || string.IsNullOrWhiteSpace(field.LabelEn) || string.IsNullOrWhiteSpace(field.LabelBn))
                return new FormValidationResult(false, "FIELD_DETAILS_REQUIRED", "Every form field must have a key, English label, and Bangla label.");

            if (!seenKeys.Add(field.Key.Trim()))
                return new FormValidationResult(false, "DUPLICATE_FIELD_KEY", $"Duplicate field key '{field.Key}'.");

            if (!AllowedFieldTypes.Contains(field.FieldType))
                return new FormValidationResult(false, "UNSUPPORTED_FIELD_TYPE", $"FieldType '{field.FieldType}' is not allowed.");

            if (ContainsXssPayload(field.LabelEn) || ContainsXssPayload(field.LabelBn))
                return new FormValidationResult(false, "XSS_PAYLOAD_REJECTED", "Form labels cannot contain script or HTML event handlers.");

            if (field.FieldType == "Dropdown")
            {
                if (field.Options is null || field.Options.Count == 0)
                    return new FormValidationResult(false, "DROPDOWN_OPTIONS_REQUIRED", $"Dropdown field '{field.Key}' must define at least one option.");

                if (field.Options.Any(ContainsXssPayload))
                    return new FormValidationResult(false, "XSS_PAYLOAD_REJECTED", "Dropdown options cannot contain script payloads.");
            }
        }

        return new FormValidationResult(true, null, null);
    }

    private static bool ContainsXssPayload(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return false;
        var lower = text.ToLowerInvariant();
        return lower.Contains("<script", StringComparison.Ordinal) ||
               lower.Contains("javascript:", StringComparison.Ordinal) ||
               lower.Contains("onerror=", StringComparison.Ordinal) ||
               lower.Contains("onload=", StringComparison.Ordinal);
    }
}

public sealed record GeneratedFeeScheduleRow(
    string FeeType,
    string? BillingYearMonth,
    decimal NetAmountBdt,
    string Status);

public static class MidYearFeeScheduleGenerator
{
    public static IReadOnlyList<GeneratedFeeScheduleRow> Generate(
        int sessionYear,
        int sessionStartMonth,
        int sessionEndMonth,
        int admissionMonth,
        string midYearBillingMode,
        decimal admissionFeeBdt,
        decimal monthlyTuitionBdt)
    {
        if (sessionStartMonth is < 1 or > 12 || sessionEndMonth is < 1 or > 12 || sessionEndMonth < sessionStartMonth)
            throw new ArgumentOutOfRangeException(nameof(sessionStartMonth), "Invalid session month range.");

        var rows = new List<GeneratedFeeScheduleRow>();
        if (admissionFeeBdt > 0m)
        {
            rows.Add(new GeneratedFeeScheduleRow("ADMISSION", null, admissionFeeBdt, "BILLED"));
        }

        var fromAdmissionOnly = string.Equals(midYearBillingMode, "FromAdmissionMonthOnly", StringComparison.OrdinalIgnoreCase);

        for (var m = sessionStartMonth; m <= sessionEndMonth; m++)
        {
            var ym = $"{sessionYear:D4}-{m:D2}";
            var status = fromAdmissionOnly && m < admissionMonth ? "NOT_APPLICABLE" : "BILLED";
            rows.Add(new GeneratedFeeScheduleRow("MONTHLY_TUITION", ym, monthlyTuitionBdt, status));
        }

        return rows;
    }
}

public sealed record CashbackVerifyResult(bool IsVerified, bool ShouldLockOut, string? ErrorCode, string? ErrorMessage);

public static class CashbackCodePolicy
{
    public const int MaxFailedAttempts = 5;

    public static CashbackVerifyResult EvaluateVerification(
        string providedCode,
        string storedHashHex,
        DateTimeOffset expiresAtUtc,
        DateTimeOffset nowUtc,
        int currentFailedAttempts)
    {
        if (currentFailedAttempts >= MaxFailedAttempts)
            return new CashbackVerifyResult(false, true, "LOCKED_OUT", "Cashback code locked after 5 failed attempts.");

        if (nowUtc > expiresAtUtc)
            return new CashbackVerifyResult(false, false, "CODE_EXPIRED", "Cashback verification code has expired.");

        var providedHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(providedCode.Trim())));
        var match = CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(providedHash),
            Encoding.ASCII.GetBytes(storedHashHex.Trim().ToUpperInvariant()));

        if (!match)
        {
            var nextAttempts = currentFailedAttempts + 1;
            return new CashbackVerifyResult(false, nextAttempts >= MaxFailedAttempts, "INVALID_CASHBACK_CODE", "Invalid 4-digit cashback code.");
        }

        return new CashbackVerifyResult(true, false, null, null);
    }
}
