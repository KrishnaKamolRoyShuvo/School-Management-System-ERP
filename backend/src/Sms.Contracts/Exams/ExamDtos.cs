namespace Sms.Contracts.Exams;

public sealed record GradingBandDto(
    string LetterGrade,
    decimal GradePoint,
    decimal MinPercentage,
    decimal MaxPercentage,
    bool IsFailing);

public sealed record CreateGradingScaleRequest(
    Guid WingId,
    string NameEn,
    string NameBn,
    decimal MaxGpa,
    decimal FourthSubjectBonusThreshold,
    IReadOnlyList<GradingBandDto> Bands);

public sealed record GradingScaleDto(
    Guid ScaleId,
    Guid WingId,
    string NameEn,
    string NameBn,
    decimal MaxGpa,
    decimal FourthSubjectBonusThreshold,
    IReadOnlyList<GradingBandDto> Bands);

public sealed record CreateExamTermRequest(
    Guid BranchId,
    Guid WingId,
    Guid AcademicSessionId,
    Guid ClassId,
    string Code,
    string NameEn,
    string NameBn);

public sealed record ExamTermDto(
    Guid ExamTermId,
    Guid BranchId,
    Guid WingId,
    Guid AcademicSessionId,
    Guid ClassId,
    string Code,
    string NameEn,
    string NameBn,
    string Status);

public sealed record ConfigureExamSubjectRequest(
    Guid SubjectId,
    string? PairGroupCode,
    bool IsFourthOptional,
    decimal CqMax,
    decimal CqPass,
    decimal McqMax,
    decimal McqPass,
    decimal PracticalMax,
    decimal PracticalPass,
    int RequiredStudyGapDays);

public sealed record SuggestExamRoutineRequest(
    DateOnly StartDate,
    IReadOnlyList<string> WeeklyOffDays,
    IReadOnlyList<DateOnly> HolidayDates,
    TimeOnly StartTime,
    TimeOnly EndTime);

public sealed record ExamRoutineEntryDto(
    Guid SubjectId,
    string SubjectCode,
    DateOnly ExamDate,
    TimeOnly StartTime,
    TimeOnly EndTime);

public sealed record EnterStudentMarksRequest(
    Guid StudentId,
    Guid SubjectId,
    bool IsAbsent,
    decimal CqObtained,
    decimal McqObtained,
    decimal PracticalObtained);

public sealed record PublishedSubjectBreakdownDto(
    string Label,
    decimal Obtained,
    decimal MaxMarks,
    decimal GradePoint,
    string LetterGrade,
    bool Passed,
    bool IsFourthOptional);

public sealed record PublishedStudentResultDto(
    Guid StudentId,
    string StudentNameEn,
    string StudentNameBn,
    decimal TotalObtained,
    decimal TotalMax,
    decimal Gpa,
    string LetterGrade,
    bool Passed,
    int FailedSubjectsCount,
    int? MeritPosition,
    IReadOnlyList<PublishedSubjectBreakdownDto> Subjects);
