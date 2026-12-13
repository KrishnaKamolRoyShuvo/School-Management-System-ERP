using Sms.Contracts.Exams;

namespace Sms.Application.Exams;

public interface IExamService
{
    Task<ExamsOverviewDto> GetOverviewAsync(Guid? branchId = null, CancellationToken ct = default);
    Task<GradingScaleDto> CreateGradingScaleAsync(CreateGradingScaleRequest request, CancellationToken ct = default);
    Task<ExamTermDto> CreateExamTermAsync(CreateExamTermRequest request, CancellationToken ct = default);
    Task ConfigureExamSubjectAsync(Guid examTermId, ConfigureExamSubjectRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<ExamRoutineEntryDto>> SuggestAndSaveRoutineAsync(Guid examTermId, SuggestExamRoutineRequest request, CancellationToken ct = default);
    Task EnterStudentMarksAsync(Guid examTermId, EnterStudentMarksRequest request, CancellationToken ct = default);
    Task<ExamTermDto> VerifyExamTermAsync(Guid examTermId, CancellationToken ct = default);
    Task<ExamTermDto> ApproveExamTermAsync(Guid examTermId, CancellationToken ct = default);
    Task<IReadOnlyList<PublishedStudentResultDto>> PublishExamTermAsync(Guid examTermId, CancellationToken ct = default);
    Task<byte[]> GenerateReportCardPdfAsync(Guid examTermId, Guid studentId, CancellationToken ct = default);
    Task<byte[]> GenerateAdmitCardPdfAsync(Guid examTermId, Guid studentId, CancellationToken ct = default);
    Task<byte[]> GenerateTabulationSheetPdfAsync(Guid examTermId, CancellationToken ct = default);
}
