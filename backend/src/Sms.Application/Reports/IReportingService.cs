using Sms.Contracts.Reports;

namespace Sms.Application.Reports;

public interface IReportingService
{
    Task<ExecutiveDashboardDto> GetExecutiveDashboardAsync(Guid? branchId, CancellationToken ct = default);
    Task<ConsolidatedLedgerReportDto> GetConsolidatedLedgerAsync(Guid? branchId, CancellationToken ct = default);
    Task<ExportedReportFileDto> ExportLedgerCsvAsync(Guid? branchId, CancellationToken ct = default);
    Task<ExportedReportFileDto> ExportExecutiveReportPdfAsync(Guid? branchId, CancellationToken ct = default);
    Task<BranchComparisonReportDto> GetBranchComparisonAsync(CancellationToken ct = default);
}
