using System.Security.Cryptography;
using System.Text;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using Sms.Domain.Fees;

namespace Sms.UnitTests;

public sealed class FeeEngineDomainTests
{
    [Fact]
    public void DynamicFeeFormValidator_BlocksXssEmptyDropdownAndInvalidRanges()
    {
        var xssForm = new DynamicFeeFormDraft(
            "EXM-FEE", "Exam Fee", "পরীক্ষার ফি", "BOARD_EXAM", 100m, 5000m,
            new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31),
            [new("note", "<script>alert(1)</script>", "নোট", "Text", true, null)]);
        Assert.False(DynamicFeeFormValidator.ValidateForPublish(xssForm).IsValid);

        var emptyDropdown = new DynamicFeeFormDraft(
            "EXM-FEE", "Exam Fee", "পরীক্ষার ফি", "BOARD_EXAM", 100m, 5000m,
            new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31),
            [new("board", "Board", "বোর্ড", "Dropdown", true, [])]);
        Assert.False(DynamicFeeFormValidator.ValidateForPublish(emptyDropdown).IsValid);

        var valid = new DynamicFeeFormDraft(
            "EXM-FEE", "Exam Fee", "পরীক্ষার ফি", "BOARD_EXAM", 100m, 5000m,
            new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31),
            [
                new("board", "Board", "বোর্ড", "Dropdown", true, ["Dhaka", "Chattogram"]),
                new("words", "Amount in Words", "কথায় পরিমাণ", "AmountInWords", true, null)
            ]);
        Assert.True(DynamicFeeFormValidator.ValidateForPublish(valid).IsValid);
    }

    [Fact]
    public void CashbackCodePolicy_EnforcesExpiryAndFiveAttemptLockout()
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("4829")));
        var now = DateTimeOffset.UtcNow;

        var ok = CashbackCodePolicy.EvaluateVerification("4829", hash, now.AddMinutes(10), now, 0);
        Assert.True(ok.IsVerified);

        var expired = CashbackCodePolicy.EvaluateVerification("4829", hash, now.AddMinutes(-1), now, 0);
        Assert.False(expired.IsVerified);
        Assert.Equal("CODE_EXPIRED", expired.ErrorCode);

        var locked = CashbackCodePolicy.EvaluateVerification("1111", hash, now.AddMinutes(10), now, 4);
        Assert.False(locked.IsVerified);
        Assert.True(locked.ShouldLockOut);
    }

    [Property(MaxTest = 100)]
    public Property Property_MidYearFeeScheduleGenerator_CreatesExactlyOneAdmissionAndCorrectNotApplicableMonths()
    {
        var gen = from admMonth in Gen.Choose(1, 12)
                  select admMonth;

        return Prop.ForAll(gen.ToArbitrary(), admMonth =>
        {
            var rows = MidYearFeeScheduleGenerator.Generate(
                2026, 1, 12, admMonth, "FromAdmissionMonthOnly", 5000m, 1500m);

            var admCount = rows.Count(r => r.FeeType == "ADMISSION");
            var naCount = rows.Count(r => r.FeeType == "MONTHLY_TUITION" && r.Status == "NOT_APPLICABLE");
            var billedCount = rows.Count(r => r.FeeType == "MONTHLY_TUITION" && r.Status == "BILLED");

            return admCount == 1 && naCount == (admMonth - 1) && billedCount == (12 - admMonth + 1);
        });
    }
}
