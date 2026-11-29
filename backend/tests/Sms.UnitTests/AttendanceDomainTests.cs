using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using Sms.Domain.Attendance;

namespace Sms.UnitTests;

public sealed class AttendanceDomainTests
{
    [Fact]
    public void AttendanceCorrectionGuard_BlocksSelfApprovalShortReasonAndNoOp()
    {
        var userA = Guid.CreateVersion7();
        var userB = Guid.CreateVersion7();

        var selfApprove = AttendanceCorrectionGuard.ValidateApproval(userA, userA, "Absent", "Present", "Medical certificate verified");
        Assert.False(selfApprove.IsValid);
        Assert.Equal("SELF_APPROVAL_FORBIDDEN", selfApprove.ErrorCode);

        var shortReason = AttendanceCorrectionGuard.ValidateApproval(userA, userB, "Absent", "Present", "ok");
        Assert.False(shortReason.IsValid);
        Assert.Equal("CORRECTION_REASON_TOO_SHORT", shortReason.ErrorCode);

        var noOp = AttendanceCorrectionGuard.ValidateApproval(userA, userB, "Present", "Present", "Medical certificate verified");
        Assert.False(noOp.IsValid);
        Assert.Equal("NO_STATUS_CHANGE", noOp.ErrorCode);

        var valid = AttendanceCorrectionGuard.ValidateApproval(userA, userB, "Absent", "Present", "Medical certificate verified");
        Assert.True(valid.IsValid);
    }

    [Fact]
    public void TeacherAttendanceAuthorizationPolicy_EnforcesAssignmentForNonAdmins()
    {
        Assert.True(TeacherAttendanceAuthorizationPolicy.CanMark(true, false, "Daily"));
        Assert.True(TeacherAttendanceAuthorizationPolicy.CanMark(false, true, "SubjectWise"));
        Assert.False(TeacherAttendanceAuthorizationPolicy.CanMark(false, false, "Daily"));
        Assert.False(TeacherAttendanceAuthorizationPolicy.CanMark(true, true, "InvalidMode"));
    }

    [Property(MaxTest = 100)]
    public Property Property_AttendanceSummaryCalculator_AlwaysBalancesCountsAndBoundsPercentage()
    {
        var gen = Gen.ListOf(Gen.Elements("Present", "Late", "Excused", "Absent"));

        return Prop.ForAll(gen.ToArbitrary(), entries =>
        {
            var list = entries.ToList();
            var snap = AttendanceSummaryCalculator.Calculate(list);

            var sumMatches = snap.PresentCount + snap.LateCount + snap.ExcusedCount + snap.AbsentCount == snap.TotalDays;
            var totalMatches = snap.TotalDays == list.Count;
            var pctBounded = snap.AttendancePercentage >= 0m && snap.AttendancePercentage <= 100m;

            return sumMatches && totalMatches && pctBounded;
        });
    }
}
