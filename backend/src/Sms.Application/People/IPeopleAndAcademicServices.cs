using Sms.Contracts.People;

namespace Sms.Application.People;

public interface IPeopleService
{
    Task<StudentProfileDto> CreateStudentAsync(CreateStudentRequest request, CancellationToken ct = default);
    Task<StudentProfileDto?> GetStudentByIdAsync(Guid studentId, CancellationToken ct = default);
    Task<IReadOnlyList<StudentProfileDto>> ListStudentsAsync(Guid? branchId = null, CancellationToken ct = default);
    Task<GuardianLinkDto> LinkGuardianAsync(Guid studentId, LinkGuardianRequest request, CancellationToken ct = default);
    Task<GuardianLinkDto> UpdateGuardianFlagsAsync(Guid studentId, Guid linkId, UpdateGuardianFlagsRequest request, CancellationToken ct = default);
    Task<EmployeeProfileDto> CreateEmployeeAsync(CreateEmployeeRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<EmployeeProfileDto>> ListEmployeesAsync(Guid? branchId = null, CancellationToken ct = default);
    Task<StoredDocumentDto> UploadPersonDocumentAsync(
        Guid branchId, Guid personId, string documentType, string originalFilename, Stream fileStream, CancellationToken ct = default);
    Task<(byte[] Bytes, string MimeType, string FileName)?> DownloadDocumentAsync(Guid documentId, CancellationToken ct = default);
    Task<byte[]> GenerateStudentIdCardPdfAsync(Guid studentId, CancellationToken ct = default);
}

public interface IAcademicsService
{
    Task<AcademicOverviewDto> GetOverviewAsync(Guid? branchId = null, CancellationToken ct = default);
    Task<AcademicSetupResultDto> CreateAcademicSetupAsync(CreateAcademicSetupRequest request, CancellationToken ct = default);
    Task<SubjectDto> CreateSubjectAsync(CreateSubjectRequest request, CancellationToken ct = default);
    Task<Guid> EnsureSubjectGroupAsync(string code, string nameEn, string nameBn, CancellationToken ct = default);
    Task<EnrollmentDto> CreateEnrollmentAsync(CreateEnrollmentRequest request, CancellationToken ct = default);
    Task ConfigureGroupChangePolicyAsync(ConfigureGroupChangePolicyRequest request, CancellationToken ct = default);
    Task<EnrollmentDto> ExecuteGroupChangeAsync(Guid enrollmentId, ExecuteGroupChangeRequest request, CancellationToken ct = default);
}
