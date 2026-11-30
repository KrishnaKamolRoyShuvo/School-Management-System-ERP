namespace Sms.Domain.Accounting;

public sealed record JournalLineDraft(Guid AccountId, decimal Debit, decimal Credit);

public sealed record JournalBalanceResult(bool IsValid, string? ErrorCode, string? ErrorMessage, decimal TotalAmount);

public static class JournalBalanceValidator
{
    public static JournalBalanceResult Validate(IReadOnlyList<JournalLineDraft> lines)
    {
        if (lines.Count < 2)
            return new JournalBalanceResult(false, "JOURNAL_MIN_LINES", "A journal entry requires at least 2 lines.", 0m);

        decimal totalDebit = 0m;
        decimal totalCredit = 0m;

        foreach (var line in lines)
        {
            var isValidDebit = line.Debit > 0m && line.Credit == 0m;
            var isValidCredit = line.Credit > 0m && line.Debit == 0m;
            if (!isValidDebit && !isValidCredit)
            {
                return new JournalBalanceResult(
                    false,
                    "INVALID_JOURNAL_LINE",
                    "Each journal line must have strictly one positive amount on either Debit or Credit.",
                    0m);
            }

            totalDebit += line.Debit;
            totalCredit += line.Credit;
        }

        if (totalDebit <= 0m || totalDebit != totalCredit)
        {
            return new JournalBalanceResult(
                false,
                "UNBALANCED_JOURNAL",
                $"Total debits ({totalDebit:F2}) must equal total credits ({totalCredit:F2}).",
                0m);
        }

        return new JournalBalanceResult(true, null, null, totalDebit);
    }
}

public sealed record CashCloseEvaluation(
    decimal VarianceBdt,
    bool HasMismatch,
    string Status,
    int AlertJobsToEnqueue);

public static class CashClosePolicyEvaluator
{
    public static CashCloseEvaluation Evaluate(decimal expectedCashBdt, decimal countedCashBdt)
    {
        var variance = Math.Round(countedCashBdt - expectedCashBdt, 2, MidpointRounding.AwayFromZero);
        var hasMismatch = variance != 0m;
        return new CashCloseEvaluation(
            variance,
            hasMismatch,
            hasMismatch ? "ClosedWithMismatch" : "ClosedBalanced",
            hasMismatch ? 2 : 0);
    }
}

public sealed record DeletionApprovalValidation(bool IsAllowed, string? ErrorCode, string? ErrorMessage);

public static class TwoApproverDeletionGuard
{
    public static DeletionApprovalValidation ValidateApprovalStep(
        string currentStatus,
        Guid requestedByUserId,
        Guid? firstApproverUserId,
        Guid currentApproverUserId)
    {
        if (currentApproverUserId == requestedByUserId)
        {
            return new DeletionApprovalValidation(false, "SELF_APPROVAL_FORBIDDEN", "Requester cannot approve their own journal reversal.");
        }

        if (currentStatus == "PendingFirstApproval")
            return new DeletionApprovalValidation(true, null, null);

        if (currentStatus == "PendingSecondApproval")
        {
            if (firstApproverUserId.HasValue && firstApproverUserId.Value == currentApproverUserId)
            {
                return new DeletionApprovalValidation(
                    false,
                    "DISTINCT_SECOND_APPROVER_REQUIRED",
                    "A distinct second approver is required to execute a payment deletion/reversal.");
            }

            return new DeletionApprovalValidation(true, null, null);
        }

        return new DeletionApprovalValidation(false, "INVALID_DELETION_STATUS", $"Cannot approve deletion in status '{currentStatus}'.");
    }
}
