namespace Sms.Contracts.Operations;

public sealed record HomeworkAssignmentDto(
    Guid Id,
    Guid BranchId,
    Guid SectionId,
    string SectionName,
    string ClassNameEn,
    Guid? SubjectId,
    string SubjectNameEn,
    string TitleEn,
    string TitleBn,
    string Instructions,
    DateOnly DueDate,
    int SubmissionCount,
    DateTimeOffset CreatedAt);

public sealed record CreateHomeworkRequest(
    Guid BranchId,
    Guid SectionId,
    Guid? SubjectId,
    string TitleEn,
    string TitleBn,
    string Instructions,
    DateOnly DueDate);

public sealed record SubmitHomeworkRequest(
    Guid StudentId,
    string? SubmissionNote);

public sealed record HomeworkSubmissionDto(
    Guid Id,
    Guid AssignmentId,
    Guid StudentId,
    string Status,
    string? SubmissionNote,
    DateTimeOffset SubmittedAt);

public sealed record LessonPlanDto(
    Guid Id,
    Guid BranchId,
    Guid SectionId,
    string SectionName,
    string ClassNameEn,
    Guid? SubjectId,
    string SubjectNameEn,
    string TopicTitle,
    DateOnly PlannedDate,
    int CompletionPercent,
    string? Notes,
    DateTimeOffset CreatedAt);

public sealed record CreateLessonPlanRequest(
    Guid BranchId,
    Guid SectionId,
    Guid? SubjectId,
    string TopicTitle,
    DateOnly PlannedDate,
    int CompletionPercent,
    string? Notes);

public sealed record UpdateLessonPlanProgressRequest(
    int CompletionPercent,
    string? Notes);

public sealed record StudentBehaviorRemarkDto(
    Guid Id,
    Guid BranchId,
    Guid StudentId,
    string StudentCode,
    string StudentNameEn,
    string Category,
    string RemarkText,
    DateTimeOffset RecordedAt);

public sealed record CreateBehaviorRemarkRequest(
    Guid BranchId,
    Guid StudentId,
    string Category,
    string RemarkText);

public sealed record StudentLeaveApplicationDto(
    Guid Id,
    Guid BranchId,
    Guid StudentId,
    string StudentCode,
    string StudentNameEn,
    DateOnly FromDate,
    DateOnly ToDate,
    string Reason,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReviewedAt);

public sealed record CreateStudentLeaveRequest(
    Guid StudentId,
    DateOnly FromDate,
    DateOnly ToDate,
    string Reason);

public sealed record DecideStudentLeaveRequest(
    string Decision);

public sealed record DirectMessageDto(
    Guid Id,
    Guid StudentId,
    string SenderRole,
    string SenderName,
    string MessageBody,
    DateTimeOffset SentAt);

public sealed record SendDirectMessageRequest(
    Guid StudentId,
    string MessageBody);

public sealed record VisitorGatePassDto(
    Guid Id,
    Guid BranchId,
    string PassCode,
    string VisitorName,
    string Purpose,
    string HostName,
    string Status,
    DateTimeOffset CheckedInAt,
    DateTimeOffset? CheckedOutAt);

public sealed record CreateVisitorGatePassRequest(
    Guid BranchId,
    string VisitorName,
    string Purpose,
    string HostName);

public sealed record SchoolOperationsOverviewDto(
    IReadOnlyList<HomeworkAssignmentDto> HomeworkAssignments,
    IReadOnlyList<LessonPlanDto> LessonPlans,
    IReadOnlyList<StudentBehaviorRemarkDto> BehaviorRemarks,
    IReadOnlyList<StudentLeaveApplicationDto> StudentLeaves,
    IReadOnlyList<VisitorGatePassDto> VisitorGatePasses);
