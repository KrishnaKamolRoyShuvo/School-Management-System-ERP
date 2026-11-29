namespace Sms.Domain.Academics;

public enum GroupChangeCutoffMode
{
    DaysFromSessionStart = 1,
    SpecificDeadlineDate = 2,
    ClosedPrincipalOverrideOnly = 3
}

public sealed record GroupChangeEligibilityInput(
    GroupChangeCutoffMode CutoffMode,
    DateOnly SessionStartDate,
    int? CutoffDays,
    DateOnly? DeadlineDate,
    bool AllowPrincipalOverride,
    bool BlockDuringActiveExam,
    bool IsExamCurrentlyActive,
    bool IsPrincipalOverrideRequested,
    string? OverrideReason,
    DateOnly RequestDate);

public sealed record GroupChangeEligibilityResult(
    bool IsAllowed,
    string? RejectionCode,
    string? RejectionMessage);

/// <summary>
/// Evaluates configurable Class 9-12 subject group switches (D-033) without hardcoding dates.
/// </summary>
public static class GroupChangePolicyEvaluator
{
    public static GroupChangeEligibilityResult Evaluate(GroupChangeEligibilityInput input)
    {
        if (input.BlockDuringActiveExam && input.IsExamCurrentlyActive)
        {
            return new GroupChangeEligibilityResult(
                false,
                "GROUP_CHANGE_BLOCKED_DURING_EXAM",
                "Subject group cannot be changed while a term examination is actively running.");
        }

        var withinStandardWindow = input.CutoffMode switch
        {
            GroupChangeCutoffMode.DaysFromSessionStart =>
                input.CutoffDays.HasValue &&
                input.RequestDate <= input.SessionStartDate.AddDays(input.CutoffDays.Value),

            GroupChangeCutoffMode.SpecificDeadlineDate =>
                input.DeadlineDate.HasValue &&
                input.RequestDate <= input.DeadlineDate.Value,

            _ => false
        };

        if (withinStandardWindow)
            return new GroupChangeEligibilityResult(true, null, null);

        if (input.AllowPrincipalOverride && input.IsPrincipalOverrideRequested)
        {
            if (string.IsNullOrWhiteSpace(input.OverrideReason) || input.OverrideReason.Trim().Length < 5)
            {
                return new GroupChangeEligibilityResult(
                    false,
                    "OVERRIDE_REASON_REQUIRED",
                    "A reason (min 5 chars) is required when using Principal override for late group change.");
            }
            return new GroupChangeEligibilityResult(true, null, null);
        }

        return new GroupChangeEligibilityResult(
            false,
            "GROUP_CHANGE_WINDOW_CLOSED",
            "The configured window for changing subject groups has closed.");
    }
}
