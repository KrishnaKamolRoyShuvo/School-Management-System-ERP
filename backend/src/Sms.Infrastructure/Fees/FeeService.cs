using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using Sms.Application.Common.Exceptions;
using Sms.Application.Common.Interfaces;
using Sms.Application.Fees;
using Sms.Application.Security;
using Sms.Contracts.Fees;
using Sms.Domain.Common;
using Sms.Domain.Fees;
using Sms.Domain.Security;
using Sms.Infrastructure.Documents;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Sms.Infrastructure.Vault;

namespace Sms.Infrastructure.Fees;

public sealed class FeeService(
    SmsDbContext dbContext,
    ICurrentUserContext currentUser,
    IBusinessClock clock,
    AesGcmFieldEncryptionService encryptionService) : IFeeService
{
    public async Task<FeesOverviewDto> GetOverviewAsync(Guid? branchId = null, CancellationToken ct = default)
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");

        if (!currentUser.HasPermission(PermissionCodes.FinanceLedgerPost) &&
            !currentUser.HasPermission(PermissionCodes.FinanceFormsManage))
        {
            throw new ForbiddenDomainException("PERMISSION_DENIED", $"Missing permission: {PermissionCodes.FinanceLedgerPost}");
        }

        if (branchId.HasValue && !currentUser.CanAccessBranch(branchId.Value))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var allowed = currentUser.AllowedBranchIds.ToArray();
        var brAllowed = allowed.Length > 0 ? "AND branch_id = ANY(@allowed)" : string.Empty;
        var sfsAllowed = allowed.Length > 0 ? "AND sfs.branch_id = ANY(@allowed)" : string.Empty;
        var fpAllowed = allowed.Length > 0 ? "AND fp.branch_id = ANY(@allowed)" : string.Empty;

        var forms = new List<FeeFormTemplateDto>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT id, code, title_en, title_bn, fee_type, status
              FROM finance.fee_form_templates
             WHERE institution_id = @inst
               AND (CAST(@branch AS uuid) IS NULL OR branch_id = CAST(@branch AS uuid))
               {brAllowed}
             ORDER BY created_at DESC
             LIMIT 50;
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.Add(new NpgsqlParameter("branch", NpgsqlDbType.Uuid) { Value = (object?)branchId ?? DBNull.Value });
            if (allowed.Length > 0)
                cmd.Parameters.Add(new NpgsqlParameter("allowed", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = allowed });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                forms.Add(new FeeFormTemplateDto(r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5)));
        }

        var schedules = new List<FeeScheduleListItemDto>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT sfs.id, sfs.branch_id, sfs.enrollment_id, st.id, st.student_code, p.name_en,
                   sfs.cohort_code, sfs.fee_type, sfs.billing_year_month, sfs.net_amount, sfs.paid_amount,
                   sfs.status, sfs.paid_receipt_number
              FROM finance.student_fee_schedules sfs
              JOIN academics.enrollments e ON e.id = sfs.enrollment_id
              JOIN people.students st ON st.id = e.student_id
              JOIN people.persons p ON p.id = st.person_id
             WHERE sfs.institution_id = @inst
               AND (CAST(@branch AS uuid) IS NULL OR sfs.branch_id = CAST(@branch AS uuid))
               {sfsAllowed}
             ORDER BY sfs.created_at DESC, sfs.billing_year_month ASC NULLS FIRST
             LIMIT 200;
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.Add(new NpgsqlParameter("branch", NpgsqlDbType.Uuid) { Value = (object?)branchId ?? DBNull.Value });
            if (allowed.Length > 0)
                cmd.Parameters.Add(new NpgsqlParameter("allowed", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = allowed });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                schedules.Add(new FeeScheduleListItemDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetGuid(3), r.GetString(4), r.GetString(5),
                    r.GetString(6), r.GetString(7), r.IsDBNull(8) ? null : r.GetString(8),
                    r.GetDecimal(9), r.GetDecimal(10), r.GetString(11), r.IsDBNull(12) ? null : r.GetString(12)));
            }
        }

        var payments = new List<FeePaymentListItemDto>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT fp.id, fp.branch_id, fp.student_id, st.student_code, p.name_en,
                   fp.receipt_number, fp.payment_channel, fp.total_paid_bdt, fp.advance_credit_bdt, fp.paid_at
              FROM finance.fee_payments fp
              JOIN people.students st ON st.id = fp.student_id
              JOIN people.persons p ON p.id = st.person_id
             WHERE fp.institution_id = @inst
               AND (CAST(@branch AS uuid) IS NULL OR fp.branch_id = CAST(@branch AS uuid))
               {fpAllowed}
             ORDER BY fp.paid_at DESC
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
                payments.Add(new FeePaymentListItemDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetString(3), r.GetString(4),
                    r.GetString(5), r.GetString(6), r.GetDecimal(7), r.GetDecimal(8), r.GetFieldValue<DateTimeOffset>(9)));
            }
        }

        var dpCases = new List<DoublePaymentCaseDto>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT id, student_id, original_receipt_number, overpayment_amount_bdt, resolution_mode, status
              FROM finance.double_payment_cases
             WHERE institution_id = @inst
               AND (CAST(@branch AS uuid) IS NULL OR branch_id = CAST(@branch AS uuid))
               {brAllowed}
             ORDER BY created_at DESC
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
                dpCases.Add(new DoublePaymentCaseDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetDecimal(3), r.GetString(4), r.GetString(5)));
            }
        }

        return new FeesOverviewDto(forms, schedules, payments, dpCases);
    }

    public async Task<FeeFormTemplateDto> CreateAndPublishFeeFormAsync(CreateFeeFormTemplateRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.FinanceFormsManage);
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        var draft = new DynamicFeeFormDraft(
            request.Code, request.TitleEn, request.TitleBn, request.FeeType,
            request.MinAmountBdt, request.MaxAmountBdt, request.ValidFrom, request.ValidTo,
            request.Fields.Select(f => new DynamicFormFieldDraft(f.Key, f.LabelEn, f.LabelBn, f.FieldType, f.Required, f.Options)).ToList());

        var validation = DynamicFeeFormValidator.ValidateForPublish(draft);
        if (!validation.IsValid)
            throw new DomainRuleException(validation.ErrorCode!, validation.ErrorMessage!);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var id = Guid.CreateVersion7();
        var code = request.Code.Trim().ToUpperInvariant();
        await using var cmd = new NpgsqlCommand("""
            INSERT INTO finance.fee_form_templates (
                id, institution_id, branch_id, wing_id, code, title_en, title_bn, fee_type,
                coa_account_id, min_amount_bdt, max_amount_bdt, valid_from, valid_to,
                fields_schema_json, status, created_by_user_id
            ) VALUES (
                @id, @inst, @branch, @wing, @code, @en, @bn, @ftype,
                @coa, @min, @max, @vf, @vt, @json::jsonb, 'Published', @actor
            );
            """, conn);
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        cmd.Parameters.AddWithValue("branch", request.BranchId);
        cmd.Parameters.AddWithValue("wing", request.WingId);
        cmd.Parameters.AddWithValue("code", code);
        cmd.Parameters.AddWithValue("en", request.TitleEn.Trim());
        cmd.Parameters.AddWithValue("bn", request.TitleBn.Trim());
        cmd.Parameters.AddWithValue("ftype", request.FeeType.Trim());
        cmd.Parameters.AddWithValue("coa", request.CoaAccountId);
        cmd.Parameters.AddWithValue("min", request.MinAmountBdt);
        cmd.Parameters.AddWithValue("max", request.MaxAmountBdt);
        cmd.Parameters.AddWithValue("vf", request.ValidFrom);
        cmd.Parameters.AddWithValue("vt", request.ValidTo);
        cmd.Parameters.AddWithValue("json", JsonSerializer.Serialize(request.Fields));
        cmd.Parameters.AddWithValue("actor", currentUser.UserId);
        await cmd.ExecuteNonQueryAsync(ct);

        var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vault.AppendAsync(conn, new VaultAuditEntryInput(
            currentUser.InstitutionId, request.BranchId, currentUser.UserId, "FEE_FORM_PUBLISHED",
            "FeeFormTemplate", id.ToString(), currentUser.ClientIp,
            $$"""{"code":"{{code}}","fields":{{request.Fields.Count}}}"""), ct);

        return new FeeFormTemplateDto(id, code, request.TitleEn.Trim(), request.TitleBn.Trim(), request.FeeType.Trim(), "Published");
    }

    public async Task<IReadOnlyList<FeeScheduleItemDto>> GenerateStudentFeeScheduleAsync(GenerateStudentFeeScheduleRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.FinanceLedgerPost);
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        var generated = MidYearFeeScheduleGenerator.Generate(
            request.SessionYear, request.SessionStartMonth, request.SessionEndMonth,
            request.AdmissionMonth, request.MidYearBillingMode,
            request.AdmissionFeeBdt, request.MonthlyTuitionBdt);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        var items = new List<FeeScheduleItemDto>(generated.Count);
        foreach (var row in generated)
        {
            var id = Guid.CreateVersion7();
            await using var cmd = new NpgsqlCommand("""
                INSERT INTO finance.student_fee_schedules (
                    id, institution_id, branch_id, enrollment_id, cohort_code, fee_type,
                    billing_year_month, net_amount, paid_amount, status
                ) VALUES (
                    @id, @inst, @branch, @eid, @cohort, @ftype, @ym, @amt, 0.00, @st
                );
                """, conn, tx);
            cmd.Parameters.AddWithValue("id", id);
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.AddWithValue("branch", request.BranchId);
            cmd.Parameters.AddWithValue("eid", request.EnrollmentId);
            cmd.Parameters.AddWithValue("cohort", request.CohortCode.Trim());
            cmd.Parameters.AddWithValue("ftype", row.FeeType);
            cmd.Parameters.Add(new NpgsqlParameter("ym", NpgsqlDbType.Char) { Value = (object?)row.BillingYearMonth ?? DBNull.Value });
            cmd.Parameters.AddWithValue("amt", row.NetAmountBdt);
            cmd.Parameters.AddWithValue("st", row.Status);
            await cmd.ExecuteNonQueryAsync(ct);

            items.Add(new FeeScheduleItemDto(id, row.FeeType, row.BillingYearMonth, row.NetAmountBdt, row.Status));
        }

        await tx.CommitAsync(ct);
        return items;
    }

    public async Task<FeeCheckoutResultDto> CheckoutFeesAsync(CheckoutFeesRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.FinanceLedgerPost);
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);
        if (string.IsNullOrWhiteSpace(request.IdempotencyKey))
            throw new DomainRuleException("IDEMPOTENCY_KEY_REQUIRED", "IdempotencyKey is required for fee checkout.");
        if (request.ScheduleIds.Count == 0 && request.AdvanceTopUpBdt <= 0m)
            throw new DomainRuleException("EMPTY_CHECKOUT", "Select at least one fee item or provide an advance top-up.");

        var idemKey = request.IdempotencyKey.Trim();

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        await using (var lockCmd = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended('fee_chk_' || @eid::text, 1001));", conn, tx))
        {
            lockCmd.Parameters.AddWithValue("eid", request.EnrollmentId);
            await lockCmd.ExecuteNonQueryAsync(ct);
        }

        // Idempotent replay check
        await using (var replayCmd = new NpgsqlCommand("""
            SELECT id, receipt_number, total_paid_bdt, advance_credit_bdt, journal_entry_id
              FROM finance.fee_payments
             WHERE institution_id = @inst AND idempotency_key = @key;
            """, conn, tx))
        {
            replayCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            replayCmd.Parameters.AddWithValue("key", idemKey);
            await using var r = await replayCmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct))
            {
                var replayDto = new FeeCheckoutResultDto(
                    r.GetGuid(0), r.GetString(1), r.GetDecimal(2), r.GetDecimal(3), r.GetGuid(4), true);
                await r.DisposeAsync();
                await tx.CommitAsync(ct);
                return replayDto;
            }
        }

        decimal schedulesTotal = 0m;
        var includesAdmission = false;
        if (request.ScheduleIds.Count > 0)
        {
            await using var schCmd = new NpgsqlCommand("""
                SELECT id, fee_type, net_amount, status
                  FROM finance.student_fee_schedules
                 WHERE institution_id = @inst
                   AND enrollment_id = @eid
                   AND id = ANY(@ids)
                 FOR UPDATE;
                """, conn, tx);
            schCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            schCmd.Parameters.AddWithValue("eid", request.EnrollmentId);
            schCmd.Parameters.AddWithValue("ids", request.ScheduleIds.ToArray());

            var foundCount = 0;
            await using var r = await schCmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                foundCount++;
                var ftype = r.GetString(1);
                var amt = r.GetDecimal(2);
                var st = r.GetString(3);

                if (ftype == "ADMISSION")
                {
                    includesAdmission = true;
                    if (st == "PAID")
                        throw new ConflictDomainException("ADMISSION_FEE_ALREADY_PAID", "Admission Fee has already been paid for this enrollment.");
                }
                else if (st is "PAID" or "NOT_APPLICABLE")
                {
                    throw new ConflictDomainException("FEE_ITEM_NOT_PAYABLE", $"Fee item is in non-payable status '{st}'.");
                }

                schedulesTotal += amt;
            }

            if (foundCount != request.ScheduleIds.Count)
                throw new DomainRuleException("FEE_SCHEDULE_NOT_FOUND", "One or more selected fee schedule items were not found.", 404);
        }

        if (includesAdmission)
        {
            await using var admChk = new NpgsqlCommand("""
                SELECT 1
                  FROM finance.student_fee_schedules
                 WHERE enrollment_id = @eid AND fee_type = 'ADMISSION' AND status = 'PAID'
                 LIMIT 1;
                """, conn, tx);
            admChk.Parameters.AddWithValue("eid", request.EnrollmentId);
            if (await admChk.ExecuteScalarAsync(ct) is not null)
                throw new ConflictDomainException("ADMISSION_FEE_ALREADY_PAID", "Admission Fee has already been paid for this enrollment.");
        }

        var totalPaid = schedulesTotal + Math.Max(0m, request.AdvanceTopUpBdt);
        var cashAccountId = await ResolveAccountIdAsync(conn, tx, currentUser.InstitutionId, "1010", ct);
        var tuitionAccountId = await ResolveAccountIdAsync(conn, tx, currentUser.InstitutionId, "4010", ct);
        var advanceAccountId = await TryResolveAccountIdAsync(conn, tx, currentUser.InstitutionId, "4090", ct) ?? tuitionAccountId;

        var businessDate = clock.GetBusinessDate();
        var branchCode = request.PaymentChannel == "OnlineSimulated"
            ? "ONLN"
            : await GetBranchCodeAsync(conn, tx, currentUser.InstitutionId, request.BranchId, ct);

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

        var receiptNo = $"{branchCode}-{serial:D6}";
        var holdId = Guid.CreateVersion7();
        await using (var holdCmd = new NpgsqlCommand("""
            INSERT INTO finance.number_holds (id, number_code, number_serial, purpose, status, actor_user_id)
            VALUES (@id, @bc, @ser, 'FEE_CHECKOUT', 'HELD', @actor);
            """, conn, tx))
        {
            holdCmd.Parameters.AddWithValue("id", holdId);
            holdCmd.Parameters.AddWithValue("bc", branchCode);
            holdCmd.Parameters.AddWithValue("ser", serial);
            holdCmd.Parameters.AddWithValue("actor", currentUser.UserId);
            await holdCmd.ExecuteNonQueryAsync(ct);
        }

        var journalEntryId = Guid.CreateVersion7();
        var paymentId = Guid.CreateVersion7();

        await using (var jeCmd = new NpgsqlCommand("""
            INSERT INTO finance.journal_entries (
                id, institution_id, branch_id, reference_code, reference_serial,
                source_type, source_id, business_date, status, is_simulated, posted_by
            ) VALUES (
                @id, @inst, @branch, @rc, @rs, 'FEE_CHECKOUT', @src, @dt, 'POSTED', @sim, @actor
            );
            """, conn, tx))
        {
            jeCmd.Parameters.AddWithValue("id", journalEntryId);
            jeCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            jeCmd.Parameters.AddWithValue("branch", request.BranchId);
            jeCmd.Parameters.AddWithValue("rc", branchCode);
            jeCmd.Parameters.AddWithValue("rs", serial);
            jeCmd.Parameters.AddWithValue("src", paymentId);
            jeCmd.Parameters.AddWithValue("dt", businessDate);
            jeCmd.Parameters.AddWithValue("sim", request.IsSimulated);
            jeCmd.Parameters.AddWithValue("actor", currentUser.UserId);
            await jeCmd.ExecuteNonQueryAsync(ct);
        }

        await InsertJournalLineAsync(conn, tx, journalEntryId, currentUser.InstitutionId, request.BranchId, cashAccountId, totalPaid, 0m, ct);
        if (schedulesTotal > 0m)
            await InsertJournalLineAsync(conn, tx, journalEntryId, currentUser.InstitutionId, request.BranchId, tuitionAccountId, 0m, schedulesTotal, ct);
        if (request.AdvanceTopUpBdt > 0m)
            await InsertJournalLineAsync(conn, tx, journalEntryId, currentUser.InstitutionId, request.BranchId, advanceAccountId, 0m, request.AdvanceTopUpBdt, ct);

        if (request.ScheduleIds.Count > 0)
        {
            try
            {
                await using var markPaid = new NpgsqlCommand("""
                    UPDATE finance.student_fee_schedules
                       SET status = 'PAID',
                           paid_amount = net_amount,
                           paid_receipt_number = @rec
                     WHERE id = ANY(@ids);
                    """, conn, tx);
                markPaid.Parameters.AddWithValue("rec", receiptNo);
                markPaid.Parameters.AddWithValue("ids", request.ScheduleIds.ToArray());
                await markPaid.ExecuteNonQueryAsync(ct);
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                throw new ConflictDomainException("ADMISSION_FEE_ALREADY_PAID", "Admission Fee has already been paid for this enrollment.");
            }
        }

        await using (var payCmd = new NpgsqlCommand("""
            INSERT INTO finance.fee_payments (
                id, institution_id, branch_id, student_id, enrollment_id, idempotency_key,
                receipt_number, payment_channel, total_paid_bdt, advance_credit_bdt, journal_entry_id, paid_by_user_id
            ) VALUES (
                @id, @inst, @branch, @sid, @eid, @key, @rec, @chan, @tot, @adv, @jeid, @actor
            );
            UPDATE finance.number_holds SET status = 'USED', resolved_at = NOW() WHERE id = @hid;
            """, conn, tx))
        {
            payCmd.Parameters.AddWithValue("id", paymentId);
            payCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            payCmd.Parameters.AddWithValue("branch", request.BranchId);
            payCmd.Parameters.AddWithValue("sid", request.StudentId);
            payCmd.Parameters.AddWithValue("eid", request.EnrollmentId);
            payCmd.Parameters.AddWithValue("key", idemKey);
            payCmd.Parameters.AddWithValue("rec", receiptNo);
            payCmd.Parameters.AddWithValue("chan", request.PaymentChannel);
            payCmd.Parameters.AddWithValue("tot", totalPaid);
            payCmd.Parameters.AddWithValue("adv", Math.Max(0m, request.AdvanceTopUpBdt));
            payCmd.Parameters.AddWithValue("jeid", journalEntryId);
            payCmd.Parameters.AddWithValue("actor", currentUser.UserId);
            payCmd.Parameters.AddWithValue("hid", holdId);
            await payCmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
        return new FeeCheckoutResultDto(paymentId, receiptNo, totalPaid, Math.Max(0m, request.AdvanceTopUpBdt), journalEntryId, false);
    }

    public async Task<byte[]> DownloadReceiptPdfAsync(Guid paymentId, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.FinanceLedgerPost);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand("""
            SELECT i.name_bn, i.name_en, b.branch_code || ' — ' || b.name_bn,
                   fp.receipt_number, p.name_bn, p.name_en, c.name_bn, fp.total_paid_bdt, je.is_simulated
              FROM finance.fee_payments fp
              JOIN core.institutions i ON i.id = fp.institution_id
              JOIN core.branches b ON b.id = fp.branch_id
              JOIN people.students st ON st.id = fp.student_id
              JOIN people.persons p ON p.id = st.person_id
              JOIN academics.enrollments e ON e.id = fp.enrollment_id
              JOIN academics.academic_classes c ON c.id = e.class_id
              JOIN finance.journal_entries je ON je.id = fp.journal_entry_id
             WHERE fp.id = @pid AND fp.institution_id = @inst;
            """, conn);
        cmd.Parameters.AddWithValue("pid", paymentId);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct))
            throw new DomainRuleException("PAYMENT_NOT_FOUND", "Fee payment receipt not found.", 404);

        var generator = new BanglaReceiptPdfGenerator(encryptionService.BlindIndexKey);
        return generator.GenerateReceiptPdf(new ReceiptPdfModel(
            r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3),
            r.GetString(4), r.GetString(5), r.GetString(6), r.GetDecimal(7), r.GetBoolean(8),
            [("টিউশন ও ভর্তি ফি", "Tuition & Admission Fees", r.GetDecimal(7))]));
    }

    public async Task<DoublePaymentCaseDto> CreateDoublePaymentCaseAsync(CreateDoublePaymentCaseRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.FinanceLedgerPost);
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var id = Guid.CreateVersion7();
        await using var cmd = new NpgsqlCommand("""
            INSERT INTO finance.double_payment_cases (
                id, institution_id, branch_id, student_id, enrollment_id, original_receipt_number, overpayment_amount_bdt
            ) VALUES (
                @id, @inst, @branch, @sid, @eid, @rec, @amt
            );
            """, conn);
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        cmd.Parameters.AddWithValue("branch", request.BranchId);
        cmd.Parameters.AddWithValue("sid", request.StudentId);
        cmd.Parameters.AddWithValue("eid", request.EnrollmentId);
        cmd.Parameters.AddWithValue("rec", request.OriginalReceiptNumber.Trim().ToUpperInvariant());
        cmd.Parameters.AddWithValue("amt", request.OverpaymentAmountBdt);
        await cmd.ExecuteNonQueryAsync(ct);

        return new DoublePaymentCaseDto(id, request.StudentId, request.OriginalReceiptNumber.Trim().ToUpperInvariant(),
            request.OverpaymentAmountBdt, "Pending", "Open");
    }

    public async Task<DoublePaymentResolutionDto> ResolveDoublePaymentAsync(Guid caseId, ResolveDoublePaymentRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.FinanceLedgerPost);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        Guid branchId, studentId;
        decimal amount;
        string currentStatus;
        await using (var selCmd = new NpgsqlCommand("""
            SELECT branch_id, student_id, overpayment_amount_bdt, status
              FROM finance.double_payment_cases
             WHERE id = @cid AND institution_id = @inst
             FOR UPDATE;
            """, conn, tx))
        {
            selCmd.Parameters.AddWithValue("cid", caseId);
            selCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await selCmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new DomainRuleException("CASE_NOT_FOUND", "Double-payment case not found.", 404);
            branchId = r.GetGuid(0);
            studentId = r.GetGuid(1);
            amount = r.GetDecimal(2);
            currentStatus = r.GetString(3);
        }

        if (!currentUser.CanAccessBranch(branchId))
            throw new DomainRuleException("NOT_FOUND", "Double-payment case not found.", 404);
        if (currentStatus == "Resolved")
            throw new ConflictDomainException("CASE_ALREADY_RESOLVED", "Double-payment case is already resolved.");

        if (request.ResolutionMode == "NextMonthCredit")
        {
            await using var upd = new NpgsqlCommand("""
                UPDATE finance.double_payment_cases
                   SET resolution_mode = 'NextMonthCredit', status = 'Resolved',
                       resolved_by_user_id = @actor, resolved_at = NOW()
                 WHERE id = @cid;
                """, conn, tx);
            upd.Parameters.AddWithValue("actor", currentUser.UserId);
            upd.Parameters.AddWithValue("cid", caseId);
            await upd.ExecuteNonQueryAsync(ct);
            await tx.CommitAsync(ct);

            return new DoublePaymentResolutionDto(caseId, "NextMonthCredit", "Resolved", null,
                $"BDT {amount:F2} has been credited toward next month's tuition.");
        }

        if (request.ResolutionMode == "OnlineCashback")
        {
            var newStatus = request.IsBranchOffline ? "QueuedOffline" : "Resolved";
            await using var upd = new NpgsqlCommand("""
                INSERT INTO core.job_records (id, institution_id, branch_id, job_type, payload_json, status, attempt_count, max_attempts, next_run_at)
                VALUES (@jid, @inst, @branch, 'PROCESS_ONLINE_CASHBACK', @payload::jsonb, 'Pending', 0, 5, NOW());
                UPDATE finance.double_payment_cases
                   SET resolution_mode = 'OnlineCashback', status = @st,
                       resolved_by_user_id = @actor, resolved_at = CASE WHEN @st = 'Resolved' THEN NOW() ELSE NULL END
                 WHERE id = @cid;
                """, conn, tx);
            upd.Parameters.AddWithValue("jid", Guid.CreateVersion7());
            upd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            upd.Parameters.AddWithValue("branch", branchId);
            upd.Parameters.AddWithValue("payload", $$"""{"caseId":"{{caseId}}","studentId":"{{studentId}}","amount":{{amount}}}""");
            upd.Parameters.AddWithValue("st", newStatus);
            upd.Parameters.AddWithValue("actor", currentUser.UserId);
            upd.Parameters.AddWithValue("cid", caseId);
            await upd.ExecuteNonQueryAsync(ct);
            await tx.CommitAsync(ct);

            var notice = request.IsBranchOffline
                ? "The school branch server is currently offline. Your online cashback request is safely queued and will process automatically once reconnected."
                : "Online cashback has been initiated to your original payment method.";
            return new DoublePaymentResolutionDto(caseId, "OnlineCashback", newStatus, null, notice);
        }

        if (request.ResolutionMode == "OfflineCounterCashback")
        {
            var codeInt = RandomNumberGenerator.GetInt32(1000, 10000);
            var codeStr = codeInt.ToString("D4");
            var codeHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(codeStr)));
            var hint = $"**{codeStr[^2..]}";
            var expiresAt = clock.UtcNow.AddMinutes(15);

            await using var upd = new NpgsqlCommand("""
                INSERT INTO core.job_records (id, institution_id, branch_id, job_type, payload_json, status, attempt_count, max_attempts, next_run_at)
                VALUES (@jid, @inst, @branch, 'SEND_CASHBACK_4DIGIT_SMS', @payload::jsonb, 'Pending', 0, 5, NOW());
                UPDATE finance.double_payment_cases
                   SET resolution_mode = 'OfflineCounterCashback',
                       status = 'AwaitingCashierCode',
                       cashback_code_hash = @hash,
                       cashback_code_hint = @hint,
                       cashback_expires_at = @exp,
                       last_regenerated_at = NOW(),
                       failed_attempts = 0
                 WHERE id = @cid;
                """, conn, tx);
            upd.Parameters.AddWithValue("jid", Guid.CreateVersion7());
            upd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            upd.Parameters.AddWithValue("branch", branchId);
            upd.Parameters.AddWithValue("payload", $$"""{"caseId":"{{caseId}}","studentId":"{{studentId}}","hint":"{{hint}}"}""");
            upd.Parameters.AddWithValue("hash", codeHash);
            upd.Parameters.AddWithValue("hint", hint);
            upd.Parameters.AddWithValue("exp", expiresAt);
            upd.Parameters.AddWithValue("cid", caseId);
            await upd.ExecuteNonQueryAsync(ct);
            await tx.CommitAsync(ct);

            return new DoublePaymentResolutionDto(caseId, "OfflineCounterCashback", "AwaitingCashierCode", codeStr,
                "Show this 4-digit code at the school cash counter. Never share this code with anyone outside the counter.");
        }

        throw new DomainRuleException("INVALID_RESOLUTION_MODE", "ResolutionMode must be NextMonthCredit, OnlineCashback, or OfflineCounterCashback.");
    }

    public async Task<DoublePaymentResolutionDto> VerifyOfflineCashbackCodeAsync(Guid caseId, VerifyOfflineCashbackRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.FinanceLedgerPost);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        Guid branchId;
        string status;
        string? storedHash;
        DateTimeOffset? expiresAt;
        int failedAttempts;

        await using (var selCmd = new NpgsqlCommand("""
            SELECT branch_id, status, cashback_code_hash, cashback_expires_at, failed_attempts
              FROM finance.double_payment_cases
             WHERE id = @cid AND institution_id = @inst
             FOR UPDATE;
            """, conn, tx))
        {
            selCmd.Parameters.AddWithValue("cid", caseId);
            selCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await selCmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new DomainRuleException("CASE_NOT_FOUND", "Double-payment case not found.", 404);

            branchId = r.GetGuid(0);
            status = r.GetString(1);
            storedHash = r.IsDBNull(2) ? null : r.GetString(2);
            expiresAt = r.IsDBNull(3) ? null : r.GetFieldValue<DateTimeOffset>(3);
            failedAttempts = r.GetInt32(4);
        }

        if (!currentUser.CanAccessBranch(branchId))
            throw new DomainRuleException("NOT_FOUND", "Double-payment case not found.", 404);
        if (status != "AwaitingCashierCode" || storedHash is null || expiresAt is null)
            throw new ConflictDomainException("INVALID_CASHBACK_STATE", $"Case is in status '{status}' and cannot verify a cashback code.");

        var eval = CashbackCodePolicy.EvaluateVerification(
            request.FourDigitCode, storedHash, expiresAt.Value, clock.UtcNow, failedAttempts);

        if (!eval.IsVerified)
        {
            await using var failUpd = new NpgsqlCommand("""
                UPDATE finance.double_payment_cases
                   SET failed_attempts = failed_attempts + 1,
                       status = CASE WHEN @lockOut THEN 'LockedOut' ELSE status END
                 WHERE id = @cid;
                """, conn, tx);
            failUpd.Parameters.AddWithValue("lockOut", eval.ShouldLockOut);
            failUpd.Parameters.AddWithValue("cid", caseId);
            await failUpd.ExecuteNonQueryAsync(ct);
            await tx.CommitAsync(ct);

            throw new ConflictDomainException(eval.ErrorCode!, eval.ErrorMessage!);
        }

        await using (var okUpd = new NpgsqlCommand("""
            UPDATE finance.double_payment_cases
               SET status = 'Resolved',
                   resolved_by_user_id = @actor,
                   resolved_at = NOW()
             WHERE id = @cid;
            """, conn, tx))
        {
            okUpd.Parameters.AddWithValue("actor", currentUser.UserId);
            okUpd.Parameters.AddWithValue("cid", caseId);
            await okUpd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);

        var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vault.AppendAsync(conn, new VaultAuditEntryInput(
            currentUser.InstitutionId, branchId, currentUser.UserId, "OFFLINE_CASHBACK_VERIFIED",
            "DoublePaymentCase", caseId.ToString(), currentUser.ClientIp,
            """{"mode":"OfflineCounterCashback"}"""), ct);

        return new DoublePaymentResolutionDto(caseId, "OfflineCounterCashback", "Resolved", null,
            "4-digit cashback code verified and cash payout completed.");
    }

    public async Task<FeeScheduleAdjustmentResultDto> AdjustScheduleAsync(
        Guid scheduleId,
        AdjustFeeScheduleRequest request,
        CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.FinanceLedgerPost);
        if (request.AmountBdt <= 0)
            throw new DomainRuleException("INVALID_AMOUNT", "Adjustment amount must be greater than zero.");
        if (request.AdjustmentType is not ("Discount" or "LateFine"))
            throw new DomainRuleException("INVALID_ADJUSTMENT_TYPE", "AdjustmentType must be Discount or LateFine.");
        if (string.IsNullOrWhiteSpace(request.Reason))
            throw new DomainRuleException("INVALID_REASON", "Reason is required.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        Guid branchId;
        decimal netAmount, paidAmount, discountAmt, lateFineAmt;
        string status;

        await using (var selCmd = new NpgsqlCommand("""
            SELECT branch_id, net_amount, paid_amount, discount_amount_bdt, late_fine_bdt, status
              FROM finance.student_fee_schedules
             WHERE id = @sid AND institution_id = @inst
               FOR UPDATE;
            """, conn, tx))
        {
            selCmd.Parameters.AddWithValue("sid", scheduleId);
            selCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await selCmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new DomainRuleException("NOT_FOUND", "Fee schedule not found.", 404);
            branchId = r.GetGuid(0);
            netAmount = r.GetDecimal(1);
            paidAmount = r.GetDecimal(2);
            discountAmt = r.GetDecimal(3);
            lateFineAmt = r.GetDecimal(4);
            status = r.GetString(5);
        }

        if (!currentUser.CanAccessBranch(branchId))
            throw new DomainRuleException("NOT_FOUND", "Fee schedule not found.", 404);

        if (request.AdjustmentType == "Discount")
        {
            var maxDiscount = netAmount - paidAmount;
            if (request.AmountBdt > maxDiscount)
                throw new DomainRuleException("DISCOUNT_EXCEEDS_DUE", "Discount cannot reduce net amount below already paid amount.");
            netAmount -= request.AmountBdt;
            discountAmt += request.AmountBdt;
            if (netAmount == 0m && paidAmount == 0m)
                status = "WAIVED";
            else if (paidAmount >= netAmount)
                status = "PAID";
        }
        else
        {
            netAmount += request.AmountBdt;
            lateFineAmt += request.AmountBdt;
            if (status == "PAID" && paidAmount < netAmount)
                status = "PARTIALLY_PAID";
            else if (status == "WAIVED" && paidAmount == 0m)
                status = "BILLED";
        }

        var reasonTrimmed = request.Reason.Trim();
        await using (var updCmd = new NpgsqlCommand("""
            UPDATE finance.student_fee_schedules
               SET net_amount = @net,
                   discount_amount_bdt = @disc,
                   late_fine_bdt = @fine,
                   discount_reason = @reason,
                   status = @status
             WHERE id = @sid AND institution_id = @inst;
            """, conn, tx))
        {
            updCmd.Parameters.AddWithValue("sid", scheduleId);
            updCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            updCmd.Parameters.AddWithValue("net", netAmount);
            updCmd.Parameters.AddWithValue("disc", discountAmt);
            updCmd.Parameters.AddWithValue("fine", lateFineAmt);
            updCmd.Parameters.AddWithValue("reason", reasonTrimmed);
            updCmd.Parameters.AddWithValue("status", status);
            await updCmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
        return new FeeScheduleAdjustmentResultDto(
            scheduleId, netAmount, paidAmount, discountAmt, lateFineAmt, status, reasonTrimmed);
    }

    public async Task<FeeAgingReportDto> GetAgingReportAsync(Guid? branchId = null, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.FinanceLedgerPost);
        if (branchId.HasValue && !currentUser.CanAccessBranch(branchId.Value))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var allowed = currentUser.AllowedBranchIds.ToArray();
        var sfsAllowed = allowed.Length > 0 ? "AND sfs.branch_id = ANY(@allowed)" : string.Empty;
        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var defaulters = new List<FeeDefaulterItemDto>();

        await using (var cmd = new NpgsqlCommand($"""
            SELECT sfs.id, sfs.branch_id, e.student_id, st.student_code, p.name_en,
                   sfs.fee_type, sfs.billing_year_month,
                   COALESCE(
                       sfs.due_date,
                       CASE WHEN sfs.billing_year_month LIKE '____-__'
                            THEN TO_DATE(sfs.billing_year_month || '-10', 'YYYY-MM-DD')
                            ELSE sfs.created_at::date
                       END
                   ) AS effective_due_date,
                   sfs.net_amount, sfs.paid_amount, sfs.reminder_sent_at
              FROM finance.student_fee_schedules sfs
              JOIN academics.enrollments e ON e.id = sfs.enrollment_id
              JOIN people.students st ON st.id = e.student_id
              JOIN people.persons p ON p.id = st.person_id
             WHERE sfs.institution_id = @inst
               AND sfs.status IN ('BILLED', 'PARTIALLY_PAID', 'UNBILLED')
               AND sfs.net_amount > sfs.paid_amount
               AND (CAST(@branch AS uuid) IS NULL OR sfs.branch_id = CAST(@branch AS uuid))
               {sfsAllowed}
             ORDER BY effective_due_date ASC, st.student_code ASC
             LIMIT 200;
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.Add(new NpgsqlParameter("branch", NpgsqlDbType.Uuid) { Value = (object?)branchId ?? DBNull.Value });
            if (allowed.Length > 0)
                cmd.Parameters.Add(new NpgsqlParameter("allowed", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = allowed });

            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var dueDate = r.GetFieldValue<DateOnly>(7);
                var daysOverdue = Math.Max(0, today.DayNumber - dueDate.DayNumber);
                var bucket = daysOverdue switch
                {
                    <= 30 => "0-30 Days",
                    <= 60 => "31-60 Days",
                    <= 90 => "61-90 Days",
                    _ => "90+ Days",
                };
                var net = r.GetDecimal(8);
                var paid = r.GetDecimal(9);
                defaulters.Add(new FeeDefaulterItemDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetString(3), r.GetString(4),
                    r.GetString(5), r.IsDBNull(6) ? null : r.GetString(6), dueDate, daysOverdue,
                    bucket, net, paid, net - paid,
                    r.IsDBNull(10) ? null : r.GetFieldValue<DateTimeOffset>(10)));
            }
        }

        string[] labels = ["0-30 Days", "31-60 Days", "61-90 Days", "90+ Days"];
        var buckets = labels.Select(lbl =>
        {
            var matched = defaulters.Where(d => d.BucketLabel == lbl).ToList();
            return new FeeAgingBucketDto(lbl, matched.Count, matched.Sum(x => x.DueAmountBdt));
        }).ToList();

        return new FeeAgingReportDto(buckets, defaulters, defaulters.Sum(d => d.DueAmountBdt));
    }

    public async Task<SendFeeRemindersResponse> SendDefaulterRemindersAsync(
        SendFeeRemindersRequest request,
        CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.FinanceLedgerPost);
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        int updatedCount;
        if (request.ScheduleIds is { Count: > 0 })
        {
            await using var updCmd = new NpgsqlCommand("""
                UPDATE finance.student_fee_schedules
                   SET reminder_sent_at = NOW()
                 WHERE institution_id = @inst
                   AND branch_id = @branch
                   AND id = ANY(@ids)
                   AND net_amount > paid_amount;
                """, conn, tx);
            updCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            updCmd.Parameters.AddWithValue("branch", request.BranchId);
            updCmd.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid)
            {
                Value = request.ScheduleIds.ToArray(),
            });
            updatedCount = await updCmd.ExecuteNonQueryAsync(ct);
        }
        else
        {
            await using var updCmd = new NpgsqlCommand("""
                UPDATE finance.student_fee_schedules
                   SET reminder_sent_at = NOW()
                 WHERE institution_id = @inst
                   AND branch_id = @branch
                   AND status IN ('BILLED', 'PARTIALLY_PAID', 'UNBILLED')
                   AND net_amount > paid_amount;
                """, conn, tx);
            updCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            updCmd.Parameters.AddWithValue("branch", request.BranchId);
            updatedCount = await updCmd.ExecuteNonQueryAsync(ct);
        }

        var noticeId = Guid.NewGuid();
        var bodyEn = string.IsNullOrWhiteSpace(request.CustomMessage)
            ? $"Friendly reminder: {updatedCount} outstanding tuition/fee invoice(s) are awaiting payment. Please settle via the Parent Portal or Accounts counter."
            : request.CustomMessage.Trim();
        var bodyBn = $"সদয় অবগতি: {updatedCount}টি বকেয়া ফি চালান পরিশোধের জন্য অপেক্ষমাণ রয়েছে। অনুগ্রহ করে অভিভাবক পোর্টাল বা হিসাব কাউন্টারে পরিশোধ করুন।";

        await using (var nCmd = new NpgsqlCommand("""
            INSERT INTO comms.notices (
                id, institution_id, branch_id, title_en, title_bn, body_en, body_bn,
                audience_scope, is_pinned, is_published, published_by_user_id)
            VALUES (@id, @inst, @branch, @tEn, @tBn, @bEn, @bBn, 'Guardians', FALSE, TRUE, @uid);
            """, conn, tx))
        {
            nCmd.Parameters.AddWithValue("id", noticeId);
            nCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            nCmd.Parameters.AddWithValue("branch", request.BranchId);
            nCmd.Parameters.AddWithValue("tEn", "Fee Payment Reminder Notice");
            nCmd.Parameters.AddWithValue("tBn", "বকেয়া ফি পরিশোধের স্মারক বিজ্ঞপ্তি");
            nCmd.Parameters.AddWithValue("bEn", bodyEn);
            nCmd.Parameters.AddWithValue("bBn", bodyBn);
            nCmd.Parameters.AddWithValue("uid", currentUser.UserId);
            await nCmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
        return new SendFeeRemindersResponse(updatedCount, noticeId);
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
}
