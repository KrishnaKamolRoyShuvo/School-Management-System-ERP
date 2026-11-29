namespace Sms.Contracts.Lifecycle;

public sealed record ConfigureStudentIdRequest(
    Guid WingId,
    string PatternTemplate,
    string Prefix,
    int SequencePadding,
    bool ResetAnnually);

public sealed record StudentIdConfigDto(
    Guid ConfigId,
    Guid WingId,
    string PatternTemplate,
    string Prefix,
    int SequencePadding,
    bool ResetAnnually);

public sealed record AllocateStudentIdRequest(
    Guid BranchId,
    Guid WingId,
    int? AcademicYear = null);

public sealed record AllocatedStudentIdDto(
    string StudentCode,
    long SequenceNumber,
    int ScopeYear);

public sealed record PromotionStudentDecision(
    Guid StudentId,
    string Action,
    Guid? TargetClassId,
    Guid? TargetSectionId,
    Guid? TargetSubjectGroupId);

public sealed record ExecuteSessionRolloverRequest(
    Guid BranchId,
    Guid FromSessionId,
    Guid ToSessionId,
    string? IdempotencyKey,
    IReadOnlyList<PromotionStudentDecision> Decisions);

public sealed record PromotionItemDto(
    Guid StudentId,
    Guid SourceEnrollmentId,
    Guid? TargetEnrollmentId,
    string Outcome,
    string? Remarks);

public sealed record PromotionBatchResultDto(
    Guid BatchId,
    int PromotedCount,
    int RepeatedCount,
    int GraduatedCount,
    int SkippedCount,
    bool IsIdempotentReplay,
    IReadOnlyList<PromotionItemDto> Items);

public sealed record SectionTransferRequest(
    Guid StudentId,
    Guid AcademicSessionId,
    Guid TargetSectionId,
    string Reason);

public sealed record BranchTransferRequest(
    Guid StudentId,
    Guid TargetBranchId,
    Guid TargetAcademicSessionId,
    Guid TargetClassId,
    Guid TargetSectionId,
    string Reason);

public sealed record StudentTransferResultDto(
    Guid TransferId,
    Guid StudentId,
    string TransferType,
    Guid ToBranchId,
    Guid ToSectionId,
    Guid TargetEnrollmentId,
    int NewRollNumber);

public sealed record IssueTcWithdrawalRequest(
    Guid StudentId,
    string WithdrawalType,
    string Reason,
    decimal OutstandingDuesBdt,
    bool LibraryCleared,
    bool AssetCleared,
    string? PrincipalOverrideReason);

public sealed record TcWithdrawalDto(
    Guid WithdrawalId,
    Guid StudentId,
    string TcNumber,
    string WithdrawalType,
    bool UsedPrincipalOverride,
    DateTimeOffset IssuedAtUtc);

public sealed record DuplicateScanRequest(
    string NameEn,
    DateOnly DateOfBirth,
    string PhoneE164,
    string? BirthRegistrationNumber);

public sealed record DuplicatePersonMatchDto(
    Guid PersonId,
    Guid? StudentId,
    string NameEn,
    DateOnly DateOfBirth,
    int ConfidencePercent,
    string MatchReason);

public sealed record BulkImportStudentsRequest(
    Guid BranchId,
    Guid WingId,
    string IdempotencyKey,
    string CsvContent);

public sealed record ImportRowOutcomeDto(
    int RowNumber,
    string StudentNameEn,
    string Status,
    string? Message,
    Guid? CreatedStudentId);

public sealed record BulkImportResultDto(
    Guid BatchId,
    string Mode,
    bool IsIdempotentReplay,
    int TotalRows,
    int ValidRows,
    int DuplicateRows,
    int InvalidRows,
    int ImportedCount,
    IReadOnlyList<ImportRowOutcomeDto> Rows);
