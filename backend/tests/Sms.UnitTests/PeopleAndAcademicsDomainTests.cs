using Sms.Domain.Academics;
using Sms.Domain.People;

namespace Sms.UnitTests;

public sealed class PeopleAndAcademicsDomainTests
{
    [Fact]
    public void ACA003_GroupChangePolicyEvaluator_EnforcesConfigurableWindowExamBlockAndPrincipalOverride()
    {
        var sessionStart = new DateOnly(2026, 1, 1);

        // 1. Within configured 60-day window -> allowed
        var within = GroupChangePolicyEvaluator.Evaluate(new GroupChangeEligibilityInput(
            GroupChangeCutoffMode.DaysFromSessionStart, sessionStart, 60, null,
            AllowPrincipalOverride: true, BlockDuringActiveExam: true,
            IsExamCurrentlyActive: false, IsPrincipalOverrideRequested: false,
            OverrideReason: null, RequestDate: new DateOnly(2026, 2, 15)));
        Assert.True(within.IsAllowed);

        // 2. Past 60-day window without override -> rejected
        var expired = GroupChangePolicyEvaluator.Evaluate(new GroupChangeEligibilityInput(
            GroupChangeCutoffMode.DaysFromSessionStart, sessionStart, 60, null,
            AllowPrincipalOverride: true, BlockDuringActiveExam: true,
            IsExamCurrentlyActive: false, IsPrincipalOverrideRequested: false,
            OverrideReason: null, RequestDate: new DateOnly(2026, 4, 10)));
        Assert.False(expired.IsAllowed);
        Assert.Equal("GROUP_CHANGE_WINDOW_CLOSED", expired.RejectionCode);

        // 3. Past window WITH Principal override + reason -> allowed
        var overridden = GroupChangePolicyEvaluator.Evaluate(new GroupChangeEligibilityInput(
            GroupChangeCutoffMode.DaysFromSessionStart, sessionStart, 60, null,
            AllowPrincipalOverride: true, BlockDuringActiveExam: true,
            IsExamCurrentlyActive: false, IsPrincipalOverrideRequested: true,
            OverrideReason: "Medical recommendation approved by Principal", RequestDate: new DateOnly(2026, 4, 10)));
        Assert.True(overridden.IsAllowed);

        // 4. Blocked during active exam even inside window
        var duringExam = GroupChangePolicyEvaluator.Evaluate(new GroupChangeEligibilityInput(
            GroupChangeCutoffMode.DaysFromSessionStart, sessionStart, 60, null,
            AllowPrincipalOverride: true, BlockDuringActiveExam: true,
            IsExamCurrentlyActive: true, IsPrincipalOverrideRequested: true,
            OverrideReason: "Urgent", RequestDate: new DateOnly(2026, 1, 20)));
        Assert.False(duringExam.IsAllowed);
        Assert.Equal("GROUP_CHANGE_BLOCKED_DURING_EXAM", duringExam.RejectionCode);
    }

    [Fact]
    public void SEC012_SafeFileSignatureInspector_AllowsRealPdfJpegPngAndRejectsSpoofedExecutable()
    {
        var pdfBytes = new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x37 }; // %PDF-1.7
        var jpgBytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10 };
        var pngBytes = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        var exeDisguisedAsJpg = new byte[] { 0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00 }; // MZ header

        Assert.Equal((true, "application/pdf"), SafeFileSignatureInspector.Inspect(pdfBytes, pdfBytes.Length));
        Assert.Equal((true, "image/jpeg"), SafeFileSignatureInspector.Inspect(jpgBytes, jpgBytes.Length));
        Assert.Equal((true, "image/png"), SafeFileSignatureInspector.Inspect(pngBytes, pngBytes.Length));
        Assert.Equal((false, null), SafeFileSignatureInspector.Inspect(exeDisguisedAsJpg, exeDisguisedAsJpg.Length));
    }
}
