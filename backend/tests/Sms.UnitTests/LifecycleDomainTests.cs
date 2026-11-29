using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using Sms.Domain.Lifecycle;

namespace Sms.UnitTests;

public sealed class LifecycleDomainTests
{
    [Fact]
    public void TcClearanceEvaluator_BlocksUnpaidOrUnclearedAndPermitsValidOverride()
    {
        var blocked = TcClearanceEvaluator.Evaluate(new TcClearanceInput(1500m, false, true, null));
        Assert.False(blocked.IsCleared);
        Assert.Equal(2, blocked.BlockingReasons.Count);

        var shortOverride = TcClearanceEvaluator.Evaluate(new TcClearanceInput(1500m, false, true, "short"));
        Assert.False(shortOverride.IsCleared);

        var validOverride = TcClearanceEvaluator.Evaluate(new TcClearanceInput(1500m, false, true, "Approved by governing body resolution #14"));
        Assert.True(validOverride.IsCleared);
        Assert.True(validOverride.UsedOverride);
    }

    [Fact]
    public void DuplicatePersonDetector_RanksConfidenceByMatchStrength()
    {
        var existing = new DuplicateCandidate("Tanvir Ahmed", new DateOnly(2013, 5, 10), "+8801711223344", "HASH_BCN_1");

        var byBcn = DuplicatePersonDetector.EvaluateMatch(
            new DuplicateCandidate("Tanvir A.", new DateOnly(2013, 5, 11), "+8801700000000", "HASH_BCN_1"),
            existing);
        Assert.Equal(100, byBcn!.ConfidencePercent);

        var byAll = DuplicatePersonDetector.EvaluateMatch(
            new DuplicateCandidate("  tanvir   ahmed ", new DateOnly(2013, 5, 10), "01711223344", null),
            existing);
        Assert.Equal(80, byAll!.ConfidencePercent); // Notice different country code prefix makes NormalizePhone differ -> SAME_NAME_AND_DOB (80)

        var exactPhone = DuplicatePersonDetector.EvaluateMatch(
            new DuplicateCandidate("tanvir ahmed", new DateOnly(2013, 5, 10), "+8801711223344", null),
            existing);
        Assert.Equal(95, exactPhone!.ConfidencePercent);
    }

    [Fact]
    public void TabularImportParser_HandlesBanglaUtf8AndQuotedCommas()
    {
        var csv = "\uFEFFname_en,name_bn,address_en,date_of_birth\r\n" +
                  "\"Rahman, Arif\",\"রহমান, আরিফ\",\"House 12, Sector 7, Uttara\",2014-01-15\r\n" +
                  "Nadia Islam,নাদিয়া ইসলাম,Dhanmondi,2014-03-20\r\n";

        var rows = TabularImportParser.ParseCsv(csv);
        Assert.Equal(2, rows.Count);
        Assert.Equal("Rahman, Arif", rows[0]["name_en"]);
        Assert.Equal("রহমান, আরিফ", rows[0]["name_bn"]);
        Assert.Equal("House 12, Sector 7, Uttara", rows[0]["address_en"]);
        Assert.Equal("নাদিয়া ইসলাম", rows[1]["name_bn"]);
    }

    [Property(MaxTest = 100)]
    public Property Property_StudentIdFormatter_AlwaysProducesUppercaseLatinWithPaddedSequence()
    {
        var gen = from year in Gen.Choose(2020, 2035)
                  from seq in Gen.Choose(1, 999999)
                  from pad in Gen.Choose(3, 7)
                  from prefix in Gen.Elements("STU", "dhk", "2026বাংলা", "  id-x ")
                  from tpl in Gen.Elements("{PREFIX}-{BRANCH}-{YEAR}-{SEQ}", "{WING}/{YY}/{SEQ:5}", "{PREFIX}{YEAR}{SEQ}")
                  select (year, seq, pad, prefix, tpl);

        return Prop.ForAll(gen.ToArbitrary(), s =>
        {
            var rendered = StudentIdFormatter.Format(new StudentIdPatternInput(
                s.tpl, s.prefix, "DHKU", "ENG", s.year, s.seq, s.pad));

            if (string.IsNullOrWhiteSpace(rendered))
                return false;

            var strictUppercaseLatin = rendered.All(ch =>
                (ch >= 'A' && ch <= 'Z') ||
                (ch >= '0' && ch <= '9') ||
                ch == '-' || ch == '_' || ch == '/');

            var minPad = s.tpl.Contains(":5") ? 5 : s.pad;
            var expectedSeq = s.seq.ToString().PadLeft(minPad, '0');
            return strictUppercaseLatin && rendered.Contains(expectedSeq, StringComparison.Ordinal);
        });
    }
}
