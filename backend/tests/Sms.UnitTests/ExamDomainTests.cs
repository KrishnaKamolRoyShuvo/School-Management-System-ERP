using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using Sms.Domain.Exams;

namespace Sms.UnitTests;

public sealed class ExamDomainTests
{
    private static readonly IReadOnlyList<GradingBandRule> NctbBands =
    [
        new("A+", 5.00m, 80m, 100m, false),
        new("A", 4.00m, 70m, 79.99m, false),
        new("A-", 3.50m, 60m, 69.99m, false),
        new("B", 3.00m, 50m, 59.99m, false),
        new("C", 2.00m, 40m, 49.99m, false),
        new("D", 1.00m, 33m, 39.99m, false),
        new("F", 0.00m, 0m, 32.99m, true)
    ];

    [Fact]
    public void ExamResultEvaluator_HandlesComponentFail_PairedPass_And_FourthSubjectBonus()
    {
        // Paired Bangla 1st + 2nd (combined 140/200 -> 70% A / 4.00) + Physics (85/100 -> A+ 5.00) + Higher Math 4th (80/100 -> A+ 5.00 -> bonus 3.00!)
        var passingStudent = ExamResultEvaluator.EvaluateStudent(
        [
            new(Guid.CreateVersion7(), "Bangla 1st", "BAN", false, false, 50, 70, 23, 20, 30, 10, 0, 0, 0),
            new(Guid.CreateVersion7(), "Bangla 2nd", "BAN", false, false, 50, 70, 23, 20, 30, 10, 0, 0, 0),
            new(Guid.CreateVersion7(), "Physics", null, false, false, 45, 50, 17, 20, 25, 8, 20, 25, 8),
            new(Guid.CreateVersion7(), "Higher Math", null, true, false, 40, 50, 17, 20, 25, 8, 20, 25, 8)
        ], NctbBands, 5.00m, 2.00m);

        Assert.True(passingStudent.Passed);
        Assert.Equal(5.00m, passingStudent.Gpa); // (4.0 + 5.0 + 3.0 bonus) / 2 = 6.0 -> capped at 5.00!

        // Student fails MCQ component (7 < 8) despite high CQ+Practical total -> overall Fail with GPA 0.00
        var componentFail = ExamResultEvaluator.EvaluateStudent(
        [
            new(Guid.CreateVersion7(), "Physics", null, false, false, 48, 50, 17, 7, 25, 8, 25, 25, 8)
        ], NctbBands, 5.00m, 2.00m);

        Assert.False(componentFail.Passed);
        Assert.Equal(0.00m, componentFail.Gpa);
        Assert.Equal(1, componentFail.FailedSubjectsCount);

        // Failing 4th optional subject must NOT fail the student
        var fourthFail = ExamResultEvaluator.EvaluateStudent(
        [
            new(Guid.CreateVersion7(), "Physics", null, false, false, 45, 50, 17, 20, 25, 8, 20, 25, 8),
            new(Guid.CreateVersion7(), "Higher Math", null, true, true, 0, 50, 17, 0, 25, 8, 0, 25, 8)
        ], NctbBands, 5.00m, 2.00m);

        Assert.True(fourthFail.Passed);
        Assert.Equal(5.00m, fourthFail.Gpa);
        Assert.Equal(0, fourthFail.FailedSubjectsCount);
    }

    [Fact]
    public void ExamPublishGuard_BlocksSelfApprovalAndMissingScale()
    {
        var u1 = Guid.CreateVersion7();
        var u2 = Guid.CreateVersion7();

        Assert.False(ExamPublishGuard.ValidateApprove("Verified", u1, u1).IsAllowed);
        Assert.True(ExamPublishGuard.ValidateApprove("Verified", u1, u2).IsAllowed);
        Assert.False(ExamPublishGuard.ValidatePublish("Approved", false, 5).IsAllowed);
        Assert.True(ExamPublishGuard.ValidatePublish("Approved", true, 5).IsAllowed);
    }

    [Property(MaxTest = 100)]
    public Property Property_ExamRoutineAutoSuggester_NeverUsesOffDaysOrHolidaysAndRespectsStudyGaps()
    {
        var gen = from gaps in Gen.NonEmptyListOf(Gen.Choose(0, 4))
                  from holidayOffsets in Gen.ListOf(Gen.Choose(0, 20))
                  select (Gaps: gaps.Take(6).ToList(), HolidayOffsets: holidayOffsets.Take(5).ToList());

        return Prop.ForAll(gen.ToArbitrary(), sample =>
        {
            var start = new DateOnly(2026, 5, 1);
            var offDays = new[] { DayOfWeek.Friday, DayOfWeek.Saturday };
            var holidays = sample.HolidayOffsets.Select(o => start.AddDays(o)).ToHashSet();

            var subjects = sample.Gaps.Select((g, i) => new RoutineSubjectInput(
                Guid.CreateVersion7(), $"SUB{i:D2}", g, g)).ToList();

            var slots = ExamRoutineAutoSuggester.Suggest(new ExamRoutineSuggestionInput(
                start, offDays, holidays, subjects, new TimeOnly(10, 0), new TimeOnly(13, 0)));

            if (slots.Count != subjects.Count)
                return false;

            var gapById = subjects.ToDictionary(s => s.SubjectId, s => s.RequiredStudyGapDays);
            for (var i = 0; i < slots.Count; i++)
            {
                var d = slots[i].ExamDate;
                if (offDays.Contains(d.DayOfWeek) || holidays.Contains(d))
                    return false;

                if (i > 0)
                {
                    if (d <= slots[i - 1].ExamDate)
                        return false;
                    var actualGap = d.DayNumber - slots[i - 1].ExamDate.DayNumber - 1;
                    if (actualGap < gapById[slots[i].SubjectId])
                        return false;
                }
            }

            return true;
        });
    }

    [Property(MaxTest = 100)]
    public Property Property_ExamResultEvaluator_AlwaysBoundsGpaAndZeroesOnCompulsoryFail()
    {
        var gen = from marks in Gen.NonEmptyListOf(Gen.Choose(0, 100))
                  from hasFourth in ArbMap.Default.GeneratorFor<bool>()
                  select (Marks: marks.Take(5).ToList(), HasFourth: hasFourth);

        return Prop.ForAll(gen.ToArbitrary(), sample =>
        {
            var inputs = sample.Marks.Select((m, idx) => new SubjectMarkEvaluationInput(
                Guid.CreateVersion7(),
                $"Sub{idx}",
                null,
                sample.HasFourth && idx == sample.Marks.Count - 1 && sample.Marks.Count > 1,
                false,
                m, 100m, 33m,
                0m, 0m, 0m,
                0m, 0m, 0m)).ToList();

            var res = ExamResultEvaluator.EvaluateStudent(inputs, NctbBands, 5.00m, 2.00m);

            var gpaBounded = res.Gpa >= 0m && res.Gpa <= 5.00m;
            var failCheck = res.Passed ? res.FailedSubjectsCount == 0 : res.Gpa == 0m;
            return gpaBounded && failCheck;
        });
    }
}
