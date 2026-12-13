using Microsoft.AspNetCore.Mvc;
using Sms.Application.Operations;
using Sms.Contracts.Operations;

namespace Sms.Api.Controllers;

[ApiController]
[Route("api/v1/operations")]
public sealed class SchoolOperationsController(ISchoolOperationsService operationsService) : ControllerBase
{
    [HttpGet("overview")]
    public async Task<ActionResult<SchoolOperationsOverviewDto>> GetOverview(
        [FromQuery] Guid? branchId,
        CancellationToken ct)
        => Ok(await operationsService.GetOverviewAsync(branchId, ct));

    [HttpPost("homework")]
    public async Task<ActionResult<HomeworkAssignmentDto>> CreateHomework(
        [FromBody] CreateHomeworkRequest request,
        CancellationToken ct)
        => Ok(await operationsService.CreateHomeworkAsync(request, ct));

    [HttpPost("homework/{assignmentId:guid}/submit")]
    public async Task<ActionResult<HomeworkSubmissionDto>> SubmitHomework(
        Guid assignmentId,
        [FromBody] SubmitHomeworkRequest request,
        CancellationToken ct)
        => Ok(await operationsService.SubmitHomeworkAsync(assignmentId, request, ct));

    [HttpPost("lesson-plans")]
    public async Task<ActionResult<LessonPlanDto>> CreateLessonPlan(
        [FromBody] CreateLessonPlanRequest request,
        CancellationToken ct)
        => Ok(await operationsService.CreateLessonPlanAsync(request, ct));

    [HttpPut("lesson-plans/{lessonPlanId:guid}")]
    public async Task<ActionResult<LessonPlanDto>> UpdateLessonPlanProgress(
        Guid lessonPlanId,
        [FromBody] UpdateLessonPlanProgressRequest request,
        CancellationToken ct)
        => Ok(await operationsService.UpdateLessonPlanProgressAsync(lessonPlanId, request, ct));

    [HttpPost("behavior-remarks")]
    public async Task<ActionResult<StudentBehaviorRemarkDto>> CreateBehaviorRemark(
        [FromBody] CreateBehaviorRemarkRequest request,
        CancellationToken ct)
        => Ok(await operationsService.CreateBehaviorRemarkAsync(request, ct));

    [HttpPost("student-leaves")]
    public async Task<ActionResult<StudentLeaveApplicationDto>> CreateStudentLeave(
        [FromBody] CreateStudentLeaveRequest request,
        CancellationToken ct)
        => Ok(await operationsService.CreateStudentLeaveAsync(request, ct));

    [HttpPost("student-leaves/{leaveId:guid}/decision")]
    public async Task<ActionResult<StudentLeaveApplicationDto>> DecideStudentLeave(
        Guid leaveId,
        [FromBody] DecideStudentLeaveRequest request,
        CancellationToken ct)
        => Ok(await operationsService.DecideStudentLeaveAsync(leaveId, request, ct));

    [HttpGet("direct-messages")]
    public async Task<ActionResult<IReadOnlyList<DirectMessageDto>>> ListDirectMessages(
        [FromQuery] Guid studentId,
        CancellationToken ct)
        => Ok(await operationsService.ListDirectMessagesAsync(studentId, ct));

    [HttpPost("direct-messages")]
    public async Task<ActionResult<DirectMessageDto>> SendDirectMessage(
        [FromBody] SendDirectMessageRequest request,
        CancellationToken ct)
        => Ok(await operationsService.SendDirectMessageAsync(request, ct));

    [HttpPost("visitor-passes")]
    public async Task<ActionResult<VisitorGatePassDto>> CheckInVisitor(
        [FromBody] CreateVisitorGatePassRequest request,
        CancellationToken ct)
        => Ok(await operationsService.CheckInVisitorAsync(request, ct));

    [HttpPost("visitor-passes/{passId:guid}/checkout")]
    public async Task<ActionResult<VisitorGatePassDto>> CheckOutVisitor(
        Guid passId,
        CancellationToken ct)
        => Ok(await operationsService.CheckOutVisitorAsync(passId, ct));
}
