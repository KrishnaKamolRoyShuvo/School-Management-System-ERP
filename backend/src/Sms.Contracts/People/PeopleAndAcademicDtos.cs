namespace Sms.Contracts.People;

public sealed record CreateStudentRequest(
    Guid BranchId,
    Guid WingId,
    string NameEn,
    string NameBn,
    DateOnly DateOfBirth,
    string Gender,
    string BloodGroup,
    string Religion,
    string AddressEn,
    string AddressBn,
    string PhoneE164,
    string? BirthRegistrationNumber,
    string? NationalIdNumber,
    string StudentCode);

public sealed record StudentProfileDto(
    Guid StudentId,
    Guid PersonId,
    Guid BranchId,
    Guid WingId,
    string StudentCode,
    string NameEn,
    string NameBn,
    DateOnly DateOfBirth,
    string Gender,
    string BloodGroup,
    string Religion,
    string PhoneE164,
    string Status,
    IReadOnlyList<GuardianLinkDto> Guardians);

public sealed record GuardianLinkDto(
    Guid LinkId,
    Guid GuardianId,
    string NameEn,
    string NameBn,
    string PhoneE164,
    string Relationship,
    bool IsLegalGuardian,
    bool SeeResults,
    bool SeeAttendance,
    bool SeeFeesAndPay,
    bool GetSms,
    bool PickUpChild);

public sealed record LinkGuardianRequest(
    string NameEn,
    string NameBn,
    DateOnly DateOfBirth,
    string Gender,
    string AddressEn,
    string AddressBn,
    string PhoneE164,
    string? NationalIdNumber,
    string Relationship,
    bool IsLegalGuardian,
    Guid? ReplaceLinkId);

public sealed record UpdateGuardianFlagsRequest(
    bool SeeResults,
    bool SeeAttendance,
    bool SeeFeesAndPay,
    bool GetSms,
    bool PickUpChild,
    string Reason);

public sealed record CreateEmployeeRequest(
    Guid BranchId,
    string NameEn,
    string NameBn,
    DateOnly DateOfBirth,
    string Gender,
    string AddressEn,
    string AddressBn,
    string PhoneE164,
    string? NationalIdNumber,
    string EmployeeCode,
    string EmploymentCategory,
    string DepartmentName,
    string DesignationName,
    string? PayoutDetailsJson);

public sealed record EmployeeProfileDto(
    Guid EmployeeId,
    Guid PersonId,
    Guid BranchId,
    string EmployeeCode,
    string NameEn,
    string NameBn,
    string EmploymentCategory,
    string DepartmentName,
    string DesignationName,
    string Status);

public sealed record StoredDocumentDto(
    Guid DocumentId,
    string DocumentType,
    string SanitizedFilename,
    string DetectedMimeType,
    long ByteSize);

public sealed record CreateAcademicSetupRequest(
    Guid BranchId,
    Guid WingId,
    string SessionCode,
    string SessionNameEn,
    string SessionNameBn,
    DateOnly SessionStartDate,
    DateOnly SessionEndDate,
    string ClassCode,
    string ClassNameEn,
    string ClassNameBn,
    int SortOrder,
    string ShiftCode,
    string ShiftNameEn,
    string ShiftNameBn,
    string SectionName,
    int SectionCapacity,
    string GenderPolicy);

public sealed record AcademicSetupResultDto(
    Guid SessionId,
    Guid ClassId,
    Guid ShiftId,
    Guid SectionId);

public sealed record CreateSubjectRequest(
    string Code,
    string NameEn,
    string NameBn,
    string PaperType,
    string EvaluationMode);

public sealed record SubjectDto(
    Guid Id,
    string Code,
    string NameEn,
    string NameBn,
    string PaperType,
    string EvaluationMode);

public sealed record SubjectSelectionItem(Guid SubjectId, string SubjectRole);

public sealed record CreateEnrollmentRequest(
    Guid StudentId,
    Guid AcademicSessionId,
    Guid ClassId,
    Guid SectionId,
    Guid? SubjectGroupId,
    int RollNumber,
    IReadOnlyList<SubjectSelectionItem> Subjects);

public sealed record EnrollmentSubjectDto(Guid SubjectId, string SubjectRole, bool IsActive);

public sealed record EnrollmentDto(
    Guid EnrollmentId,
    Guid StudentId,
    Guid BranchId,
    Guid AcademicSessionId,
    Guid ClassId,
    Guid SectionId,
    Guid? SubjectGroupId,
    int RollNumber,
    string Status,
    IReadOnlyList<EnrollmentSubjectDto> Subjects);

public sealed record ConfigureGroupChangePolicyRequest(
    Guid AcademicSessionId,
    Guid ClassId,
    string CutoffMode,
    int? CutoffDays,
    DateOnly? DeadlineDate,
    bool AllowPrincipalOverride,
    bool BlockDuringActiveExam);

public sealed record ExecuteGroupChangeRequest(
    Guid ToGroupId,
    Guid TargetSectionId,
    DateOnly EffectiveDate,
    string Reason,
    bool IsPrincipalOverride,
    bool IsExamCurrentlyActive,
    IReadOnlyList<SubjectSelectionItem> NewGroupSubjects);

public sealed record AcademicSessionItemDto(
    Guid Id,
    Guid WingId,
    string Code,
    string NameEn,
    string NameBn,
    DateOnly StartDate,
    DateOnly EndDate,
    bool IsActive);

public sealed record AcademicClassItemDto(
    Guid Id,
    string Code,
    string NameEn,
    string NameBn,
    int SortOrder);

public sealed record AcademicShiftItemDto(
    Guid Id,
    Guid BranchId,
    string Code,
    string NameEn,
    string NameBn);

public sealed record AcademicSectionItemDto(
    Guid Id,
    Guid BranchId,
    Guid WingId,
    Guid AcademicSessionId,
    Guid ClassId,
    Guid ShiftId,
    string Name,
    int Capacity,
    string GenderPolicy,
    string ClassNameEn,
    string SessionCode,
    string ShiftNameEn,
    int ActiveEnrolled);

public sealed record SubjectGroupItemDto(
    Guid Id,
    string Code,
    string NameEn,
    string NameBn);

public sealed record EnrollmentSummaryDto(
    Guid EnrollmentId,
    Guid StudentId,
    string StudentCode,
    string StudentNameEn,
    string StudentNameBn,
    Guid SectionId,
    string SectionName,
    string ClassNameEn,
    string SessionCode,
    int RollNumber,
    string Status,
    string? SubjectGroupNameEn);

public sealed record AcademicOverviewDto(
    IReadOnlyList<AcademicSessionItemDto> Sessions,
    IReadOnlyList<AcademicClassItemDto> Classes,
    IReadOnlyList<AcademicShiftItemDto> Shifts,
    IReadOnlyList<AcademicSectionItemDto> Sections,
    IReadOnlyList<SubjectDto> Subjects,
    IReadOnlyList<SubjectGroupItemDto> SubjectGroups,
    IReadOnlyList<EnrollmentSummaryDto> Enrollments);
