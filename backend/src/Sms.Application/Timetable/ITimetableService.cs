using Sms.Contracts.Timetable;

namespace Sms.Application.Timetable;

public interface ITimetableService
{
    Task<TimetableOverviewDto> GetOverviewAsync(Guid? branchId = null, CancellationToken ct = default);
    Task<SchoolHolidayDto> CreateHolidayAsync(CreateSchoolHolidayRequest request, CancellationToken ct = default);
    Task<ShiftPeriodDto> CreateShiftPeriodAsync(CreateShiftPeriodRequest request, CancellationToken ct = default);
    Task<ClassroomDto> CreateClassroomAsync(CreateClassroomRequest request, CancellationToken ct = default);
    Task<TimetableGenerationResultDto> AutoGenerateAndPublishTimetableAsync(AutoGenerateTimetableRequest request, CancellationToken ct = default);
    Task<SubstituteAssignmentDto> AssignSubstituteAsync(AssignSubstituteRequest request, CancellationToken ct = default);
}
