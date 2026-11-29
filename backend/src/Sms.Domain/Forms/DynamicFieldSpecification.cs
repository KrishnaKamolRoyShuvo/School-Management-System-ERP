namespace Sms.Domain.Forms;

public enum DynamicInputType
{
    Unspecified = 0,
    CurrencyAmount = 1,
    AmountInWords = 2,
    WholeNumber = 3,
    DecimalNumber = 4,
    ShortText = 5,
    Paragraph = 6,
    SingleSelectDropdown = 7,
    MultiSelectDropdown = 8,
    Checkbox = 9,
    Date = 10,
    FileUpload = 11
}

public enum FieldAccountingNature
{
    InformationalOnly = 0,
    SchoolIncome = 1,
    HeldPassThroughLiability = 2,
    Expense = 3
}

public enum FieldApplicationScope
{
    Unspecified = 0,
    SingleTransactionOnly = 1,
    AllFutureTransactions = 2,
    SelectedWings = 3,
    SelectedBranches = 4,
    SelectedClasses = 5,
    SelectedSections = 6,
    SelectedShifts = 7,
    SelectedSubjectGroups = 8,
    SelectedStudentCategories = 9
}

/// <summary>
/// Enforces the strict completeness rule (D-041): no dynamic form field can be saved or activated
/// unless its input type, bilingual labels, type-specific validation details, scope, and accounting link
/// (when financial) are completely and validly provided.
/// </summary>
public sealed record DynamicFieldDraft(
    string LabelEn,
    string LabelBn,
    DynamicInputType InputType,
    bool IsRequired,
    FieldApplicationScope Scope,
    FieldAccountingNature AccountingNature,
    Guid? LedgerAccountId = null,
    decimal? MinNumericValue = null,
    decimal? MaxNumericValue = null,
    int? MaxTextLength = null,
    IReadOnlyList<string>? DropdownOptions = null,
    IReadOnlyList<string>? AllowedMimeTypes = null,
    long? MaxUploadBytes = null,
    DateTimeOffset? ValidFrom = null,
    DateTimeOffset? ValidUntil = null);

public static class DynamicFieldValidator
{
    public static IReadOnlyList<string> ValidateCompleteness(DynamicFieldDraft draft)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(draft.LabelEn))
            errors.Add("English field label is required.");

        if (string.IsNullOrWhiteSpace(draft.LabelBn))
            errors.Add("Bangla field label is required.");

        if (draft.InputType == DynamicInputType.Unspecified)
            errors.Add("An explicit input field type must be selected.");

        if (draft.Scope == FieldApplicationScope.Unspecified)
            errors.Add("Target application scope must be selected.");

        if (draft.AccountingNature != FieldAccountingNature.InformationalOnly &&
            (draft.LedgerAccountId is null || draft.LedgerAccountId == Guid.Empty))
        {
            errors.Add("A ledger account is required for income, held liability, or expense fields.");
        }

        if (draft.ValidFrom.HasValue && draft.ValidUntil.HasValue && draft.ValidUntil <= draft.ValidFrom)
        {
            errors.Add("Field expiry timestamp must be later than its start timestamp.");
        }

        switch (draft.InputType)
        {
            case DynamicInputType.CurrencyAmount:
            case DynamicInputType.WholeNumber:
            case DynamicInputType.DecimalNumber:
                if (!draft.MinNumericValue.HasValue || !draft.MaxNumericValue.HasValue)
                {
                    errors.Add("Numeric and currency fields require both minimum and maximum validation bounds.");
                }
                else if (draft.MinNumericValue > draft.MaxNumericValue)
                {
                    errors.Add("Minimum numeric bound cannot exceed the maximum bound.");
                }
                else if (draft.InputType == DynamicInputType.CurrencyAmount && draft.MinNumericValue < 0)
                {
                    errors.Add("Currency amount fields cannot allow negative minimums.");
                }
                break;

            case DynamicInputType.ShortText:
            case DynamicInputType.Paragraph:
            case DynamicInputType.AmountInWords:
                if (!draft.MaxTextLength.HasValue || draft.MaxTextLength <= 0 || draft.MaxTextLength > 5000)
                {
                    errors.Add("Text fields require a valid maximum character length between 1 and 5000.");
                }
                break;

            case DynamicInputType.SingleSelectDropdown:
            case DynamicInputType.MultiSelectDropdown:
                var distinctNonEmpty = draft.DropdownOptions?
                    .Where(opt => !string.IsNullOrWhiteSpace(opt))
                    .Select(opt => opt.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList() ?? [];

                if (distinctNonEmpty.Count < 2)
                {
                    errors.Add("Dropdown fields require at least two distinct non-empty options.");
                }
                break;

            case DynamicInputType.FileUpload:
                if (draft.AllowedMimeTypes is null || draft.AllowedMimeTypes.Count == 0)
                {
                    errors.Add("File upload fields must specify at least one allowed MIME type.");
                }
                if (!draft.MaxUploadBytes.HasValue || draft.MaxUploadBytes <= 0 || draft.MaxUploadBytes > 25 * 1024 * 1024)
                {
                    errors.Add("File upload fields require a maximum file size between 1 byte and 25 MB.");
                }
                break;
        }

        return errors;
    }
}
