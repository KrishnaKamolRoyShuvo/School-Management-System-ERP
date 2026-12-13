using Sms.Contracts.Operations;

namespace Sms.Application.Operations;

public interface ISchoolOperationsService
{
    Task<SchoolOperationsOverviewDto> GetOverviewAsync(Guid? branchId = null, CancellationToken ct = default);
    Task<HomeworkAssignmentDto> CreateHomeworkAsync(CreateHomeworkRequest request, CancellationToken ct = default);
    Task<HomeworkSubmissionDto> SubmitHomeworkAsync(Guid assignmentId, SubmitHomeworkRequest request, CancellationToken ct = default);
    Task<LessonPlanDto> CreateLessonPlanAsync(CreateLessonPlanRequest request, CancellationToken ct = default);
    Task<LessonPlanDto> UpdateLessonPlanProgressAsync(Guid lessonPlanId, UpdateLessonPlanProgressRequest request, CancellationToken ct = default);
    Task<StudentBehaviorRemarkDto> CreateBehaviorRemarkAsync(CreateBehaviorRemarkRequest request, CancellationToken ct = default);
    Task<StudentLeaveApplicationDto> CreateStudentLeaveAsync(CreateStudentLeaveRequest request, CancellationToken ct = default);
    Task<StudentLeaveApplicationDto> DecideStudentLeaveAsync(Guid leaveId, DecideStudentLeaveRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<DirectMessageDto>> ListDirectMessagesAsync(Guid studentId, CancellationToken ct = default);
    Task<DirectMessageDto> SendDirectMessageAsync(SendDirectMessageRequest request, CancellationToken ct = default);
    Task<VisitorGatePassDto> CheckInVisitorAsync(CreateVisitorGatePassRequest request, CancellationToken ct = default);
    Task<VisitorGatePassDto> CheckOutVisitorAsync(Guid passId, CancellationToken ct = default);
}
