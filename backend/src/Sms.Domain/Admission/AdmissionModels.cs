namespace Sms.Domain.Admission;

public sealed record AdmissionEligibilityInput(
    string CycleStatus,
    DateTimeOffset OpensAtUtc,
    DateTimeOffset ClosesAtUtc,
    DateTimeOffset SubmittedAtUtc,
    string CycleGenderPolicy,
    int? MinAgeYears,
    int? MaxAgeYears,
    DateOnly ApplicantDateOfBirth,
    string ApplicantGender,
    DateOnly ReferenceDate);

public sealed record AdmissionEligibilityResult(
    bool IsEligible,
    string? RejectionCode,
    string? RejectionMessage);

public static class AdmissionEligibilityEvaluator
{
    public static AdmissionEligibilityResult Evaluate(AdmissionEligibilityInput input)
    {
        if (!string.Equals(input.CycleStatus, "Open", StringComparison.OrdinalIgnoreCase))
        {
            return new AdmissionEligibilityResult(false, "CYCLE_NOT_OPEN", "Admission cycle is not currently open.");
        }

        if (input.SubmittedAtUtc < input.OpensAtUtc || input.SubmittedAtUtc > input.ClosesAtUtc)
        {
            return new AdmissionEligibilityResult(false, "CYCLE_OUTSIDE_WINDOW", "Applications are outside the configured admission window.");
        }

        if (string.Equals(input.CycleGenderPolicy, "BoysOnly", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(input.ApplicantGender, "Male", StringComparison.OrdinalIgnoreCase))
        {
            return new AdmissionEligibilityResult(false, "GENDER_POLICY_MISMATCH", "This admission section only accepts male applicants.");
        }

        if (string.Equals(input.CycleGenderPolicy, "GirlsOnly", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(input.ApplicantGender, "Female", StringComparison.OrdinalIgnoreCase))
        {
            return new AdmissionEligibilityResult(false, "GENDER_POLICY_MISMATCH", "This admission section only accepts female applicants.");
        }

        var ageYears = ComputeCompletedAgeYears(input.ApplicantDateOfBirth, input.ReferenceDate);
        if (input.MinAgeYears.HasValue && ageYears < input.MinAgeYears.Value)
        {
            return new AdmissionEligibilityResult(
                false,
                "AGE_BELOW_MINIMUM",
                $"Applicant age ({ageYears}) is below the minimum required age ({input.MinAgeYears.Value}).");
        }

        if (input.MaxAgeYears.HasValue && ageYears > input.MaxAgeYears.Value)
        {
            return new AdmissionEligibilityResult(
                false,
                "AGE_ABOVE_MAXIMUM",
                $"Applicant age ({ageYears}) exceeds the maximum allowed age ({input.MaxAgeYears.Value}).");
        }

        return new AdmissionEligibilityResult(true, null, null);
    }

    public static int ComputeCompletedAgeYears(DateOnly dob, DateOnly referenceDate)
    {
        var age = referenceDate.Year - dob.Year;
        if (referenceDate < dob.AddYears(age))
        {
            age--;
        }

        return age;
    }
}

public sealed record ApplicantScoreCandidate(
    Guid ApplicationId,
    decimal ExamScore,
    DateOnly DateOfBirth,
    DateTimeOffset CreatedAtUtc);

public sealed record RankedApplicantDecision(
    Guid ApplicationId,
    string ResultingStatus,
    int? MeritRank,
    int? WaitlistPosition);

/// <summary>
/// Deterministic Bangladesh admission merit-list and waitlist ranker.
/// Sorts passing candidates by ExamScore DESC, DateOfBirth ASC (older wins tie),
/// CreatedAtUtc ASC (earlier applicant wins tie), ApplicationId ASC.
/// </summary>
public static class MeritListRanker
{
    public static IReadOnlyList<RankedApplicantDecision> Rank(
        IReadOnlyList<ApplicantScoreCandidate> candidates,
        int availableSeats,
        decimal minPassingScore)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(availableSeats);
        ArgumentOutOfRangeException.ThrowIfNegative(minPassingScore);

        var passing = candidates
            .Where(c => c.ExamScore >= minPassingScore)
            .OrderByDescending(c => c.ExamScore)
            .ThenBy(c => c.DateOfBirth)
            .ThenBy(c => c.CreatedAtUtc)
            .ThenBy(c => c.ApplicationId)
            .ToList();

        var failing = candidates
            .Where(c => c.ExamScore < minPassingScore)
            .OrderBy(c => c.ApplicationId)
            .ToList();

        var results = new List<RankedApplicantDecision>(candidates.Count);
        var meritRank = 0;
        var waitlistPos = 0;

        foreach (var candidate in passing)
        {
            if (meritRank < availableSeats)
            {
                meritRank++;
                results.Add(new RankedApplicantDecision(candidate.ApplicationId, "MeritListed", meritRank, null));
            }
            else
            {
                waitlistPos++;
                results.Add(new RankedApplicantDecision(candidate.ApplicationId, "Waitlisted", null, waitlistPos));
            }
        }

        foreach (var candidate in failing)
        {
            results.Add(new RankedApplicantDecision(candidate.ApplicationId, "Rejected", null, null));
        }

        return results;
    }
}
