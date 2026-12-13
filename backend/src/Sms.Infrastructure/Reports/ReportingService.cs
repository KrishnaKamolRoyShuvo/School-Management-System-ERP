using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using Sms.Application.Common.Exceptions;
using Sms.Application.Reports;
using Sms.Application.Security;
using Sms.Contracts.Reports;
using Sms.Domain.Reports;
using Sms.Domain.Security;
using Sms.Infrastructure.Documents;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Sms.Infrastructure.Vault;

namespace Sms.Infrastructure.Reports;

public sealed class ReportingService(
    SmsDbContext dbContext,
    ICurrentUserContext currentUser,
    AesGcmFieldEncryptionService encryptionService) : IReportingService
{
    public async Task<ExecutiveDashboardDto> GetExecutiveDashboardAsync(Guid? branchId, CancellationToken ct = default)
    {
        EnsureAuthorized(PermissionCodes.ReportsView, branchId);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var allowedBranchIds = GetAllowedBranchFilter();
        var sBranchFilter = allowedBranchIds is { Length: > 0 } ? "AND s.branch_id = ANY(@allowedBranches)" : string.Empty;
        var eBranchFilter = allowedBranchIds is { Length: > 0 } ? "AND e.branch_id = ANY(@allowedBranches)" : string.Empty;
        var directBranchFilter = allowedBranchIds is { Length: > 0 } ? "AND branch_id = ANY(@allowedBranches)" : string.Empty;
        var jlBranchFilter = allowedBranchIds is { Length: > 0 } ? "AND jl.branch_id = ANY(@allowedBranches)" : string.Empty;
        var etBranchFilter = allowedBranchIds is { Length: > 0 } ? "AND et.branch_id = ANY(@allowedBranches)" : string.Empty;
        var bBranchFilter = allowedBranchIds is { Length: > 0 } ? "AND b.id = ANY(@allowedBranches)" : string.Empty;

        // 1. Occupancy (separate subqueries avoid multiplicative join inflation of section capacity)
        int totalCapacity = 0, activeEnrolled = 0;
        await using (var cmd = new NpgsqlCommand($"""
            SELECT
                (SELECT COALESCE(SUM(s.capacity), 0)::int
                 FROM academics.sections s
                 WHERE s.institution_id = @instId
                   AND (CAST(@branchId AS uuid) IS NULL OR s.branch_id = CAST(@branchId AS uuid))
                   {sBranchFilter}),
                (SELECT COALESCE(COUNT(e.id), 0)::int
                 FROM academics.enrollments e
                 WHERE e.institution_id = @instId
                   AND e.status = 'Active'
                   AND (CAST(@branchId AS uuid) IS NULL OR e.branch_id = CAST(@branchId AS uuid))
                   {eBranchFilter});
            """, conn))
        {
            BindScopeParams(cmd, branchId, allowedBranchIds);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct))
            {
                totalCapacity = reader.GetInt32(0);
                activeEnrolled = reader.GetInt32(1);
            }
        }

        // 2. Attendance
        int totalAttendance = 0, presentCount = 0, lateCount = 0, absentCount = 0, excusedCount = 0;
        await using (var cmd = new NpgsqlCommand($"""
            SELECT COUNT(*)::int,
                   COUNT(*) FILTER (WHERE status = 'Present')::int,
                   COUNT(*) FILTER (WHERE status = 'Late')::int,
                   COUNT(*) FILTER (WHERE status = 'Absent')::int,
                   COUNT(*) FILTER (WHERE status = 'Excused')::int
            FROM attendance.student_attendance_records
            WHERE institution_id = @instId
              AND (CAST(@branchId AS uuid) IS NULL OR branch_id = CAST(@branchId AS uuid))
              {directBranchFilter};
            """, conn))
        {
            BindScopeParams(cmd, branchId, allowedBranchIds);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct))
            {
                totalAttendance = reader.GetInt32(0);
                presentCount = reader.GetInt32(1);
                lateCount = reader.GetInt32(2);
                absentCount = reader.GetInt32(3);
                excusedCount = reader.GetInt32(4);
            }
        }

        // 3. Collection vs Dues
        decimal totalBilled = 0m, totalCollected = 0m;
        await using (var cmd = new NpgsqlCommand($"""
            SELECT COALESCE(SUM(net_amount), 0),
                   COALESCE(SUM(paid_amount), 0)
            FROM finance.student_fee_schedules
            WHERE institution_id = @instId
              AND status IN ('UNBILLED', 'BILLED', 'PARTIALLY_PAID', 'PAID')
              AND (CAST(@branchId AS uuid) IS NULL OR branch_id = CAST(@branchId AS uuid))
              {directBranchFilter};
            """, conn))
        {
            BindScopeParams(cmd, branchId, allowedBranchIds);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct))
            {
                totalBilled = reader.GetDecimal(0);
                totalCollected = reader.GetDecimal(1);
            }
        }

        var totalDue = Math.Max(0m, Math.Round(totalBilled - totalCollected, 2, MidpointRounding.AwayFromZero));

        // 4. Income vs Expense
        decimal totalIncome = 0m, totalExpense = 0m;
        await using (var cmd = new NpgsqlCommand($"""
            SELECT COALESCE(SUM(CASE WHEN a.account_type = 'Income' THEN jl.credit - jl.debit ELSE 0 END), 0),
                   COALESCE(SUM(CASE WHEN a.account_type = 'Expense' THEN jl.debit - jl.credit ELSE 0 END), 0)
            FROM finance.journal_lines jl
            INNER JOIN finance.accounts a ON a.id = jl.account_id
            WHERE jl.institution_id = @instId
              AND (CAST(@branchId AS uuid) IS NULL OR jl.branch_id = CAST(@branchId AS uuid))
              {jlBranchFilter};
            """, conn))
        {
            BindScopeParams(cmd, branchId, allowedBranchIds);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct))
            {
                totalIncome = reader.GetDecimal(0);
                totalExpense = reader.GetDecimal(1);
            }
        }

        // 5. Grade Distribution
        var rawGrades = new List<(string LetterGrade, int Count)>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT pr.letter_grade, COUNT(*)::int
            FROM exams.published_results pr
            INNER JOIN exams.exam_terms et ON et.id = pr.exam_term_id
            WHERE et.institution_id = @instId
              AND (CAST(@branchId AS uuid) IS NULL OR et.branch_id = CAST(@branchId AS uuid))
              {etBranchFilter}
            GROUP BY pr.letter_grade
            ORDER BY COUNT(*) DESC, pr.letter_grade ASC;
            """, conn))
        {
            BindScopeParams(cmd, branchId, allowedBranchIds);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                rawGrades.Add((reader.GetString(0), reader.GetInt32(1)));
            }
        }

        var totalGradeStudents = rawGrades.Sum(g => g.Count);
        var gradeDistribution = rawGrades
            .Select(g => new GradeDistributionItemDto(
                g.LetterGrade,
                g.Count,
                DashboardMetricsCalculator.CalculateRatePercent(g.Count, totalGradeStudents)))
            .ToList();

        // 6. Branch Sync Lag
        var syncItems = new List<BranchSyncLagItemDto>();
        var nowUtc = DateTimeOffset.UtcNow;
        await using (var cmd = new NpgsqlCommand($"""
            SELECT b.id,
                   b.branch_code,
                   b.name_en,
                   b.last_successful_sync_at,
                   COALESCE(COUNT(sc.id), 0)::int AS open_conflicts
            FROM core.branches b
            LEFT JOIN sync.sync_conflicts sc
                ON sc.expected_owner_branch = b.branch_code AND sc.status = 'OPEN'
            WHERE b.institution_id = @instId
              AND (CAST(@branchId AS uuid) IS NULL OR b.id = CAST(@branchId AS uuid))
              {bBranchFilter}
            GROUP BY b.id, b.branch_code, b.name_en, b.last_successful_sync_at
            ORDER BY b.branch_code ASC;
            """, conn))
        {
            BindScopeParams(cmd, branchId, allowedBranchIds);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                DateTimeOffset? lastSync = reader.IsDBNull(3) ? null : reader.GetFieldValue<DateTimeOffset>(3);
                double? lagMinutes = lastSync.HasValue
                    ? Math.Round(Math.Max(0d, (nowUtc - lastSync.Value).TotalMinutes), 1)
                    : null;

                syncItems.Add(new BranchSyncLagItemDto(
                    reader.GetGuid(0),
                    reader.GetString(1),
                    reader.GetString(2),
                    lastSync,
                    lagMinutes,
                    reader.GetInt32(4)));
            }
        }

        return new ExecutiveDashboardDto(
            branchId,
            nowUtc,
            new OccupancySummaryDto(
                totalCapacity,
                activeEnrolled,
                DashboardMetricsCalculator.CalculateOccupancyPercent(activeEnrolled, totalCapacity)),
            new AttendanceSummaryDto(
                totalAttendance,
                presentCount,
                lateCount,
                absentCount,
                excusedCount,
                DashboardMetricsCalculator.CalculateRatePercent(presentCount + lateCount, totalAttendance)),
            new CollectionSummaryDto(
                totalBilled,
                totalCollected,
                totalDue,
                DashboardMetricsCalculator.CalculateRatePercent(totalCollected, totalBilled)),
            new IncomeExpenseSummaryDto(
                totalIncome,
                totalExpense,
                DashboardMetricsCalculator.CalculateNetSurplus(totalIncome, totalExpense)),
            gradeDistribution,
            syncItems);
    }

    public async Task<ConsolidatedLedgerReportDto> GetConsolidatedLedgerAsync(Guid? branchId, CancellationToken ct = default)
    {
        EnsureAuthorized(PermissionCodes.ReportsView, branchId);
        return await QueryConsolidatedLedgerInternalAsync(branchId, ct);
    }

    public async Task<ExportedReportFileDto> ExportLedgerCsvAsync(Guid? branchId, CancellationToken ct = default)
    {
        EnsureAuthorized(PermissionCodes.ReportsExport, branchId);
        var ledger = await QueryConsolidatedLedgerInternalAsync(branchId, ct);

        var sb = new StringBuilder();
        sb.AppendLine("BranchCode,AccountCode,AccountNameEn,AccountNameBn,AccountType,TotalDebit,TotalCredit,NetBalance");
        foreach (var line in ledger.Lines)
        {
            sb.Append(CsvFormulaSanitizer.SanitizeCell(line.BranchCode)).Append(',')
              .Append(CsvFormulaSanitizer.SanitizeCell(line.AccountCode)).Append(',')
              .Append(CsvFormulaSanitizer.SanitizeCell(line.AccountNameEn)).Append(',')
              .Append(CsvFormulaSanitizer.SanitizeCell(line.AccountNameBn)).Append(',')
              .Append(CsvFormulaSanitizer.SanitizeCell(line.AccountType)).Append(',')
              .Append(line.TotalDebit.ToString("F2", CultureInfo.InvariantCulture)).Append(',')
              .Append(line.TotalCredit.ToString("F2", CultureInfo.InvariantCulture)).Append(',')
              .Append(line.NetBalance.ToString("F2", CultureInfo.InvariantCulture)).AppendLine();
        }

        var utf8Bom = Encoding.UTF8.GetPreamble();
        var bodyBytes = Encoding.UTF8.GetBytes(sb.ToString());
        var payload = new byte[utf8Bom.Length + bodyBytes.Length];
        Buffer.BlockCopy(utf8Bom, 0, payload, 0, utf8Bom.Length);
        Buffer.BlockCopy(bodyBytes, 0, payload, utf8Bom.Length, bodyBytes.Length);

        await RecordExportAuditAsync(branchId, "REPORT_EXPORTED_CSV", $"Exported {ledger.Lines.Count} consolidated ledger rows to CSV.", ct);

        return new ExportedReportFileDto(
            $"consolidated-ledger-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}.csv",
            "text/csv; charset=utf-8",
            payload);
    }

    public async Task<ExportedReportFileDto> ExportExecutiveReportPdfAsync(Guid? branchId, CancellationToken ct = default)
    {
        EnsureAuthorized(PermissionCodes.ReportsExport, branchId);
        var dashboard = await GetExecutiveDashboardAsync(branchId, ct);
        var ledger = await QueryConsolidatedLedgerInternalAsync(branchId, ct);

        var pdfBytes = BanglaReceiptPdfGenerator.GenerateExecutiveReportPdf(dashboard, ledger);
        await RecordExportAuditAsync(branchId, "REPORT_EXPORTED_PDF", $"Exported executive reconciliation PDF ({ledger.Lines.Count} ledger rows).", ct);

        return new ExportedReportFileDto(
            $"executive-reconciliation-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}.pdf",
            "application/pdf",
            pdfBytes);
    }

    private async Task<ConsolidatedLedgerReportDto> QueryConsolidatedLedgerInternalAsync(Guid? branchId, CancellationToken ct)
    {
        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var allowedBranchIds = GetAllowedBranchFilter();
        var jlBranchFilter = allowedBranchIds is { Length: > 0 } ? "AND jl.branch_id = ANY(@allowedBranches)" : string.Empty;
        var lines = new List<ConsolidatedLedgerLineDto>();

        await using (var cmd = new NpgsqlCommand($"""
            SELECT b.id,
                   b.branch_code,
                   a.code,
                   a.name_en,
                   a.name_bn,
                   a.account_type,
                   COALESCE(SUM(jl.debit), 0),
                   COALESCE(SUM(jl.credit), 0)
            FROM finance.journal_lines jl
            INNER JOIN finance.accounts a ON a.id = jl.account_id
            INNER JOIN core.branches b ON b.id = jl.branch_id
            WHERE jl.institution_id = @instId
              AND (CAST(@branchId AS uuid) IS NULL OR jl.branch_id = CAST(@branchId AS uuid))
              {jlBranchFilter}
            GROUP BY b.id, b.branch_code, a.code, a.name_en, a.name_bn, a.account_type
            ORDER BY b.branch_code ASC, a.code ASC;
            """, conn))
        {
            BindScopeParams(cmd, branchId, allowedBranchIds);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var debit = reader.GetDecimal(6);
                var credit = reader.GetDecimal(7);
                lines.Add(new ConsolidatedLedgerLineDto(
                    reader.GetGuid(0),
                    reader.GetString(1),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.GetString(4),
                    reader.GetString(5),
                    debit,
                    credit,
                    Math.Round(debit - credit, 2, MidpointRounding.AwayFromZero)));
            }
        }

        var totalDebit = lines.Sum(l => l.TotalDebit);
        var totalCredit = lines.Sum(l => l.TotalCredit);
        var isBalanced = Math.Abs(totalDebit - totalCredit) < 0.005m;

        return new ConsolidatedLedgerReportDto(
            branchId,
            DateTimeOffset.UtcNow,
            totalDebit,
            totalCredit,
            isBalanced,
            lines);
    }

    private async Task RecordExportAuditAsync(Guid? branchId, string eventType, string summary, CancellationToken ct)
    {
        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vault.AppendAsync(conn, new VaultAuditEntryInput(
            currentUser.InstitutionId,
            branchId,
            currentUser.UserId,
            eventType,
            "Reports",
            branchId?.ToString() ?? "CONSOLIDATED",
            currentUser.ClientIp,
            $$"""{"summary":"{{summary}}"}"""), ct);
    }

    private void EnsureAuthorized(string permissionCode, Guid? branchId)
    {
        if (!currentUser.HasPermission(permissionCode))
        {
            throw new ForbiddenDomainException("FORBIDDEN", $"Missing permission '{permissionCode}'.");
        }

        if (branchId.HasValue && !currentUser.CanAccessBranch(branchId.Value))
        {
            throw new ForbiddenDomainException("BRANCH_FORBIDDEN", "You do not have access to this branch.");
        }
    }

    private Guid[]? GetAllowedBranchFilter()
        => currentUser.AllowedBranchIds.Count > 0 ? [.. currentUser.AllowedBranchIds] : null;

    private void BindScopeParams(NpgsqlCommand cmd, Guid? branchId, Guid[]? allowedBranchIds)
    {
        cmd.Parameters.AddWithValue("instId", currentUser.InstitutionId);
        cmd.Parameters.Add(new NpgsqlParameter("branchId", NpgsqlDbType.Uuid) { Value = (object?)branchId ?? DBNull.Value });
        if (allowedBranchIds is { Length: > 0 })
        {
            cmd.Parameters.Add(new NpgsqlParameter("allowedBranches", NpgsqlDbType.Array | NpgsqlDbType.Uuid)
            {
                Value = allowedBranchIds
            });
        }
    }

    public async Task<BranchComparisonReportDto> GetBranchComparisonAsync(CancellationToken ct = default)
    {
        EnsureAuthorized(PermissionCodes.ReportsView, null);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var allowedBranchIds = GetAllowedBranchFilter();
        var bFilter = allowedBranchIds is { Length: > 0 } ? "AND b.id = ANY(@allowedBranches)" : string.Empty;

        var rows = new List<BranchComparisonItemDto>();
        await using var cmd = new NpgsqlCommand($"""
            SELECT b.id, b.branch_code, b.name_en, b.name_bn,
                   COALESCE((SELECT COUNT(e.id)::int FROM academics.enrollments e WHERE e.branch_id = b.id AND e.status = 'Active'), 0) AS active_students,
                   COALESCE((SELECT SUM(s.capacity)::int FROM academics.sections s WHERE s.branch_id = b.id), 0) AS seat_capacity,
                   COALESCE((SELECT COUNT(*) FILTER (WHERE sar.status IN ('Present', 'Late'))::int FROM attendance.student_attendance_records sar WHERE sar.branch_id = b.id), 0) AS present_cnt,
                   COALESCE((SELECT COUNT(*)::int FROM attendance.student_attendance_records sar WHERE sar.branch_id = b.id), 0) AS total_att_cnt,
                   COALESCE((SELECT SUM(sfs.paid_amount) FROM finance.student_fee_schedules sfs WHERE sfs.branch_id = b.id), 0)::numeric(18,2) AS fee_collected,
                   COALESCE((SELECT SUM(GREATEST(sfs.net_amount - sfs.paid_amount, 0)) FROM finance.student_fee_schedules sfs WHERE sfs.branch_id = b.id AND sfs.status IN ('BILLED', 'PARTIALLY_PAID', 'UNBILLED')), 0)::numeric(18,2) AS fee_due,
                   COALESCE((SELECT AVG(pr.gpa) FROM exams.published_results pr JOIN exams.exam_terms et ON et.id = pr.exam_term_id WHERE et.branch_id = b.id), 0)::numeric(6,2) AS avg_gpa,
                   COALESCE((SELECT SUM(jl.credit - jl.debit) FROM finance.journal_lines jl JOIN finance.accounts a ON a.id = jl.account_id WHERE jl.branch_id = b.id AND a.account_type = 'Income'), 0)::numeric(18,2) -
                   COALESCE((SELECT SUM(jl.debit - jl.credit) FROM finance.journal_lines jl JOIN finance.accounts a ON a.id = jl.account_id WHERE jl.branch_id = b.id AND a.account_type = 'Expense'), 0)::numeric(18,2) AS net_surplus
              FROM core.branches b
             WHERE b.institution_id = @instId
               {bFilter}
             ORDER BY b.branch_code ASC;
            """, conn);
        cmd.Parameters.AddWithValue("instId", currentUser.InstitutionId);
        if (allowedBranchIds is { Length: > 0 })
            cmd.Parameters.Add(new NpgsqlParameter("allowedBranches", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = allowedBranchIds });

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var active = r.GetInt32(4);
            var cap = r.GetInt32(5);
            var occ = cap > 0 ? Math.Round(active * 100m / cap, 1) : 0m;
            var present = r.GetInt32(6);
            var totalAtt = r.GetInt32(7);
            var attRate = totalAtt > 0 ? Math.Round(present * 100m / totalAtt, 1) : 0m;
            rows.Add(new BranchComparisonItemDto(
                r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3),
                active, cap, occ, attRate, r.GetDecimal(8), r.GetDecimal(9),
                r.GetDecimal(10), r.GetDecimal(11)));
        }

        return new BranchComparisonReportDto(rows);
    }
}
