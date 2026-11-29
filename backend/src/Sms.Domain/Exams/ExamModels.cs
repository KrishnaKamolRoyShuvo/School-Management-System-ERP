namespace Sms.Domain.Exams;

public sealed record RoutineSubjectInput(
    Guid SubjectId,
    string SubjectCode,
    int RequiredStudyGapDays,
    int DifficultyWeight = 1);

public sealed record ExamRoutineSuggestionInput(
    DateOnly StartDate,
    IReadOnlyCollection<DayOfWeek> WeeklyOffDays,
    IReadOnlySet<DateOnly> HolidayDates,
    IReadOnlyList<RoutineSubjectInput> Subjects,
    TimeOnly StartTime,
    TimeOnly EndTime);

public sealed record SuggestedRoutineSlot(
    Guid SubjectId,
    string SubjectCode,
    DateOnly ExamDate,
    TimeOnly StartTime,
    TimeOnly EndTime,
    int ActualGapDaysBefore);

public static class ExamRoutineAutoSuggester
{
    public static IReadOnlyList<SuggestedRoutineSlot> Suggest(ExamRoutineSuggestionInput input)
    {
        if (input.Subjects.Count == 0)
            return [];

        if (input.WeeklyOffDays.Count >= 7)
            throw new ArgumentException("Cannot mark all 7 days of the week as off days.");

        var weeklyOffs = input.WeeklyOffDays.ToHashSet();
        var ordered = input.Subjects
            .OrderByDescending(s => s.RequiredStudyGapDays)
            .ThenByDescending(s => s.DifficultyWeight)
            .ThenBy(s => s.SubjectCode, StringComparer.Ordinal)
            .ToList();

        var slots = new List<SuggestedRoutineSlot>(ordered.Count);
        DateOnly? previousDate = null;

        foreach (var subject in ordered)
        {
            var gapDays = Math.Clamp(subject.RequiredStudyGapDays, 0, 14);
            var candidate = previousDate is null
                ? input.StartDate
                : previousDate.Value.AddDays(gapDays + 1);

            candidate = AdvanceToWorkingDay(candidate, weeklyOffs, input.HolidayDates);
            var actualGap = previousDate is null ? 0 : candidate.DayNumber - previousDate.Value.DayNumber - 1;

            slots.Add(new SuggestedRoutineSlot(
                subject.SubjectId,
                subject.SubjectCode,
                candidate,
                input.StartTime,
                input.EndTime,
                actualGap));

            previousDate = candidate;
        }

        return slots;
    }

    private static DateOnly AdvanceToWorkingDay(
        DateOnly date,
        HashSet<DayOfWeek> weeklyOffs,
        IReadOnlySet<DateOnly> holidays)
    {
        var guard = 0;
        while ((weeklyOffs.Contains(date.DayOfWeek) || holidays.Contains(date)) && guard < 3660)
        {
            date = date.AddDays(1);
            guard++;
        }

        if (guard >= 3660)
            throw new InvalidOperationException("No available working day found within 10 years.");

        return date;
    }
}

public sealed record GradingBandRule(
    string LetterGrade,
    decimal GradePoint,
    decimal MinPercentage,
    decimal MaxPercentage,
    bool IsFailing);

public sealed record SubjectMarkEvaluationInput(
    Guid SubjectId,
    string SubjectLabel,
    string? PairGroupCode,
    bool IsFourthOptional,
    bool IsAbsent,
    decimal CqObtained,
    decimal CqMax,
    decimal CqPass,
    decimal McqObtained,
    decimal McqMax,
    decimal McqPass,
    decimal PracticalObtained,
    decimal PracticalMax,
    decimal PracticalPass);

public sealed record EvaluatedSubjectResult(
    string Label,
    decimal Obtained,
    decimal MaxMarks,
    decimal GradePoint,
    string LetterGrade,
    bool Passed,
    bool IsFourthOptional);

public sealed record EvaluatedStudentResult(
    decimal TotalObtained,
    decimal TotalMax,
    decimal Gpa,
    string LetterGrade,
    bool Passed,
    int FailedSubjectsCount,
    IReadOnlyList<EvaluatedSubjectResult> Subjects);

