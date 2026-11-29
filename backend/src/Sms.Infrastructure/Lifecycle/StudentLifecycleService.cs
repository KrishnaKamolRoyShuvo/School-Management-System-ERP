using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using Sms.Application.Common.Exceptions;
using Sms.Application.Common.Interfaces;
using Sms.Application.Lifecycle;
using Sms.Application.Security;
using Sms.Contracts.Lifecycle;
using Sms.Domain.Common;
using Sms.Domain.Lifecycle;
using Sms.Domain.Security;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Sms.Infrastructure.Vault;

namespace Sms.Infrastructure.Lifecycle;

public sealed class StudentLifecycleService(
    SmsDbContext dbContext,
    ICurrentUserContext currentUser,
    INodeConfiguration nodeConfig,
    IBusinessClock clock,
    AesGcmFieldEncryptionService encryptionService) : IStudentLifecycleService
{
    private sealed record EvaluatedImportRow(
        int RowNumber,
        string Fingerprint,
        string NameEn,
        string NameBn,
        DateOnly? DateOfBirth,
        string Gender,
        string BloodGroup,
        string Religion,
        string AddressEn,
        string AddressBn,
        string PhoneE164,
        string? BirthRegNo,
        string? BirthRegBlindHash,
        string Status,
        string? Message);

    public async Task<StudentIdConfigDto> ConfigureStudentIdAsync(ConfigureStudentIdRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.StudentsLifecycleManage);
        var padding = Math.Clamp(request.SequencePadding, 3, 8);
        var template = string.IsNullOrWhiteSpace(request.PatternTemplate)
            ? "{PREFIX}-{BRANCH}-{YEAR}-{SEQ:4}"
            : request.PatternTemplate.Trim();
        var prefix = string.IsNullOrWhiteSpace(request.Prefix) ? "STU" : request.Prefix.Trim().ToUpperInvariant();

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var id = Guid.CreateVersion7();
        await using var cmd = new NpgsqlCommand("""
            INSERT INTO core.student_id_configs (
                id, institution_id, wing_id, pattern_template, prefix, sequence_padding, reset_annually, updated_at
            ) VALUES (
                @id, @inst, @wing, @tpl, @pref, @pad, @rst, NOW()
            )
            ON CONFLICT (institution_id, wing_id) DO UPDATE SET
                pattern_template = EXCLUDED.pattern_template,
                prefix = EXCLUDED.prefix,
                sequence_padding = EXCLUDED.sequence_padding,
                reset_annually = EXCLUDED.reset_annually,
                updated_at = NOW()
            RETURNING id;
            """, conn);
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        cmd.Parameters.AddWithValue("wing", request.WingId);
        cmd.Parameters.AddWithValue("tpl", template);
        cmd.Parameters.AddWithValue("pref", prefix);
        cmd.Parameters.AddWithValue("pad", padding);
        cmd.Parameters.AddWithValue("rst", request.ResetAnnually);
        var savedId = (Guid)(await cmd.ExecuteScalarAsync(ct))!;

        return new StudentIdConfigDto(savedId, request.WingId, template, prefix, padding, request.ResetAnnually);
    }

    public async Task<AllocatedStudentIdDto> AllocateNextStudentIdAsync(AllocateStudentIdRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.StudentsLifecycleManage);
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        var allocated = await AllocateNextStudentIdInTxAsync(conn, tx, currentUser.InstitutionId, request.BranchId, request.WingId, request.AcademicYear, ct);
        await tx.CommitAsync(ct);
        return allocated;
    }

    public async Task<PromotionBatchResultDto> ExecuteSessionRolloverAsync(ExecuteSessionRolloverRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.StudentsLifecycleManage);
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);
        if (request.FromSessionId == request.ToSessionId)
            throw new DomainRuleException("SAME_SESSION", "Target academic session must differ from source session.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        var idemKey = string.IsNullOrWhiteSpace(request.IdempotencyKey) ? null : request.IdempotencyKey.Trim();
        if (idemKey is not null)
        {
            await using (var lockIdem = new NpgsqlCommand(
                "SELECT pg_advisory_xact_lock(hashtextextended('promo_' || @inst::text || '_' || @key, 502));", conn, tx))
            {
                lockIdem.Parameters.AddWithValue("inst", currentUser.InstitutionId);
                lockIdem.Parameters.AddWithValue("key", idemKey);
                await lockIdem.ExecuteNonQueryAsync(ct);
            }

            await using var findCmd = new NpgsqlCommand("""
                SELECT id
                  FROM academics.promotion_batches
                 WHERE institution_id = @inst AND idempotency_key = @key;
                """, conn, tx);
            findCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            findCmd.Parameters.AddWithValue("key", idemKey);
            var existingBatchObj = await findCmd.ExecuteScalarAsync(ct);
            if (existingBatchObj is Guid existingBatchId)
            {
                var replay = await LoadPromotionBatchAsync(conn, tx, existingBatchId, isReplay: true, ct);
                await tx.CommitAsync(ct);
                return replay;
            }
        }

        var batchId = Guid.CreateVersion7();
        await using (var insBatch = new NpgsqlCommand("""
            INSERT INTO academics.promotion_batches (
                id, institution_id, branch_id, from_session_id, to_session_id, idempotency_key, executed_by
            ) VALUES (
                @id, @inst, @branch, @fromSess, @toSess, @key, @actor
            );
            """, conn, tx))
        {
            insBatch.Parameters.AddWithValue("id", batchId);
            insBatch.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            insBatch.Parameters.AddWithValue("branch", request.BranchId);
            insBatch.Parameters.AddWithValue("fromSess", request.FromSessionId);
            insBatch.Parameters.AddWithValue("toSess", request.ToSessionId);
            insBatch.Parameters.Add(new NpgsqlParameter("key", NpgsqlDbType.Varchar) { Value = (object?)idemKey ?? DBNull.Value });
            insBatch.Parameters.AddWithValue("actor", currentUser.UserId);
            await insBatch.ExecuteNonQueryAsync(ct);
        }

        var items = new List<PromotionItemDto>(request.Decisions.Count);
        var promotedCount = 0;
        var repeatedCount = 0;
        var graduatedCount = 0;
        var skippedCount = 0;

        foreach (var decision in request.Decisions)
        {
            Guid sourceEnrollmentId;
            Guid wingId;
            Guid currentClassId;
            Guid? currentGroupId;
            int rollNumber;

            await using (var srcCmd = new NpgsqlCommand("""
                SELECT id, wing_id, class_id, subject_group_id, roll_number
                  FROM academics.enrollments
                 WHERE institution_id = @inst
                   AND branch_id = @branch
                   AND student_id = @sid
                   AND academic_session_id = @fromSess
                   AND status = 'Active'
                 FOR UPDATE;
                """, conn, tx))
            {
                srcCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
                srcCmd.Parameters.AddWithValue("branch", request.BranchId);
                srcCmd.Parameters.AddWithValue("sid", decision.StudentId);
                srcCmd.Parameters.AddWithValue("fromSess", request.FromSessionId);
                await using var r = await srcCmd.ExecuteReaderAsync(ct);
                if (!await r.ReadAsync(ct))
                    throw new DomainRuleException("SOURCE_ENROLLMENT_NOT_FOUND", $"No active enrollment found for student {decision.StudentId} in source session.", 404);

                sourceEnrollmentId = r.GetGuid(0);
                wingId = r.GetGuid(1);
                currentClassId = r.GetGuid(2);
                currentGroupId = r.IsDBNull(3) ? null : r.GetGuid(3);
                rollNumber = r.GetInt32(4);
            }

            if (string.Equals(decision.Action, "Graduate", StringComparison.OrdinalIgnoreCase))
            {
                await using (var closeEnr = new NpgsqlCommand("""
                    UPDATE academics.enrollments
                       SET status = 'Completed', row_version = row_version + 1, updated_at = NOW()
                     WHERE id = @eid;
                    UPDATE people.students
                       SET status = 'Graduated', row_version = row_version + 1, updated_at = NOW()
                     WHERE id = @sid;
                    """, conn, tx))
                {
                    closeEnr.Parameters.AddWithValue("eid", sourceEnrollmentId);
                    closeEnr.Parameters.AddWithValue("sid", decision.StudentId);
                    await closeEnr.ExecuteNonQueryAsync(ct);
                }

                await InsertPromotionItemAsync(conn, tx, batchId, decision.StudentId, sourceEnrollmentId, null, "Graduated", "Graduated out of institution", ct);
                items.Add(new PromotionItemDto(decision.StudentId, sourceEnrollmentId, null, "Graduated", "Graduated out of institution"));
                graduatedCount++;
                continue;
            }

            var isRepeat = string.Equals(decision.Action, "Repeat", StringComparison.OrdinalIgnoreCase);
            if (!isRepeat && !string.Equals(decision.Action, "Promote", StringComparison.OrdinalIgnoreCase))
                throw new DomainRuleException("INVALID_PROMOTION_ACTION", $"Unsupported action '{decision.Action}'. Must be Promote, Repeat, or Graduate.");

            // Check if already enrolled in ToSessionId
            await using (var existsTarget = new NpgsqlCommand("""
                SELECT id
                  FROM academics.enrollments
                 WHERE student_id = @sid AND academic_session_id = @toSess AND status = 'Active';
                """, conn, tx))
            {
                existsTarget.Parameters.AddWithValue("sid", decision.StudentId);
                existsTarget.Parameters.AddWithValue("toSess", request.ToSessionId);
                var existingTarget = await existsTarget.ExecuteScalarAsync(ct);
                if (existingTarget is Guid alreadyEnrId)
                {
                    await InsertPromotionItemAsync(conn, tx, batchId, decision.StudentId, sourceEnrollmentId, alreadyEnrId, "SkippedAlreadyEnrolled", "Already active in target session", ct);
                    items.Add(new PromotionItemDto(decision.StudentId, sourceEnrollmentId, alreadyEnrId, "SkippedAlreadyEnrolled", "Already active in target session"));
                    skippedCount++;
                    continue;
                }
            }

            if (!decision.TargetSectionId.HasValue)
                throw new DomainRuleException("TARGET_SECTION_REQUIRED", "TargetSectionId is required for Promote/Repeat decisions.");

            var targetClassId = decision.TargetClassId ?? currentClassId;
            var targetSectionId = decision.TargetSectionId.Value;
            var targetGroupId = decision.TargetSubjectGroupId ?? currentGroupId;

            await VerifySectionCapacityForUpdateAsync(conn, tx, targetSectionId, request.BranchId, ct);

            await using (var closeSrc = new NpgsqlCommand("""
                UPDATE academics.enrollments
                   SET status = @status, row_version = row_version + 1, updated_at = NOW()
                 WHERE id = @eid;
                """, conn, tx))
            {
                closeSrc.Parameters.AddWithValue("status", isRepeat ? "Repeated" : "Completed");
                closeSrc.Parameters.AddWithValue("eid", sourceEnrollmentId);
                await closeSrc.ExecuteNonQueryAsync(ct);
            }

            var newRoll = await AllocateSectionRollNumberAsync(conn, tx, targetSectionId, request.ToSessionId, rollNumber, ct);
            var targetEnrollmentId = Guid.CreateVersion7();

            await using (var insTarget = new NpgsqlCommand("""
                INSERT INTO academics.enrollments (
                    id, institution_id, branch_id, wing_id, student_id,
                    academic_session_id, class_id, section_id, subject_group_id, roll_number, status, origin_node_id
                ) VALUES (
                    @id, @inst, @branch, @wing, @sid,
                    @sess, @cls, @sec, @grp, @roll, 'Active', @node
                );
                """, conn, tx))
            {
                insTarget.Parameters.AddWithValue("id", targetEnrollmentId);
                insTarget.Parameters.AddWithValue("inst", currentUser.InstitutionId);
                insTarget.Parameters.AddWithValue("branch", request.BranchId);
                insTarget.Parameters.AddWithValue("wing", wingId);
                insTarget.Parameters.AddWithValue("sid", decision.StudentId);
                insTarget.Parameters.AddWithValue("sess", request.ToSessionId);
                insTarget.Parameters.AddWithValue("cls", targetClassId);
                insTarget.Parameters.AddWithValue("sec", targetSectionId);
                insTarget.Parameters.Add(new NpgsqlParameter("grp", NpgsqlDbType.Uuid) { Value = (object?)targetGroupId ?? DBNull.Value });
                insTarget.Parameters.AddWithValue("roll", newRoll);
                insTarget.Parameters.AddWithValue("node", nodeConfig.NodeId);
                await insTarget.ExecuteNonQueryAsync(ct);
            }

            var outcome = isRepeat ? "Repeated" : "Promoted";
            await InsertPromotionItemAsync(conn, tx, batchId, decision.StudentId, sourceEnrollmentId, targetEnrollmentId, outcome, null, ct);
            items.Add(new PromotionItemDto(decision.StudentId, sourceEnrollmentId, targetEnrollmentId, outcome, null));

            if (isRepeat) repeatedCount++; else promotedCount++;
        }

        await tx.CommitAsync(ct);
        return new PromotionBatchResultDto(batchId, promotedCount, repeatedCount, graduatedCount, skippedCount, false, items);
    }

    public async Task<StudentTransferResultDto> TransferSectionAsync(SectionTransferRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.StudentsLifecycleManage);
        if (string.IsNullOrWhiteSpace(request.Reason))
            throw new DomainRuleException("TRANSFER_REASON_REQUIRED", "A transfer reason is required.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        Guid sourceEnrollmentId;
        Guid branchId;
        Guid wingId;
        Guid classId;
        Guid fromSectionId;
        Guid? groupId;

        await using (var srcCmd = new NpgsqlCommand("""
            SELECT id, branch_id, wing_id, class_id, section_id, subject_group_id
              FROM academics.enrollments
             WHERE institution_id = @inst
               AND student_id = @sid
               AND academic_session_id = @sess
               AND status = 'Active'
             FOR UPDATE;
            """, conn, tx))
        {
            srcCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            srcCmd.Parameters.AddWithValue("sid", request.StudentId);
            srcCmd.Parameters.AddWithValue("sess", request.AcademicSessionId);
            await using var r = await srcCmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new DomainRuleException("ACTIVE_ENROLLMENT_NOT_FOUND", "Active enrollment not found.", 404);

            sourceEnrollmentId = r.GetGuid(0);
            branchId = r.GetGuid(1);
            wingId = r.GetGuid(2);
            classId = r.GetGuid(3);
            fromSectionId = r.GetGuid(4);
            groupId = r.IsDBNull(5) ? null : r.GetGuid(5);
        }

        if (!currentUser.CanAccessBranch(branchId))
            throw new DomainRuleException("NOT_FOUND", "Student enrollment not found.", 404);
        if (fromSectionId == request.TargetSectionId)
            throw new DomainRuleException("SAME_SECTION", "Target section must be different from current section.");

        await VerifySectionCapacityForUpdateAsync(conn, tx, request.TargetSectionId, branchId, ct);

        await using (var closeCmd = new NpgsqlCommand("""
            UPDATE academics.enrollments
               SET status = 'Transferred', row_version = row_version + 1, updated_at = NOW()
             WHERE id = @eid;
            """, conn, tx))
        {
            closeCmd.Parameters.AddWithValue("eid", sourceEnrollmentId);
            await closeCmd.ExecuteNonQueryAsync(ct);
        }

        var newRoll = await AllocateSectionRollNumberAsync(conn, tx, request.TargetSectionId, request.AcademicSessionId, null, ct);
        var targetEnrollmentId = Guid.CreateVersion7();

        await using (var insEnr = new NpgsqlCommand("""
            INSERT INTO academics.enrollments (
                id, institution_id, branch_id, wing_id, student_id,
                academic_session_id, class_id, section_id, subject_group_id, roll_number, status, origin_node_id
            ) VALUES (
                @id, @inst, @branch, @wing, @sid,
                @sess, @cls, @sec, @grp, @roll, 'Active', @node
            );
            """, conn, tx))
        {
            insEnr.Parameters.AddWithValue("id", targetEnrollmentId);
            insEnr.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            insEnr.Parameters.AddWithValue("branch", branchId);
            insEnr.Parameters.AddWithValue("wing", wingId);
            insEnr.Parameters.AddWithValue("sid", request.StudentId);
            insEnr.Parameters.AddWithValue("sess", request.AcademicSessionId);
            insEnr.Parameters.AddWithValue("cls", classId);
            insEnr.Parameters.AddWithValue("sec", request.TargetSectionId);
            insEnr.Parameters.Add(new NpgsqlParameter("grp", NpgsqlDbType.Uuid) { Value = (object?)groupId ?? DBNull.Value });
            insEnr.Parameters.AddWithValue("roll", newRoll);
            insEnr.Parameters.AddWithValue("node", nodeConfig.NodeId);
            await insEnr.ExecuteNonQueryAsync(ct);
        }

        var transferId = Guid.CreateVersion7();
        await using (var insTr = new NpgsqlCommand("""
            INSERT INTO academics.student_transfers (
                id, institution_id, student_id, transfer_type, from_branch_id, to_branch_id,
                from_section_id, to_section_id, source_enrollment_id, target_enrollment_id, reason, processed_by
            ) VALUES (
                @id, @inst, @sid, 'Section', @fromB, @toB, @fromS, @toS, @srcE, @tgtE, @reason, @actor
            );
            """, conn, tx))
        {
            insTr.Parameters.AddWithValue("id", transferId);
            insTr.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            insTr.Parameters.AddWithValue("sid", request.StudentId);
            insTr.Parameters.AddWithValue("fromB", branchId);
            insTr.Parameters.AddWithValue("toB", branchId);
            insTr.Parameters.AddWithValue("fromS", fromSectionId);
            insTr.Parameters.AddWithValue("toS", request.TargetSectionId);
            insTr.Parameters.AddWithValue("srcE", sourceEnrollmentId);
            insTr.Parameters.AddWithValue("tgtE", targetEnrollmentId);
            insTr.Parameters.AddWithValue("reason", request.Reason.Trim());
            insTr.Parameters.AddWithValue("actor", currentUser.UserId);
            await insTr.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);

        var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vault.AppendAsync(conn, new VaultAuditEntryInput(
            currentUser.InstitutionId, branchId, currentUser.UserId, "STUDENT_SECTION_TRANSFERRED",
            "Student", request.StudentId.ToString(), currentUser.ClientIp,
            $$"""{"transferId":"{{transferId}}","toSection":"{{request.TargetSectionId}}"}"""), ct);

        return new StudentTransferResultDto(transferId, request.StudentId, "Section", branchId, request.TargetSectionId, targetEnrollmentId, newRoll);
    }

    public async Task<StudentTransferResultDto> TransferBranchAsync(BranchTransferRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.StudentsLifecycleManage);
        if (string.IsNullOrWhiteSpace(request.Reason))
            throw new DomainRuleException("TRANSFER_REASON_REQUIRED", "A transfer reason is required.");
        if (!currentUser.CanAccessBranch(request.TargetBranchId))
            throw new DomainRuleException("NOT_FOUND", "Target branch not found.", 404);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        Guid sourceEnrollmentId;
        Guid fromBranchId;
        Guid wingId;
        Guid fromSectionId;
        Guid? groupId;

        await using (var srcCmd = new NpgsqlCommand("""
            SELECT id, branch_id, wing_id, section_id, subject_group_id
              FROM academics.enrollments
             WHERE institution_id = @inst
               AND student_id = @sid
               AND status = 'Active'
             ORDER BY created_at DESC
             LIMIT 1
             FOR UPDATE;
            """, conn, tx))
        {
            srcCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            srcCmd.Parameters.AddWithValue("sid", request.StudentId);
            await using var r = await srcCmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new DomainRuleException("ACTIVE_ENROLLMENT_NOT_FOUND", "Active enrollment not found.", 404);

            sourceEnrollmentId = r.GetGuid(0);
            fromBranchId = r.GetGuid(1);
            wingId = r.GetGuid(2);
            fromSectionId = r.GetGuid(3);
            groupId = r.IsDBNull(4) ? null : r.GetGuid(4);
        }

        if (!currentUser.CanAccessBranch(fromBranchId))
            throw new DomainRuleException("NOT_FOUND", "Student enrollment not found.", 404);
        if (fromBranchId == request.TargetBranchId)
            throw new DomainRuleException("SAME_BRANCH", "Target branch must differ from current branch.");

        await VerifySectionCapacityForUpdateAsync(conn, tx, request.TargetSectionId, request.TargetBranchId, ct);

        await using (var closeCmd = new NpgsqlCommand("""
            UPDATE academics.enrollments
               SET status = 'Transferred', row_version = row_version + 1, updated_at = NOW()
             WHERE id = @eid;
            UPDATE people.students
               SET branch_id = @toBranch, row_version = row_version + 1, updated_at = NOW()
             WHERE id = @sid AND institution_id = @inst;
            """, conn, tx))
        {
            closeCmd.Parameters.AddWithValue("eid", sourceEnrollmentId);
            closeCmd.Parameters.AddWithValue("toBranch", request.TargetBranchId);
            closeCmd.Parameters.AddWithValue("sid", request.StudentId);
            closeCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await closeCmd.ExecuteNonQueryAsync(ct);
        }

        var newRoll = await AllocateSectionRollNumberAsync(conn, tx, request.TargetSectionId, request.TargetAcademicSessionId, null, ct);
        var targetEnrollmentId = Guid.CreateVersion7();

        await using (var insEnr = new NpgsqlCommand("""
            INSERT INTO academics.enrollments (
                id, institution_id, branch_id, wing_id, student_id,
                academic_session_id, class_id, section_id, subject_group_id, roll_number, status, origin_node_id
            ) VALUES (
                @id, @inst, @branch, @wing, @sid,
                @sess, @cls, @sec, @grp, @roll, 'Active', @node
            );
            """, conn, tx))
        {
            insEnr.Parameters.AddWithValue("id", targetEnrollmentId);
            insEnr.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            insEnr.Parameters.AddWithValue("branch", request.TargetBranchId);
            insEnr.Parameters.AddWithValue("wing", wingId);
            insEnr.Parameters.AddWithValue("sid", request.StudentId);
            insEnr.Parameters.AddWithValue("sess", request.TargetAcademicSessionId);
            insEnr.Parameters.AddWithValue("cls", request.TargetClassId);
            insEnr.Parameters.AddWithValue("sec", request.TargetSectionId);
            insEnr.Parameters.Add(new NpgsqlParameter("grp", NpgsqlDbType.Uuid) { Value = (object?)groupId ?? DBNull.Value });
            insEnr.Parameters.AddWithValue("roll", newRoll);
            insEnr.Parameters.AddWithValue("node", nodeConfig.NodeId);
            await insEnr.ExecuteNonQueryAsync(ct);
        }

        var transferId = Guid.CreateVersion7();
        await using (var insTr = new NpgsqlCommand("""
            INSERT INTO academics.student_transfers (
                id, institution_id, student_id, transfer_type, from_branch_id, to_branch_id,
                from_section_id, to_section_id, source_enrollment_id, target_enrollment_id, reason, processed_by
            ) VALUES (
                @id, @inst, @sid, 'Branch', @fromB, @toB, @fromS, @toS, @srcE, @tgtE, @reason, @actor
            );
            """, conn, tx))
        {
            insTr.Parameters.AddWithValue("id", transferId);
            insTr.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            insTr.Parameters.AddWithValue("sid", request.StudentId);
            insTr.Parameters.AddWithValue("fromB", fromBranchId);
            insTr.Parameters.AddWithValue("toB", request.TargetBranchId);
            insTr.Parameters.AddWithValue("fromS", fromSectionId);
            insTr.Parameters.AddWithValue("toS", request.TargetSectionId);
            insTr.Parameters.AddWithValue("srcE", sourceEnrollmentId);
            insTr.Parameters.AddWithValue("tgtE", targetEnrollmentId);
            insTr.Parameters.AddWithValue("reason", request.Reason.Trim());
            insTr.Parameters.AddWithValue("actor", currentUser.UserId);
            await insTr.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);

        var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vault.AppendAsync(conn, new VaultAuditEntryInput(
            currentUser.InstitutionId, request.TargetBranchId, currentUser.UserId, "STUDENT_BRANCH_TRANSFERRED",
            "Student", request.StudentId.ToString(), currentUser.ClientIp,
            $$"""{"transferId":"{{transferId}}","fromBranch":"{{fromBranchId}}","toBranch":"{{request.TargetBranchId}}"}"""), ct);

        return new StudentTransferResultDto(transferId, request.StudentId, "Branch", request.TargetBranchId, request.TargetSectionId, targetEnrollmentId, newRoll);
    }

    public async Task<TcWithdrawalDto> IssueTcWithdrawalAsync(IssueTcWithdrawalRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.StudentsLifecycleManage);
        if (request.WithdrawalType is not ("Transferred" or "Withdrawn"))
            throw new DomainRuleException("INVALID_WITHDRAWAL_TYPE", "WithdrawalType must be 'Transferred' or 'Withdrawn'.");
        if (string.IsNullOrWhiteSpace(request.Reason))
            throw new DomainRuleException("WITHDRAWAL_REASON_REQUIRED", "A withdrawal/TC reason is required.");

        var clearance = TcClearanceEvaluator.Evaluate(new TcClearanceInput(
            request.OutstandingDuesBdt, request.LibraryCleared, request.AssetCleared, request.PrincipalOverrideReason));
        if (!clearance.IsCleared)
            throw new ConflictDomainException("CLEARANCE_PENDING", string.Join(" ", clearance.BlockingReasons));

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        Guid branchId;
        string branchCode;
        await using (var stCmd = new NpgsqlCommand("""
            SELECT s.branch_id, b.branch_code
              FROM people.students s
              JOIN core.branches b ON b.id = s.branch_id
             WHERE s.id = @sid AND s.institution_id = @inst
             FOR UPDATE OF s;
            """, conn, tx))
        {
            stCmd.Parameters.AddWithValue("sid", request.StudentId);
            stCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await stCmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new DomainRuleException("STUDENT_NOT_FOUND", "Student not found.", 404);
            branchId = r.GetGuid(0);
            branchCode = r.GetString(1);
        }

        if (!currentUser.CanAccessBranch(branchId))
            throw new DomainRuleException("NOT_FOUND", "Student not found.", 404);

        await using (var lockTc = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended('tc_' || @bcode, 503));", conn, tx))
        {
            lockTc.Parameters.AddWithValue("bcode", branchCode);
            await lockTc.ExecuteNonQueryAsync(ct);
        }

        long nextSeq;
        await using (var seqCmd = new NpgsqlCommand(
            "SELECT COUNT(*) + 1 FROM people.tc_withdrawals WHERE branch_id = @branch;", conn, tx))
        {
            seqCmd.Parameters.AddWithValue("branch", branchId);
            nextSeq = (long)(await seqCmd.ExecuteScalarAsync(ct))!;
        }

        var tcNumber = $"TC-{branchCode}-{nextSeq:D6}";
        var withdrawalId = Guid.CreateVersion7();

        await using (var updCmd = new NpgsqlCommand("""
            UPDATE people.students
               SET status = @status, row_version = row_version + 1, updated_at = NOW()
             WHERE id = @sid;
            UPDATE academics.enrollments
               SET status = @status, row_version = row_version + 1, updated_at = NOW()
             WHERE student_id = @sid AND status = 'Active';
            """, conn, tx))
        {
            updCmd.Parameters.AddWithValue("status", request.WithdrawalType);
            updCmd.Parameters.AddWithValue("sid", request.StudentId);
            await updCmd.ExecuteNonQueryAsync(ct);
        }

        DateTimeOffset issuedAt;
        await using (var insTc = new NpgsqlCommand("""
            INSERT INTO people.tc_withdrawals (
                id, institution_id, branch_id, student_id, tc_number, withdrawal_type,
                reason, outstanding_dues_bdt, library_cleared, asset_cleared, principal_override_reason, issued_by
            ) VALUES (
                @id, @inst, @branch, @sid, @tc, @wtype, @reason, @dues, @lib, @asset, @ovr, @actor
            )
            RETURNING issued_at;
            """, conn, tx))
        {
            insTc.Parameters.AddWithValue("id", withdrawalId);
            insTc.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            insTc.Parameters.AddWithValue("branch", branchId);
            insTc.Parameters.AddWithValue("sid", request.StudentId);
            insTc.Parameters.AddWithValue("tc", tcNumber);
            insTc.Parameters.AddWithValue("wtype", request.WithdrawalType);
            insTc.Parameters.AddWithValue("reason", request.Reason.Trim());
            insTc.Parameters.AddWithValue("dues", request.OutstandingDuesBdt);
            insTc.Parameters.AddWithValue("lib", request.LibraryCleared);
            insTc.Parameters.AddWithValue("asset", request.AssetCleared);
            insTc.Parameters.Add(new NpgsqlParameter("ovr", NpgsqlDbType.Text) { Value = (object?)request.PrincipalOverrideReason?.Trim() ?? DBNull.Value });
            insTc.Parameters.AddWithValue("actor", currentUser.UserId);
            await using var r = await insTc.ExecuteReaderAsync(ct);
            await r.ReadAsync(ct);
            issuedAt = r.GetFieldValue<DateTimeOffset>(0);
        }

        await tx.CommitAsync(ct);

        var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vault.AppendAsync(conn, new VaultAuditEntryInput(
            currentUser.InstitutionId, branchId, currentUser.UserId, "STUDENT_TC_ISSUED",
            "TcWithdrawal", withdrawalId.ToString(), currentUser.ClientIp,
            $$"""{"tcNumber":"{{tcNumber}}","type":"{{request.WithdrawalType}}","override":{{clearance.UsedOverride.ToString().ToLowerInvariant()}}}"""), ct);

        return new TcWithdrawalDto(withdrawalId, request.StudentId, tcNumber, request.WithdrawalType, clearance.UsedOverride, issuedAt);
    }

    public async Task<IReadOnlyList<DuplicatePersonMatchDto>> ScanDuplicatePersonsAsync(DuplicateScanRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.StudentsLifecycleManage);

        var bcnHash = string.IsNullOrWhiteSpace(request.BirthRegistrationNumber)
            ? null
            : encryptionService.ComputeBlindHash(request.BirthRegistrationNumber.Trim());
        var incoming = new DuplicateCandidate(request.NameEn, request.DateOfBirth, request.PhoneE164, bcnHash);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand("""
            SELECT p.id, s.id, p.name_en, p.date_of_birth, p.phone_e164, p.birth_reg_blind_hash
              FROM people.persons p
              LEFT JOIN people.students s ON s.person_id = p.id
             WHERE p.institution_id = @inst
               AND (
                   (CAST(@bcnHash AS CHAR(64)) IS NOT NULL AND p.birth_reg_blind_hash = CAST(@bcnHash AS CHAR(64)))
                   OR p.date_of_birth = @dob
                   OR p.phone_e164 = @phone
               );
            """, conn);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
        cmd.Parameters.Add(new NpgsqlParameter("bcnHash", NpgsqlDbType.Text) { Value = (object?)bcnHash ?? DBNull.Value });
        cmd.Parameters.AddWithValue("dob", request.DateOfBirth);
        cmd.Parameters.AddWithValue("phone", request.PhoneE164.Trim());

        var matches = new List<DuplicatePersonMatchDto>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var existing = new DuplicateCandidate(
                r.GetString(2),
                r.GetFieldValue<DateOnly>(3),
                r.GetString(4),
                r.IsDBNull(5) ? null : r.GetString(5));
            var score = DuplicatePersonDetector.EvaluateMatch(incoming, existing);
            if (score is not null)
            {
                matches.Add(new DuplicatePersonMatchDto(
                    r.GetGuid(0),
                    r.IsDBNull(1) ? null : r.GetGuid(1),
                    existing.NameEn,
                    existing.DateOfBirth,
                    score.ConfidencePercent,
                    score.MatchReason));
            }
        }

        return matches.OrderByDescending(m => m.ConfidencePercent).ToList();
    }

    public async Task<BulkImportResultDto> DryRunImportAsync(BulkImportStudentsRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.StudentsLifecycleManage);
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        var evaluated = await EvaluateCsvRowsAsync(conn, tx: null, request.CsvContent, ct);

        var valid = evaluated.Count(r => r.Status == "Valid");
        var dups = evaluated.Count(r => r.Status is "DuplicateExisting" or "DuplicateInFile");
        var invalid = evaluated.Count(r => r.Status == "Invalid");

        return new BulkImportResultDto(
            Guid.CreateVersion7(),
            "DryRun",
            false,
            evaluated.Count,
            valid,
            dups,
            invalid,
            0,
            evaluated.Select(r => new ImportRowOutcomeDto(r.RowNumber, r.NameEn, r.Status, r.Message, null)).ToList());
    }

    public async Task<BulkImportResultDto> CommitImportAsync(BulkImportStudentsRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.StudentsLifecycleManage);
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);
        if (string.IsNullOrWhiteSpace(request.IdempotencyKey))
            throw new DomainRuleException("IDEMPOTENCY_KEY_REQUIRED", "An idempotencyKey is required for commit imports.");

        var idemKey = request.IdempotencyKey.Trim();

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        await using (var lockCmd = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended('import_' || @inst::text || '_' || @key, 504));", conn, tx))
        {
            lockCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            lockCmd.Parameters.AddWithValue("key", idemKey);
            await lockCmd.ExecuteNonQueryAsync(ct);
        }

        // Idempotent replay check
        await using (var findCmd = new NpgsqlCommand("""
            SELECT id
              FROM core.import_batches
             WHERE institution_id = @inst AND idempotency_key = @key;
            """, conn, tx))
        {
            findCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            findCmd.Parameters.AddWithValue("key", idemKey);
            var existingObj = await findCmd.ExecuteScalarAsync(ct);
            if (existingObj is Guid existingBatchId)
            {
                var replay = await LoadImportBatchAsync(conn, tx, existingBatchId, isReplay: true, ct);
                await tx.CommitAsync(ct);
                return replay;
            }
        }

        var evaluated = await EvaluateCsvRowsAsync(conn, tx, request.CsvContent, ct);
        var batchId = Guid.CreateVersion7();

        var validCount = evaluated.Count(r => r.Status == "Valid");
        var dupCount = evaluated.Count(r => r.Status is "DuplicateExisting" or "DuplicateInFile");
        var invalidCount = evaluated.Count(r => r.Status == "Invalid");
        var importedCount = 0;

        await using (var insBatch = new NpgsqlCommand("""
            INSERT INTO core.import_batches (
                id, institution_id, branch_id, wing_id, idempotency_key, mode,
                total_rows, valid_rows, duplicate_rows, invalid_rows, imported_count, created_by
            ) VALUES (
                @id, @inst, @branch, @wing, @key, 'Committed',
                @tot, @val, @dup, @inv, 0, @actor
            );
            """, conn, tx))
        {
            insBatch.Parameters.AddWithValue("id", batchId);
            insBatch.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            insBatch.Parameters.AddWithValue("branch", request.BranchId);
            insBatch.Parameters.AddWithValue("wing", request.WingId);
            insBatch.Parameters.AddWithValue("key", idemKey);
            insBatch.Parameters.AddWithValue("tot", evaluated.Count);
            insBatch.Parameters.AddWithValue("val", validCount);
            insBatch.Parameters.AddWithValue("dup", dupCount);
            insBatch.Parameters.AddWithValue("inv", invalidCount);
            insBatch.Parameters.AddWithValue("actor", currentUser.UserId);
            await insBatch.ExecuteNonQueryAsync(ct);
        }

        var outcomes = new List<ImportRowOutcomeDto>(evaluated.Count);
        foreach (var row in evaluated)
        {
            Guid? createdStudentId = null;
            var finalStatus = row.Status;
            var finalMsg = row.Message;

            if (row.Status == "Valid" && row.DateOfBirth.HasValue)
            {
                var personId = Guid.CreateVersion7();
                byte[]? bcnEnc = string.IsNullOrWhiteSpace(row.BirthRegNo) ? null : encryptionService.Encrypt(row.BirthRegNo);

                await using (var pCmd = new NpgsqlCommand("""
                    INSERT INTO people.persons (
                        id, institution_id, name_en, name_bn, date_of_birth, gender, blood_group, religion,
                        address_en, address_bn, phone_e164, birth_reg_encrypted, birth_reg_blind_hash
                    ) VALUES (
                        @id, @inst, @en, @bn, @dob, @gen, @bg, @rel,
                        @addrEn, @addrBn, @phone, @bcnEnc, @bcnHash
                    );
                    """, conn, tx))
                {
                    pCmd.Parameters.AddWithValue("id", personId);
                    pCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
                    pCmd.Parameters.AddWithValue("en", row.NameEn);
                    pCmd.Parameters.AddWithValue("bn", row.NameBn);
                    pCmd.Parameters.AddWithValue("dob", row.DateOfBirth.Value);
                    pCmd.Parameters.AddWithValue("gen", row.Gender);
                    pCmd.Parameters.AddWithValue("bg", row.BloodGroup);
                    pCmd.Parameters.AddWithValue("rel", row.Religion);
                    pCmd.Parameters.AddWithValue("addrEn", row.AddressEn);
                    pCmd.Parameters.AddWithValue("addrBn", row.AddressBn);
                    pCmd.Parameters.AddWithValue("phone", row.PhoneE164);
                    pCmd.Parameters.Add(new NpgsqlParameter("bcnEnc", NpgsqlDbType.Bytea) { Value = (object?)bcnEnc ?? DBNull.Value });
                    pCmd.Parameters.Add(new NpgsqlParameter("bcnHash", NpgsqlDbType.Char) { Value = (object?)row.BirthRegBlindHash ?? DBNull.Value });
                    await pCmd.ExecuteNonQueryAsync(ct);
                }

                var allocatedId = await AllocateNextStudentIdInTxAsync(conn, tx, currentUser.InstitutionId, request.BranchId, request.WingId, academicYear: null, ct);
                createdStudentId = Guid.CreateVersion7();

                await using (var sCmd = new NpgsqlCommand("""
                    INSERT INTO people.students (
                        id, institution_id, branch_id, wing_id, person_id, student_code, status, origin_node_id
                    ) VALUES (
                        @id, @inst, @branch, @wing, @pid, @code, 'Active', @node
                    );
                    """, conn, tx))
                {
                    sCmd.Parameters.AddWithValue("id", createdStudentId.Value);
                    sCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
                    sCmd.Parameters.AddWithValue("branch", request.BranchId);
                    sCmd.Parameters.AddWithValue("wing", request.WingId);
                    sCmd.Parameters.AddWithValue("pid", personId);
                    sCmd.Parameters.AddWithValue("code", allocatedId.StudentCode);
                    sCmd.Parameters.AddWithValue("node", nodeConfig.NodeId);
                    await sCmd.ExecuteNonQueryAsync(ct);
                }

                finalStatus = "Imported";
                finalMsg = allocatedId.StudentCode;
                importedCount++;
            }

            await using (var rCmd = new NpgsqlCommand("""
                INSERT INTO core.import_batch_rows (
                    id, batch_id, row_number, row_fingerprint, student_name_en, status, message, created_student_id
                ) VALUES (
                    @id, @bid, @rnum, @fp, @name, @st, @msg, @sid
                );
                """, conn, tx))
            {
                rCmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
                rCmd.Parameters.AddWithValue("bid", batchId);
                rCmd.Parameters.AddWithValue("rnum", row.RowNumber);
                rCmd.Parameters.AddWithValue("fp", row.Fingerprint);
                rCmd.Parameters.AddWithValue("name", row.NameEn);
                rCmd.Parameters.AddWithValue("st", finalStatus);
                rCmd.Parameters.Add(new NpgsqlParameter("msg", NpgsqlDbType.Text) { Value = (object?)finalMsg ?? DBNull.Value });
                rCmd.Parameters.Add(new NpgsqlParameter("sid", NpgsqlDbType.Uuid) { Value = (object?)createdStudentId ?? DBNull.Value });
                await rCmd.ExecuteNonQueryAsync(ct);
            }

            outcomes.Add(new ImportRowOutcomeDto(row.RowNumber, row.NameEn, finalStatus, finalMsg, createdStudentId));
        }

        await using (var updBatch = new NpgsqlCommand(
            "UPDATE core.import_batches SET imported_count = @cnt WHERE id = @bid;", conn, tx))
        {
            updBatch.Parameters.AddWithValue("cnt", importedCount);
            updBatch.Parameters.AddWithValue("bid", batchId);
            await updBatch.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);

        var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vault.AppendAsync(conn, new VaultAuditEntryInput(
            currentUser.InstitutionId, request.BranchId, currentUser.UserId, "STUDENT_BULK_IMPORT_COMMITTED",
            "ImportBatch", batchId.ToString(), currentUser.ClientIp,
            $$"""{"total":{{evaluated.Count}},"imported":{{importedCount}},"duplicates":{{dupCount}}}"""), ct);

        return new BulkImportResultDto(batchId, "Committed", false, evaluated.Count, validCount, dupCount, invalidCount, importedCount, outcomes);
    }

    private async Task<AllocatedStudentIdDto> AllocateNextStudentIdInTxAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        Guid institutionId,
        Guid branchId,
        Guid wingId,
        int? academicYear,
        CancellationToken ct)
    {
        string branchCode;
        await using (var bCmd = new NpgsqlCommand(
            "SELECT branch_code FROM core.branches WHERE id = @bid AND institution_id = @inst;", conn, tx))
        {
            bCmd.Parameters.AddWithValue("bid", branchId);
            bCmd.Parameters.AddWithValue("inst", institutionId);
            var obj = await bCmd.ExecuteScalarAsync(ct);
            if (obj is not string bc)
                throw new DomainRuleException("BRANCH_NOT_FOUND", "Branch not found.", 404);
            branchCode = bc;
        }

        string wingCode;
        await using (var wCmd = new NpgsqlCommand(
            "SELECT code FROM core.academic_wings WHERE id = @wid AND institution_id = @inst;", conn, tx))
        {
            wCmd.Parameters.AddWithValue("wid", wingId);
            wCmd.Parameters.AddWithValue("inst", institutionId);
            var obj = await wCmd.ExecuteScalarAsync(ct);
            if (obj is not string wc)
                throw new DomainRuleException("WING_NOT_FOUND", "Academic wing not found.", 404);
            wingCode = wc;
        }

        var template = "{PREFIX}-{BRANCH}-{YEAR}-{SEQ:4}";
        var prefix = "STU";
        var padding = 4;
        var resetAnnually = true;

        await using (var cfgCmd = new NpgsqlCommand("""
            SELECT pattern_template, prefix, sequence_padding, reset_annually
              FROM core.student_id_configs
             WHERE institution_id = @inst AND wing_id = @wid;
            """, conn, tx))
        {
            cfgCmd.Parameters.AddWithValue("inst", institutionId);
            cfgCmd.Parameters.AddWithValue("wid", wingId);
            await using var r = await cfgCmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct))
            {
                template = r.GetString(0);
                prefix = r.GetString(1);
                padding = r.GetInt32(2);
                resetAnnually = r.GetBoolean(3);
            }
        }

        var year = academicYear ?? clock.GetBusinessDate().Year;
        var scopeYear = resetAnnually ? year : 0;

        await using (var lockCmd = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended('stuid_' || @inst::text || '_' || @wid::text || '_' || @bc || '_' || @sy::text, 501));", conn, tx))
        {
            lockCmd.Parameters.AddWithValue("inst", institutionId);
            lockCmd.Parameters.AddWithValue("wid", wingId);
            lockCmd.Parameters.AddWithValue("bc", branchCode);
            lockCmd.Parameters.AddWithValue("sy", scopeYear);
            await lockCmd.ExecuteNonQueryAsync(ct);
        }

        long nextSeq;
        string formatted;
        while (true)
        {
            await using (var seqCmd = new NpgsqlCommand("""
                INSERT INTO core.student_id_counters (institution_id, wing_id, branch_code, scope_year, last_sequence)
                VALUES (@inst, @wid, @bc, @sy, 1)
                ON CONFLICT (institution_id, wing_id, branch_code, scope_year)
                DO UPDATE SET last_sequence = core.student_id_counters.last_sequence + 1
                RETURNING last_sequence;
                """, conn, tx))
            {
                seqCmd.Parameters.AddWithValue("inst", institutionId);
                seqCmd.Parameters.AddWithValue("wid", wingId);
                seqCmd.Parameters.AddWithValue("bc", branchCode);
                seqCmd.Parameters.AddWithValue("sy", scopeYear);
                nextSeq = (long)(await seqCmd.ExecuteScalarAsync(ct))!;
            }

            formatted = StudentIdFormatter.Format(new StudentIdPatternInput(
                template, prefix, branchCode, wingCode, year, nextSeq, padding));

            await using var existsCmd = new NpgsqlCommand("""
                SELECT 1 FROM people.students
                 WHERE institution_id = @inst AND student_code = @code
                 LIMIT 1;
                """, conn, tx);
            existsCmd.Parameters.AddWithValue("inst", institutionId);
            existsCmd.Parameters.AddWithValue("code", formatted);
            var collision = await existsCmd.ExecuteScalarAsync(ct);
            if (collision is null)
                break;
        }

        return new AllocatedStudentIdDto(formatted, nextSeq, scopeYear);
    }

    private async Task<List<EvaluatedImportRow>> EvaluateCsvRowsAsync(
        NpgsqlConnection conn, NpgsqlTransaction? tx, string csvContent, CancellationToken ct)
    {
        var parsedRows = TabularImportParser.ParseCsv(csvContent);

        var existingPersons = new List<DuplicateCandidate>();
        await using (var exCmd = new NpgsqlCommand("""
            SELECT name_en, date_of_birth, phone_e164, birth_reg_blind_hash
              FROM people.persons
             WHERE institution_id = @inst;
            """, conn, tx))
        {
            exCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await exCmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                existingPersons.Add(new DuplicateCandidate(
                    r.GetString(0),
                    r.GetFieldValue<DateOnly>(1),
                    r.GetString(2),
                    r.IsDBNull(3) ? null : r.GetString(3)));
            }
        }

        var seenBcnHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenSignatures = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var results = new List<EvaluatedImportRow>(parsedRows.Count);

        for (var i = 0; i < parsedRows.Count; i++)
        {
            var rowNum = i + 1;
            var dict = parsedRows[i];

            string Get(string key) => dict.TryGetValue(key, out var val) ? val.Trim() : string.Empty;

            var nameEn = Get("name_en");
            var nameBn = string.IsNullOrWhiteSpace(Get("name_bn")) ? nameEn : Get("name_bn");
            var dobRaw = Get("date_of_birth");
            var gender = string.IsNullOrWhiteSpace(Get("gender")) ? "Male" : Get("gender");
            var bloodGroup = string.IsNullOrWhiteSpace(Get("blood_group")) ? "Unknown" : Get("blood_group");
            var religion = string.IsNullOrWhiteSpace(Get("religion")) ? "Islam" : Get("religion");
            var addressEn = string.IsNullOrWhiteSpace(Get("address_en")) ? "Dhaka" : Get("address_en");
            var addressBn = string.IsNullOrWhiteSpace(Get("address_bn")) ? "ঢাকা" : Get("address_bn");
            var phone = Get("phone_e164");
            var bcn = Get("birth_reg_no");
            var bcnHash = string.IsNullOrWhiteSpace(bcn) ? null : encryptionService.ComputeBlindHash(bcn);

            var canonical = $"{nameEn}|{dobRaw}|{phone}|{bcn}";
            var fingerprint = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));

            if (string.IsNullOrWhiteSpace(nameEn) || string.IsNullOrWhiteSpace(phone) ||
                !DateOnly.TryParseExact(dobRaw, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dob))
            {
                results.Add(new EvaluatedImportRow(
                    rowNum, fingerprint, nameEn, nameBn, null, gender, bloodGroup, religion,
                    addressEn, addressBn, phone, bcn, bcnHash, "Invalid",
                    "Required fields missing or date_of_birth not in YYYY-MM-DD format."));
                continue;
            }

            if (gender is not ("Male" or "Female" or "Other"))
            {
                results.Add(new EvaluatedImportRow(
                    rowNum, fingerprint, nameEn, nameBn, dob, gender, bloodGroup, religion,
                    addressEn, addressBn, phone, bcn, bcnHash, "Invalid",
                    "Gender must be Male, Female, or Other."));
                continue;
            }

            var inFileSig = $"{DuplicatePersonDetector.NormalizeName(nameEn)}|{dob:yyyy-MM-dd}|{DuplicatePersonDetector.NormalizePhone(phone)}";
            if ((bcnHash is not null && !seenBcnHashes.Add(bcnHash)) || !seenSignatures.Add(inFileSig))
            {
                results.Add(new EvaluatedImportRow(
                    rowNum, fingerprint, nameEn, nameBn, dob, gender, bloodGroup, religion,
                    addressEn, addressBn, phone, bcn, bcnHash, "DuplicateInFile",
                    "Duplicate student row within the same import file."));
                continue;
            }

            var candidate = new DuplicateCandidate(nameEn, dob, phone, bcnHash);
            var dbMatch = existingPersons
                .Select(e => DuplicatePersonDetector.EvaluateMatch(candidate, e))
                .FirstOrDefault(m => m is not null);

            if (dbMatch is not null)
            {
                results.Add(new EvaluatedImportRow(
                    rowNum, fingerprint, nameEn, nameBn, dob, gender, bloodGroup, religion,
                    addressEn, addressBn, phone, bcn, bcnHash, "DuplicateExisting",
                    $"Matches existing person ({dbMatch.ConfidencePercent}%: {dbMatch.MatchReason})."));
                continue;
            }

            results.Add(new EvaluatedImportRow(
                rowNum, fingerprint, nameEn, nameBn, dob, gender, bloodGroup, religion,
                addressEn, addressBn, phone, bcn, bcnHash, "Valid", null));
        }

        return results;
    }

    private async Task VerifySectionCapacityForUpdateAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, Guid sectionId, Guid expectedBranchId, CancellationToken ct)
    {
        int capacity;
        await using (var secCmd = new NpgsqlCommand("""
            SELECT capacity
              FROM academics.sections
             WHERE id = @sec AND branch_id = @branch AND institution_id = @inst
             FOR UPDATE;
            """, conn, tx))
        {
            secCmd.Parameters.AddWithValue("sec", sectionId);
            secCmd.Parameters.AddWithValue("branch", expectedBranchId);
            secCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            var obj = await secCmd.ExecuteScalarAsync(ct);
            if (obj is not int cap)
                throw new DomainRuleException("TARGET_SECTION_NOT_FOUND", "Target section not found in branch.", 404);
            capacity = cap;
        }

        await using var cntCmd = new NpgsqlCommand(
            "SELECT COUNT(*) FROM academics.enrollments WHERE section_id = @sec AND status = 'Active';", conn, tx);
        cntCmd.Parameters.AddWithValue("sec", sectionId);
        var active = (long)(await cntCmd.ExecuteScalarAsync(ct))!;
        if (active >= capacity)
            throw new ConflictDomainException("SECTION_FULL", "Target section has reached maximum seat capacity.");
    }

    private static async Task<int> AllocateSectionRollNumberAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, Guid sectionId, Guid sessionId, int? preferredRoll, CancellationToken ct)
    {
        await using var maxCmd = new NpgsqlCommand("""
            SELECT COALESCE(MAX(roll_number), 0) + 1
              FROM academics.enrollments
             WHERE section_id = @sec AND academic_session_id = @sess;
            """, conn, tx);
        maxCmd.Parameters.AddWithValue("sec", sectionId);
        maxCmd.Parameters.AddWithValue("sess", sessionId);
        var nextRoll = (int)(await maxCmd.ExecuteScalarAsync(ct))!;

        if (!preferredRoll.HasValue || preferredRoll.Value <= 0)
            return nextRoll;

        await using var takenCmd = new NpgsqlCommand("""
            SELECT COUNT(*)
              FROM academics.enrollments
             WHERE section_id = @sec AND academic_session_id = @sess AND roll_number = @roll AND status = 'Active';
            """, conn, tx);
        takenCmd.Parameters.AddWithValue("sec", sectionId);
        takenCmd.Parameters.AddWithValue("sess", sessionId);
        takenCmd.Parameters.AddWithValue("roll", preferredRoll.Value);
        var taken = (long)(await takenCmd.ExecuteScalarAsync(ct))!;
        return taken == 0 ? preferredRoll.Value : nextRoll;
    }

    private static async Task InsertPromotionItemAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, Guid batchId, Guid studentId,
        Guid sourceEnrollmentId, Guid? targetEnrollmentId, string outcome, string? remarks, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("""
            INSERT INTO academics.promotion_items (
                id, batch_id, student_id, source_enrollment_id, target_enrollment_id, outcome, remarks
            ) VALUES (
                @id, @bid, @sid, @src, @tgt, @out, @rem
            );
            """, conn, tx);
        cmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
        cmd.Parameters.AddWithValue("bid", batchId);
        cmd.Parameters.AddWithValue("sid", studentId);
        cmd.Parameters.AddWithValue("src", sourceEnrollmentId);
        cmd.Parameters.Add(new NpgsqlParameter("tgt", NpgsqlDbType.Uuid) { Value = (object?)targetEnrollmentId ?? DBNull.Value });
        cmd.Parameters.AddWithValue("out", outcome);
        cmd.Parameters.Add(new NpgsqlParameter("rem", NpgsqlDbType.Text) { Value = (object?)remarks ?? DBNull.Value });
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<PromotionBatchResultDto> LoadPromotionBatchAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, Guid batchId, bool isReplay, CancellationToken ct)
    {
        var items = new List<PromotionItemDto>();
        await using var cmd = new NpgsqlCommand("""
            SELECT student_id, source_enrollment_id, target_enrollment_id, outcome, remarks
              FROM academics.promotion_items
             WHERE batch_id = @bid;
            """, conn, tx);
        cmd.Parameters.AddWithValue("bid", batchId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            items.Add(new PromotionItemDto(
                r.GetGuid(0),
                r.GetGuid(1),
                r.IsDBNull(2) ? null : r.GetGuid(2),
                r.GetString(3),
                r.IsDBNull(4) ? null : r.GetString(4)));
        }

        return new PromotionBatchResultDto(
            batchId,
            items.Count(i => i.Outcome == "Promoted"),
            items.Count(i => i.Outcome == "Repeated"),
            items.Count(i => i.Outcome == "Graduated"),
            items.Count(i => i.Outcome == "SkippedAlreadyEnrolled"),
            isReplay,
            items);
    }

    private static async Task<BulkImportResultDto> LoadImportBatchAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, Guid batchId, bool isReplay, CancellationToken ct)
    {
        string mode;
        int total, valid, dup, invalid, imported;
        await using (var bCmd = new NpgsqlCommand("""
            SELECT mode, total_rows, valid_rows, duplicate_rows, invalid_rows, imported_count
              FROM core.import_batches
             WHERE id = @bid;
            """, conn, tx))
        {
            bCmd.Parameters.AddWithValue("bid", batchId);
            await using var r = await bCmd.ExecuteReaderAsync(ct);
            await r.ReadAsync(ct);
            mode = r.GetString(0);
            total = r.GetInt32(1);
            valid = r.GetInt32(2);
            dup = r.GetInt32(3);
            invalid = r.GetInt32(4);
            imported = r.GetInt32(5);
        }

        var rows = new List<ImportRowOutcomeDto>();
        await using (var rCmd = new NpgsqlCommand("""
            SELECT row_number, student_name_en, status, message, created_student_id
              FROM core.import_batch_rows
             WHERE batch_id = @bid
             ORDER BY row_number ASC;
            """, conn, tx))
        {
            rCmd.Parameters.AddWithValue("bid", batchId);
            await using var r = await rCmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                rows.Add(new ImportRowOutcomeDto(
                    r.GetInt32(0),
                    r.IsDBNull(1) ? string.Empty : r.GetString(1),
                    r.GetString(2),
                    r.IsDBNull(3) ? null : r.GetString(3),
                    r.IsDBNull(4) ? null : r.GetGuid(4)));
            }
        }

        return new BulkImportResultDto(batchId, mode, isReplay, total, valid, dup, invalid, imported, rows);
    }

    private void RequirePermission(string permissionCode)
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");
        if (!currentUser.HasPermission(permissionCode))
            throw new ForbiddenDomainException("PERMISSION_DENIED", $"Missing permission: {permissionCode}");
    }
}
