namespace Sms.Contracts.Admission;

public sealed record CreateAdmissionCycleRequest(
    Guid BranchId,
    Guid WingId,
    Guid AcademicSessionId,
    Guid ClassId,
    Guid SectionId,
    string Code,
    string NameEn,
    string NameBn,
    DateTimeOffset OpensAtUtc,
    DateTimeOffset ClosesAtUtc,
    int SeatCapacity,
    int SeatHoldTtlMinutes,
    int? MinAgeYears,
    int? MaxAgeYears,
    decimal MinPassingScore,
    string GenderPolicy);

public sealed record AdmissionCycleDto(
    Guid CycleId,
    Guid BranchId,
    Guid WingId,
    Guid AcademicSessionId,
    Guid ClassId,
    Guid SectionId,
    string Code,
    string NameEn,
    string NameBn,
    DateTimeOffset OpensAtUtc,
    DateTimeOffset ClosesAtUtc,
    int SeatCapacity,
    int OccupiedSeats,
    int AvailableSeats,
    int SeatHoldTtlMinutes,
    int? MinAgeYears,
    int? MaxAgeYears,
    decimal MinPassingScore,
    string GenderPolicy,
    string Status);

public sealed record SubmitAdmissionApplicationRequest(
    Guid CycleId,
    string? IdempotencyKey,
    string ApplicantNameEn,
    string ApplicantNameBn,
    DateOnly DateOfBirth,
    string Gender,
    string BloodGroup,
    string Religion,
    string AddressEn,
    string AddressBn,
    string PhoneE164,
    string? BirthRegistrationNumber,
    string GuardianNameEn,
    string GuardianNameBn,
    string GuardianPhoneE164,
    string GuardianRelationship,
    string? GuardianNationalIdNumber);

public sealed record AdmissionApplicationDto(
    Guid ApplicationId,
    Guid CycleId,
    Guid BranchId,
    string TrackingCode,
    string ApplicantNameEn,
    string ApplicantNameBn,
    DateOnly DateOfBirth,
    string Gender,
    string GuardianNameEn,
    string GuardianPhoneE164,
    decimal? ExamScore,
    int? MeritRank,
    int? WaitlistPosition,
    string Status,
    Guid? ConvertedStudentId,
    Guid? ConvertedEnrollmentId,
    bool IsIdempotentReplay);

public sealed record ApplicantScoreInput(Guid ApplicationId, decimal ExamScore);

public sealed record PublishMeritListRequest(IReadOnlyList<ApplicantScoreInput> Scores);

public sealed record MeritListPublishResultDto(
    Guid CycleId,
    int MeritListedCount,
    int WaitlistedCount,
    int RejectedCount,
    IReadOnlyList<AdmissionApplicationDto> Applications);

public sealed record ReserveSeatHoldRequest(int? OverrideTtlMinutes = null);

public sealed record SeatHoldDto(
    Guid HoldId,
    Guid CycleId,
    Guid ApplicationId,
    string Status,
    DateTimeOffset HeldAtUtc,
    DateTimeOffset ExpiresAtUtc,
    int RemainingAvailableSeats);

public sealed record ExpireAndPromoteResultDto(
    Guid CycleId,
    int ExpiredHoldCount,
    int PromotedWaitlistCount,
    IReadOnlyList<Guid> PromotedApplicationIds);

public sealed record ConfirmAdmissionRequest(string? CustomStudentCode = null);

public sealed record AdmissionConfirmationDto(
    Guid ApplicationId,
    Guid StudentId,
    Guid EnrollmentId,
    Guid GuardianId,
    string StudentCode,
    int RollNumber,
    bool IsSiblingGuardianMatched,
    bool IsIdempotentReplay,
    string? FirstTimeGuardianCode,
    string GuardianCodeHint,
    DateTimeOffset GuardianCodeExpiresAtUtc);