public static class ExamResultEvaluator
{
    public static EvaluatedStudentResult EvaluateStudent(
        IReadOnlyList<SubjectMarkEvaluationInput> subjectMarks,
        IReadOnlyList<GradingBandRule> bands,
        decimal maxGpa,
        decimal fourthSubjectBonusThreshold)
    {
        if (bands.Count == 0)
            throw new InvalidOperationException("At least one grading scale band is required.");

        var orderedBands = bands.OrderByDescending(b => b.MinPercentage).ToList();
        var unitResults = new List<EvaluatedSubjectResult>();

        // Group paired subjects (e.g. Bangla 1st + Bangla 2nd) together; unpaired stay individual
        var pairedGroups = subjectMarks
            .Where(s => !string.IsNullOrWhiteSpace(s.PairGroupCode))
            .GroupBy(s => s.PairGroupCode!.Trim().ToUpperInvariant());

        foreach (var group in pairedGroups)
        {
            var items = group.ToList();
            var label = string.Join(" + ", items.Select(i => i.SubjectLabel));
            var anyAbsent = items.Any(i => i.IsAbsent);
            var sumCq = items.Sum(i => i.CqObtained);
            var sumMcq = items.Sum(i => i.McqObtained);
            var sumPrac = items.Sum(i => i.PracticalObtained);

            var maxTotal = items.Sum(i => i.CqMax + i.McqMax + i.PracticalMax);
            var obtainedTotal = anyAbsent ? 0m : sumCq + sumMcq + sumPrac;

            var componentPass = !anyAbsent &&
                                sumCq >= items.Sum(i => i.CqPass) &&
                                sumMcq >= items.Sum(i => i.McqPass) &&
                                sumPrac >= items.Sum(i => i.PracticalPass);

            var isFourth = items.All(i => i.IsFourthOptional);
            var band = ResolveBand(obtainedTotal, maxTotal, componentPass, orderedBands);

            unitResults.Add(new EvaluatedSubjectResult(
                label, obtainedTotal, maxTotal, band.GradePoint, band.LetterGrade, !band.IsFailing && componentPass, isFourth));
        }

        foreach (var s in subjectMarks.Where(s => string.IsNullOrWhiteSpace(s.PairGroupCode)))
        {
            var maxTotal = s.CqMax + s.McqMax + s.PracticalMax;
            var obtainedTotal = s.IsAbsent ? 0m : s.CqObtained + s.McqObtained + s.PracticalObtained;
            var componentPass = !s.IsAbsent &&
                                s.CqObtained >= s.CqPass &&
                                s.McqObtained >= s.McqPass &&
                                s.PracticalObtained >= s.PracticalPass;

            var band = ResolveBand(obtainedTotal, maxTotal, componentPass, orderedBands);
            unitResults.Add(new EvaluatedSubjectResult(
                s.SubjectLabel, obtainedTotal, maxTotal, band.GradePoint, band.LetterGrade, !band.IsFailing && componentPass, s.IsFourthOptional));
        }

        var compulsoryUnits = unitResults.Where(u => !u.IsFourthOptional).ToList();
        var fourthUnits = unitResults.Where(u => u.IsFourthOptional).ToList();

        var failedCompulsoryCount = compulsoryUnits.Count(u => !u.Passed);
        var totalObtained = unitResults.Sum(u => u.Obtained);
        var totalMax = unitResults.Sum(u => u.MaxMarks);

        if (failedCompulsoryCount > 0 || compulsoryUnits.Count == 0)
        {
            var failBand = orderedBands.LastOrDefault(b => b.IsFailing) ?? orderedBands.Last();
            return new EvaluatedStudentResult(
                totalObtained, totalMax, 0.00m, failBand.LetterGrade, false, failedCompulsoryCount, unitResults);
        }

        var compulsoryGpSum = compulsoryUnits.Sum(u => u.GradePoint);
        var fourthBonus = fourthUnits
            .Where(u => u.Passed)
            .Sum(u => Math.Max(0m, u.GradePoint - fourthSubjectBonusThreshold));

        var rawGpa = (compulsoryGpSum + fourthBonus) / compulsoryUnits.Count;
        var finalGpa = Math.Min(maxGpa, Math.Round(rawGpa, 2, MidpointRounding.AwayFromZero));

        var overallBand = orderedBands
            .Where(b => !b.IsFailing && finalGpa >= b.GradePoint)
            .OrderByDescending(b => b.GradePoint)
            .FirstOrDefault() ?? orderedBands.First(b => !b.IsFailing);

        return new EvaluatedStudentResult(
            totalObtained, totalMax, finalGpa, overallBand.LetterGrade, true, 0, unitResults);
    }

    private static GradingBandRule ResolveBand(
        decimal obtained,
        decimal maxMarks,
        bool componentPass,
        List<GradingBandRule> orderedBands)
    {
        if (!componentPass || maxMarks <= 0m)
        {
            return orderedBands.LastOrDefault(b => b.IsFailing) ?? orderedBands.Last();
        }

        var pct = Math.Round(obtained * 100m / maxMarks, 2, MidpointRounding.AwayFromZero);
        return orderedBands.FirstOrDefault(b => pct >= b.MinPercentage && pct <= b.MaxPercentage)
               ?? orderedBands.LastOrDefault(b => b.IsFailing)
               ?? orderedBands.Last();
    }
}

public sealed record ExamTransitionValidationResult(bool IsAllowed, string? ErrorCode, string? ErrorMessage);

public static class ExamPublishGuard
{
    public static ExamTransitionValidationResult ValidateApprove(string currentStatus, Guid? verifiedByUserId, Guid approverUserId)
    {
        if (!string.Equals(currentStatus, "Verified", StringComparison.Ordinal))
            return new ExamTransitionValidationResult(false, "EXAM_NOT_VERIFIED", "Exam term must be Verified before Approval.");

        if (verifiedByUserId.HasValue && verifiedByUserId.Value == approverUserId)
            return new ExamTransitionValidationResult(false, "SELF_APPROVAL_FORBIDDEN", "Verifier cannot approve the same exam term.");

        return new ExamTransitionValidationResult(true, null, null);
    }

    public static ExamTransitionValidationResult ValidatePublish(string currentStatus, bool hasActiveGradingScale, int markedStudentCount)
    {
        if (!hasActiveGradingScale)
            return new ExamTransitionValidationResult(false, "GRADING_SCALE_REQUIRED", "An active grading scale must be configured before publishing results.");

        if (currentStatus is not ("Approved" or "Published"))
            return new ExamTransitionValidationResult(false, "EXAM_NOT_APPROVED", "Exam term must be Approved before Publishing.");

        if (markedStudentCount <= 0)
            return new ExamTransitionValidationResult(false, "NO_MARKS_TO_PUBLISH", "At least one student mark must be entered before publishing.");

        return new ExamTransitionValidationResult(true, null, null);
    }
}
