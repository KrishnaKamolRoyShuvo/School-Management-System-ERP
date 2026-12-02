using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using Sms.Application.Accounting;
using Sms.Application.Common.Exceptions;
using Sms.Application.Common.Interfaces;
using Sms.Application.Security;
using Sms.Contracts.Accounting;
using Sms.Domain.Accounting;
using Sms.Domain.Common;
using Sms.Domain.Security;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Sms.Infrastructure.Vault;

namespace Sms.Infrastructure.Accounting;

public sealed class AccountingService(
    SmsDbContext dbContext,
    ICurrentUserContext currentUser,
    IBusinessClock clock,
    AesGcmFieldEncryptionService encryptionService) : IAccountingService
{
    public async Task<AccountingOverviewDto> GetOverviewAsync(Guid? branchId = null, CancellationToken ct = default)
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");

        if (!currentUser.HasPermission(PermissionCodes.FinanceLedgerPost) &&
            !currentUser.HasPermission(PermissionCodes.FinanceCashClose) &&
            !currentUser.HasPermission(PermissionCodes.FinanceApproveReversal) &&
            !currentUser.HasPermission(PermissionCodes.FinanceArchiveView))
        {
            throw new ForbiddenDomainException("PERMISSION_DENIED", $"Missing permission: {PermissionCodes.FinanceLedgerPost}");
        }

        if (branchId.HasValue && !currentUser.CanAccessBranch(branchId.Value))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var allowed = currentUser.AllowedBranchIds.ToArray();
        var jeAllowed = allowed.Length > 0 ? "AND je.branch_id = ANY(@allowed)" : string.Empty;
        var evAllowed = allowed.Length > 0 ? "AND ev.branch_id = ANY(@allowed)" : string.Empty;
        var ccAllowed = allowed.Length > 0 ? "AND branch_id = ANY(@allowed)" : string.Empty;
        var jlAllowed = allowed.Length > 0 ? "AND jl.branch_id = ANY(@allowed)" : string.Empty;

        var years = new List<FinancialYearDto>();
        await using (var cmd = new NpgsqlCommand("""
            SELECT id, code, start_date, end_date, status
              FROM finance.financial_years
             WHERE institution_id = @inst
             ORDER BY start_date DESC;
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                years.Add(new FinancialYearDto(r.GetGuid(0), r.GetString(1), r.GetFieldValue<DateOnly>(2), r.GetFieldValue<DateOnly>(3), r.GetString(4)));
        }

        var accounts = new List<AccountDto>();
        await using (var cmd = new NpgsqlCommand("""
            SELECT id, code, name_en, name_bn, account_type
              FROM finance.accounts
             WHERE institution_id = @inst AND is_active = TRUE
             ORDER BY code ASC;
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                accounts.Add(new AccountDto(r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4)));
        }

        var journals = new List<JournalEntryListItemDto>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT je.id, je.branch_id, je.reference_code || '-' || LPAD(je.reference_serial::text, 6, '0'),
                   je.business_date, je.source_type,
                   COALESCE((SELECT SUM(jl.debit) FROM finance.journal_lines jl WHERE jl.journal_entry_id = je.id), 0),
                   je.reversal_of_entry_id, je.posted_at
              FROM finance.journal_entries je
             WHERE je.institution_id = @inst
               AND (CAST(@branch AS uuid) IS NULL OR je.branch_id = CAST(@branch AS uuid))
               {jeAllowed}
             ORDER BY je.posted_at DESC
             LIMIT 50;
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.Add(new NpgsqlParameter("branch", NpgsqlDbType.Uuid) { Value = (object?)branchId ?? DBNull.Value });
            if (allowed.Length > 0)
                cmd.Parameters.Add(new NpgsqlParameter("allowed", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = allowed });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                journals.Add(new JournalEntryListItemDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetFieldValue<DateOnly>(3),
                    r.GetString(4), r.GetDecimal(5), r.IsDBNull(6) ? null : r.GetGuid(6), r.GetFieldValue<DateTimeOffset>(7)));
            }
        }

        var vouchers = new List<ExpenseVoucherListItemDto>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT ev.id, ev.branch_id, ev.expense_account_id, ea.code, ev.payment_account_id, pa.code,
                   ev.amount_bdt, ev.description, ev.business_date, ev.status, ev.requested_by_user_id, ev.posted_journal_entry_id
              FROM finance.expense_vouchers ev
              JOIN finance.accounts ea ON ea.id = ev.expense_account_id
              JOIN finance.accounts pa ON pa.id = ev.payment_account_id
             WHERE ev.institution_id = @inst
               AND (CAST(@branch AS uuid) IS NULL OR ev.branch_id = CAST(@branch AS uuid))
               {evAllowed}
             ORDER BY ev.created_at DESC
             LIMIT 50;
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.Add(new NpgsqlParameter("branch", NpgsqlDbType.Uuid) { Value = (object?)branchId ?? DBNull.Value });
            if (allowed.Length > 0)
                cmd.Parameters.Add(new NpgsqlParameter("allowed", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = allowed });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                vouchers.Add(new ExpenseVoucherListItemDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetString(3), r.GetGuid(4), r.GetString(5),
                    r.GetDecimal(6), r.GetString(7), r.GetFieldValue<DateOnly>(8), r.GetString(9),
                    r.GetGuid(10), r.IsDBNull(11) ? null : r.GetGuid(11)));
            }
        }

        var closes = new List<CashCloseDto>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT id, branch_id, business_date, expected_cash_bdt, counted_cash_bdt, variance_bdt, status
              FROM finance.cash_closes
             WHERE institution_id = @inst
               AND (CAST(@branch AS uuid) IS NULL OR branch_id = CAST(@branch AS uuid))
               {ccAllowed}
             ORDER BY business_date DESC
             LIMIT 30;
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.Add(new NpgsqlParameter("branch", NpgsqlDbType.Uuid) { Value = (object?)branchId ?? DBNull.Value });
            if (allowed.Length > 0)
                cmd.Parameters.Add(new NpgsqlParameter("allowed", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = allowed });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                closes.Add(new CashCloseDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetFieldValue<DateOnly>(2),
                    r.GetDecimal(3), r.GetDecimal(4), r.GetDecimal(5), r.GetString(6), 0));
            }
        }

        var tb = new List<TrialBalanceLineDto>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT a.code, a.name_en, a.account_type,
                   COALESCE(SUM(jl.debit), 0), COALESCE(SUM(jl.credit), 0)
              FROM finance.accounts a
              LEFT JOIN finance.journal_lines jl
                     ON jl.account_id = a.id
                    AND (CAST(@branch AS uuid) IS NULL OR jl.branch_id = CAST(@branch AS uuid))
                    {jlAllowed}
             WHERE a.institution_id = @inst
             GROUP BY a.code, a.name_en, a.account_type
            HAVING COALESCE(SUM(jl.debit), 0) > 0 OR COALESCE(SUM(jl.credit), 0) > 0
             ORDER BY a.code ASC;
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.Add(new NpgsqlParameter("branch", NpgsqlDbType.Uuid) { Value = (object?)branchId ?? DBNull.Value });
            if (allowed.Length > 0)
                cmd.Parameters.Add(new NpgsqlParameter("allowed", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = allowed });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                tb.Add(new TrialBalanceLineDto(r.GetString(0), r.GetString(1), r.GetString(2), r.GetDecimal(3), r.GetDecimal(4)));
        }

        return new AccountingOverviewDto(years, accounts, journals, vouchers, closes, tb);
    }

    public async Task<FinancialYearDto> CreateFinancialYearAsync(CreateFinancialYearRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.FinanceLedgerPost);
        if (request.EndDate <= request.StartDate)
            throw new DomainRuleException("INVALID_FINANCIAL_YEAR", "EndDate must be after StartDate.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var id = Guid.CreateVersion7();
        var code = request.Code.Trim().ToUpperInvariant();
        try
        {
            await using var cmd = new NpgsqlCommand("""
                INSERT INTO finance.financial_years (id, institution_id, code, start_date, end_date, status)
                VALUES (@id, @inst, @code, @st, @ed, 'Open');
                """, conn);
            cmd.Parameters.AddWithValue("id", id);
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.AddWithValue("code", code);
            cmd.Parameters.AddWithValue("st", request.StartDate);
            cmd.Parameters.AddWithValue("ed", request.EndDate);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            throw new ConflictDomainException("FINANCIAL_YEAR_EXISTS", $"Financial year '{code}' already exists.");
        }

        return new FinancialYearDto(id, code, request.StartDate, request.EndDate, "Open");
    }

    public async Task<FinancialYearDto> CloseFinancialYearAsync(Guid financialYearId, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.FinanceLedgerPost);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand("""
            UPDATE finance.financial_years
               SET status = 'Closed',
                   closed_by_user_id = @actor,
                   closed_at = NOW()
             WHERE id = @id AND institution_id = @inst AND status = 'Open'
            RETURNING code, start_date, end_date, status;
            """, conn);
        cmd.Parameters.AddWithValue("actor", currentUser.UserId);
        cmd.Parameters.AddWithValue("id", financialYearId);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct))
            throw new ConflictDomainException("FINANCIAL_YEAR_NOT_OPEN", "Financial year not found or already closed.");

        return new FinancialYearDto(
            financialYearId, r.GetString(0), r.GetFieldValue<DateOnly>(1), r.GetFieldValue<DateOnly>(2), r.GetString(3));
    }

    public async Task<AccountDto> CreateAccountAsync(CreateAccountRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.FinanceLedgerPost);
        if (request.AccountType is not ("Asset" or "Liability" or "Equity" or "Income" or "Expense"))
            throw new DomainRuleException("INVALID_ACCOUNT_TYPE", "AccountType must be Asset, Liability, Equity, Income, or Expense.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var id = Guid.CreateVersion7();
        var code = request.Code.Trim().ToUpperInvariant();
        await using var cmd = new NpgsqlCommand("""
            INSERT INTO finance.accounts (id, institution_id, code, name_en, name_bn, account_type, is_active)
            VALUES (@id, @inst, @code, @en, @bn, @type, TRUE)
            ON CONFLICT (institution_id, code) DO UPDATE SET
                name_en = EXCLUDED.name_en,
                name_bn = EXCLUDED.name_bn
            RETURNING id;
            """, conn);
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        cmd.Parameters.AddWithValue("code", code);
        cmd.Parameters.AddWithValue("en", request.NameEn.Trim());
        cmd.Parameters.AddWithValue("bn", request.NameBn.Trim());
        cmd.Parameters.AddWithValue("type", request.AccountType);
        var savedId = (Guid)(await cmd.ExecuteScalarAsync(ct))!;

        return new AccountDto(savedId, code, request.NameEn.Trim(), request.NameBn.Trim(), request.AccountType);
    }

    public async Task<JournalEntryDto> PostJournalEntryAsync(PostJournalEntryRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.FinanceLedgerPost);
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        var dto = await PostJournalEntryInTxAsync(
            conn, tx, currentUser.InstitutionId, request.BranchId, request.WingId,
            request.SourceType.Trim().ToUpperInvariant(), request.SourceId,
            request.BusinessDate ?? clock.GetBusinessDate(), request.IsSimulated,
            reversalOfEntryId: null,
            request.Lines.Select(l => new JournalLineDraft(l.AccountId, l.Debit, l.Credit)).ToList(),
            ct);

        await tx.CommitAsync(ct);
        return dto;
    }

    public async Task<CashCloseDto> CloseCashDayAsync(CloseCashDayRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.FinanceCashClose);
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        await using (var lockCmd = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended('cashclose_' || @b::text || '_' || @dt::text, 901));", conn, tx))
        {
            lockCmd.Parameters.AddWithValue("b", request.BranchId);
            lockCmd.Parameters.AddWithValue("dt", request.BusinessDate);
            await lockCmd.ExecuteNonQueryAsync(ct);
        }

        decimal expectedCash;
        await using (var expCmd = new NpgsqlCommand("""
            SELECT COALESCE(SUM(l.debit - l.credit), 0.00)
              FROM finance.journal_lines l
              JOIN finance.journal_entries e ON e.id = l.journal_entry_id
              JOIN finance.accounts a ON a.id = l.account_id
             WHERE e.institution_id = @inst
               AND e.branch_id = @branch
               AND e.business_date = @dt
               AND a.code = '1010';
            """, conn, tx))
        {
            expCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            expCmd.Parameters.AddWithValue("branch", request.BranchId);
            expCmd.Parameters.AddWithValue("dt", request.BusinessDate);
            expectedCash = (decimal)(await expCmd.ExecuteScalarAsync(ct))!;
        }

        var eval = CashClosePolicyEvaluator.Evaluate(expectedCash, request.CountedCashBdt);
        var closeId = Guid.CreateVersion7();

        try
        {
            await using var insCmd = new NpgsqlCommand("""
                INSERT INTO finance.cash_closes (
                    id, institution_id, branch_id, business_date, expected_cash_bdt,
                    counted_cash_bdt, variance_bdt, status, notes, closed_by_user_id
                ) VALUES (
                    @id, @inst, @branch, @dt, @exp, @cnt, @var, @st, @notes, @actor
                );
                """, conn, tx);
            insCmd.Parameters.AddWithValue("id", closeId);
            insCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            insCmd.Parameters.AddWithValue("branch", request.BranchId);
            insCmd.Parameters.AddWithValue("dt", request.BusinessDate);
            insCmd.Parameters.AddWithValue("exp", expectedCash);
            insCmd.Parameters.AddWithValue("cnt", request.CountedCashBdt);
            insCmd.Parameters.AddWithValue("var", eval.VarianceBdt);
            insCmd.Parameters.AddWithValue("st", eval.Status);
            insCmd.Parameters.Add(new NpgsqlParameter("notes", NpgsqlDbType.Text) { Value = (object?)request.Notes?.Trim() ?? DBNull.Value });
            insCmd.Parameters.AddWithValue("actor", currentUser.UserId);
            await insCmd.ExecuteNonQueryAsync(ct);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            throw new ConflictDomainException("CASH_DAY_ALREADY_CLOSED", $"Cash close already completed for {request.BusinessDate:yyyy-MM-dd}.");
        }

        if (eval.HasMismatch)
        {
            var payload = $$"""{"branchId":"{{request.BranchId}}","businessDate":"{{request.BusinessDate:yyyy-MM-dd}}","expected":{{expectedCash}},"counted":{{request.CountedCashBdt}},"variance":{{eval.VarianceBdt}}}""";

            await using var alertCmd = new NpgsqlCommand("""
                INSERT INTO core.job_records (id, institution_id, branch_id, job_type, payload_json, status, attempt_count, max_attempts, next_run_at)
                VALUES
                    (@j1, @inst, @branch, 'ALERT_BRANCH_ADMIN_CASH_MISMATCH', @payload::jsonb, 'Pending', 0, 5, NOW()),
                    (@j2, @inst, @branch, 'ALERT_OWNER_CASH_MISMATCH_6H', @payload::jsonb, 'Pending', 0, 5, NOW() + INTERVAL '6 hours');
                """, conn, tx);
            alertCmd.Parameters.AddWithValue("j1", Guid.CreateVersion7());
            alertCmd.Parameters.AddWithValue("j2", Guid.CreateVersion7());
            alertCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            alertCmd.Parameters.AddWithValue("branch", request.BranchId);
            alertCmd.Parameters.AddWithValue("payload", payload);
            await alertCmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);

        var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vault.AppendAsync(conn, new VaultAuditEntryInput(
            currentUser.InstitutionId, request.BranchId, currentUser.UserId, "CASH_DAY_CLOSED",
            "CashClose", closeId.ToString(), currentUser.ClientIp,
            $$"""{"date":"{{request.BusinessDate:yyyy-MM-dd}}","status":"{{eval.Status}}","variance":{{eval.VarianceBdt}}}"""), ct);

        return new CashCloseDto(closeId, request.BranchId, request.BusinessDate, expectedCash,
            request.CountedCashBdt, eval.VarianceBdt, eval.Status, eval.AlertJobsToEnqueue);
    }

    public async Task<DeletionRequestDto> RequestJournalDeletionAsync(RequestJournalDeletionRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.FinanceLedgerPost);
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length < 5)
            throw new DomainRuleException("DELETION_REASON_REQUIRED", "Deletion/reversal reason must be at least 5 characters.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        Guid branchId;
        await using (var jeCmd = new NpgsqlCommand("""
            SELECT branch_id
              FROM finance.journal_entries
             WHERE id = @jeid AND institution_id = @inst;
            """, conn))
        {
            jeCmd.Parameters.AddWithValue("jeid", request.JournalEntryId);
            jeCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            var obj = await jeCmd.ExecuteScalarAsync(ct);
            if (obj is not Guid bid)
                throw new DomainRuleException("JOURNAL_ENTRY_NOT_FOUND", "Journal entry not found.", 404);
            branchId = bid;
        }

        if (!currentUser.CanAccessBranch(branchId))
            throw new DomainRuleException("NOT_FOUND", "Journal entry not found.", 404);

        var reqId = Guid.CreateVersion7();
        try
        {
            await using var insCmd = new NpgsqlCommand("""
                INSERT INTO finance.deletion_requests (
                    id, institution_id, branch_id, journal_entry_id, reason, requested_by_user_id, status
                ) VALUES (
                    @id, @inst, @branch, @jeid, @reason, @actor, 'PendingFirstApproval'
                );
                """, conn);
            insCmd.Parameters.AddWithValue("id", reqId);
            insCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            insCmd.Parameters.AddWithValue("branch", branchId);
            insCmd.Parameters.AddWithValue("jeid", request.JournalEntryId);
            insCmd.Parameters.AddWithValue("reason", request.Reason.Trim());
            insCmd.Parameters.AddWithValue("actor", currentUser.UserId);
            await insCmd.ExecuteNonQueryAsync(ct);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            throw new ConflictDomainException("DELETION_REQUEST_EXISTS", "A deletion request already exists for this journal entry.");
        }

        return new DeletionRequestDto(reqId, request.JournalEntryId, "PendingFirstApproval", null);
    }

    public async Task<DeletionRequestDto> ApproveJournalDeletionAsync(Guid requestId, ApproveJournalDeletionRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.FinanceApproveReversal);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        Guid branchId, journalEntryId, requestedBy;
        Guid? firstApprover;
        string status, reason;

        await using (var selCmd = new NpgsqlCommand("""
            SELECT branch_id, journal_entry_id, reason, requested_by_user_id, first_approver_user_id, status
              FROM finance.deletion_requests
             WHERE id = @id AND institution_id = @inst
             FOR UPDATE;
            """, conn, tx))
        {
            selCmd.Parameters.AddWithValue("id", requestId);
            selCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await selCmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new DomainRuleException("DELETION_REQUEST_NOT_FOUND", "Deletion request not found.", 404);

            branchId = r.GetGuid(0);
            journalEntryId = r.GetGuid(1);
            reason = r.GetString(2);
            requestedBy = r.GetGuid(3);
            firstApprover = r.IsDBNull(4) ? null : r.GetGuid(4);
            status = r.GetString(5);
        }

        if (!currentUser.CanAccessBranch(branchId))
            throw new DomainRuleException("NOT_FOUND", "Deletion request not found.", 404);

        if (!request.Approve)
        {
            await using var rejCmd = new NpgsqlCommand(
                "UPDATE finance.deletion_requests SET status = 'Rejected' WHERE id = @id;", conn, tx);
            rejCmd.Parameters.AddWithValue("id", requestId);
            await rejCmd.ExecuteNonQueryAsync(ct);
            await tx.CommitAsync(ct);
            return new DeletionRequestDto(requestId, journalEntryId, "Rejected", null);
        }

        var guard = TwoApproverDeletionGuard.ValidateApprovalStep(status, requestedBy, firstApprover, currentUser.UserId);
        if (!guard.IsAllowed)
            throw new ConflictDomainException(guard.ErrorCode!, guard.ErrorMessage!);

        if (status == "PendingFirstApproval")
        {
            await using var upd1 = new NpgsqlCommand("""
                UPDATE finance.deletion_requests
                   SET first_approver_user_id = @actor,
                       first_approved_at = NOW(),
                       status = 'PendingSecondApproval'
                 WHERE id = @id;
                """, conn, tx);
            upd1.Parameters.AddWithValue("actor", currentUser.UserId);
            upd1.Parameters.AddWithValue("id", requestId);
            await upd1.ExecuteNonQueryAsync(ct);
            await tx.CommitAsync(ct);
            return new DeletionRequestDto(requestId, journalEntryId, "PendingSecondApproval", null);
        }

        // PendingSecondApproval -> Execute Reversal JournalEntry + Immutable Deletion Archive
        Guid? origWingId;
        DateOnly origBusinessDate;
        bool origSimulated;
        string origRef;
        await using (var jeCmd = new NpgsqlCommand("""
            SELECT wing_id, business_date, is_simulated, reference_code || '-' || LPAD(reference_serial::text, 6, '0')
              FROM finance.journal_entries
             WHERE id = @jeid;
            """, conn, tx))
        {
            jeCmd.Parameters.AddWithValue("jeid", journalEntryId);
            await using var r = await jeCmd.ExecuteReaderAsync(ct);
            await r.ReadAsync(ct);
            origWingId = r.IsDBNull(0) ? null : r.GetGuid(0);
            origBusinessDate = r.GetFieldValue<DateOnly>(1);
            origSimulated = r.GetBoolean(2);
            origRef = r.GetString(3);
        }

        var reversedLines = new List<JournalLineDraft>();
        await using (var linesCmd = new NpgsqlCommand("""
            SELECT account_id, debit, credit
              FROM finance.journal_lines
             WHERE journal_entry_id = @jeid;
            """, conn, tx))
        {
            linesCmd.Parameters.AddWithValue("jeid", journalEntryId);
            await using var r = await linesCmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                // Swap debit and credit for exact contra reversal
                reversedLines.Add(new JournalLineDraft(r.GetGuid(0), r.GetDecimal(2), r.GetDecimal(1)));
            }
        }

        var reversalEntry = await PostJournalEntryInTxAsync(
            conn, tx, currentUser.InstitutionId, branchId, origWingId,
            "REVERSAL", journalEntryId, origBusinessDate, origSimulated,
            reversalOfEntryId: journalEntryId, reversedLines, ct);

        var snapshotJson = JsonSerializer.Serialize(new
        {
            OriginalEntryId = journalEntryId,
            OriginalReference = origRef,
            ReversalEntryId = reversalEntry.EntryId,
            ReversalReference = reversalEntry.ReferenceNumber,
            Reason = reason,
            RequestedBy = requestedBy,
            FirstApprover = firstApprover!.Value,
            SecondApprover = currentUser.UserId,
            Note = request.Note
        });

        await using (var archCmd = new NpgsqlCommand("""
            INSERT INTO finance.deletion_archive (
                id, institution_id, branch_id, original_journal_entry_id, reversal_journal_entry_id,
                reason, requested_by_user_id, first_approver_user_id, second_approver_user_id, snapshot_json
            ) VALUES (
                @id, @inst, @branch, @orig, @rev, @reason, @reqBy, @app1, @app2, @snap::jsonb
            );
            UPDATE finance.deletion_requests
               SET second_approver_user_id = @app2,
                   second_approved_at = NOW(),
                   reversal_journal_entry_id = @rev,
                   status = 'Executed'
             WHERE id = @reqId;
            """, conn, tx))
        {
            archCmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
            archCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            archCmd.Parameters.AddWithValue("branch", branchId);
            archCmd.Parameters.AddWithValue("orig", journalEntryId);
            archCmd.Parameters.AddWithValue("rev", reversalEntry.EntryId);
            archCmd.Parameters.AddWithValue("reason", reason);
            archCmd.Parameters.AddWithValue("reqBy", requestedBy);
            archCmd.Parameters.AddWithValue("app1", firstApprover.Value);
            archCmd.Parameters.AddWithValue("app2", currentUser.UserId);
            archCmd.Parameters.AddWithValue("snap", snapshotJson);
            archCmd.Parameters.AddWithValue("reqId", requestId);
            await archCmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);

        var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vault.AppendAsync(conn, new VaultAuditEntryInput(
            currentUser.InstitutionId, branchId, currentUser.UserId, "JOURNAL_REVERSAL_EXECUTED",
            "JournalEntry", journalEntryId.ToString(), currentUser.ClientIp,
            $$"""{"reversalEntryId":"{{reversalEntry.EntryId}}","reason":"{{reason}}"}"""), ct);

        return new DeletionRequestDto(requestId, journalEntryId, "Executed", reversalEntry.EntryId);
    }

    public async Task<IReadOnlyList<DeletionArchiveEntryDto>> ListDeletionArchiveAsync(Guid? branchId, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.FinanceArchiveView);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand("""
            SELECT id, original_journal_entry_id, reversal_journal_entry_id, reason, archived_at, snapshot_json::text
              FROM finance.deletion_archive
             WHERE institution_id = @inst
               AND (CAST(@branch AS UUID) IS NULL OR branch_id = CAST(@branch AS UUID))
             ORDER BY archived_at DESC;
            """, conn);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        cmd.Parameters.Add(new NpgsqlParameter("branch", NpgsqlDbType.Uuid) { Value = (object?)branchId ?? DBNull.Value });

        var list = new List<DeletionArchiveEntryDto>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new DeletionArchiveEntryDto(
                r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetString(3),
                r.GetFieldValue<DateTimeOffset>(4), r.GetString(5)));
        }

        return list;
    }

    public async Task<ExpenseVoucherDto> CreateExpenseVoucherAsync(CreateExpenseVoucherRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.FinanceLedgerPost);
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);
        if (request.AmountBdt <= 0m)
            throw new DomainRuleException("INVALID_EXPENSE_AMOUNT", "Expense amount must be positive.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var id = Guid.CreateVersion7();
        await using var cmd = new NpgsqlCommand("""
            INSERT INTO finance.expense_vouchers (
                id, institution_id, branch_id, expense_account_id, payment_account_id,
                amount_bdt, description, business_date, status, requested_by_user_id
            ) VALUES (
                @id, @inst, @branch, @expAcc, @payAcc, @amt, @desc, @dt, 'Pending', @actor
            );
            """, conn);
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        cmd.Parameters.AddWithValue("branch", request.BranchId);
        cmd.Parameters.AddWithValue("expAcc", request.ExpenseAccountId);
        cmd.Parameters.AddWithValue("payAcc", request.PaymentAccountId);
        cmd.Parameters.AddWithValue("amt", request.AmountBdt);
        cmd.Parameters.AddWithValue("desc", request.Description.Trim());
        cmd.Parameters.AddWithValue("dt", request.BusinessDate ?? clock.GetBusinessDate());
        cmd.Parameters.AddWithValue("actor", currentUser.UserId);
        await cmd.ExecuteNonQueryAsync(ct);

        return new ExpenseVoucherDto(id, request.BranchId, request.AmountBdt, "Pending", null);
    }

    public async Task<ExpenseVoucherDto> ApproveExpenseVoucherAsync(Guid voucherId, bool approve, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.FinanceApproveReversal);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        Guid branchId, expAcc, payAcc, requestedBy;
        decimal amount;
        DateOnly bDate;
        string status;

        await using (var selCmd = new NpgsqlCommand("""
            SELECT branch_id, expense_account_id, payment_account_id, amount_bdt, business_date, status, requested_by_user_id
              FROM finance.expense_vouchers
             WHERE id = @id AND institution_id = @inst
             FOR UPDATE;
            """, conn, tx))
        {
            selCmd.Parameters.AddWithValue("id", voucherId);
            selCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await selCmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new DomainRuleException("VOUCHER_NOT_FOUND", "Expense voucher not found.", 404);
            branchId = r.GetGuid(0);
            expAcc = r.GetGuid(1);
            payAcc = r.GetGuid(2);
            amount = r.GetDecimal(3);
            bDate = r.GetFieldValue<DateOnly>(4);
            status = r.GetString(5);
            requestedBy = r.GetGuid(6);
        }

        if (!currentUser.CanAccessBranch(branchId))
            throw new DomainRuleException("NOT_FOUND", "Expense voucher not found.", 404);
        if (status != "Pending")
            throw new ConflictDomainException("VOUCHER_ALREADY_PROCESSED", $"Expense voucher is already '{status}'.");
        if (requestedBy == currentUser.UserId)
            throw new ConflictDomainException("SELF_APPROVAL_FORBIDDEN", "Requester cannot approve their own expense voucher.");

        if (!approve)
        {
            await using var rejCmd = new NpgsqlCommand(
                "UPDATE finance.expense_vouchers SET status = 'Rejected', approved_by_user_id = @actor, approved_at = NOW() WHERE id = @id;", conn, tx);
            rejCmd.Parameters.AddWithValue("actor", currentUser.UserId);
            rejCmd.Parameters.AddWithValue("id", voucherId);
            await rejCmd.ExecuteNonQueryAsync(ct);
            await tx.CommitAsync(ct);
            return new ExpenseVoucherDto(voucherId, branchId, amount, "Rejected", null);
        }

        var je = await PostJournalEntryInTxAsync(
            conn, tx, currentUser.InstitutionId, branchId, null,
            "EXPENSE", voucherId, bDate, false, null,
            [new JournalLineDraft(expAcc, amount, 0m), new JournalLineDraft(payAcc, 0m, amount)],
            ct);

        await using (var updCmd = new NpgsqlCommand("""
            UPDATE finance.expense_vouchers
               SET status = 'Approved',
                   approved_by_user_id = @actor,
                   posted_journal_entry_id = @jeid,
                   approved_at = NOW()
             WHERE id = @id;
            """, conn, tx))
        {
            updCmd.Parameters.AddWithValue("actor", currentUser.UserId);
            updCmd.Parameters.AddWithValue("jeid", je.EntryId);
            updCmd.Parameters.AddWithValue("id", voucherId);
            await updCmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
        return new ExpenseVoucherDto(voucherId, branchId, amount, "Approved", je.EntryId);
    }

    public async Task<IReadOnlyList<TrialBalanceLineDto>> GetTrialBalanceAsync(Guid branchId, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.FinanceLedgerPost);
        if (!currentUser.CanAccessBranch(branchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand("""
            SELECT a.code, a.name_en, a.account_type, COALESCE(SUM(l.debit), 0.00), COALESCE(SUM(l.credit), 0.00)
              FROM finance.accounts a
              LEFT JOIN finance.journal_lines l ON l.account_id = a.id AND l.branch_id = @branch
             WHERE a.institution_id = @inst
             GROUP BY a.code, a.name_en, a.account_type
             ORDER BY a.code ASC;
            """, conn);
        cmd.Parameters.AddWithValue("branch", branchId);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);

        var lines = new List<TrialBalanceLineDto>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            lines.Add(new TrialBalanceLineDto(
                r.GetString(0), r.GetString(1), r.GetString(2), r.GetDecimal(3), r.GetDecimal(4)));
        }

        return lines;
    }

    private async Task<JournalEntryDto> PostJournalEntryInTxAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        Guid institutionId,
        Guid branchId,
        Guid? wingId,
        string sourceType,
        Guid sourceId,
        DateOnly businessDate,
        bool isSimulated,
        Guid? reversalOfEntryId,
        IReadOnlyList<JournalLineDraft> lines,
        CancellationToken ct)
    {
        var balance = JournalBalanceValidator.Validate(lines);
        if (!balance.IsValid)
            throw new DomainRuleException(balance.ErrorCode!, balance.ErrorMessage!);

        // 1. Financial year closed check
        await using (var fyCmd = new NpgsqlCommand("""
            SELECT status
              FROM finance.financial_years
             WHERE institution_id = @inst AND @dt BETWEEN start_date AND end_date
             LIMIT 1;
            """, conn, tx))
        {
            fyCmd.Parameters.AddWithValue("inst", institutionId);
            fyCmd.Parameters.AddWithValue("dt", businessDate);
            if (await fyCmd.ExecuteScalarAsync(ct) is string fyStatus && fyStatus == "Closed")
                throw new ConflictDomainException("FINANCIAL_YEAR_CLOSED", $"Financial year covering {businessDate:yyyy-MM-dd} is closed.");
        }

        // 2. Strict yesterday-closed hard gate for Cash (1010) transactions (excluding Opening Balance & Reversals)
        var accountIds = lines.Select(l => l.AccountId).Distinct().ToArray();
        var touchesCash = false;
        await using (var cashChk = new NpgsqlCommand("""
            SELECT 1
              FROM finance.accounts
             WHERE institution_id = @inst
               AND id = ANY(@ids)
               AND code = '1010'
             LIMIT 1;
            """, conn, tx))
        {
            cashChk.Parameters.AddWithValue("inst", institutionId);
            cashChk.Parameters.AddWithValue("ids", accountIds);
            touchesCash = await cashChk.ExecuteScalarAsync(ct) is not null;
        }

        if (touchesCash && sourceType is not ("OPENING_BALANCE" or "REVERSAL"))
        {
            await using var yestCmd = new NpgsqlCommand("""
                SELECT e.business_date
                  FROM finance.journal_entries e
                  JOIN finance.journal_lines l ON l.journal_entry_id = e.id
                  JOIN finance.accounts a ON a.id = l.account_id
                 WHERE e.institution_id = @inst
                   AND e.branch_id = @branch
                   AND e.business_date < @dt
                   AND a.code = '1010'
                   AND NOT EXISTS (
                       SELECT 1 FROM finance.cash_closes cc
                        WHERE cc.branch_id = e.branch_id
                          AND cc.business_date = e.business_date
                   )
                 ORDER BY e.business_date ASC
                 LIMIT 1;
                """, conn, tx);
            yestCmd.Parameters.AddWithValue("inst", institutionId);
            yestCmd.Parameters.AddWithValue("branch", branchId);
            yestCmd.Parameters.AddWithValue("dt", businessDate);
            var unclosedDate = await yestCmd.ExecuteScalarAsync(ct);
            if (unclosedDate is DateOnly d)
            {
                throw new ConflictDomainException(
                    "YESTERDAY_CASH_NOT_CLOSED",
                    $"Cash register for {d:yyyy-MM-dd} must be closed before posting new cash transactions on {businessDate:yyyy-MM-dd}.");
            }
        }

        // 3. Allocate gapless NumberCounter + NumberHold
        string branchCode;
        await using (var bCmd = new NpgsqlCommand(
            "SELECT branch_code FROM core.branches WHERE id = @bid AND institution_id = @inst;", conn, tx))
        {
            bCmd.Parameters.AddWithValue("bid", branchId);
            bCmd.Parameters.AddWithValue("inst", institutionId);
            branchCode = (string)(await bCmd.ExecuteScalarAsync(ct))!;
        }

        await using (var lockCmd = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended('num_' || @bc, 902));", conn, tx))
        {
            lockCmd.Parameters.AddWithValue("bc", branchCode);
            await lockCmd.ExecuteNonQueryAsync(ct);
        }

        long serial;
        await using (var cntCmd = new NpgsqlCommand("""
            INSERT INTO finance.number_counters (branch_code, last_serial, updated_at)
            VALUES (@bc, 1, NOW())
            ON CONFLICT (branch_code) DO UPDATE SET
                last_serial = finance.number_counters.last_serial + 1,
                updated_at = NOW()
            RETURNING last_serial;
            """, conn, tx))
        {
            cntCmd.Parameters.AddWithValue("bc", branchCode);
            serial = (long)(await cntCmd.ExecuteScalarAsync(ct))!;
        }

        var holdId = Guid.CreateVersion7();
        await using (var holdCmd = new NpgsqlCommand("""
            INSERT INTO finance.number_holds (id, number_code, number_serial, purpose, status, actor_user_id)
            VALUES (@id, @bc, @ser, @purp, 'HELD', @actor);
            """, conn, tx))
        {
            holdCmd.Parameters.AddWithValue("id", holdId);
            holdCmd.Parameters.AddWithValue("bc", branchCode);
            holdCmd.Parameters.AddWithValue("ser", serial);
            holdCmd.Parameters.AddWithValue("purp", sourceType);
            holdCmd.Parameters.AddWithValue("actor", currentUser.UserId);
            await holdCmd.ExecuteNonQueryAsync(ct);
        }

        // 4. Insert JournalEntry + JournalLines (verified by DEFERRABLE INITIALLY DEFERRED INV-01 trigger!)
        var entryId = Guid.CreateVersion7();
        await using (var jeCmd = new NpgsqlCommand("""
            INSERT INTO finance.journal_entries (
                id, institution_id, branch_id, wing_id, reference_code, reference_serial,
                source_type, source_id, business_date, status, is_simulated, reversal_of_entry_id, posted_by
            ) VALUES (
                @id, @inst, @branch, @wing, @rc, @rs, @stype, @sid, @dt, 'POSTED', @sim, @rev, @actor
            );
            """, conn, tx))
        {
            jeCmd.Parameters.AddWithValue("id", entryId);
            jeCmd.Parameters.AddWithValue("inst", institutionId);
            jeCmd.Parameters.AddWithValue("branch", branchId);
            jeCmd.Parameters.Add(new NpgsqlParameter("wing", NpgsqlDbType.Uuid) { Value = (object?)wingId ?? DBNull.Value });
            jeCmd.Parameters.AddWithValue("rc", branchCode);
            jeCmd.Parameters.AddWithValue("rs", serial);
            jeCmd.Parameters.AddWithValue("stype", sourceType);
            jeCmd.Parameters.AddWithValue("sid", sourceId);
            jeCmd.Parameters.AddWithValue("dt", businessDate);
            jeCmd.Parameters.AddWithValue("sim", isSimulated);
            jeCmd.Parameters.Add(new NpgsqlParameter("rev", NpgsqlDbType.Uuid) { Value = (object?)reversalOfEntryId ?? DBNull.Value });
            jeCmd.Parameters.AddWithValue("actor", currentUser.UserId);
            await jeCmd.ExecuteNonQueryAsync(ct);
        }

        foreach (var line in lines)
        {
            await using var jlCmd = new NpgsqlCommand("""
                INSERT INTO finance.journal_lines (
                    id, journal_entry_id, institution_id, branch_id, wing_id, account_id, debit, credit
                ) VALUES (
                    @id, @jeid, @inst, @branch, @wing, @acc, @deb, @cred
                );
                """, conn, tx);
            jlCmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
            jlCmd.Parameters.AddWithValue("jeid", entryId);
            jlCmd.Parameters.AddWithValue("inst", institutionId);
            jlCmd.Parameters.AddWithValue("branch", branchId);
            jlCmd.Parameters.Add(new NpgsqlParameter("wing", NpgsqlDbType.Uuid) { Value = (object?)wingId ?? DBNull.Value });
            jlCmd.Parameters.AddWithValue("acc", line.AccountId);
            jlCmd.Parameters.AddWithValue("deb", line.Debit);
            jlCmd.Parameters.AddWithValue("cred", line.Credit);
            await jlCmd.ExecuteNonQueryAsync(ct);
        }

        await using (var useHold = new NpgsqlCommand(
            "UPDATE finance.number_holds SET status = 'USED', resolved_at = NOW() WHERE id = @hid;", conn, tx))
        {
            useHold.Parameters.AddWithValue("hid", holdId);
            await useHold.ExecuteNonQueryAsync(ct);
        }

        return new JournalEntryDto(entryId, $"{branchCode}-{serial:D6}", businessDate, sourceType, balance.TotalAmount, reversalOfEntryId);
    }

    private void RequirePermission(string permissionCode)
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");
        if (!currentUser.HasPermission(permissionCode))
            throw new ForbiddenDomainException("PERMISSION_DENIED", $"Missing permission: {permissionCode}");
    }
}
