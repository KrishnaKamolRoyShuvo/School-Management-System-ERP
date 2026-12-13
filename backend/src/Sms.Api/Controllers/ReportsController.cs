using Microsoft.AspNetCore.Mvc;
using Sms.Application.Reports;

namespace Sms.Api.Controllers;

[ApiController]
[Route("api/v1/reports")]
public sealed class ReportsController(IReportingService reportingService) : ControllerBase
{
    [HttpGet("dashboard")]
    public async Task<IActionResult> GetDashboard([FromQuery] Guid? branchId, CancellationToken ct)
        => Ok(await reportingService.GetExecutiveDashboardAsync(branchId, ct));

    [HttpGet("ledger")]
    public async Task<IActionResult> GetLedger([FromQuery] Guid? branchId, CancellationToken ct)
        => Ok(await reportingService.GetConsolidatedLedgerAsync(branchId, ct));

    [HttpGet("ledger.csv")]
    public async Task<IActionResult> ExportLedgerCsv([FromQuery] Guid? branchId, CancellationToken ct)
    {
        var exported = await reportingService.ExportLedgerCsvAsync(branchId, ct);
        return File(exported.Content, exported.ContentType, exported.FileName);
    }

    [HttpGet("executive.pdf")]
    public async Task<IActionResult> ExportExecutivePdf([FromQuery] Guid? branchId, CancellationToken ct)
    {
        var exported = await reportingService.ExportExecutiveReportPdfAsync(branchId, ct);
        return File(exported.Content, exported.ContentType, exported.FileName);
    }

    [HttpGet("branch-comparison")]
    public async Task<ActionResult<Sms.Contracts.Reports.BranchComparisonReportDto>> GetBranchComparison(CancellationToken ct)
        => Ok(await reportingService.GetBranchComparisonAsync(ct));
}
