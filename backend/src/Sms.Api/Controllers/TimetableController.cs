using Microsoft.AspNetCore.Mvc;
using Sms.Application.Timetable;
using Sms.Contracts.Timetable;

namespace Sms.Api.Controllers;

[ApiController]
[Route("api/v1/timetable")]
public sealed class TimetableController(ITimetableService timetableService) : ControllerBase
{
    [HttpGet("overview")]
    public async Task<ActionResult<TimetableOverviewDto>> GetOverview([FromQuery] Guid? branchId, CancellationToken ct)
        => Ok(await timetableService.GetOverviewAsync(branchId, ct));

    [HttpPost("holidays")]
    public async Task<ActionResult<SchoolHolidayDto>> CreateHoliday(
        [FromBody] CreateSchoolHolidayRequest request,
        CancellationToken ct)
        => Ok(await timetableService.CreateHolidayAsync(request, ct));

    [HttpPost("shift-periods")]
    public async Task<ActionResult<ShiftPeriodDto>> CreateShiftPeriod(
        [FromBody] CreateShiftPeriodRequest request,
        CancellationToken ct)
        => Ok(await timetableService.CreateShiftPeriodAsync(request, ct));

    [HttpPost("classrooms")]
    public async Task<ActionResult<ClassroomDto>> CreateClassroom(
        [FromBody] CreateClassroomRequest request,
        CancellationToken ct)
        => Ok(await timetableService.CreateClassroomAsync(request, ct));

    [HttpPost("auto-generate")]
    public async Task<ActionResult<TimetableGenerationResultDto>> AutoGenerate(
        [FromBody] AutoGenerateTimetableRequest request,
        CancellationToken ct)
        => Ok(await timetableService.AutoGenerateAndPublishTimetableAsync(request, ct));

    [HttpPost("substitutes")]
    public async Task<ActionResult<SubstituteAssignmentDto>> AssignSubstitute(
        [FromBody] AssignSubstituteRequest request,
        CancellationToken ct)
        => Ok(await timetableService.AssignSubstituteAsync(request, ct));
}
