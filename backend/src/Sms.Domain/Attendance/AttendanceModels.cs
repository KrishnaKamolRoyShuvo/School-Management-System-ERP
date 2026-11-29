namespace Sms.Domain.Attendance;

public sealed record AttendanceSummarySnapshot(
    int TotalDays,
    int PresentCount,
    int LateCount,
    int ExcusedCount,
    int AbsentCount,
    decimal AttendancePercentage);

public static class AttendanceSummaryCalculator
{
    public static AttendanceSummarySnapshot Calculate(IReadOnlyList<string> statuses)
    {
        var present = 0;
        var late = 0;
        var excused = 0;
        var absent = 0;

        foreach (var raw in statuses)
        {
            switch (raw.Trim())
            {
                case "Present":
                    present++;
                    break;
                case "Late":
                    late++;
                    break;
                case "Excused":
                    excused++;
                    break;
                default:
                    absent++;
                    break;
            }
        }

        var total = present + late + excused + absent;
        var pct = total == 0
            ? 0m
            : Math.Round((present + late) * 100m / total, 2, MidpointRounding.AwayFromZero);

        return new AttendanceSummarySnapshot(total, present, late, excused, absent, pct);
    }
}

public sealed record CorrectionGuardResult(bool IsValid, string? ErrorCode, string? ErrorMessage);

public static class AttendanceCorrectionGuard
{
    public static CorrectionGuardResult ValidateApproval(
        Guid requestedByUserId,
        Guid reviewerUserId,
        string currentStatus,
        string requestedStatus,
        string reason)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length < 5)
        {
            return new CorrectionGuardResult(false, "CORRECTION_REASON_TOO_SHORT", "Correction reason must be at least 5 characters.");
        }

        if (string.Equals(currentStatus, requestedStatus, StringComparison.OrdinalIgnoreCase))
        {
            return new CorrectionGuardResult(false, "NO_STATUS_CHANGE", "Requested status is identical to current status.");
        }

        if (requestedByUserId == reviewerUserId)
        {
            return new CorrectionGuardResult(false, "SELF_APPROVAL_FORBIDDEN", "Requester cannot approve their own attendance correction.");
        }

        return new CorrectionGuardResult(true, null, null);
    }
}

public static class TeacherAttendanceAuthorizationPolicy
{
    public static bool CanMark(bool isAdminOrPrincipal, bool hasMatchingTeacherAssignment, string mode)
    {
        if (mode is not ("Daily" or "SubjectWise"))
            return false;

        return isAdminOrPrincipal || hasMatchingTeacherAssignment;
    }
}
