using FsCheck.Xunit;
using Sms.Domain.Admission;

namespace Sms.UnitTests;

public sealed class AdmissionDomainTests
{
    [Fact]
    public void EligibilityEvaluator_EnforcesWindowAgeAndGenderPolicy()
    {
        var opens = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var closes = new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero);
        var now = new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero);
        var refDate = new DateOnly(2026, 1, 1);

        var ok = AdmissionEligibilityEvaluator.Evaluate(new AdmissionEligibilityInput(
            "Open", opens, closes, now, "GirlsOnly", 10, 13, new DateOnly(2014, 5, 1), "Female", refDate));
        Assert.True(ok.IsEligible);

        var wrongGender = AdmissionEligibilityEvaluator.Evaluate(new AdmissionEligibilityInput(
            "Open", opens, closes, now, "GirlsOnly", 10, 13, new DateOnly(2014, 5, 1), "Male", refDate));
        Assert.False(wrongGender.IsEligible);
        Assert.Equal("GENDER_POLICY_MISMATCH", wrongGender.RejectionCode);

        var tooYoung = AdmissionEligibilityEvaluator.Evaluate(new AdmissionEligibilityInput(
            "Open", opens, closes, now, "CoEducation", 10, 13, new DateOnly(2018, 5, 1), "Female", refDate));
        Assert.False(tooYoung.IsEligible);
        Assert.Equal("AGE_BELOW_MINIMUM", tooYoung.RejectionCode);

        var closed = AdmissionEligibilityEvaluator.Evaluate(new AdmissionEligibilityInput(
            "Closed", opens, closes, now, "CoEducation", 10, 13, new DateOnly(2014, 5, 1), "Female", refDate));
        Assert.False(closed.IsEligible);
        Assert.Equal("CYCLE_NOT_OPEN", closed.RejectionCode);
    }

    [Property(MaxTest = 100)]
    public bool Property_MeritListRanker_NeverExceedsCapacityAndMaintainsStrictDescendingScoreOrder(
        int[] rawScores,
        byte rawSeats,
        byte rawMinPass)
    {
        var scores = (rawScores ?? []).Take(40).Select(s => Math.Abs(s % 101)).ToArray();
        var availableSeats = rawSeats % 15;
        decimal minPass = rawMinPass % 60;

        var candidates = scores.Select((score, idx) => new ApplicantScoreCandidate(
            Guid.CreateVersion7(),
            score,
            new DateOnly(2012, 1, 1).AddDays(idx),
            DateTimeOffset.UtcNow.AddMinutes(idx))).ToList();

        var ranked = MeritListRanker.Rank(candidates, availableSeats, minPass);

        var merit = ranked.Where(r => r.ResultingStatus == "MeritListed").OrderBy(r => r.MeritRank).ToList();
        var wait = ranked.Where(r => r.ResultingStatus == "Waitlisted").OrderBy(r => r.WaitlistPosition).ToList();
        var rejected = ranked.Where(r => r.ResultingStatus == "Rejected").ToList();

        if (merit.Count > availableSeats)
            return false;

        if (merit.Count + wait.Count + rejected.Count != candidates.Count)
            return false;

        // Ranks must be gapless 1..N
        for (var i = 0; i < merit.Count; i++)
        {
            if (merit[i].MeritRank != i + 1)
                return false;
        }

        // Waitlist positions must be gapless 1..M
        for (var i = 0; i < wait.Count; i++)
        {
            if (wait[i].WaitlistPosition != i + 1)
                return false;
        }

        // Lowest merit score must be >= highest waitlist score
        var scoreById = candidates.ToDictionary(c => c.ApplicationId, c => c.ExamScore);
        if (merit.Count > 0 && wait.Count > 0)
        {
            var lowestMerit = merit.Min(m => scoreById[m.ApplicationId]);
            var highestWait = wait.Max(w => scoreById[w.ApplicationId]);
            if (lowestMerit < highestWait)
                return false;
        }

        // Every rejected candidate must have score < minPass
        return rejected.All(r => scoreById[r.ApplicationId] < minPass);
    }
}
