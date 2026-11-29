namespace Sms.Contracts.Attendance;

public sealed record AssignTeacherRequest(
    Guid BranchId,
    Guid AcademicSessionId,
    Guid EmployeeId,
    Guid SectionId,
    Guid SubjectId,
    bool IsClassTeacher);

public sealed record TeacherAssignmentDto(
    Guid AssignmentId,
    Guid BranchId,
    Guid AcademicSessionId,
    Guid EmployeeId,
    Guid SectionId,
    Guid SubjectId,
    bool IsClassTeacher);

public sealed record StudentAttendanceEntryInput(
    Guid StudentId,
    string Status,
    string? Remarks);

public sealed record MarkStudentAttendanceRequest(
    Guid BranchId,
    Guid AcademicSessionId,
    Guid SectionId,
    Guid? SubjectId,
    DateOnly AttendanceDate,
    string Mode,
    bool IsOfflineLanEntry,
    IReadOnlyList<StudentAttendanceEntryInput> Entries);

public sealed record StudentAttendanceRecordDto(
    Guid RecordId,
    Guid StudentId,
    string Status,
    string OriginalStatus,
    string? Remarks,
    Guid? AbsenceJobId);

public sealed record StudentAttendanceSessionDto(
    Guid SessionId,
    Guid SectionId,
    Guid? SubjectId,
    DateOnly AttendanceDate,
    string Mode,
    bool IsOfflineLanEntry,
    int AbsenceJobsEnqueued,
    IReadOnlyList<StudentAttendanceRecordDto> Records);

public sealed record RequestAttendanceCorrectionRequest(
    Guid AttendanceRecordId,
    string RequestedStatus,
    string Reason);

public sealed record ReviewAttendanceCorrectionRequest(
    bool Approve,
    string ReviewNote);

public sealed record AttendanceCorrectionDto(
    Guid CorrectionId,
    Guid AttendanceRecordId,
    Guid StudentId,
    string OriginalStatus,
    string RequestedStatus,
    string Status,
    string Reason,
    Guid RequestedByUserId,
    Guid? ReviewedByUserId,
    string? ReviewNote);

public sealed record MarkStaffAttendanceRequest(
    Guid BranchId,
    Guid EmployeeId,
    DateOnly AttendanceDate,
    string Status,
    DateTimeOffset? CheckInUtc,
    DateTimeOffset? CheckOutUtc,
    string? Remarks);

public sealed record StaffAttendanceRecordDto(
    Guid RecordId,
    Guid EmployeeId,
    DateOnly AttendanceDate,
    string Status,
    DateTimeOffset? CheckInUtc,
    DateTimeOffset? CheckOutUtc,
    string? Remarks);

public sealed record StudentAttendanceSummaryDto(
    Guid StudentId,
    int TotalDays,
    int PresentCount,
    int LateCount,
    int ExcusedCount,
    int AbsentCount,
    decimal AttendancePercentage);
