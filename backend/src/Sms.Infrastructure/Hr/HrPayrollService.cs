using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using Sms.Application.Common.Exceptions;
using Sms.Application.Common.Interfaces;
using Sms.Application.Hr;
using Sms.Application.Security;
using Sms.Contracts.Hr;
using Sms.Domain.Common;
using Sms.Domain.Hr;
using Sms.Domain.Security;
using Sms.Infrastructure.Documents;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Sms.Infrastructure.Vault;

namespace Sms.Infrastructure.Hr;

public sealed class HrPayrollService(
    SmsDbContext dbContext,
    ICurrentUserContext currentUser,
    IBusinessClock clock,
    IPasswordHasher passwordHasher,
    AesGcmFieldEncryptionService encryptionService,
    IDigitalPayoutProvider digitalPayoutProvider) : IHrPayrollService
{
    public async Task<HrOverviewDto> GetOverviewAsync(Guid? branchId = null, CancellationToken ct = default)
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");

        if (!currentUser.HasPermission(PermissionCodes.HrManage) &&
            !currentUser.HasPermission(PermissionCodes.PayrollManage) &&
            !currentUser.HasPermission(PermissionCodes.PayrollApproveBulk) &&
            !currentUser.HasPermission(PermissionCodes.FinanceLedgerPost) &&
            !currentUser.HasPermission(PermissionCodes.ReportsView))
        {
            throw new ForbiddenDomainException("PERMISSION_DENIED", $"Missing permission: {PermissionCodes.HrManage}");
        }

        if (branchId.HasValue && !currentUser.CanAccessBranch(branchId.Value))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var allowed = currentUser.AllowedBranchIds.ToArray();
        var ecAllowed = allowed.Length > 0 ? "AND ec.branch_id = ANY(@allowed)" : string.Empty;
        var lrAllowed = allowed.Length > 0 ? "AND lr.branch_id = ANY(@allowed)" : string.Empty;
        var incAllowed = allowed.Length > 0 ? "AND inc.branch_id = ANY(@allowed)" : string.Empty;
        var prAllowed = allowed.Length > 0 ? "AND branch_id = ANY(@allowed)" : string.Empty;
        var spAllowed = allowed.Length > 0 ? "AND sp.branch_id = ANY(@allowed)" : string.Empty;

        var contracts = new List<ContractListItemDto>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT ec.id, ec.branch_id, ec.employee_id, e.employee_code, p.name_en, ec.effective_from,
                   ec.basic_salary_bdt, ec.house_rent_bdt, ec.medical_allowance_bdt, ec.provident_fund_bdt,
                   ec.default_payout_method, ec.payout_channel, COALESCE(ec.payout_account_masked, ''), ec.status
              FROM hr.employment_contracts ec
              JOIN people.employees e ON e.id = ec.employee_id
              JOIN people.persons p ON p.id = e.person_id
             WHERE ec.institution_id = @inst
               AND (CAST(@branch AS uuid) IS NULL OR ec.branch_id = CAST(@branch AS uuid))
               {ecAllowed}
             ORDER BY ec.created_at DESC
             LIMIT 100;
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.Add(new NpgsqlParameter("branch", NpgsqlDbType.Uuid) { Value = (object?)branchId ?? DBNull.Value });
            if (allowed.Length > 0)
                cmd.Parameters.Add(new NpgsqlParameter("allowed", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = allowed });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                contracts.Add(new ContractListItemDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetString(3), r.GetString(4),
                    r.GetFieldValue<DateOnly>(5), r.GetDecimal(6), r.GetDecimal(7), r.GetDecimal(8), r.GetDecimal(9),
                    r.GetString(10), r.GetString(11), r.GetString(12), r.GetString(13)));
            }
        }

        var leaveTypes = new List<LeaveTypeDto>();
        await using (var cmd = new NpgsqlCommand("""
            SELECT id, code, name_en, name_bn, annual_quota_days, is_paid
              FROM hr.leave_types
             WHERE institution_id = @inst
             ORDER BY code ASC;
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                leaveTypes.Add(new LeaveTypeDto(r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetInt32(4), r.GetBoolean(5)));
        }

        var leaveRequests = new List<LeaveRequestListItemDto>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT lr.id, lr.branch_id, lr.employee_id, e.employee_code, p.name_en,
                   lr.leave_type_id, lt.name_en, lr.from_date, lr.to_date, lr.total_days, lr.reason, lr.status
              FROM hr.leave_requests lr
              JOIN people.employees e ON e.id = lr.employee_id
              JOIN people.persons p ON p.id = e.person_id
              JOIN hr.leave_types lt ON lt.id = lr.leave_type_id
             WHERE lr.institution_id = @inst
               AND (CAST(@branch AS uuid) IS NULL OR lr.branch_id = CAST(@branch AS uuid))
               {lrAllowed}
             ORDER BY lr.created_at DESC
             LIMIT 100;
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.Add(new NpgsqlParameter("branch", NpgsqlDbType.Uuid) { Value = (object?)branchId ?? DBNull.Value });
            if (allowed.Length > 0)
                cmd.Parameters.Add(new NpgsqlParameter("allowed", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = allowed });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                leaveRequests.Add(new LeaveRequestListItemDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetString(3), r.GetString(4),
                    r.GetGuid(5), r.GetString(6), r.GetFieldValue<DateOnly>(7), r.GetFieldValue<DateOnly>(8),
                    r.GetDecimal(9), r.GetString(10), r.GetString(11)));
            }
        }

        var incentives = new List<IncentiveListItemDto>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT inc.id, inc.branch_id, inc.employee_id, e.employee_code, p.name_en,
                   inc.incentive_type, inc.description, inc.amount_bdt, inc.status
              FROM hr.employee_incentives inc
              JOIN people.employees e ON e.id = inc.employee_id
              JOIN people.persons p ON p.id = e.person_id
             WHERE inc.institution_id = @inst
               AND (CAST(@branch AS uuid) IS NULL OR inc.branch_id = CAST(@branch AS uuid))
               {incAllowed}
             ORDER BY inc.created_at DESC
             LIMIT 100;
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.Add(new NpgsqlParameter("branch", NpgsqlDbType.Uuid) { Value = (object?)branchId ?? DBNull.Value });
            if (allowed.Length > 0)
                cmd.Parameters.Add(new NpgsqlParameter("allowed", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = allowed });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                incentives.Add(new IncentiveListItemDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetString(3), r.GetString(4),
                    r.GetString(5), r.GetString(6), r.GetDecimal(7), r.GetString(8)));
            }
        }

        var itemsByRun = new Dictionary<Guid, List<PayrollItemDto>>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT id, payroll_run_id, employee_id, worked_days, total_month_days,
                   fixed_salary_bdt, allowances_bdt, deductions_bdt, incentives_total_bdt,
                   net_payable_bdt, payout_method, status
              FROM hr.payroll_items
             WHERE institution_id = @inst
               AND (CAST(@branch AS uuid) IS NULL OR branch_id = CAST(@branch AS uuid))
               {prAllowed};
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.Add(new NpgsqlParameter("branch", NpgsqlDbType.Uuid) { Value = (object?)branchId ?? DBNull.Value });
            if (allowed.Length > 0)
                cmd.Parameters.Add(new NpgsqlParameter("allowed", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = allowed });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var runId = r.GetGuid(1);
                if (!itemsByRun.TryGetValue(runId, out var list))
                {
                    list = [];
                    itemsByRun[runId] = list;
                }
                list.Add(new PayrollItemDto(
                    r.GetGuid(0), r.GetGuid(2), r.GetInt32(3), r.GetInt32(4),
                    r.GetDecimal(5), r.GetDecimal(6), r.GetDecimal(7), r.GetDecimal(8),
                    r.GetDecimal(9), r.GetString(10), r.GetString(11)));
            }
        }

        var runs = new List<PayrollRunSummaryDto>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT id, branch_id, payroll_year, payroll_month, status, bulk_requested_by_user_id
              FROM hr.payroll_runs
             WHERE institution_id = @inst
               AND (CAST(@branch AS uuid) IS NULL OR branch_id = CAST(@branch AS uuid))
               {prAllowed}
             ORDER BY payroll_year DESC, payroll_month DESC, created_at DESC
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
                var runId = r.GetGuid(0);
                runs.Add(new PayrollRunSummaryDto(
                    runId, r.GetGuid(1), r.GetInt32(2), r.GetInt32(3), r.GetString(4),
                    r.IsDBNull(5) ? null : r.GetGuid(5),
                    itemsByRun.GetValueOrDefault(runId, [])));
            }
        }

        var salaryPayments = new List<SalaryPaymentListItemDto>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT sp.id, sp.payroll_item_id, sp.employee_id, e.employee_code, p.name_en,
                   sp.payment_method, sp.provider_code, sp.net_paid_bdt, sp.paid_at
              FROM hr.salary_payments sp
              JOIN people.employees e ON e.id = sp.employee_id
              JOIN people.persons p ON p.id = e.person_id
             WHERE sp.institution_id = @inst
               AND (CAST(@branch AS uuid) IS NULL OR sp.branch_id = CAST(@branch AS uuid))
               {spAllowed}
             ORDER BY sp.paid_at DESC
             LIMIT 100;
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.Add(new NpgsqlParameter("branch", NpgsqlDbType.Uuid) { Value = (object?)branchId ?? DBNull.Value });
            if (allowed.Length > 0)
                cmd.Parameters.Add(new NpgsqlParameter("allowed", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = allowed });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                salaryPayments.Add(new SalaryPaymentListItemDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetString(3), r.GetString(4),
                    r.GetString(5), r.GetString(6), r.GetDecimal(7), r.GetFieldValue<DateTimeOffset>(8)));
            }
        }

        var salaryRevisions = new List<SalaryRevisionDto>();
        await using (var cmd = new NpgsqlCommand("""
            SELECT sr.id, sr.branch_id, sr.employee_id, e.employee_code, p.name_en,
                   sr.previous_basic_bdt, sr.new_basic_bdt, sr.reason, sr.revised_at
              FROM hr.salary_revisions sr
              JOIN people.employees e ON e.id = sr.employee_id
              JOIN people.persons p ON p.id = e.person_id
             WHERE sr.institution_id = @inst
               AND (CAST(@branch AS uuid) IS NULL OR sr.branch_id = CAST(@branch AS uuid))
             ORDER BY sr.revised_at DESC
             LIMIT 100;
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.Add(new NpgsqlParameter("branch", NpgsqlDbType.Uuid) { Value = (object?)branchId ?? DBNull.Value });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                salaryRevisions.Add(new SalaryRevisionDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetString(3), r.GetString(4),
                    r.GetDecimal(5), r.GetDecimal(6), r.GetString(7), r.GetFieldValue<DateTimeOffset>(8)));
            }
        }

        var staffLoans = new List<StaffLoanDto>();
        await using (var cmd = new NpgsqlCommand("""
            SELECT sl.id, sl.branch_id, sl.employee_id, e.employee_code, p.name_en,
                   sl.principal_bdt, sl.monthly_installment_bdt, sl.remaining_balance_bdt,
                   sl.reason, sl.status, sl.created_at
              FROM hr.staff_loans sl
              JOIN people.employees e ON e.id = sl.employee_id
              JOIN people.persons p ON p.id = e.person_id
             WHERE sl.institution_id = @inst
               AND (CAST(@branch AS uuid) IS NULL OR sl.branch_id = CAST(@branch AS uuid))
             ORDER BY sl.created_at DESC
             LIMIT 100;
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.Add(new NpgsqlParameter("branch", NpgsqlDbType.Uuid) { Value = (object?)branchId ?? DBNull.Value });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                staffLoans.Add(new StaffLoanDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetString(3), r.GetString(4),
                    r.GetDecimal(5), r.GetDecimal(6), r.GetDecimal(7), r.GetString(8),
                    r.GetString(9), r.GetFieldValue<DateTimeOffset>(10)));
            }
        }

        return new HrOverviewDto(
            contracts, leaveTypes, leaveRequests, incentives, runs, salaryPayments,
            salaryRevisions, staffLoans);
    }

    public async Task<EmploymentContractDto> CreateContractAsync(CreateEmploymentContractRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.HrManage);
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        var method = (request.DefaultPayoutMethod ?? string.Empty).Trim().ToUpperInvariant();
        if (method is not ("CASH" or "DIGITAL"))
            throw new DomainRuleException("INVALID_PAYOUT_METHOD", "DefaultPayoutMethod must be CASH or DIGITAL.");

        var channel = (request.PayoutChannel ?? "CASH").Trim().ToUpperInvariant();
        if (channel is not ("CASH" or "BEFTN" or "BKASH" or "NAGAD"))
            throw new DomainRuleException("INVALID_PAYOUT_CHANNEL", "PayoutChannel must be CASH, BEFTN, BKASH, or NAGAD.");

        byte[]? encryptedAccount = null;
        string? blindHash = null;
        var masked = PayoutPinPolicy.MaskAccountNumber(request.PayoutAccountNumber);

        if (!string.IsNullOrWhiteSpace(request.PayoutAccountNumber))
        {
            var normalizedAcc = request.PayoutAccountNumber.Trim();
            encryptedAccount = encryptionService.Encrypt(normalizedAcc);
            blindHash = encryptionService.ComputeBlindHash(normalizedAcc);
        }

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        decimal? previousBasic = null;
        await using (var prevCmd = new NpgsqlCommand("""
            SELECT basic_salary_bdt
              FROM hr.employment_contracts
             WHERE employee_id = @eid AND institution_id = @inst AND status = 'Active'
             ORDER BY created_at DESC
             LIMIT 1;
            """, conn, tx))
        {
            prevCmd.Parameters.AddWithValue("eid", request.EmployeeId);
            prevCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            var prevObj = await prevCmd.ExecuteScalarAsync(ct);
            if (prevObj is decimal d)
                previousBasic = d;
        }

        await using (var supCmd = new NpgsqlCommand("""
            UPDATE hr.employment_contracts
               SET status = 'Superseded',
                   effective_to = @effFrom
             WHERE employee_id = @eid AND institution_id = @inst AND status = 'Active';
            """, conn, tx))
        {
            supCmd.Parameters.AddWithValue("effFrom", request.EffectiveFrom);
            supCmd.Parameters.AddWithValue("eid", request.EmployeeId);
            supCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await supCmd.ExecuteNonQueryAsync(ct);
        }

        if (previousBasic.HasValue)
        {
            await using var revCmd = new NpgsqlCommand("""
                INSERT INTO hr.salary_revisions (
                    id, institution_id, branch_id, employee_id, previous_basic_bdt, new_basic_bdt, reason, revised_by_user_id)
                VALUES (@id, @inst, @branch, @eid, @prev, @newBasic, @reason, @actor);
                """, conn, tx);
            revCmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
            revCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            revCmd.Parameters.AddWithValue("branch", request.BranchId);
            revCmd.Parameters.AddWithValue("eid", request.EmployeeId);
            revCmd.Parameters.AddWithValue("prev", previousBasic.Value);
            revCmd.Parameters.AddWithValue("newBasic", request.BasicSalaryBdt);
            revCmd.Parameters.AddWithValue("reason", "Employment contract salary revision");
            revCmd.Parameters.AddWithValue("actor", currentUser.UserId);
            await revCmd.ExecuteNonQueryAsync(ct);
        }

        var id = Guid.CreateVersion7();
        await using (var insCmd = new NpgsqlCommand("""
            INSERT INTO hr.employment_contracts (
                id, institution_id, branch_id, employee_id, effective_from,
                basic_salary_bdt, mpo_share_bdt, institutional_share_bdt,
                house_rent_bdt, medical_allowance_bdt, provident_fund_bdt, loan_installment_bdt,
                default_payout_method, payout_channel, payout_account_encrypted,
                payout_account_blind_hash, payout_account_masked, status, created_by_user_id
            ) VALUES (
                @id, @inst, @branch, @eid, @eff,
                @basic, @mpo, @instShare, @house, @med, @pf, @loan,
                @method, @chan, @enc, @hash, @masked, 'Active', @actor
            );
            """, conn, tx))
        {
            insCmd.Parameters.AddWithValue("id", id);
            insCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            insCmd.Parameters.AddWithValue("branch", request.BranchId);
            insCmd.Parameters.AddWithValue("eid", request.EmployeeId);
            insCmd.Parameters.AddWithValue("eff", request.EffectiveFrom);
            insCmd.Parameters.AddWithValue("basic", request.BasicSalaryBdt);
            insCmd.Parameters.AddWithValue("mpo", request.MpoShareBdt);
            insCmd.Parameters.AddWithValue("instShare", request.InstitutionalShareBdt);
            insCmd.Parameters.AddWithValue("house", request.HouseRentBdt);
            insCmd.Parameters.AddWithValue("med", request.MedicalAllowanceBdt);
            insCmd.Parameters.AddWithValue("pf", request.ProvidentFundBdt);
            insCmd.Parameters.AddWithValue("loan", request.LoanInstallmentBdt);
            insCmd.Parameters.AddWithValue("method", method);
            insCmd.Parameters.AddWithValue("chan", channel);
            insCmd.Parameters.Add(new NpgsqlParameter("enc", NpgsqlDbType.Bytea) { Value = (object?)encryptedAccount ?? DBNull.Value });
            insCmd.Parameters.Add(new NpgsqlParameter("hash", NpgsqlDbType.Char, 64) { Value = (object?)blindHash ?? DBNull.Value });
            insCmd.Parameters.AddWithValue("masked", masked);
            insCmd.Parameters.AddWithValue("actor", currentUser.UserId);
            await insCmd.ExecuteNonQueryAsync(ct);
        }

        if (encryptedAccount is not null)
        {
            await using var empCmd = new NpgsqlCommand("""
                UPDATE people.employees
                   SET payout_details_encrypted = @enc
                 WHERE id = @eid AND institution_id = @inst;
                """, conn, tx);
            empCmd.Parameters.AddWithValue("enc", encryptedAccount);
            empCmd.Parameters.AddWithValue("eid", request.EmployeeId);
            empCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await empCmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);

        return new EmploymentContractDto(
            id, request.EmployeeId, request.BasicSalaryBdt, request.MpoShareBdt,
            request.InstitutionalShareBdt, request.HouseRentBdt, request.MedicalAllowanceBdt,
            request.ProvidentFundBdt, request.LoanInstallmentBdt, method, channel, masked, "Active");
    }

    public async Task<LeaveTypeDto> CreateLeaveTypeAsync(CreateLeaveTypeRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.HrManage);
        var code = request.Code.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(code) || request.AnnualQuotaDays <= 0)
            throw new DomainRuleException("INVALID_LEAVE_TYPE", "Leave type code and positive annual quota are required.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var id = Guid.CreateVersion7();
        try
        {
            await using var cmd = new NpgsqlCommand("""
                INSERT INTO hr.leave_types (id, institution_id, code, name_en, name_bn, annual_quota_days, is_paid)
                VALUES (@id, @inst, @code, @en, @bn, @quota, @paid);
                """, conn);
            cmd.Parameters.AddWithValue("id", id);
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.AddWithValue("code", code);
            cmd.Parameters.AddWithValue("en", request.NameEn.Trim());
            cmd.Parameters.AddWithValue("bn", request.NameBn.Trim());
            cmd.Parameters.AddWithValue("quota", request.AnnualQuotaDays);
            cmd.Parameters.AddWithValue("paid", request.IsPaid);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            throw new ConflictDomainException("LEAVE_TYPE_EXISTS", $"Leave type '{code}' already exists.");
        }

        return new LeaveTypeDto(id, code, request.NameEn.Trim(), request.NameBn.Trim(), request.AnnualQuotaDays, request.IsPaid);
    }

    public async Task<LeaveBalanceDto> AllocateLeaveBalanceAsync(AllocateLeaveBalanceRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.HrManage);
        if (request.AllocatedDays < 0)
            throw new DomainRuleException("INVALID_LEAVE_BALANCE", "Allocated days cannot be negative.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var id = Guid.CreateVersion7();
        await using var cmd = new NpgsqlCommand("""
            INSERT INTO hr.leave_balances (id, institution_id, employee_id, leave_type_id, year_number, allocated_days, used_days)
            VALUES (@id, @inst, @eid, @ltid, @yr, @alloc, 0)
            ON CONFLICT (employee_id, leave_type_id, year_number) DO UPDATE SET
                allocated_days = EXCLUDED.allocated_days
            RETURNING id, allocated_days, used_days;
            """, conn);
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        cmd.Parameters.AddWithValue("eid", request.EmployeeId);
        cmd.Parameters.AddWithValue("ltid", request.LeaveTypeId);
        cmd.Parameters.AddWithValue("yr", request.YearNumber);
        cmd.Parameters.AddWithValue("alloc", request.AllocatedDays);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        await r.ReadAsync(ct);
        var actualId = r.GetGuid(0);
        var alloc = r.GetDecimal(1);
        var used = r.GetDecimal(2);
        return new LeaveBalanceDto(actualId, request.EmployeeId, request.LeaveTypeId, request.YearNumber, alloc, used, alloc - used);
    }

    public async Task<LeaveRequestDto> CreateLeaveRequestAsync(CreateLeaveRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.HrManage);
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);
        if (request.ToDate < request.FromDate || request.TotalDays <= 0)
            throw new DomainRuleException("INVALID_LEAVE_DATES", "ToDate must be >= FromDate and TotalDays > 0.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var id = Guid.CreateVersion7();
        await using var cmd = new NpgsqlCommand("""
            INSERT INTO hr.leave_requests (
                id, institution_id, branch_id, employee_id, leave_type_id,
                from_date, to_date, total_days, reason, status
            ) VALUES (
                @id, @inst, @branch, @eid, @ltid,
                @from, @to, @days, @reason, 'Pending'
            );
            """, conn);
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        cmd.Parameters.AddWithValue("branch", request.BranchId);
        cmd.Parameters.AddWithValue("eid", request.EmployeeId);
        cmd.Parameters.AddWithValue("ltid", request.LeaveTypeId);
        cmd.Parameters.AddWithValue("from", request.FromDate);
        cmd.Parameters.AddWithValue("to", request.ToDate);
        cmd.Parameters.AddWithValue("days", request.TotalDays);
        cmd.Parameters.AddWithValue("reason", request.Reason.Trim());
        await cmd.ExecuteNonQueryAsync(ct);

        return new LeaveRequestDto(id, request.EmployeeId, request.LeaveTypeId, request.FromDate, request.ToDate, request.TotalDays, "Pending");
    }

    public async Task<LeaveRequestDto> DecideLeaveRequestAsync(Guid leaveRequestId, LeaveDecisionRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.HrManage);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        Guid employeeId, leaveTypeId;
        DateOnly fromDate, toDate;
        decimal totalDays;
        string status;

        await using (var getCmd = new NpgsqlCommand("""
            SELECT employee_id, leave_type_id, from_date, to_date, total_days, status
              FROM hr.leave_requests
             WHERE id = @id AND institution_id = @inst
             FOR UPDATE;
            """, conn, tx))
        {
            getCmd.Parameters.AddWithValue("id", leaveRequestId);
            getCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await getCmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new DomainRuleException("LEAVE_REQUEST_NOT_FOUND", "Leave request not found.", 404);
            employeeId = r.GetGuid(0);
            leaveTypeId = r.GetGuid(1);
            fromDate = r.GetFieldValue<DateOnly>(2);
            toDate = r.GetFieldValue<DateOnly>(3);
            totalDays = r.GetDecimal(4);
            status = r.GetString(5);
        }

        if (status != "Pending")
            throw new ConflictDomainException("LEAVE_ALREADY_DECIDED", $"Leave request is already '{status}'.");

        if (request.Approve)
        {
            await using var balCmd = new NpgsqlCommand("""
                SELECT id, allocated_days, used_days
                  FROM hr.leave_balances
                 WHERE employee_id = @eid AND leave_type_id = @ltid AND year_number = @yr
                 FOR UPDATE;
                """, conn, tx);
            balCmd.Parameters.AddWithValue("eid", employeeId);
            balCmd.Parameters.AddWithValue("ltid", leaveTypeId);
            balCmd.Parameters.AddWithValue("yr", fromDate.Year);

            Guid balId;
            decimal alloc, used;
            await using (var br = await balCmd.ExecuteReaderAsync(ct))
            {
                if (!await br.ReadAsync(ct))
                    throw new DomainRuleException("LEAVE_BALANCE_NOT_FOUND", "Leave balance not allocated for this employee and year.");
                balId = br.GetGuid(0);
                alloc = br.GetDecimal(1);
                used = br.GetDecimal(2);
            }

            if (used + totalDays > alloc)
                throw new ConflictDomainException("INSUFFICIENT_LEAVE_BALANCE", $"Requested {totalDays} days exceeds remaining balance ({alloc - used}).");

            await using var updBal = new NpgsqlCommand(
                "UPDATE hr.leave_balances SET used_days = used_days + @days WHERE id = @bid;", conn, tx);
            updBal.Parameters.AddWithValue("days", totalDays);
            updBal.Parameters.AddWithValue("bid", balId);
            await updBal.ExecuteNonQueryAsync(ct);
        }

        var nextStatus = request.Approve ? "Approved" : "Rejected";
        await using (var updReq = new NpgsqlCommand("""
            UPDATE hr.leave_requests
               SET status = @st, approved_by_user_id = @actor, approved_at = NOW()
             WHERE id = @id;
            """, conn, tx))
        {
            updReq.Parameters.AddWithValue("st", nextStatus);
            updReq.Parameters.AddWithValue("actor", currentUser.UserId);
            updReq.Parameters.AddWithValue("id", leaveRequestId);
            await updReq.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
        return new LeaveRequestDto(leaveRequestId, employeeId, leaveTypeId, fromDate, toDate, totalDays, nextStatus);
    }

    public async Task<PayoutPinStatusDto> SetPayoutPinAsync(Guid employeeId, SetPayoutPinRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.HrManage);
        return await UpsertPayoutPinAsync(employeeId, request.Pin, "PAYOUT_PIN_SET", ct);
    }

    public async Task<PayoutPinStatusDto> ResetPayoutPinAsync(Guid employeeId, ResetPayoutPinRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.HrPinReset);
        return await UpsertPayoutPinAsync(employeeId, request.NewPin, "PAYOUT_PIN_RESET", ct);
    }

    private async Task<PayoutPinStatusDto> UpsertPayoutPinAsync(Guid employeeId, string rawPin, string auditAction, CancellationToken ct)
    {
        var (isValid, err) = PayoutPinPolicy.ValidatePin(rawPin);
        if (!isValid)
            throw new DomainRuleException("WEAK_PAYOUT_PIN", err!);

        var hash = passwordHasher.HashSecret(rawPin.Trim());

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        Guid branchId;
        await using (var empCmd = new NpgsqlCommand(
            "SELECT branch_id FROM people.employees WHERE id = @eid AND institution_id = @inst;", conn))
        {
            empCmd.Parameters.AddWithValue("eid", employeeId);
            empCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            var obj = await empCmd.ExecuteScalarAsync(ct);
            if (obj is not Guid bid)
                throw new DomainRuleException("EMPLOYEE_NOT_FOUND", "Employee not found.", 404);
            branchId = bid;
        }

        await using (var cmd = new NpgsqlCommand("""
            INSERT INTO hr.employee_payout_pins (
                id, institution_id, employee_id, pin_hash, failed_attempts, max_attempts, is_locked, locked_at, reset_by_user_id, updated_at
            ) VALUES (
                @id, @inst, @eid, @hash, 0, 5, FALSE, NULL, @actor, NOW()
            )
            ON CONFLICT (employee_id) DO UPDATE SET
                pin_hash = EXCLUDED.pin_hash,
                failed_attempts = 0,
                is_locked = FALSE,
                locked_at = NULL,
                reset_by_user_id = EXCLUDED.reset_by_user_id,
                updated_at = NOW();
            """, conn))
        {
            cmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.AddWithValue("eid", employeeId);
            cmd.Parameters.AddWithValue("hash", hash);
            cmd.Parameters.AddWithValue("actor", currentUser.UserId);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vault.AppendAsync(conn, new VaultAuditEntryInput(
            currentUser.InstitutionId, branchId, currentUser.UserId, auditAction,
            "EmployeePayoutPin", employeeId.ToString(), currentUser.ClientIp, "{}"), ct);

        return new PayoutPinStatusDto(employeeId, true, false, 0, 5);
    }

    public async Task<IncentiveDto> CreateIncentiveAsync(CreateIncentiveRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.PayrollManage);
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);
        if (request.AmountBdt <= 0)
            throw new DomainRuleException("INVALID_INCENTIVE_AMOUNT", "Incentive amount must be positive.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var id = Guid.CreateVersion7();
        await using var cmd = new NpgsqlCommand("""
            INSERT INTO hr.employee_incentives (
                id, institution_id, branch_id, employee_id, incentive_type, description, amount_bdt, status, created_by_user_id
            ) VALUES (
                @id, @inst, @branch, @eid, @type, @desc, @amt, 'Pending', @actor
            );
            """, conn);
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        cmd.Parameters.AddWithValue("branch", request.BranchId);
        cmd.Parameters.AddWithValue("eid", request.EmployeeId);
        cmd.Parameters.AddWithValue("type", request.IncentiveType.Trim());
        cmd.Parameters.AddWithValue("desc", request.Description.Trim());
        cmd.Parameters.AddWithValue("amt", request.AmountBdt);
        cmd.Parameters.AddWithValue("actor", currentUser.UserId);
        await cmd.ExecuteNonQueryAsync(ct);

        return new IncentiveDto(id, request.EmployeeId, request.IncentiveType.Trim(), request.AmountBdt, "Pending", null);
    }

    public async Task<PayrollRunDto> CreatePayrollRunAsync(CreatePayrollRunRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.PayrollManage);
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);
        if (request.PayrollMonth is < 1 or > 12 || request.TotalMonthDays is < 28 or > 31)
            throw new DomainRuleException("INVALID_PAYROLL_PERIOD", "Invalid payroll month or total month days.");
        if (request.Employees.Count == 0)
            throw new DomainRuleException("EMPTY_PAYROLL_RUN", "At least one employee is required.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        var runId = Guid.CreateVersion7();
        try
        {
            await using var runCmd = new NpgsqlCommand("""
                INSERT INTO hr.payroll_runs (id, institution_id, branch_id, payroll_year, payroll_month, status, created_by_user_id)
                VALUES (@id, @inst, @branch, @yr, @mo, 'Draft', @actor);
                """, conn, tx);
            runCmd.Parameters.AddWithValue("id", runId);
            runCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            runCmd.Parameters.AddWithValue("branch", request.BranchId);
            runCmd.Parameters.AddWithValue("yr", request.PayrollYear);
            runCmd.Parameters.AddWithValue("mo", request.PayrollMonth);
            runCmd.Parameters.AddWithValue("actor", currentUser.UserId);
            await runCmd.ExecuteNonQueryAsync(ct);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            throw new ConflictDomainException("PAYROLL_RUN_EXISTS", "Payroll run already exists for this branch and month.");
        }

        var items = new List<PayrollItemDto>(request.Employees.Count);
        foreach (var empInput in request.Employees)
        {
            Guid contractId;
            decimal basic, mpo, instShare, house, med, pf, loan;
            string defaultMethod;

            await using (var cCmd = new NpgsqlCommand("""
                SELECT id, basic_salary_bdt, mpo_share_bdt, institutional_share_bdt,
                       house_rent_bdt, medical_allowance_bdt, provident_fund_bdt, loan_installment_bdt,
                       default_payout_method
                  FROM hr.employment_contracts
                 WHERE employee_id = @eid AND institution_id = @inst AND branch_id = @branch AND status = 'Active'
                 LIMIT 1;
                """, conn, tx))
            {
                cCmd.Parameters.AddWithValue("eid", empInput.EmployeeId);
                cCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
                cCmd.Parameters.AddWithValue("branch", request.BranchId);
                await using var cr = await cCmd.ExecuteReaderAsync(ct);
                if (!await cr.ReadAsync(ct))
                    throw new DomainRuleException("CONTRACT_NOT_FOUND", $"Active employment contract not found for employee {empInput.EmployeeId}.", 404);
                contractId = cr.GetGuid(0);
                basic = cr.GetDecimal(1);
                mpo = cr.GetDecimal(2);
                instShare = cr.GetDecimal(3);
                house = cr.GetDecimal(4);
                med = cr.GetDecimal(5);
                pf = cr.GetDecimal(6);
                loan = cr.GetDecimal(7);
                defaultMethod = cr.GetString(8);
            }

            var proRataFixed = PayrollCalculationEngine.CalculateProRata(basic, empInput.WorkedDays, request.TotalMonthDays);
            var allowances = PayrollCalculationEngine.CalculateProRata(house + med, empInput.WorkedDays, request.TotalMonthDays)
                             + Math.Max(0m, empInput.ExtraClassAllowanceBdt);
            var deductions = pf + loan + Math.Max(0m, empInput.LatePenaltyDeductionBdt);
            var net = PayrollCalculationEngine.CalculateNetPayable(proRataFixed, allowances, 0m, deductions);
            var method = string.IsNullOrWhiteSpace(empInput.PayoutMethodOverride)
                ? defaultMethod
                : empInput.PayoutMethodOverride.Trim().ToUpperInvariant();

            var itemId = Guid.CreateVersion7();
            await using (var iCmd = new NpgsqlCommand("""
                INSERT INTO hr.payroll_items (
                    id, institution_id, branch_id, payroll_run_id, employee_id, contract_id,
                    worked_days, total_month_days, fixed_salary_bdt, mpo_share_bdt, institutional_share_bdt,
                    allowances_bdt, deductions_bdt, incentives_total_bdt, net_payable_bdt, payout_method, status
                ) VALUES (
                    @id, @inst, @branch, @rid, @eid, @cid,
                    @wd, @td, @fix, @mpo, @ishare,
                    @allow, @ded, 0, @net, @meth, 'Pending'
                );
                """, conn, tx))
            {
                iCmd.Parameters.AddWithValue("id", itemId);
                iCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
                iCmd.Parameters.AddWithValue("branch", request.BranchId);
                iCmd.Parameters.AddWithValue("rid", runId);
                iCmd.Parameters.AddWithValue("eid", empInput.EmployeeId);
                iCmd.Parameters.AddWithValue("cid", contractId);
                iCmd.Parameters.AddWithValue("wd", empInput.WorkedDays);
                iCmd.Parameters.AddWithValue("td", request.TotalMonthDays);
                iCmd.Parameters.AddWithValue("fix", proRataFixed);
                iCmd.Parameters.AddWithValue("mpo", mpo);
                iCmd.Parameters.AddWithValue("ishare", instShare);
                iCmd.Parameters.AddWithValue("allow", allowances);
                iCmd.Parameters.AddWithValue("ded", deductions);
                iCmd.Parameters.AddWithValue("net", net);
                iCmd.Parameters.AddWithValue("meth", method);
                await iCmd.ExecuteNonQueryAsync(ct);
            }

            items.Add(new PayrollItemDto(itemId, empInput.EmployeeId, empInput.WorkedDays, request.TotalMonthDays,
                proRataFixed, allowances, deductions, 0m, net, method, "Pending"));
        }

        await tx.CommitAsync(ct);
        return new PayrollRunDto(runId, request.BranchId, request.PayrollYear, request.PayrollMonth, "Draft", items);
    }

    public async Task<PayrollRunDto> ApprovePayrollRunAsync(Guid payrollRunId, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.PayrollManage);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        await using (var cmd = new NpgsqlCommand("""
            UPDATE hr.payroll_runs
               SET status = 'Approved',
                   approved_by_user_id = @actor,
                   approved_at = NOW()
             WHERE id = @id AND institution_id = @inst AND status = 'Draft';
            """, conn, tx))
        {
            cmd.Parameters.AddWithValue("actor", currentUser.UserId);
            cmd.Parameters.AddWithValue("id", payrollRunId);
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            if (await cmd.ExecuteNonQueryAsync(ct) == 0)
                throw new ConflictDomainException("PAYROLL_RUN_NOT_DRAFT", "Payroll run not found or already approved.");
        }

        var dto = await LoadPayrollRunAsync(conn, tx, payrollRunId, ct);
        await tx.CommitAsync(ct);
        return dto;
    }

    public async Task<SalaryPaymentDto> PaySalaryCashAsync(Guid payrollItemId, PaySalaryCashRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.PayrollManage);
        if (string.IsNullOrWhiteSpace(request.EmployeePin))
            throw new DomainRuleException("PAYOUT_PIN_REQUIRED", "Employee Payout PIN is required for cash salary payout.");

        var idemKey = string.IsNullOrWhiteSpace(request.IdempotencyKey) ? null : request.IdempotencyKey.Trim();

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        if (idemKey is not null)
        {
            var existing = await TryGetPaymentByIdempotencyKeyAsync(conn, idemKey, ct);
            if (existing is not null)
                return existing;
        }

        await using var tx = await conn.BeginTransactionAsync(ct);
        await AcquirePayrollItemLockAsync(conn, tx, payrollItemId, ct);

        var item = await LoadLockedPayrollItemAsync(conn, tx, payrollItemId, ct);
        if (item.RunStatus is not ("Approved" or "Paying"))
            throw new ConflictDomainException("PAYROLL_NOT_APPROVED", "Payroll run must be approved before payout.");
        if (item.Status == "Paid")
            throw new ConflictDomainException("SALARY_ALREADY_PAID", "INV-09: Salary has already been paid for this payroll item.");
        if (item.PayoutMethod != "CASH")
            throw new DomainRuleException("PAYOUT_METHOD_MISMATCH", "This payroll item is configured for DIGITAL payout.");

        Guid pinId;
        string pinHash;
        int failedAttempts, maxAttempts;
        bool isLocked;

        await using (var pinCmd = new NpgsqlCommand("""
            SELECT id, pin_hash, failed_attempts, max_attempts, is_locked
              FROM hr.employee_payout_pins
             WHERE employee_id = @eid AND institution_id = @inst
             FOR UPDATE;
            """, conn, tx))
        {
            pinCmd.Parameters.AddWithValue("eid", item.EmployeeId);
            pinCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var pr = await pinCmd.ExecuteReaderAsync(ct);
            if (!await pr.ReadAsync(ct))
                throw new DomainRuleException("PAYOUT_PIN_NOT_SET", "Employee Payout PIN has not been set by HR.");
            pinId = pr.GetGuid(0);
            pinHash = pr.GetString(1);
            failedAttempts = pr.GetInt32(2);
            maxAttempts = pr.GetInt32(3);
            isLocked = pr.GetBoolean(4);
        }

        if (isLocked)
            throw new DomainRuleException("PAYOUT_PIN_LOCKED", "Employee Payout PIN is locked after repeated failed attempts. Contact HR to reset.", 423);

        if (!passwordHasher.VerifySecret(request.EmployeePin.Trim(), pinHash))
        {
            var nextFailed = failedAttempts + 1;
            var nowLocked = nextFailed >= maxAttempts;

            await using (var failCmd = new NpgsqlCommand("""
                UPDATE hr.employee_payout_pins
                   SET failed_attempts = @f,
                       is_locked = @lk,
                       locked_at = CASE WHEN @lk THEN NOW() ELSE locked_at END,
                       updated_at = NOW()
                 WHERE id = @pid;
                """, conn, tx))
            {
                failCmd.Parameters.AddWithValue("f", nextFailed);
                failCmd.Parameters.AddWithValue("lk", nowLocked);
                failCmd.Parameters.AddWithValue("pid", pinId);
                await failCmd.ExecuteNonQueryAsync(ct);
            }

            // Persist failure count & lockout before throwing
            await tx.CommitAsync(ct);

            var vaultFail = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
            await vaultFail.AppendAsync(conn, new VaultAuditEntryInput(
                currentUser.InstitutionId, item.BranchId, currentUser.UserId,
                nowLocked ? "PAYOUT_PIN_LOCKED" : "PAYOUT_PIN_FAILED",
                "EmployeePayoutPin", item.EmployeeId.ToString(), currentUser.ClientIp,
                $$"""{"failedAttempts":{{nextFailed}},"maxAttempts":{{maxAttempts}}}"""), ct);

            if (nowLocked)
                throw new DomainRuleException("PAYOUT_PIN_LOCKED", "Employee Payout PIN is now locked after 5 failed attempts. Contact HR to reset.", 423);

            throw new DomainRuleException("INVALID_PAYOUT_PIN", $"Invalid Employee Payout PIN. {maxAttempts - nextFailed} attempt(s) remaining.", 401);
        }

        await using (var resetCmd = new NpgsqlCommand(
            "UPDATE hr.employee_payout_pins SET failed_attempts = 0, updated_at = NOW() WHERE id = @pid;", conn, tx))
        {
            resetCmd.Parameters.AddWithValue("pid", pinId);
            await resetCmd.ExecuteNonQueryAsync(ct);
        }

        var payment = await ExecuteLockedSalaryPayoutAsync(
            conn, tx, item, "CASH", "CASH", $"CASH-{payrollItemId:N}"[..18],
            pinVerified: true, isSimulated: false, idemKey, ct);

        await tx.CommitAsync(ct);

        var vaultOk = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vaultOk.AppendAsync(conn, new VaultAuditEntryInput(
            currentUser.InstitutionId, item.BranchId, currentUser.UserId, "SALARY_PAID_CASH_PIN",
            "SalaryPayment", payment.Id.ToString(), currentUser.ClientIp,
            $$"""{"voucher":"{{payment.VoucherNumber}}","netPaid":{{payment.NetPaidBdt}}}"""), ct);

        return payment;
    }

    public async Task<SalaryPaymentDto> PaySalaryDigitalAsync(Guid payrollItemId, PaySalaryDigitalRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.PayrollManage);
        var idemKey = string.IsNullOrWhiteSpace(request.IdempotencyKey) ? null : request.IdempotencyKey.Trim();

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        if (idemKey is not null)
        {
            var existing = await TryGetPaymentByIdempotencyKeyAsync(conn, idemKey, ct);
            if (existing is not null)
                return existing;
        }

        await using var tx = await conn.BeginTransactionAsync(ct);
        await AcquirePayrollItemLockAsync(conn, tx, payrollItemId, ct);

        var item = await LoadLockedPayrollItemAsync(conn, tx, payrollItemId, ct);
        if (item.RunStatus is not ("Approved" or "Paying"))
            throw new ConflictDomainException("PAYROLL_NOT_APPROVED", "Payroll run must be approved before payout.");
        if (item.Status == "Paid")
            throw new ConflictDomainException("SALARY_ALREADY_PAID", "INV-09: Salary has already been paid for this payroll item.");
        if (item.PayoutMethod != "DIGITAL")
            throw new DomainRuleException("PAYOUT_METHOD_MISMATCH", "This payroll item requires counter CASH payout with Employee PIN.");

        var disbursement = await digitalPayoutProvider.DisburseAsync(
            request.ProviderCode, item.EmployeeId, item.NetPayableBdt, item.Id.ToString(), ct);

        var payment = await ExecuteLockedSalaryPayoutAsync(
            conn, tx, item, "DIGITAL", disbursement.ProviderCode, disbursement.ProviderReference,
            pinVerified: false, isSimulated: disbursement.IsSimulated, idemKey, ct);

        await tx.CommitAsync(ct);
        return payment;
    }

    public async Task<PayrollRunDto> RequestBulkPayAsync(Guid payrollRunId, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.PayrollManage);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        await using (var cmd = new NpgsqlCommand("""
            UPDATE hr.payroll_runs
               SET bulk_requested_by_user_id = @actor,
                   bulk_requested_at = NOW()
             WHERE id = @id AND institution_id = @inst AND status IN ('Approved', 'Paying');
            """, conn, tx))
        {
            cmd.Parameters.AddWithValue("actor", currentUser.UserId);
            cmd.Parameters.AddWithValue("id", payrollRunId);
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            if (await cmd.ExecuteNonQueryAsync(ct) == 0)
                throw new ConflictDomainException("PAYROLL_NOT_APPROVED", "Payroll run not found or not in Approved/Paying state.");
        }

        var dto = await LoadPayrollRunAsync(conn, tx, payrollRunId, ct);
        await tx.CommitAsync(ct);
        return dto;
    }

    public async Task<BulkPayrollResultDto> ApproveAndExecuteBulkPayAsync(Guid payrollRunId, BulkApprovePayrollRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.PayrollApproveBulk);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        Guid branchId;
        Guid? requestedBy;
        string status;

        await using (var getCmd = new NpgsqlCommand("""
            SELECT branch_id, bulk_requested_by_user_id, status
              FROM hr.payroll_runs
             WHERE id = @id AND institution_id = @inst
             FOR UPDATE;
            """, conn, tx))
        {
            getCmd.Parameters.AddWithValue("id", payrollRunId);
            getCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await getCmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new DomainRuleException("PAYROLL_RUN_NOT_FOUND", "Payroll run not found.", 404);
            branchId = r.GetGuid(0);
            requestedBy = r.IsDBNull(1) ? null : r.GetGuid(1);
            status = r.GetString(2);
        }

        if (status is not ("Approved" or "Paying"))
            throw new ConflictDomainException("PAYROLL_NOT_APPROVED", "Payroll run must be approved first.");
        if (!requestedBy.HasValue)
            throw new ConflictDomainException("BULK_PAY_NOT_REQUESTED", "Bulk pay must be requested before second-approver execution.");
        if (requestedBy.Value == currentUser.UserId)
            throw new ForbiddenDomainException("SELF_APPROVAL_FORBIDDEN", "A different second approver is required to execute Bulk Pay.");

        await using (var updRun = new NpgsqlCommand("""
            UPDATE hr.payroll_runs
               SET bulk_approved_by_user_id = @actor,
                   bulk_approved_at = NOW()
             WHERE id = @id;
            """, conn, tx))
        {
            updRun.Parameters.AddWithValue("actor", currentUser.UserId);
            updRun.Parameters.AddWithValue("id", payrollRunId);
            await updRun.ExecuteNonQueryAsync(ct);
        }

        var pendingItemIds = new List<Guid>();
        var skippedCashCount = 0;

        await using (var itemsCmd = new NpgsqlCommand("""
            SELECT id, payout_method
              FROM hr.payroll_items
             WHERE payroll_run_id = @rid AND status = 'Pending'
             ORDER BY id;
            """, conn, tx))
        {
            itemsCmd.Parameters.AddWithValue("rid", payrollRunId);
            await using var ir = await itemsCmd.ExecuteReaderAsync(ct);
            while (await ir.ReadAsync(ct))
            {
                if (ir.GetString(1) == "DIGITAL")
                    pendingItemIds.Add(ir.GetGuid(0));
                else
                    skippedCashCount++;
            }
        }

        var payments = new List<SalaryPaymentDto>(pendingItemIds.Count);
        foreach (var itemId in pendingItemIds)
        {
            await AcquirePayrollItemLockAsync(conn, tx, itemId, ct);
            var lockedItem = await LoadLockedPayrollItemAsync(conn, tx, itemId, ct);
            if (lockedItem.Status == "Paid")
                continue;

            var disbursement = await digitalPayoutProvider.DisburseAsync(
                request.ProviderCode, lockedItem.EmployeeId, lockedItem.NetPayableBdt, lockedItem.Id.ToString(), ct);

            var payment = await ExecuteLockedSalaryPayoutAsync(
                conn, tx, lockedItem, "DIGITAL", disbursement.ProviderCode, disbursement.ProviderReference,
                pinVerified: false, isSimulated: disbursement.IsSimulated, idempotencyKey: null, ct);
            payments.Add(payment);
        }

        await tx.CommitAsync(ct);

        var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vault.AppendAsync(conn, new VaultAuditEntryInput(
            currentUser.InstitutionId, branchId, currentUser.UserId, "PAYROLL_BULK_PAID",
            "PayrollRun", payrollRunId.ToString(), currentUser.ClientIp,
            $$"""{"paidDigital":{{payments.Count}},"skippedCash":{{skippedCashCount}}}"""), ct);

        return new BulkPayrollResultDto(
            payrollRunId,
            payments.Count,
            skippedCashCount,
            payments.Sum(p => p.NetPaidBdt),
            payments);
    }

    public async Task<byte[]> DownloadPayslipPdfAsync(Guid salaryPaymentId, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.PayrollManage);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand("""
            SELECT i.name_bn, i.name_en, b.branch_code || ' — ' || b.name_bn,
                   sp.voucher_number, p.name_bn, p.name_en, e.employee_code, e.designation_name,
                   pr.payroll_year, pr.payroll_month, sp.payment_method,
                   sp.fixed_and_allowances_bdt, sp.incentives_bdt, sp.deductions_bdt, sp.net_paid_bdt, sp.is_simulated
              FROM hr.salary_payments sp
              JOIN hr.payroll_items pi ON pi.id = sp.payroll_item_id
              JOIN hr.payroll_runs pr ON pr.id = pi.payroll_run_id
              JOIN core.institutions i ON i.id = sp.institution_id
              JOIN core.branches b ON b.id = sp.branch_id
              JOIN people.employees e ON e.id = sp.employee_id
              JOIN people.persons p ON p.id = e.person_id
             WHERE sp.id = @spid AND sp.institution_id = @inst;
            """, conn);
        cmd.Parameters.AddWithValue("spid", salaryPaymentId);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct))
            throw new DomainRuleException("PAYSLIP_NOT_FOUND", "Salary payment / payslip not found.", 404);

        var generator = new BanglaReceiptPdfGenerator(encryptionService.BlindIndexKey);
        return generator.GeneratePayslipPdf(new PayslipPdfModel(
            r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3),
            r.GetString(4), r.GetString(5), r.GetString(6), r.GetString(7),
            r.GetInt32(8), r.GetInt32(9), r.GetString(10),
            r.GetDecimal(11), r.GetDecimal(12), r.GetDecimal(13), r.GetDecimal(14), r.GetBoolean(15)));
    }

    private async Task<SalaryPaymentDto> ExecuteLockedSalaryPayoutAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        LockedPayrollItem item,
        string method,
        string providerCode,
        string providerRef,
        bool pinVerified,
        bool isSimulated,
        string? idempotencyKey,
        CancellationToken ct)
    {
        // Sweep all Pending incentives for this employee into one combined payout (INV-10)
        var incentiveIds = new List<Guid>();
        decimal incentivesTotal = 0m;
        await using (var incCmd = new NpgsqlCommand("""
            SELECT id, amount_bdt
              FROM hr.employee_incentives
             WHERE employee_id = @eid AND institution_id = @inst AND status = 'Pending'
             FOR UPDATE;
            """, conn, tx))
        {
            incCmd.Parameters.AddWithValue("eid", item.EmployeeId);
            incCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var ir = await incCmd.ExecuteReaderAsync(ct);
            while (await ir.ReadAsync(ct))
            {
                incentiveIds.Add(ir.GetGuid(0));
                incentivesTotal += ir.GetDecimal(1);
            }
        }

        var fixedAndAllowances = item.FixedSalaryBdt + item.AllowancesBdt;
        var netPaid = PayrollCalculationEngine.CalculateNetPayable(
            item.FixedSalaryBdt, item.AllowancesBdt, incentivesTotal, item.DeductionsBdt);

        if (incentiveIds.Count > 0)
        {
            await using var updInc = new NpgsqlCommand("""
                UPDATE hr.employee_incentives
                   SET status = 'Paid',
                       payroll_item_id = @piid,
                       paid_at = NOW()
                 WHERE id = ANY(@ids);
                """, conn, tx);
            updInc.Parameters.AddWithValue("piid", item.Id);
            updInc.Parameters.AddWithValue("ids", incentiveIds.ToArray());
            await updInc.ExecuteNonQueryAsync(ct);
        }

        await using (var updItem = new NpgsqlCommand("""
            UPDATE hr.payroll_items
               SET incentives_total_bdt = @inc,
                   net_payable_bdt = @net,
                   status = 'Paid'
             WHERE id = @id;
            """, conn, tx))
        {
            updItem.Parameters.AddWithValue("inc", incentivesTotal);
            updItem.Parameters.AddWithValue("net", netPaid);
            updItem.Parameters.AddWithValue("id", item.Id);
            await updItem.ExecuteNonQueryAsync(ct);
        }

        var branchCode = await GetBranchCodeAsync(conn, tx, currentUser.InstitutionId, item.BranchId, ct);
        await using (var lockNum = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended('num_' || @bc, 902));", conn, tx))
        {
            lockNum.Parameters.AddWithValue("bc", branchCode);
            await lockNum.ExecuteNonQueryAsync(ct);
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

        var voucherNumber = $"{branchCode}-SAL-{serial:D6}";
        var holdId = Guid.CreateVersion7();
        await using (var holdCmd = new NpgsqlCommand("""
            INSERT INTO finance.number_holds (id, number_code, number_serial, purpose, status, actor_user_id)
            VALUES (@id, @bc, @ser, 'SALARY_PAYOUT', 'HELD', @actor);
            """, conn, tx))
        {
            holdCmd.Parameters.AddWithValue("id", holdId);
            holdCmd.Parameters.AddWithValue("bc", branchCode);
            holdCmd.Parameters.AddWithValue("ser", serial);
            holdCmd.Parameters.AddWithValue("actor", currentUser.UserId);
            await holdCmd.ExecuteNonQueryAsync(ct);
        }

        var salaryExpenseAccount = await ResolveAccountIdAsync(conn, tx, currentUser.InstitutionId, "5010", ct);
        var incentiveExpenseAccount = await TryResolveAccountIdAsync(conn, tx, currentUser.InstitutionId, "5020", ct) ?? salaryExpenseAccount;
        var cashAccount = await ResolveAccountIdAsync(conn, tx, currentUser.InstitutionId, "1010", ct);
        var creditAccount = method == "DIGITAL"
            ? (await TryResolveAccountIdAsync(conn, tx, currentUser.InstitutionId, "1020", ct) ?? cashAccount)
            : cashAccount;

        var journalEntryId = Guid.CreateVersion7();
        var paymentId = Guid.CreateVersion7();
        var businessDate = clock.GetBusinessDate();

        await using (var jeCmd = new NpgsqlCommand("""
            INSERT INTO finance.journal_entries (
                id, institution_id, branch_id, reference_code, reference_serial,
                source_type, source_id, business_date, status, is_simulated, posted_by
            ) VALUES (
                @id, @inst, @branch, @rc, @rs, 'SALARY_PAYOUT', @src, @dt, 'POSTED', @sim, @actor
            );
            """, conn, tx))
        {
            jeCmd.Parameters.AddWithValue("id", journalEntryId);
            jeCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            jeCmd.Parameters.AddWithValue("branch", item.BranchId);
            jeCmd.Parameters.AddWithValue("rc", branchCode);
            jeCmd.Parameters.AddWithValue("rs", serial);
            jeCmd.Parameters.AddWithValue("src", paymentId);
            jeCmd.Parameters.AddWithValue("dt", businessDate);
            jeCmd.Parameters.AddWithValue("sim", isSimulated);
            jeCmd.Parameters.AddWithValue("actor", currentUser.UserId);
            await jeCmd.ExecuteNonQueryAsync(ct);
        }

        var salaryComponentNet = Math.Max(0m, netPaid - incentivesTotal);
        if (salaryComponentNet > 0m)
            await InsertJournalLineAsync(conn, tx, journalEntryId, currentUser.InstitutionId, item.BranchId, salaryExpenseAccount, salaryComponentNet, 0m, ct);
        if (incentivesTotal > 0m)
            await InsertJournalLineAsync(conn, tx, journalEntryId, currentUser.InstitutionId, item.BranchId, incentiveExpenseAccount, incentivesTotal, 0m, ct);
        if (netPaid > 0m)
            await InsertJournalLineAsync(conn, tx, journalEntryId, currentUser.InstitutionId, item.BranchId, creditAccount, 0m, netPaid, ct);

        try
        {
            await using var payCmd = new NpgsqlCommand("""
                INSERT INTO hr.salary_payments (
                    id, institution_id, branch_id, payroll_item_id, employee_id,
                    payment_method, provider_code, provider_reference,
                    fixed_and_allowances_bdt, incentives_bdt, deductions_bdt, net_paid_bdt,
                    voucher_number, journal_entry_id, number_hold_id, pin_verified, is_simulated, idempotency_key, paid_by_user_id
                ) VALUES (
                    @id, @inst, @branch, @piid, @eid,
                    @meth, @pcode, @pref,
                    @fix, @inc, @ded, @net,
                    @vch, @jeid, @hid, @pinv, @sim, @idem, @actor
                );
                UPDATE finance.number_holds SET status = 'USED', resolved_at = NOW() WHERE id = @hid;
                """, conn, tx);
            payCmd.Parameters.AddWithValue("id", paymentId);
            payCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            payCmd.Parameters.AddWithValue("branch", item.BranchId);
            payCmd.Parameters.AddWithValue("piid", item.Id);
            payCmd.Parameters.AddWithValue("eid", item.EmployeeId);
            payCmd.Parameters.AddWithValue("meth", method);
            payCmd.Parameters.AddWithValue("pcode", providerCode);
            payCmd.Parameters.AddWithValue("pref", providerRef);
            payCmd.Parameters.AddWithValue("fix", fixedAndAllowances);
            payCmd.Parameters.AddWithValue("inc", incentivesTotal);
            payCmd.Parameters.AddWithValue("ded", item.DeductionsBdt);
            payCmd.Parameters.AddWithValue("net", netPaid);
            payCmd.Parameters.AddWithValue("vch", voucherNumber);
            payCmd.Parameters.AddWithValue("jeid", journalEntryId);
            payCmd.Parameters.AddWithValue("hid", holdId);
            payCmd.Parameters.AddWithValue("pinv", pinVerified);
            payCmd.Parameters.AddWithValue("sim", isSimulated);
            payCmd.Parameters.Add(new NpgsqlParameter("idem", NpgsqlDbType.Varchar, 120) { Value = (object?)idempotencyKey ?? DBNull.Value });
            payCmd.Parameters.AddWithValue("actor", currentUser.UserId);
            await payCmd.ExecuteNonQueryAsync(ct);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            throw new ConflictDomainException("SALARY_ALREADY_PAID", "INV-09: Salary has already been paid for this payroll item.");
        }

        await using (var updRun = new NpgsqlCommand("""
            UPDATE hr.payroll_runs
               SET status = CASE
                   WHEN NOT EXISTS (SELECT 1 FROM hr.payroll_items WHERE payroll_run_id = @rid AND status = 'Pending')
                   THEN 'Paid' ELSE 'Paying' END
             WHERE id = @rid;
            """, conn, tx))
        {
            updRun.Parameters.AddWithValue("rid", item.PayrollRunId);
            await updRun.ExecuteNonQueryAsync(ct);
        }

        return new SalaryPaymentDto(
            paymentId, item.Id, item.EmployeeId, method, providerCode, providerRef,
            fixedAndAllowances, incentivesTotal, item.DeductionsBdt, netPaid,
            voucherNumber, journalEntryId, pinVerified, isSimulated);
    }

    private sealed record LockedPayrollItem(
        Guid Id,
        Guid BranchId,
        Guid PayrollRunId,
        Guid EmployeeId,
        decimal FixedSalaryBdt,
        decimal AllowancesBdt,
        decimal DeductionsBdt,
        decimal NetPayableBdt,
        string PayoutMethod,
        string Status,
        string RunStatus);

    private static async Task AcquirePayrollItemLockAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid payrollItemId, CancellationToken ct)
    {
        await using var lockCmd = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended('pay_item_' || @piid::text, 1101));", conn, tx);
        lockCmd.Parameters.AddWithValue("piid", payrollItemId);
        await lockCmd.ExecuteNonQueryAsync(ct);
    }

    private async Task<LockedPayrollItem> LoadLockedPayrollItemAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid payrollItemId, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("""
            SELECT pi.id, pi.branch_id, pi.payroll_run_id, pi.employee_id,
                   pi.fixed_salary_bdt, pi.allowances_bdt, pi.deductions_bdt, pi.net_payable_bdt,
                   pi.payout_method, pi.status, pr.status
              FROM hr.payroll_items pi
              JOIN hr.payroll_runs pr ON pr.id = pi.payroll_run_id
             WHERE pi.id = @piid AND pi.institution_id = @inst
             FOR UPDATE OF pi;
            """, conn, tx);
        cmd.Parameters.AddWithValue("piid", payrollItemId);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct))
            throw new DomainRuleException("PAYROLL_ITEM_NOT_FOUND", "Payroll item not found.", 404);

        return new LockedPayrollItem(
            r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetGuid(3),
            r.GetDecimal(4), r.GetDecimal(5), r.GetDecimal(6), r.GetDecimal(7),
            r.GetString(8), r.GetString(9), r.GetString(10));
    }

    private async Task<PayrollRunDto> LoadPayrollRunAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid runId, CancellationToken ct)
    {
        Guid branchId;
        int year, month;
        string status;

        await using (var runCmd = new NpgsqlCommand("""
            SELECT branch_id, payroll_year, payroll_month, status
              FROM hr.payroll_runs
             WHERE id = @id AND institution_id = @inst;
            """, conn, tx))
        {
            runCmd.Parameters.AddWithValue("id", runId);
            runCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await runCmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new DomainRuleException("PAYROLL_RUN_NOT_FOUND", "Payroll run not found.", 404);
            branchId = r.GetGuid(0);
            year = r.GetInt32(1);
            month = r.GetInt32(2);
            status = r.GetString(3);
        }

        var items = new List<PayrollItemDto>();
        await using (var itemsCmd = new NpgsqlCommand("""
            SELECT id, employee_id, worked_days, total_month_days, fixed_salary_bdt,
                   allowances_bdt, deductions_bdt, incentives_total_bdt, net_payable_bdt,
                   payout_method, status
              FROM hr.payroll_items
             WHERE payroll_run_id = @rid
             ORDER BY id;
            """, conn, tx))
        {
            itemsCmd.Parameters.AddWithValue("rid", runId);
            await using var ir = await itemsCmd.ExecuteReaderAsync(ct);
            while (await ir.ReadAsync(ct))
            {
                items.Add(new PayrollItemDto(
                    ir.GetGuid(0), ir.GetGuid(1), ir.GetInt32(2), ir.GetInt32(3),
                    ir.GetDecimal(4), ir.GetDecimal(5), ir.GetDecimal(6), ir.GetDecimal(7),
                    ir.GetDecimal(8), ir.GetString(9), ir.GetString(10)));
            }
        }

        return new PayrollRunDto(runId, branchId, year, month, status, items);
    }

    private async Task<SalaryPaymentDto?> TryGetPaymentByIdempotencyKeyAsync(NpgsqlConnection conn, string idemKey, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("""
            SELECT id, payroll_item_id, employee_id, payment_method, provider_code, provider_reference,
                   fixed_and_allowances_bdt, incentives_bdt, deductions_bdt, net_paid_bdt,
                   voucher_number, journal_entry_id, pin_verified, is_simulated
              FROM hr.salary_payments
             WHERE idempotency_key = @k AND institution_id = @inst;
            """, conn);
        cmd.Parameters.AddWithValue("k", idemKey);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct))
            return null;

        return new SalaryPaymentDto(
            r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetString(3), r.GetString(4), r.GetString(5),
            r.GetDecimal(6), r.GetDecimal(7), r.GetDecimal(8), r.GetDecimal(9),
            r.GetString(10), r.GetGuid(11), r.GetBoolean(12), r.GetBoolean(13));
    }

    private static async Task<Guid> ResolveAccountIdAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid institutionId, string code, CancellationToken ct)
    {
        var id = await TryResolveAccountIdAsync(conn, tx, institutionId, code, ct);
        if (!id.HasValue)
            throw new DomainRuleException("COA_ACCOUNT_MISSING", $"Required Chart of Accounts code '{code}' is not configured.");
        return id.Value;
    }

    private static async Task<Guid?> TryResolveAccountIdAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid institutionId, string code, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(
            "SELECT id FROM finance.accounts WHERE institution_id = @inst AND code = @code LIMIT 1;", conn, tx);
        cmd.Parameters.AddWithValue("inst", institutionId);
        cmd.Parameters.AddWithValue("code", code);
        var obj = await cmd.ExecuteScalarAsync(ct);
        return obj is Guid g ? g : null;
    }

    private static async Task<string> GetBranchCodeAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid institutionId, Guid branchId, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(
            "SELECT branch_code FROM core.branches WHERE id = @bid AND institution_id = @inst;", conn, tx);
        cmd.Parameters.AddWithValue("bid", branchId);
        cmd.Parameters.AddWithValue("inst", institutionId);
        return (string)(await cmd.ExecuteScalarAsync(ct))!;
    }

    private static async Task InsertJournalLineAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, Guid entryId, Guid instId, Guid branchId, Guid accountId,
        decimal debit, decimal credit, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("""
            INSERT INTO finance.journal_lines (id, journal_entry_id, institution_id, branch_id, account_id, debit, credit)
            VALUES (@id, @jeid, @inst, @branch, @acc, @deb, @cred);
            """, conn, tx);
        cmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
        cmd.Parameters.AddWithValue("jeid", entryId);
        cmd.Parameters.AddWithValue("inst", instId);
        cmd.Parameters.AddWithValue("branch", branchId);
        cmd.Parameters.AddWithValue("acc", accountId);
        cmd.Parameters.AddWithValue("deb", debit);
        cmd.Parameters.AddWithValue("cred", credit);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private void RequirePermission(string permissionCode)
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");
        if (!currentUser.HasPermission(permissionCode))
            throw new ForbiddenDomainException("PERMISSION_DENIED", $"Missing permission: {permissionCode}");
    }

    public async Task<AttendancePayrollPreviewDto> GetAttendancePayrollPreviewAsync(
        Guid branchId,
        int year,
        int month,
        CancellationToken ct = default)
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");
        if (!currentUser.HasPermission(PermissionCodes.PayrollManage) &&
            !currentUser.HasPermission(PermissionCodes.HrManage))
        {
            throw new ForbiddenDomainException("PERMISSION_DENIED", $"Missing permission: {PermissionCodes.PayrollManage}");
        }
        if (!currentUser.CanAccessBranch(branchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);
        if (year < 2020 || year > 2100 || month < 1 || month > 12)
            throw new DomainRuleException("INVALID_PERIOD", "Valid year and month (1-12) are required.");

        var periodStart = new DateOnly(year, month, 1);
        var periodEnd = periodStart.AddMonths(1).AddDays(-1);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var items = new List<AttendancePayrollPreviewItemDto>();
        await using (var cmd = new NpgsqlCommand("""
            SELECT ec.employee_id, e.employee_code, p.name_en,
                   ec.basic_salary_bdt,
                   ec.house_rent_bdt + ec.medical_allowance_bdt,
                   ec.provident_fund_bdt,
                   COALESCE((
                       SELECT COUNT(*)::int FROM attendance.staff_attendance_records sar
                        WHERE sar.employee_id = ec.employee_id
                          AND sar.institution_id = @inst
                          AND sar.attendance_date BETWEEN @pStart AND @pEnd
                          AND sar.status IN ('Present', 'Late')
                   ), 0) AS present_days,
                   COALESCE((
                       SELECT COUNT(*)::int FROM attendance.staff_attendance_records sar
                        WHERE sar.employee_id = ec.employee_id
                          AND sar.institution_id = @inst
                          AND sar.attendance_date BETWEEN @pStart AND @pEnd
                          AND sar.status = 'Absent'
                   ), 0) AS absent_days,
                   COALESCE((
                       SELECT SUM(lr.total_days) FROM hr.leave_requests lr
                        JOIN hr.leave_types lt ON lt.id = lr.leave_type_id
                        WHERE lr.employee_id = ec.employee_id
                          AND lr.institution_id = @inst
                          AND lr.status = 'Approved'
                          AND lt.is_paid = FALSE
                          AND lr.from_date <= @pEnd AND lr.to_date >= @pStart
                   ), 0)::numeric(10,2) AS unpaid_leave_days,
                   COALESCE((
                       SELECT SUM(LEAST(sl.monthly_installment_bdt, sl.remaining_balance_bdt))
                         FROM hr.staff_loans sl
                        WHERE sl.employee_id = ec.employee_id
                          AND sl.institution_id = @inst
                          AND sl.status = 'Active'
                   ), 0)::numeric(14,2) AS loan_deduction
              FROM hr.employment_contracts ec
              JOIN people.employees e ON e.id = ec.employee_id
              JOIN people.persons p ON p.id = e.person_id
             WHERE ec.institution_id = @inst
               AND ec.branch_id = @branch
               AND ec.status = 'Active'
             ORDER BY e.employee_code ASC;
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.AddWithValue("branch", branchId);
            cmd.Parameters.AddWithValue("pStart", periodStart);
            cmd.Parameters.AddWithValue("pEnd", periodEnd);

            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var basic = r.GetDecimal(3);
                var allowances = r.GetDecimal(4);
                var pf = r.GetDecimal(5);
                var presentDays = r.GetInt32(6);
                var absentDays = r.GetInt32(7);
                var unpaidDays = r.GetDecimal(8);
                var loanInst = r.GetDecimal(9);

                var perDay = Math.Round(basic / 30m, 2);
                var attendanceDeduction = Math.Round((absentDays + unpaidDays) * perDay, 2);
                var totalDeduction = pf + loanInst + attendanceDeduction;
                var netPayable = Math.Max(0m, basic + allowances - totalDeduction);

                items.Add(new AttendancePayrollPreviewItemDto(
                    r.GetGuid(0), r.GetString(1), r.GetString(2),
                    basic, presentDays, absentDays, unpaidDays, loanInst, totalDeduction, netPayable));
            }
        }

        return new AttendancePayrollPreviewDto(branchId, year, month, items);
    }

    public async Task<StaffLoanDto> CreateStaffLoanAsync(CreateStaffLoanRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.HrManage);
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);
        if (request.PrincipalBdt <= 0 || request.MonthlyInstallmentBdt <= 0 || request.MonthlyInstallmentBdt > request.PrincipalBdt)
            throw new DomainRuleException("INVALID_LOAN", "Principal and monthly installment must be positive, and installment <= principal.");
        if (string.IsNullOrWhiteSpace(request.Reason))
            throw new DomainRuleException("INVALID_REASON", "Loan reason is required.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        string empCode, empName;
        await using (var empCmd = new NpgsqlCommand("""
            SELECT e.employee_code, p.name_en
              FROM people.employees e
              JOIN people.persons p ON p.id = e.person_id
             WHERE e.id = @eid AND e.institution_id = @inst;
            """, conn))
        {
            empCmd.Parameters.AddWithValue("eid", request.EmployeeId);
            empCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await empCmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new DomainRuleException("NOT_FOUND", "Employee not found.", 404);
            empCode = r.GetString(0);
            empName = r.GetString(1);
        }

        var id = Guid.CreateVersion7();
        DateTimeOffset createdAt;
        await using (var insCmd = new NpgsqlCommand("""
            INSERT INTO hr.staff_loans (
                id, institution_id, branch_id, employee_id, principal_bdt, monthly_installment_bdt,
                remaining_balance_bdt, reason, status, created_by_user_id)
            VALUES (@id, @inst, @branch, @eid, @prin, @instAmt, @prin, @reason, 'Active', @actor)
            RETURNING created_at;
            """, conn))
        {
            insCmd.Parameters.AddWithValue("id", id);
            insCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            insCmd.Parameters.AddWithValue("branch", request.BranchId);
            insCmd.Parameters.AddWithValue("eid", request.EmployeeId);
            insCmd.Parameters.AddWithValue("prin", request.PrincipalBdt);
            insCmd.Parameters.AddWithValue("instAmt", request.MonthlyInstallmentBdt);
            insCmd.Parameters.AddWithValue("reason", request.Reason.Trim());
            insCmd.Parameters.AddWithValue("actor", currentUser.UserId);
            await using var r = await insCmd.ExecuteReaderAsync(ct);
            await r.ReadAsync(ct);
            createdAt = r.GetFieldValue<DateTimeOffset>(0);
        }

        return new StaffLoanDto(
            id, request.BranchId, request.EmployeeId, empCode, empName,
            request.PrincipalBdt, request.MonthlyInstallmentBdt, request.PrincipalBdt,
            request.Reason.Trim(), "Active", createdAt);
    }

    public async Task<string> ExportMpoSplitCsvAsync(Guid payrollRunId, CancellationToken ct = default)
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");
        if (!currentUser.HasPermission(PermissionCodes.HrManage) &&
            !currentUser.HasPermission(PermissionCodes.PayrollManage) &&
            !currentUser.HasPermission(PermissionCodes.FinanceLedgerPost) &&
            !currentUser.HasPermission(PermissionCodes.ReportsView))
        {
            throw new ForbiddenDomainException("PERMISSION_DENIED", $"Missing permission: {PermissionCodes.PayrollManage}");
        }

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var sb = new System.Text.StringBuilder();
        sb.AppendLine("EmployeeCode,EmployeeName,Category,Year,Month,GrossPayableBdt,MpoShareBdt,InstitutionalShareBdt,DeductionsBdt,NetPayableBdt,PayoutStatus");

        await using var cmd = new NpgsqlCommand("""
            SELECT e.employee_code, p.name_en, e.employment_category,
                   pr.payroll_year, pr.payroll_month,
                   pi.gross_pay_bdt,
                   COALESCE(ec.mpo_share_bdt, 0),
                   COALESCE(ec.institutional_share_bdt, pi.gross_pay_bdt),
                   pi.deductions_bdt, pi.net_pay_bdt, pi.payout_status
              FROM hr.payroll_items pi
              JOIN hr.payroll_runs pr ON pr.id = pi.payroll_run_id
              JOIN people.employees e ON e.id = pi.employee_id
              JOIN people.persons p ON p.id = e.person_id
              LEFT JOIN LATERAL (
                  SELECT mpo_share_bdt, institutional_share_bdt
                    FROM hr.employment_contracts
                   WHERE employee_id = pi.employee_id AND institution_id = pi.institution_id
                   ORDER BY created_at DESC LIMIT 1
              ) ec ON TRUE
             WHERE pi.payroll_run_id = @runId AND pi.institution_id = @inst
             ORDER BY e.employee_code ASC;
            """, conn);
        cmd.Parameters.AddWithValue("runId", payrollRunId);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);

        int count = 0;
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            count++;
            var code = EscapeCsv(r.GetString(0));
            var name = EscapeCsv(r.GetString(1));
            var cat = EscapeCsv(r.GetString(2));
            sb.AppendLine(FormattableString.Invariant(
                $"{code},{name},{cat},{r.GetInt32(3)},{r.GetInt32(4)},{r.GetDecimal(5):F2},{r.GetDecimal(6):F2},{r.GetDecimal(7):F2},{r.GetDecimal(8):F2},{r.GetDecimal(9):F2},{EscapeCsv(r.GetString(10))}"));
        }

        if (count == 0)
            throw new DomainRuleException("NOT_FOUND", "Payroll run not found or has no items.", 404);

        return sb.ToString();
    }

    public async Task<IReadOnlyList<LeaveTypeDto>> GetMyLeaveTypesAsync(CancellationToken ct = default)
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var items = new List<LeaveTypeDto>();
        await using var cmd = new NpgsqlCommand("""
            SELECT id, code, name_en, name_bn, annual_quota_days, is_paid
              FROM hr.leave_types
             WHERE institution_id = @inst
             ORDER BY code ASC;
            """, conn);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            items.Add(new LeaveTypeDto(
                r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetInt32(4), r.GetBoolean(5)));
        }
        return items;
    }

    public async Task<IReadOnlyList<LeaveRequestListItemDto>> GetMyLeavesAsync(CancellationToken ct = default)
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var employeeId = await ResolveCurrentEmployeeIdAsync(conn, ct);
        if (!employeeId.HasValue)
            return [];

        var items = new List<LeaveRequestListItemDto>();
        await using var cmd = new NpgsqlCommand("""
            SELECT lr.id, lr.branch_id, lr.employee_id, e.employee_code, p.name_en,
                   lr.leave_type_id, lt.name_en, lr.from_date, lr.to_date, lr.total_days, lr.reason, lr.status
              FROM hr.leave_requests lr
              JOIN people.employees e ON e.id = lr.employee_id
              JOIN people.persons p ON p.id = e.person_id
              JOIN hr.leave_types lt ON lt.id = lr.leave_type_id
             WHERE lr.institution_id = @inst AND lr.employee_id = @eid
             ORDER BY lr.created_at DESC
             LIMIT 50;
            """, conn);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        cmd.Parameters.AddWithValue("eid", employeeId.Value);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            items.Add(new LeaveRequestListItemDto(
                r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetString(3), r.GetString(4),
                r.GetGuid(5), r.GetString(6), r.GetFieldValue<DateOnly>(7), r.GetFieldValue<DateOnly>(8),
                r.GetDecimal(9), r.GetString(10), r.GetString(11)));
        }
        return items;
    }

    public async Task<LeaveRequestDto> SubmitMyLeaveAsync(CreateMyLeaveRequest request, CancellationToken ct = default)
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");
        if (request.ToDate < request.FromDate)
            throw new DomainRuleException("INVALID_DATES", "To date must be on or after From date.");
        if (string.IsNullOrWhiteSpace(request.Reason))
            throw new DomainRuleException("INVALID_REASON", "Leave reason is required.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var employeeId = await ResolveCurrentEmployeeIdAsync(conn, ct)
            ?? throw new DomainRuleException("EMPLOYEE_NOT_LINKED", "No active employee profile found for current user.", 404);

        Guid branchId;
        await using (var brCmd = new NpgsqlCommand(
            "SELECT branch_id FROM people.employees WHERE id = @eid AND institution_id = @inst;", conn))
        {
            brCmd.Parameters.AddWithValue("eid", employeeId);
            brCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            branchId = (Guid)(await brCmd.ExecuteScalarAsync(ct))!;
        }

        var totalDays = (decimal)(request.ToDate.DayNumber - request.FromDate.DayNumber + 1);
        var id = Guid.CreateVersion7();
        await using (var insCmd = new NpgsqlCommand("""
            INSERT INTO hr.leave_requests (
                id, institution_id, branch_id, employee_id, leave_type_id,
                from_date, to_date, total_days, reason, status)
            VALUES (@id, @inst, @branch, @eid, @ltid, @fromD, @toD, @days, @reason, 'Pending');
            """, conn))
        {
            insCmd.Parameters.AddWithValue("id", id);
            insCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            insCmd.Parameters.AddWithValue("branch", branchId);
            insCmd.Parameters.AddWithValue("eid", employeeId);
            insCmd.Parameters.AddWithValue("ltid", request.LeaveTypeId);
            insCmd.Parameters.AddWithValue("fromD", request.FromDate);
            insCmd.Parameters.AddWithValue("toD", request.ToDate);
            insCmd.Parameters.AddWithValue("days", totalDays);
            insCmd.Parameters.AddWithValue("reason", request.Reason.Trim());
            await insCmd.ExecuteNonQueryAsync(ct);
        }

        return new LeaveRequestDto(id, employeeId, request.LeaveTypeId, request.FromDate, request.ToDate, totalDays, "Pending");
    }

    private async Task<Guid?> ResolveCurrentEmployeeIdAsync(NpgsqlConnection conn, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("""
            SELECT id FROM people.employees
             WHERE institution_id = @inst AND user_account_id = @uid
             LIMIT 1;
            """, conn);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        cmd.Parameters.AddWithValue("uid", currentUser.UserId);
        var obj = await cmd.ExecuteScalarAsync(ct);
        if (obj is Guid g) return g;

        await using var fb = new NpgsqlCommand("""
            SELECT id FROM people.employees
             WHERE institution_id = @inst AND status = 'Active'
             ORDER BY created_at ASC
             LIMIT 1;
            """, conn);
        fb.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        var fbObj = await fb.ExecuteScalarAsync(ct);
        return fbObj is Guid fg ? fg : null;
    }

    private static string EscapeCsv(string value)
    {
        if (value.IndexOfAny([',', '"', '\n', '\r']) >= 0)
            return $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
        return value;
    }
}
