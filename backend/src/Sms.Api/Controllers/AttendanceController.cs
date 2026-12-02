using Microsoft.AspNetCore.Mvc;
using Sms.Application.Attendance;
using Sms.Contracts.Attendance;

namespace Sms.Api.Controllers;

[ApiController]
[Route("api/v1/attendance")]
public sealed class AttendanceController(IAttendanceService attendanceService) : ControllerBase
{
    [HttpGet("overview")]
    public async Task<ActionResult<AttendanceOverviewDto>> GetOverview([FromQuery] Guid? branchId, CancellationToken ct)
        => Ok(await attendanceService.GetOverviewAsync(branchId, ct));

    [HttpPost("teacher-assignments")]
    public async Task<ActionResult<TeacherAssignmentDto>> AssignTeacher(
        [FromBody] AssignTeacherRequest request,
        CancellationToken ct)
        => Ok(await attendanceService.AssignTeacherAsync(request, ct));

    [HttpPost("students/mark")]
    public async Task<ActionResult<StudentAttendanceSessionDto>> MarkStudentAttendance(
        [FromBody] MarkStudentAttendanceRequest request,
        CancellationToken ct)
        => Ok(await attendanceService.MarkStudentAttendanceAsync(request, ct));

    [HttpGet("students/{studentId:guid}/summary")]
    public async Task<ActionResult<StudentAttendanceSummaryDto>> GetStudentSummary(
        [FromRoute] Guid studentId,
        CancellationToken ct)
        => Ok(await attendanceService.GetStudentAttendanceSummaryAsync(studentId, ct));

    [HttpPost("corrections")]
    public async Task<ActionResult<AttendanceCorrectionDto>> RequestCorrection(
        [FromBody] RequestAttendanceCorrectionRequest request,
        CancellationToken ct)
        => Ok(await attendanceService.RequestCorrectionAsync(request, ct));

    [HttpPost("corrections/{correctionId:guid}/review")]
    public async Task<ActionResult<AttendanceCorrectionDto>> ReviewCorrection(
        [FromRoute] Guid correctionId,
        [FromBody] ReviewAttendanceCorrectionRequest request,
        CancellationToken ct)
        => Ok(await attendanceService.ReviewCorrectionAsync(correctionId, request, ct));

    [HttpPost("staff/mark")]
    public async Task<ActionResult<StaffAttendanceRecordDto>> MarkStaffAttendance(
        [FromBody] MarkStaffAttendanceRequest request,
        CancellationToken ct)
        => Ok(await attendanceService.MarkStaffAttendanceAsync(request, ct));
}
