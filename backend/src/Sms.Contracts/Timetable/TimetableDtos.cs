namespace Sms.Contracts.Timetable;

public sealed record CreateSchoolHolidayRequest(
    Guid BranchId,
    DateOnly HolidayDate,
    string TitleEn,
    string TitleBn);

public sealed record SchoolHolidayDto(
    Guid HolidayId,
    Guid BranchId,
    DateOnly HolidayDate,
    string TitleEn,
    string TitleBn);

public sealed record CreateShiftPeriodRequest(
    Guid ShiftId,
    int PeriodNumber,
    string LabelEn,
    TimeOnly StartTime,
    TimeOnly EndTime,
    bool IsBreak);

public sealed record ShiftPeriodDto(
    Guid PeriodId,
    Guid ShiftId,
    int PeriodNumber,
    string LabelEn,
    TimeOnly StartTime,
    TimeOnly EndTime,
    bool IsBreak);

public sealed record CreateClassroomRequest(
    Guid BranchId,
    string BuildingName,
    string RoomCode,
    string RoomType,
    int Capacity);

public sealed record ClassroomDto(
    Guid RoomId,
    Guid BranchId,
    string BuildingName,
    string RoomCode,
    string RoomType,
    int Capacity);

public sealed record TimetableDemandDto(
    Guid SectionId,
    Guid SubjectId,
    Guid TeacherEmployeeId,
    int WeeklyPeriodsRequired,
    Guid? PreferredRoomId);

public sealed record AutoGenerateTimetableRequest(
    Guid BranchId,
    Guid AcademicSessionId,
    Guid ShiftId,
    IReadOnlyList<string> WorkingDays,
    IReadOnlyList<TimetableDemandDto> Demands,
    string RevisionSummary);

public sealed record TimetableSlotDto(
    Guid SlotId,
    int DayOfWeek,
    Guid PeriodId,
    Guid SectionId,
    Guid SubjectId,
    Guid TeacherEmployeeId,
    Guid RoomId,
    int RevisionNo);

public sealed record TimetableGenerationResultDto(
    int RevisionNo,
    int ScheduledCount,
    int UnscheduledCount,
    IReadOnlyList<TimetableSlotDto> Slots);

public sealed record AssignSubstituteRequest(
    Guid TimetableSlotId,
    DateOnly SubstituteDate,
    Guid SubstituteEmployeeId,
    string Reason);

public sealed record SubstituteAssignmentDto(
    Guid SubstituteAssignmentId,
    Guid TimetableSlotId,
    DateOnly SubstituteDate,
    Guid SubstituteEmployeeId,
    string Reason);

public sealed record TimetableSlotDetailDto(
    Guid SlotId,
    Guid BranchId,
    Guid AcademicSessionId,
    int DayOfWeek,
    Guid PeriodId,
    int PeriodNumber,
    string PeriodLabel,
    TimeOnly StartTime,
    TimeOnly EndTime,
    Guid SectionId,
    string SectionName,
    string ClassNameEn,
    Guid SubjectId,
    string SubjectCode,
    Guid TeacherEmployeeId,
    string TeacherNameEn,
    Guid RoomId,
    string RoomCode,
    int RevisionNo);

public sealed record SubstituteListItemDto(
    Guid SubstituteAssignmentId,
    Guid TimetableSlotId,
    DateOnly SubstituteDate,
    Guid SubstituteEmployeeId,
    string SubstituteNameEn,
    string Reason);

public sealed record TimetableOverviewDto(
    IReadOnlyList<SchoolHolidayDto> Holidays,
    IReadOnlyList<ShiftPeriodDto> ShiftPeriods,
    IReadOnlyList<ClassroomDto> Classrooms,
    IReadOnlyList<TimetableSlotDetailDto> Slots,
    IReadOnlyList<SubstituteListItemDto> Substitutes);
