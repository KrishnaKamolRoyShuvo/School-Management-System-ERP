using Microsoft.AspNetCore.Mvc;
using Sms.Application.Exams;
using Sms.Contracts.Exams;

namespace Sms.Api.Controllers;

[ApiController]
[Route("api/v1/exams")]
public sealed class ExamsController(IExamService examService) : ControllerBase
{
    [HttpGet("overview")]
    public async Task<ActionResult<ExamsOverviewDto>> GetOverview([FromQuery] Guid? branchId, CancellationToken ct)
        => Ok(await examService.GetOverviewAsync(branchId, ct));

    [HttpPost("grading-scales")]
    public async Task<ActionResult<GradingScaleDto>> CreateGradingScale(
        [FromBody] CreateGradingScaleRequest request,
        CancellationToken ct)
        => Ok(await examService.CreateGradingScaleAsync(request, ct));

    [HttpPost("terms")]
    public async Task<ActionResult<ExamTermDto>> CreateExamTerm(
        [FromBody] CreateExamTermRequest request,
        CancellationToken ct)
        => Ok(await examService.CreateExamTermAsync(request, ct));

    [HttpPut("terms/{examTermId:guid}/subjects")]
    public async Task<IActionResult> ConfigureSubject(
        [FromRoute] Guid examTermId,
        [FromBody] ConfigureExamSubjectRequest request,
        CancellationToken ct)
    {
        await examService.ConfigureExamSubjectAsync(examTermId, request, ct);
        return NoContent();
    }

    [HttpPost("terms/{examTermId:guid}/routine/suggest")]
    public async Task<ActionResult<IReadOnlyList<ExamRoutineEntryDto>>> SuggestRoutine(
        [FromRoute] Guid examTermId,
        [FromBody] SuggestExamRoutineRequest request,
        CancellationToken ct)
        => Ok(await examService.SuggestAndSaveRoutineAsync(examTermId, request, ct));

    [HttpPost("terms/{examTermId:guid}/marks")]
    public async Task<IActionResult> EnterMarks(
        [FromRoute] Guid examTermId,
        [FromBody] EnterStudentMarksRequest request,
        CancellationToken ct)
    {
        await examService.EnterStudentMarksAsync(examTermId, request, ct);
        return NoContent();
    }

    [HttpPost("terms/{examTermId:guid}/verify")]
    public async Task<ActionResult<ExamTermDto>> VerifyTerm(
        [FromRoute] Guid examTermId,
        CancellationToken ct)
        => Ok(await examService.VerifyExamTermAsync(examTermId, ct));

    [HttpPost("terms/{examTermId:guid}/approve")]
    public async Task<ActionResult<ExamTermDto>> ApproveTerm(
        [FromRoute] Guid examTermId,
        CancellationToken ct)
        => Ok(await examService.ApproveExamTermAsync(examTermId, ct));

    [HttpPost("terms/{examTermId:guid}/publish")]
    public async Task<ActionResult<IReadOnlyList<PublishedStudentResultDto>>> PublishTerm(
        [FromRoute] Guid examTermId,
        CancellationToken ct)
        => Ok(await examService.PublishExamTermAsync(examTermId, ct));

    [HttpGet("terms/{examTermId:guid}/results/{studentId:guid}/report-card.pdf")]
    public async Task<IActionResult> DownloadReportCard(
        [FromRoute] Guid examTermId,
        [FromRoute] Guid studentId,
        CancellationToken ct)
    {
        var pdf = await examService.GenerateReportCardPdfAsync(examTermId, studentId, ct);
        return File(pdf, "application/pdf", $"report-card-{studentId}.pdf");
    }

    [HttpGet("terms/{examTermId:guid}/admit-card/{studentId:guid}.pdf")]
    public async Task<IActionResult> DownloadAdmitCard(
        [FromRoute] Guid examTermId,
        [FromRoute] Guid studentId,
        CancellationToken ct)
    {
        var pdf = await examService.GenerateAdmitCardPdfAsync(examTermId, studentId, ct);
        return File(pdf, "application/pdf", $"admit-card-{studentId}.pdf");
    }

    [HttpGet("terms/{examTermId:guid}/tabulation-sheet.pdf")]
    public async Task<IActionResult> DownloadTabulationSheet(
        [FromRoute] Guid examTermId,
        CancellationToken ct)
    {
        var pdf = await examService.GenerateTabulationSheetPdfAsync(examTermId, ct);
        return File(pdf, "application/pdf", $"tabulation-sheet-{examTermId}.pdf");
    }
}
