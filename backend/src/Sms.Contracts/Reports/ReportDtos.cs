namespace Sms.Contracts.Reports;

public sealed record OccupancySummaryDto(
    int TotalCapacity,
    int ActiveEnrolled,
    decimal OccupancyPercent);

public sealed record AttendanceSummaryDto(
    int TotalRecords,
    int PresentCount,
    int LateCount,
    int AbsentCount,
    int ExcusedCount,
    decimal AttendanceRatePercent);

public sealed record CollectionSummaryDto(
    decimal TotalBilled,
    decimal TotalCollected,
    decimal TotalDue,
    decimal CollectionRatePercent);

public sealed record IncomeExpenseSummaryDto(
    decimal TotalIncome,
    decimal TotalExpense,
    decimal NetSurplus);

public sealed record GradeDistributionItemDto(
    string LetterGrade,
    int StudentCount,
    decimal SharePercent);

public sealed record BranchSyncLagItemDto(
    Guid BranchId,
    string BranchCode,
    string BranchNameEn,
    DateTimeOffset? LastSuccessfulSyncAt,
    double? SyncLagMinutes,
    int OpenConflicts);

public sealed record ExecutiveDashboardDto(
    Guid? BranchId,
    DateTimeOffset GeneratedAtUtc,
    OccupancySummaryDto Occupancy,
    AttendanceSummaryDto Attendance,
    CollectionSummaryDto Collection,
    IncomeExpenseSummaryDto IncomeExpense,
    IReadOnlyList<GradeDistributionItemDto> GradeDistribution,
    IReadOnlyList<BranchSyncLagItemDto> BranchSyncStatus);

public sealed record ConsolidatedLedgerLineDto(
    Guid BranchId,
    string BranchCode,
    string AccountCode,
    string AccountNameEn,
    string AccountNameBn,
    string AccountType,
    decimal TotalDebit,
    decimal TotalCredit,
    decimal NetBalance);

public sealed record ConsolidatedLedgerReportDto(
    Guid? BranchId,
    DateTimeOffset GeneratedAtUtc,
    decimal TotalDebit,
    decimal TotalCredit,
    bool IsBalanced,
    IReadOnlyList<ConsolidatedLedgerLineDto> Lines);

public sealed record ExportedReportFileDto(
    string FileName,
    string ContentType,
    byte[] Content);

public sealed record BranchComparisonItemDto(
    Guid BranchId,
    string BranchCode,
    string BranchNameEn,
    string BranchNameBn,
    int ActiveStudents,
    int SeatCapacity,
    decimal OccupancyPercent,
    decimal AttendanceRatePercent,
    decimal FeeCollectedBdt,
    decimal FeeDueBdt,
    decimal AverageGpa,
    decimal NetSurplusBdt);

public sealed record BranchComparisonReportDto(
    IReadOnlyList<BranchComparisonItemDto> Branches);
