using Sms.Contracts.Comms;

namespace Sms.Contracts.Portal;

// -----------------------------------------------------------------------------
// Vendor Super Admin: 10-Role × Feature Policy Matrix & Signed Policy Lock
// -----------------------------------------------------------------------------
public sealed record RoleFeatureItemDto(
    string FeatureCode,
    string RoleCode,
    string Category,
    string LabelEn,
    string LabelBn,
    bool IsEnabled);

public sealed record RolePolicyGroupDto(
    string RoleCode,
    string LabelEn,
    string LabelBn,
    string SummaryEn,
    string SummaryBn,
    IReadOnlyList<RoleFeatureItemDto> Features);

public sealed record SignedPolicyLockDto(
    bool IsLocked,
    bool IsSignatureValid,
    string? KeyId,
    DateTimeOffset? LockedAtUtc);

public sealed record RolePolicyMatrixDto(
    Guid InstitutionId,
    SignedPolicyLockDto PolicyLock,
    IReadOnlyList<RolePolicyGroupDto> Roles);

public sealed record UpdateRoleFeatureToggleRequest(
    string RoleCode,
    string FeatureCode,
    bool IsEnabled);

public sealed record BatchUpdateRolePolicyRequest(
    IReadOnlyList<UpdateRoleFeatureToggleRequest> Toggles);

// -----------------------------------------------------------------------------
// Client-First Demo Sandbox & Self Sign-Up
// -----------------------------------------------------------------------------
public sealed record DemoModeStatusDto(
    bool DemoModeEnabled,
    bool IsBootstrapped);

public sealed record DemoRoleCredentialDto(
    string RoleCode,
    string LabelEn,
    string LabelBn,
    string Username,
    string DemoPassword,
    string DemoTotpBypassCode,
    string TotpSecretBase32);

public sealed record DemoWorkspaceInfoDto(
    string WorkspaceCode,
    Guid InstitutionId,
    Guid BranchId,
    string BranchCode,
    string InstitutionNameEn,
    string InstitutionNameBn,
    IReadOnlyList<DemoRoleCredentialDto> DemoCredentials);

public sealed record InitDemoWorkspaceRequest(
    string? WorkspaceCode = null);

public sealed record DemoSignUpRequest(
    string? WorkspaceCode,
    string RoleCode,
    string Username,
    string Email,
    string PhoneE164,
    string FullNameEn,
    string? FullNameBn,
    string Password);

public sealed record DemoSignUpResponse(
    string WorkspaceCode,
    Guid UserId,
    string Username,
    string RoleCode,
    string TotpSecretBase32,
    string TotpQrDataUri,
    string? DemoBypassCode,
    bool IsDemoSimulation);

// -----------------------------------------------------------------------------
// Perspective-Driven Role Portals (Parent / Student / Teacher)
// -----------------------------------------------------------------------------
public sealed record PortalTimetableSlotDto(
    string DayOfWeek,
    int PeriodNo,
    string StartTime,
    string EndTime,
    string SubjectNameEn,
    string SubjectNameBn,
    string ClassroomCode,
    string TeacherNameEn);

public sealed record PortalExamRoutineItemDto(
    string TermNameEn,
    string TermNameBn,
    string SubjectNameEn,
    string SubjectNameBn,
    string ExamDate,
    string StartTime,
    string RoomCode);

public sealed record PortalSubjectMarkDto(
    string SubjectCode,
    string SubjectNameEn,
    string SubjectNameBn,
    decimal MarksObtained,
    decimal MaxMarks,
    string LetterGrade,
    decimal GradePoint);

public sealed record PortalTermResultDto(
    Guid TermId,
    string TermNameEn,
    string TermNameBn,
    decimal TotalMarks,
    decimal MaxTotalMarks,
    decimal Gpa,
    string LetterGrade,
    IReadOnlyList<PortalSubjectMarkDto> Subjects);

public sealed record PortalFeeItemDto(
    Guid ScheduleId,
    string FeeType,
    string BillingYearMonth,
    decimal NetAmount,
    decimal PaidAmount,
    decimal RemainingDue,
    string Status);

public sealed record PortalTransportAssignmentDto(
    string RouteNameEn,
    string StopNameEn,
    string VehicleCode,
    string PickupTime,
    string DropoffTime);

public sealed record PortalHomeworkItemDto(
    Guid AssignmentId,
    string SubjectNameEn,
    string TitleEn,
    string TitleBn,
    string Instructions,
    DateOnly DueDate,
    string SubmissionStatus);

public sealed record PortalStudentLeaveDto(
    Guid LeaveId,
    DateOnly FromDate,
    DateOnly ToDate,
    string Reason,
    string Status);

public sealed record PortalDirectMessageDto(
    Guid MessageId,
    string SenderRole,
    string SenderName,
    string MessageBody,
    DateTimeOffset SentAt);

public sealed record StudentAcademicSnapshotDto(
    Guid StudentId,
    Guid EnrollmentId,
    string StudentCode,
    string NameEn,
    string NameBn,
    string ClassNameEn,
    string ClassNameBn,
    string SectionName,
    int RollNumber,
    decimal AttendancePercent,
    int PresentDays,
    int LateDays,
    int AbsentDays,
    IReadOnlyList<PortalTimetableSlotDto> ClassRoutine,
    IReadOnlyList<PortalExamRoutineItemDto> ExamRoutine,
    IReadOnlyList<PortalTermResultDto> TermResults,
    IReadOnlyList<PortalFeeItemDto> FeeSchedules,
    PortalTransportAssignmentDto? TransportAssignment = null,
    IReadOnlyList<PortalHomeworkItemDto>? Homework = null,
    IReadOnlyList<PortalStudentLeaveDto>? LeaveApplications = null,
    IReadOnlyList<PortalDirectMessageDto>? DirectMessages = null);

public sealed record ParentPortalWorkspaceDto(
    Guid UserId,
    string Username,
    string RoleCode,
    IReadOnlyList<string> EnabledFeatures,
    bool ResultsLocked,
    bool FeesPayLocked,
    IReadOnlyList<StudentAcademicSnapshotDto> Children,
    IReadOnlyList<NoticeDto> VisibleNotices,
    IReadOnlyList<NotificationDeliveryDto> RecentNotifications);

public sealed record PayStudentFeeFromPortalRequest(
    Guid FeeScheduleId,
    decimal Amount,
    string PaymentMethod = "bKash_Simulated");

public sealed record PayStudentFeeFromPortalResponse(
    Guid PaymentId,
    string ReceiptNumber,
    decimal PaidAmount,
    decimal RemainingDue,
    string Status);

public sealed record TeacherSectionSummaryDto(
    Guid SectionId,
    string ClassNameEn,
    string ClassNameBn,
    string SectionName,
    int ActiveStudentsCount);

public sealed record TeacherPortalWorkspaceDto(
    Guid UserId,
    string Username,
    IReadOnlyList<string> EnabledFeatures,
    IReadOnlyList<PortalTimetableSlotDto> MyTimetable,
    IReadOnlyList<PortalExamRoutineItemDto> ExamRoutine,
    IReadOnlyList<TeacherSectionSummaryDto> AssignedSections,
    int TodayPresentCount,
    int TodayLateCount,
    int TodayTotalMarked,
    IReadOnlyList<NoticeDto> VisibleNotices);
