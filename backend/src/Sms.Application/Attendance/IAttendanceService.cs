using Sms.Contracts.Attendance;

namespace Sms.Application.Attendance;

public interface IAttendanceService
{
    Task<AttendanceOverviewDto> GetOverviewAsync(Guid? branchId = null, CancellationToken ct = default);
    Task<TeacherAssignmentDto> AssignTeacherAsync(AssignTeacherRequest request, CancellationToken ct = default);
    Task<StudentAttendanceSessionDto> MarkStudentAttendanceAsync(MarkStudentAttendanceRequest request, CancellationToken ct = default);
    Task<StudentAttendanceSummaryDto> GetStudentAttendanceSummaryAsync(Guid studentId, CancellationToken ct = default);
    Task<AttendanceCorrectionDto> RequestCorrectionAsync(RequestAttendanceCorrectionRequest request, CancellationToken ct = default);
    Task<AttendanceCorrectionDto> ReviewCorrectionAsync(Guid correctionId, ReviewAttendanceCorrectionRequest request, CancellationToken ct = default);
    Task<StaffAttendanceRecordDto> MarkStaffAttendanceAsync(MarkStaffAttendanceRequest request, CancellationToken ct = default);
}
