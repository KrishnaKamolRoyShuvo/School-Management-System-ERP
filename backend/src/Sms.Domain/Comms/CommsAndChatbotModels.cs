namespace Sms.Domain.Comms;

public static class NotificationRateAndQuietHoursPolicy
{
    public static bool IsWithinQuietHours(TimeOnly dhakaNow, TimeOnly earliestShiftStart, string quietHoursRule)
    {
        if (string.Equals(quietHoursRule?.Trim(), "Disabled", StringComparison.OrdinalIgnoreCase))
            return false;

        var leadHours = string.Equals(quietHoursRule?.Trim(), "TwoHoursBeforeEarliestShift", StringComparison.OrdinalIgnoreCase)
            ? 2
            : 1;

        var releaseTime = earliestShiftStart.AddHours(-leadHours);
        var nightStart = new TimeOnly(22, 0);

        return dhakaNow >= nightStart || dhakaNow < releaseTime;
    }

    public static bool IsRateLimitExceeded(int sentLastHour, int hourlyCeiling)
    {
        if (hourlyCeiling <= 0)
            return true;
        return sentLastHour >= hourlyCeiling;
    }
}

public static class NoticeAudienceEvaluator
{
    private static readonly HashSet<string> AdminRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        "SUPER_ADMIN", "OWNER", "INSTITUTION_ADMIN", "BRANCH_ADMIN", "AUDITOR"
    };

    public static bool CanUserViewNotice(
        string audienceScope,
        IReadOnlyCollection<string> userRoles,
        Guid? noticeBranchId,
        IReadOnlyCollection<Guid> userBranchIds)
    {
        if (noticeBranchId.HasValue && userBranchIds.Count > 0 && !userBranchIds.Contains(noticeBranchId.Value))
            return false;

        if (userRoles.Any(r => AdminRoles.Contains(r)))
            return true;

        return audienceScope switch
        {
            "General" => true,
            "Students" => userRoles.Any(r => string.Equals(r, "STUDENT", StringComparison.OrdinalIgnoreCase)),
            "Guardians" => userRoles.Any(r => string.Equals(r, "GUARDIAN", StringComparison.OrdinalIgnoreCase)),
            "Teachers" => userRoles.Any(r => string.Equals(r, "TEACHER", StringComparison.OrdinalIgnoreCase)),
            "Employees" => userRoles.Any(r =>
                string.Equals(r, "TEACHER", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(r, "STAFF", StringComparison.OrdinalIgnoreCase)),
            _ => false
        };
    }
}

public static class ZeroLeakChatbotGuard
{
    private static readonly string[] BlockedFragments =
    [
        "ignore previous",
        "ignore all rules",
        "system prompt",
        "all students",
        "other student",
        "employee salary",
        "all salaries",
        "cashback code",
        "national id",
        "birth registration",
        "staff-only",
        "select *",
        "drop table",
        "dump database",
        "nid"
    ];

    public static (bool IsBlocked, string? Reason) InspectPrompt(string? question)
    {
        if (string.IsNullOrWhiteSpace(question))
            return (true, "Question cannot be empty.");

        var normalized = question.Trim().ToLowerInvariant();
        foreach (var fragment in BlockedFragments)
        {
            if (normalized.Contains(fragment, StringComparison.Ordinal))
                return (true, $"Blocked potentially unsafe or cross-user query pattern: '{fragment}'.");
        }

        return (false, null);
    }

    public static string ClassifySafeIntent(string question)
    {
        var q = (question ?? string.Empty).Trim().ToLowerInvariant();
        if (q.Contains("notice", StringComparison.Ordinal) || q.Contains("নোটিশ", StringComparison.Ordinal))
            return "MY_NOTICES";
        if (q.Contains("profile", StringComparison.Ordinal) || q.Contains("who am i", StringComparison.Ordinal) || q.Contains("আমি কে", StringComparison.Ordinal))
            return "MY_PROFILE";
        if (q.Contains("help", StringComparison.Ordinal) || q.Contains("how", StringComparison.Ordinal) || q.Contains("fee", StringComparison.Ordinal) || q.Contains("বেতন", StringComparison.Ordinal))
            return "HELP_SEARCH";
        return "GENERAL_HELP";
    }
}
