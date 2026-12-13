using Microsoft.AspNetCore.Mvc;
using Sms.Application.People;
using Sms.Contracts.People;

namespace Sms.Api.Controllers;

[ApiController]
[Route("api/v1/people")]
public sealed class PeopleController(IPeopleService peopleService) : ControllerBase
{
    [HttpGet("students")]
    public async Task<ActionResult<IReadOnlyList<StudentProfileDto>>> ListStudents([FromQuery] Guid? branchId, CancellationToken ct)
        => Ok(await peopleService.ListStudentsAsync(branchId, ct));

    [HttpGet("students/{studentId:guid}")]
    public async Task<ActionResult<StudentProfileDto>> GetStudent(Guid studentId, CancellationToken ct)
    {
        var student = await peopleService.GetStudentByIdAsync(studentId, ct);
        return student is null ? NotFound() : Ok(student);
    }

    [HttpPost("students")]
    public async Task<ActionResult<StudentProfileDto>> CreateStudent([FromBody] CreateStudentRequest request, CancellationToken ct)
        => Ok(await peopleService.CreateStudentAsync(request, ct));

    [HttpPost("students/{studentId:guid}/guardians")]
    public async Task<ActionResult<GuardianLinkDto>> LinkGuardian(Guid studentId, [FromBody] LinkGuardianRequest request, CancellationToken ct)
        => Ok(await peopleService.LinkGuardianAsync(studentId, request, ct));

    [HttpPut("students/{studentId:guid}/guardians/{linkId:guid}/flags")]
    public async Task<ActionResult<GuardianLinkDto>> UpdateGuardianFlags(
        Guid studentId, Guid linkId, [FromBody] UpdateGuardianFlagsRequest request, CancellationToken ct)
        => Ok(await peopleService.UpdateGuardianFlagsAsync(studentId, linkId, request, ct));

    [HttpPost("employees")]
    public async Task<ActionResult<EmployeeProfileDto>> CreateEmployee([FromBody] CreateEmployeeRequest request, CancellationToken ct)
        => Ok(await peopleService.CreateEmployeeAsync(request, ct));

    [HttpGet("employees")]
    public async Task<ActionResult<IReadOnlyList<EmployeeProfileDto>>> ListEmployees([FromQuery] Guid? branchId, CancellationToken ct)
        => Ok(await peopleService.ListEmployeesAsync(branchId, ct));

    [HttpPost("documents")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<ActionResult<StoredDocumentDto>> UploadDocument(
        [FromForm] Guid branchId,
        [FromForm] Guid personId,
        [FromForm] string documentType,
        [FromForm] IFormFile file,
        CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        return Ok(await peopleService.UploadPersonDocumentAsync(branchId, personId, documentType, file.FileName, stream, ct));
    }

    [HttpGet("documents/{documentId:guid}")]
    public async Task<IActionResult> DownloadDocument(Guid documentId, CancellationToken ct)
    {
        var doc = await peopleService.DownloadDocumentAsync(documentId, ct);
        return doc is null ? NotFound() : File(doc.Value.Bytes, doc.Value.MimeType, doc.Value.FileName);
    }

    [HttpGet("students/{studentId:guid}/id-card.pdf")]
    public async Task<IActionResult> DownloadStudentIdCard(Guid studentId, CancellationToken ct)
    {
        var pdf = await peopleService.GenerateStudentIdCardPdfAsync(studentId, ct);
        return File(pdf, "application/pdf", $"student-id-{studentId}.pdf");
    }
}

[ApiController]
[Route("api/v1/academics")]
public sealed class AcademicsController(IAcademicsService academicsService) : ControllerBase
{
    [HttpGet("overview")]
    public async Task<ActionResult<AcademicOverviewDto>> GetOverview([FromQuery] Guid? branchId, CancellationToken ct)
        => Ok(await academicsService.GetOverviewAsync(branchId, ct));

    [HttpPost("setup")]
    public async Task<ActionResult<AcademicSetupResultDto>> CreateSetup([FromBody] CreateAcademicSetupRequest request, CancellationToken ct)
        => Ok(await academicsService.CreateAcademicSetupAsync(request, ct));

    [HttpPost("subjects")]
    public async Task<ActionResult<SubjectDto>> CreateSubject([FromBody] CreateSubjectRequest request, CancellationToken ct)
        => Ok(await academicsService.CreateSubjectAsync(request, ct));

    [HttpPost("subject-groups")]
    public async Task<ActionResult<object>> EnsureGroup([FromBody] CreateSubjectRequest request, CancellationToken ct)
    {
        var id = await academicsService.EnsureSubjectGroupAsync(request.Code, request.NameEn, request.NameBn, ct);
        return Ok(new { id });
    }

    [HttpPost("enrollments")]
    public async Task<ActionResult<EnrollmentDto>> CreateEnrollment([FromBody] CreateEnrollmentRequest request, CancellationToken ct)
        => Ok(await academicsService.CreateEnrollmentAsync(request, ct));

    [HttpPut("group-change-policies")]
    public async Task<IActionResult> ConfigureGroupPolicy([FromBody] ConfigureGroupChangePolicyRequest request, CancellationToken ct)
    {
        await academicsService.ConfigureGroupChangePolicyAsync(request, ct);
        return NoContent();
    }

    [HttpPost("enrollments/{enrollmentId:guid}/group-change")]
    public async Task<ActionResult<EnrollmentDto>> ExecuteGroupChange(
        Guid enrollmentId, [FromBody] ExecuteGroupChangeRequest request, CancellationToken ct)
        => Ok(await academicsService.ExecuteGroupChangeAsync(enrollmentId, request, ct));
}
