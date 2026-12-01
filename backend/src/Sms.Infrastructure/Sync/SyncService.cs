using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using Sms.Application.Common.Exceptions;
using Sms.Application.Security;
using Sms.Application.Sync;
using Sms.Contracts.Sync;
using Sms.Domain.Common;
using Sms.Domain.Security;
using Sms.Domain.Sync;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Sms.Infrastructure.Vault;

namespace Sms.Infrastructure.Sync;

public sealed class SyncService(
    SmsDbContext dbContext,
    ICurrentUserContext currentUser,
    IBusinessClock clock,
    AesGcmFieldEncryptionService encryptionService) : ISyncService
{
    public async Task<RegisteredBranchNodeDto> RegisterBranchNodeAsync(RegisterBranchNodeRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.SyncManage);
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);
        if (string.IsNullOrWhiteSpace(request.NodeName))
            throw new DomainRuleException("NODE_NAME_REQUIRED", "NodeName is required.");

        var apiKeyBytes = RandomNumberGenerator.GetBytes(32);
        var plaintextApiKey = Convert.ToHexStringLower(apiKeyBytes);
        var apiKeyHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(plaintextApiKey)));

        var hmacKeyBytes = RandomNumberGenerator.GetBytes(32);
        var hmacSecretBase64 = Convert.ToBase64String(hmacKeyBytes);
        var encryptedHmacSecret = encryptionService.Encrypt(hmacSecretBase64);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        string branchCode;
        await using (var bCmd = new NpgsqlCommand(
            "SELECT branch_code FROM core.branches WHERE id = @bid AND institution_id = @inst;", conn))
        {
            bCmd.Parameters.AddWithValue("bid", request.BranchId);
            bCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            var obj = await bCmd.ExecuteScalarAsync(ct);
            if (obj is not string bc)
                throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);
            branchCode = bc;
        }

        var nodeId = Guid.CreateVersion7();
        await using (var insCmd = new NpgsqlCommand("""
            INSERT INTO sync.branch_nodes (
                id, institution_id, branch_id, branch_code, node_name, api_key_hash, hmac_secret_encrypted, status
            ) VALUES (
                @id, @inst, @branch, @bc, @name, @hash, @hmacEnc, 'Active'
            );
            """, conn))
        {
            insCmd.Parameters.AddWithValue("id", nodeId);
            insCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            insCmd.Parameters.AddWithValue("branch", request.BranchId);
            insCmd.Parameters.AddWithValue("bc", branchCode);
            insCmd.Parameters.AddWithValue("name", request.NodeName.Trim());
            insCmd.Parameters.AddWithValue("hash", apiKeyHash);
            insCmd.Parameters.AddWithValue("hmacEnc", encryptedHmacSecret);
            await insCmd.ExecuteNonQueryAsync(ct);
        }

        var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vault.AppendAsync(conn, new VaultAuditEntryInput(
            currentUser.InstitutionId, request.BranchId, currentUser.UserId, "SYNC_NODE_REGISTERED",
            "BranchNode", nodeId.ToString(), currentUser.ClientIp,
            $$"""{"branchCode":"{{branchCode}}","nodeName":"{{request.NodeName.Trim()}}"}"""), ct);

        return new RegisteredBranchNodeDto(
            nodeId, request.BranchId, branchCode, request.NodeName.Trim(),
            plaintextApiKey, hmacSecretBase64, "Active");
    }

    public async Task<BranchNodeStatusDto> RevokeBranchNodeAsync(Guid nodeId, RevokeBranchNodeRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.SyncManage);
        if (string.IsNullOrWhiteSpace(request.Reason))
            throw new DomainRuleException("REVOKE_REASON_REQUIRED", "Revocation reason is required.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand("""
            UPDATE sync.branch_nodes
               SET status = 'Revoked',
                   revoked_reason = @reason,
                   revoked_by_user_id = @actor,
                   revoked_at = NOW()
             WHERE id = @id AND institution_id = @inst
            RETURNING branch_id, branch_code, node_name, status, revoked_reason, last_heartbeat_at, last_clock_drift_seconds;
            """, conn);
        cmd.Parameters.AddWithValue("reason", request.Reason.Trim());
        cmd.Parameters.AddWithValue("actor", currentUser.UserId);
        cmd.Parameters.AddWithValue("id", nodeId);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);

        BranchNodeStatusDto dto;
        await using (var r = await cmd.ExecuteReaderAsync(ct))
        {
            if (!await r.ReadAsync(ct))
                throw new DomainRuleException("NODE_NOT_FOUND", "Branch node not found.", 404);

            dto = new BranchNodeStatusDto(
                nodeId, r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3),
                r.IsDBNull(4) ? null : r.GetString(4),
                r.IsDBNull(5) ? null : r.GetFieldValue<DateTimeOffset>(5),
                r.GetInt32(6));
        }

        var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vault.AppendAsync(conn, new VaultAuditEntryInput(
            currentUser.InstitutionId, dto.BranchId, currentUser.UserId, "SYNC_NODE_REVOKED",
            "BranchNode", nodeId.ToString(), currentUser.ClientIp,
            $$"""{"reason":"{{request.Reason.Trim()}}"}"""), ct);

        return dto;
    }

    public async Task<SyncBatchResponseDto> ProcessSignedSyncBatchAsync(
        string nodeApiKey,
        EncryptedSyncPacketRequest request,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(nodeApiKey))
            throw new UnauthorizedDomainException("INVALID_NODE_KEY", "Missing X-Sms-Node-Key header.");

        var apiKeyHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(nodeApiKey.Trim())));

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        Guid institutionId, branchId;
        string branchCode, status;
        byte[] encryptedHmacSecret;

        await using (var nodeCmd = new NpgsqlCommand("""
            SELECT id, institution_id, branch_id, branch_code, status, hmac_secret_encrypted
              FROM sync.branch_nodes
             WHERE api_key_hash = @hash;
            """, conn))
        {
            nodeCmd.Parameters.AddWithValue("hash", apiKeyHash);
            await using var r = await nodeCmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new UnauthorizedDomainException("INVALID_NODE_KEY", "Invalid branch node API key.");

            var actualNodeId = r.GetGuid(0);
            if (actualNodeId != request.NodeId)
                throw new UnauthorizedDomainException("NODE_ID_MISMATCH", "NodeId does not match API key.");

            institutionId = r.GetGuid(1);
            branchId = r.GetGuid(2);
            branchCode = r.GetString(3);
            status = r.GetString(4);
            encryptedHmacSecret = (byte[])r[5];
        }

        if (status == "Revoked")
            throw new ForbiddenDomainException("NODE_KEY_REVOKED", "Branch node key has been revoked.");

        var hmacKeyBase64 = encryptionService.Decrypt(encryptedHmacSecret);
        var hmacKey = Convert.FromBase64String(hmacKeyBase64);

        var expectedSig = HMACSHA256.HashData(hmacKey, Encoding.UTF8.GetBytes(request.EncryptedPayloadBase64));
        byte[] providedSig;
        try
        {
            providedSig = Convert.FromHexString(request.HmacSignatureHex.Trim());
        }
        catch (FormatException)
        {
            throw new UnauthorizedDomainException("INVALID_SYNC_HMAC", "Malformed sync HMAC signature.");
        }

        if (!CryptographicOperations.FixedTimeEquals(expectedSig, providedSig))
            throw new UnauthorizedDomainException("INVALID_SYNC_HMAC", "Sync packet HMAC signature verification failed.");

        List<SyncPacketEventDto> events;
        try
        {
            var blob = Convert.FromBase64String(request.EncryptedPayloadBase64);
            var nonce = blob.AsSpan(0, 12);
            var tag = blob.AsSpan(12, 16);
            var cipher = blob.AsSpan(28);
            var plain = new byte[cipher.Length];
            using var aes = new AesGcm(hmacKey, 16);
            aes.Decrypt(nonce, cipher, tag, plain);
            events = JsonSerializer.Deserialize<List<SyncPacketEventDto>>(Encoding.UTF8.GetString(plain),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or JsonException or ArgumentException)
        {
            throw new DomainRuleException("INVALID_SYNC_CIPHERTEXT", "Unable to decrypt sync packet payload.");
        }

        var (driftSeconds, driftAlertQueued) = ClockDriftPolicy.EvaluateClockDrift(request.BranchUtcTimestamp, clock.UtcNow);
        if (driftAlertQueued)
        {
            await using var alertCmd = new NpgsqlCommand("""
                INSERT INTO core.job_records (id, institution_id, branch_id, job_type, payload_json, status, attempt_count, max_attempts, next_run_at)
                VALUES (@jid, @inst, @branch, 'ALERT_SYNC_CLOCK_DRIFT', @payload::jsonb, 'Pending', 0, 5, NOW());
                """, conn);
            alertCmd.Parameters.AddWithValue("jid", Guid.CreateVersion7());
            alertCmd.Parameters.AddWithValue("inst", institutionId);
            alertCmd.Parameters.AddWithValue("branch", branchId);
            alertCmd.Parameters.AddWithValue("payload", $$"""{"nodeId":"{{request.NodeId}}","driftSeconds":{{driftSeconds}}}""");
            await alertCmd.ExecuteNonQueryAsync(ct);
        }

        var coordinator = new OutboxSyncCoordinator();
        int applied = 0, duplicate = 0, conflict = 0;

        foreach (var evt in events)
        {
            var outcome = await coordinator.ApplyIncomingEventAsync(conn, new IncomingSyncEvent(
                evt.EventId,
                request.NodeId,
                evt.SenderBranchCode,
                evt.ExpectedOwnerBranchCode,
                evt.EntityType,
                evt.EntityId,
                evt.RowVersion,
                evt.PayloadJson), ct);

            switch (outcome)
            {
                case SyncApplyOutcome.Applied: applied++; break;
                case SyncApplyOutcome.DuplicateIgnored: duplicate++; break;
                case SyncApplyOutcome.RoutedToConflictQueue: conflict++; break;
            }
        }

        var reconciledSerial = await coordinator.ReconcileBranchCounterAfterRestoreAsync(
            conn, branchCode, request.LocalMaxSerial, ct);

        bool wasMoneyLocked = false;
        await using (var prevCmd = new NpgsqlCommand("""
            SELECT i.topology_mode, b.last_successful_sync_at
              FROM core.branches b
              JOIN core.institutions i ON i.id = b.institution_id
             WHERE b.id = @bid;
            """, conn))
        {
            prevCmd.Parameters.AddWithValue("bid", branchId);
            await using var pr = await prevCmd.ExecuteReaderAsync(ct);
            if (await pr.ReadAsync(ct))
            {
                var topo = Enum.TryParse<TopologyMode>(pr.GetString(0), true, out var parsed) ? parsed : TopologyMode.Standalone;
                DateTimeOffset? lastSync = pr.IsDBNull(1) ? null : pr.GetFieldValue<DateTimeOffset>(1);
                wasMoneyLocked = clock.EvaluateOfflineWindow(topo, lastSync).IsMoneyLocked;
            }
        }

        await using (var updCmd = new NpgsqlCommand("""
            UPDATE core.branches
               SET last_successful_sync_at = NOW()
             WHERE id = @bid;
            UPDATE sync.branch_nodes
               SET last_heartbeat_at = NOW(),
                   last_clock_drift_seconds = @drift
             WHERE id = @nid;
            """, conn))
        {
            updCmd.Parameters.AddWithValue("bid", branchId);
            updCmd.Parameters.AddWithValue("drift", driftSeconds);
            updCmd.Parameters.AddWithValue("nid", request.NodeId);
            await updCmd.ExecuteNonQueryAsync(ct);
        }

        return new SyncBatchResponseDto(
            request.NodeId, applied, duplicate, conflict, driftSeconds, driftAlertQueued, reconciledSerial, wasMoneyLocked);
    }

    public async Task<IReadOnlyList<SyncConflictDto>> ListConflictsAsync(CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.SyncConflictsResolve);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var items = new List<SyncConflictDto>();
        await using var cmd = new NpgsqlCommand("""
            SELECT sc.id, sc.event_id, sc.expected_owner_branch, sc.sender_branch,
                   sc.entity_type, sc.entity_id, sc.conflict_reason, sc.status, sc.detected_at
              FROM sync.sync_conflicts sc
              JOIN sync.branch_nodes bn ON bn.id = sc.origin_node_id
             WHERE bn.institution_id = @inst
             ORDER BY sc.detected_at DESC
             LIMIT 100;
            """, conn);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            items.Add(new SyncConflictDto(
                r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetString(3),
                r.GetString(4), r.GetGuid(5), r.GetString(6), r.GetString(7),
                r.GetFieldValue<DateTimeOffset>(8)));
        }

        return items;
    }

    public async Task<SyncConflictDto> ResolveConflictAsync(Guid conflictId, ResolveSyncConflictRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.SyncConflictsResolve);
        if (request.ResolutionStatus is not ("RESOLVED_KEEP_OWNER" or "RESOLVED_MANUAL"))
            throw new DomainRuleException("INVALID_CONFLICT_RESOLUTION", "ResolutionStatus must be RESOLVED_KEEP_OWNER or RESOLVED_MANUAL.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand("""
            UPDATE sync.sync_conflicts sc
               SET status = @st,
                   resolved_by = @actor,
                   resolved_at = NOW()
              FROM sync.branch_nodes bn
             WHERE sc.id = @cid
               AND bn.id = sc.origin_node_id
               AND bn.institution_id = @inst
               AND sc.status = 'OPEN'
            RETURNING sc.event_id, sc.expected_owner_branch, sc.sender_branch, sc.entity_type, sc.entity_id, sc.conflict_reason, sc.status, sc.detected_at;
            """, conn);
        cmd.Parameters.AddWithValue("st", request.ResolutionStatus);
        cmd.Parameters.AddWithValue("actor", currentUser.UserId);
        cmd.Parameters.AddWithValue("cid", conflictId);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);

        SyncConflictDto dto;
        await using (var r = await cmd.ExecuteReaderAsync(ct))
        {
            if (!await r.ReadAsync(ct))
                throw new DomainRuleException("CONFLICT_NOT_FOUND", "Open sync conflict not found.", 404);

            dto = new SyncConflictDto(
                conflictId, r.GetGuid(0), r.GetString(1), r.GetString(2),
                r.GetString(3), r.GetGuid(4), r.GetString(5), r.GetString(6),
                r.GetFieldValue<DateTimeOffset>(7));
        }

        var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vault.AppendAsync(conn, new VaultAuditEntryInput(
            currentUser.InstitutionId, null, currentUser.UserId, "SYNC_CONFLICT_RESOLVED",
            "SyncConflict", conflictId.ToString(), currentUser.ClientIp,
            $$"""{"status":"{{request.ResolutionStatus}}"}"""), ct);

        return dto;
    }

    public async Task<CrossBranchTransferDto> InitiateCrossBranchTransferAsync(InitiateCrossBranchTransferRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.SyncManage);
        if (request.FromBranchId == request.ToBranchId)
            throw new DomainRuleException("SAME_BRANCH_TRANSFER", "FromBranchId and ToBranchId must be different.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var transferId = Guid.CreateVersion7();
        try
        {
            await using var cmd = new NpgsqlCommand("""
                INSERT INTO sync.cross_branch_transfer_handshakes (
                    id, institution_id, student_id, from_branch_id, to_branch_id,
                    target_section_id, source_enrollment_id, reason, status, initiated_by_user_id
                ) VALUES (
                    @id, @inst, @sid, @from, @to, @sec, @srcEnr, @reason, 'PendingCentralSync', @actor
                );
                """, conn);
            cmd.Parameters.AddWithValue("id", transferId);
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.AddWithValue("sid", request.StudentId);
            cmd.Parameters.AddWithValue("from", request.FromBranchId);
            cmd.Parameters.AddWithValue("to", request.ToBranchId);
            cmd.Parameters.AddWithValue("sec", request.TargetSectionId);
            cmd.Parameters.AddWithValue("srcEnr", request.SourceEnrollmentId);
            cmd.Parameters.AddWithValue("reason", request.Reason.Trim());
            cmd.Parameters.AddWithValue("actor", currentUser.UserId);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            throw new ConflictDomainException("CROSS_BRANCH_TRANSFER_PENDING", "A pending cross-branch transfer already exists for this student.");
        }

        return new CrossBranchTransferDto(transferId, request.StudentId, request.FromBranchId,
            request.ToBranchId, request.TargetSectionId, "PendingCentralSync", null);
    }

    public async Task<CrossBranchTransferDto> CompleteCrossBranchTransferAsync(Guid transferId, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.SyncManage);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        Guid studentId, fromBranchId, toBranchId, targetSectionId, sourceEnrollmentId;
        string status;

        await using (var getCmd = new NpgsqlCommand("""
            SELECT student_id, from_branch_id, to_branch_id, target_section_id, source_enrollment_id, status
              FROM sync.cross_branch_transfer_handshakes
             WHERE id = @id AND institution_id = @inst
             FOR UPDATE;
            """, conn, tx))
        {
            getCmd.Parameters.AddWithValue("id", transferId);
            getCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await getCmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new DomainRuleException("TRANSFER_NOT_FOUND", "Cross-branch transfer not found.", 404);
            studentId = r.GetGuid(0);
            fromBranchId = r.GetGuid(1);
            toBranchId = r.GetGuid(2);
            targetSectionId = r.GetGuid(3);
            sourceEnrollmentId = r.GetGuid(4);
            status = r.GetString(5);
        }

        if (status != "PendingCentralSync")
            throw new ConflictDomainException("TRANSFER_NOT_PENDING", $"Transfer is already '{status}'.");

        Guid sessionId, classId, wingId;
        await using (var secCmd = new NpgsqlCommand("""
            SELECT academic_session_id, class_id, wing_id
              FROM academics.sections
             WHERE id = @sec AND branch_id = @toBranch AND institution_id = @inst;
            """, conn, tx))
        {
            secCmd.Parameters.AddWithValue("sec", targetSectionId);
            secCmd.Parameters.AddWithValue("toBranch", toBranchId);
            secCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var sr = await secCmd.ExecuteReaderAsync(ct);
            if (!await sr.ReadAsync(ct))
                throw new DomainRuleException("TARGET_SECTION_NOT_FOUND", "Target section not found in destination branch.", 404);
            sessionId = sr.GetGuid(0);
            classId = sr.GetGuid(1);
            wingId = sr.GetGuid(2);
        }

        Guid originNodeId;
        await using (var srcCmd = new NpgsqlCommand("""
            UPDATE academics.enrollments
               SET status = 'Transferred',
                   updated_at = NOW()
             WHERE id = @srcEnr
            RETURNING origin_node_id;
            """, conn, tx))
        {
            srcCmd.Parameters.AddWithValue("srcEnr", sourceEnrollmentId);
            originNodeId = (Guid)(await srcCmd.ExecuteScalarAsync(ct))!;
        }

        int nextRoll;
        await using (var rollCmd = new NpgsqlCommand("""
            SELECT COALESCE(MAX(roll_number), 0) + 1
              FROM academics.enrollments
             WHERE section_id = @sec AND academic_session_id = @sess;
            """, conn, tx))
        {
            rollCmd.Parameters.AddWithValue("sec", targetSectionId);
            rollCmd.Parameters.AddWithValue("sess", sessionId);
            nextRoll = Convert.ToInt32(await rollCmd.ExecuteScalarAsync(ct));
        }

        var targetEnrollmentId = Guid.CreateVersion7();
        await using (var insEnr = new NpgsqlCommand("""
            INSERT INTO academics.enrollments (
                id, institution_id, branch_id, wing_id, student_id, academic_session_id, class_id, section_id, roll_number, status, origin_node_id
            ) VALUES (
                @id, @inst, @toBranch, @wing, @sid, @sess, @cls, @sec, @roll, 'Active', @node
            );
            UPDATE people.students
               SET branch_id = @toBranch,
                   updated_at = NOW()
             WHERE id = @sid AND institution_id = @inst;
            UPDATE sync.cross_branch_transfer_handshakes
               SET status = 'Completed',
                   target_enrollment_id = @id,
                   completed_by_user_id = @actor,
                   completed_at = NOW()
             WHERE id = @tid;
            """, conn, tx))
        {
            insEnr.Parameters.AddWithValue("id", targetEnrollmentId);
            insEnr.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            insEnr.Parameters.AddWithValue("toBranch", toBranchId);
            insEnr.Parameters.AddWithValue("wing", wingId);
            insEnr.Parameters.AddWithValue("sid", studentId);
            insEnr.Parameters.AddWithValue("sess", sessionId);
            insEnr.Parameters.AddWithValue("cls", classId);
            insEnr.Parameters.AddWithValue("sec", targetSectionId);
            insEnr.Parameters.AddWithValue("roll", nextRoll);
            insEnr.Parameters.AddWithValue("node", originNodeId);
            insEnr.Parameters.AddWithValue("actor", currentUser.UserId);
            insEnr.Parameters.AddWithValue("tid", transferId);
            await insEnr.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);

        var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vault.AppendAsync(conn, new VaultAuditEntryInput(
            currentUser.InstitutionId, toBranchId, currentUser.UserId, "CROSS_BRANCH_TRANSFER_COMPLETED",
            "CrossBranchTransfer", transferId.ToString(), currentUser.ClientIp,
            $$"""{"studentId":"{{studentId}}","targetEnrollmentId":"{{targetEnrollmentId}}"}"""), ct);

        return new CrossBranchTransferDto(transferId, studentId, fromBranchId, toBranchId,
            targetSectionId, "Completed", targetEnrollmentId);
    }

    public async Task<BranchOfflineStatusDto> GetBranchOfflineStatusAsync(Guid branchId, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.SyncManage);
        if (!currentUser.CanAccessBranch(branchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand("""
            SELECT i.topology_mode, b.branch_code, b.last_successful_sync_at
              FROM core.branches b
              JOIN core.institutions i ON i.id = b.institution_id
             WHERE b.id = @bid AND b.institution_id = @inst;
            """, conn);
        cmd.Parameters.AddWithValue("bid", branchId);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        var topo = Enum.TryParse<TopologyMode>(r.GetString(0), true, out var parsed) ? parsed : TopologyMode.Standalone;
        var branchCode = r.GetString(1);
        DateTimeOffset? lastSync = r.IsDBNull(2) ? null : r.GetFieldValue<DateTimeOffset>(2);
        var snap = clock.EvaluateOfflineWindow(topo, lastSync);

        return new BranchOfflineStatusDto(
            branchId, branchCode, snap.IsOfflineApplicable, snap.IsWarningActive, snap.IsMoneyLocked,
            snap.RemainingDays, snap.RemainingHours, snap.RemainingMinutes, lastSync);
    }

    public async Task<(bool IsWarningActive, bool IsMoneyLocked)> EvaluateBranchMoneyLockAsync(
        Guid institutionId,
        IReadOnlyCollection<Guid> allowedBranchIds,
        CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand("""
            SELECT i.topology_mode, b.last_successful_sync_at
              FROM core.branches b
              JOIN core.institutions i ON i.id = b.institution_id
             WHERE b.institution_id = @inst
               AND (@hasAll OR b.id = ANY(@branches));
            """, conn);
        cmd.Parameters.AddWithValue("inst", institutionId);
        cmd.Parameters.AddWithValue("hasAll", allowedBranchIds.Count == 0);
        cmd.Parameters.AddWithValue("branches", allowedBranchIds.ToArray());

        bool warning = false;
        bool locked = false;

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var topo = Enum.TryParse<TopologyMode>(r.GetString(0), true, out var parsed) ? parsed : TopologyMode.Standalone;
            DateTimeOffset? lastSync = r.IsDBNull(1) ? null : r.GetFieldValue<DateTimeOffset>(1);
            var snap = clock.EvaluateOfflineWindow(topo, lastSync);
            if (snap.IsWarningActive) warning = true;
            if (snap.IsMoneyLocked) locked = true;
        }

        return (warning, locked);
    }

    public async Task<FailoverDrillResultDto> ExecuteFailoverDrillAsync(RunFailoverDrillRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.SyncManage);
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        var (outcome, summary) = PatroniFailoverEvaluator.Evaluate(
            request.WitnessQuorumOk, request.OldPrimaryFenced, request.StandbyLsnCaughtUp);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        string branchCode;
        await using (var bCmd = new NpgsqlCommand(
            "SELECT branch_code FROM core.branches WHERE id = @bid AND institution_id = @inst;", conn))
        {
            bCmd.Parameters.AddWithValue("bid", request.BranchId);
            bCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            var obj = await bCmd.ExecuteScalarAsync(ct);
            if (obj is not string bc)
                throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);
            branchCode = bc;
        }

        var coordinator = new OutboxSyncCoordinator();
        var reconciledSerial = await coordinator.ReconcileBranchCounterAfterRestoreAsync(
            conn, branchCode, request.CentralMaxSerial, ct);

        var drillId = Guid.CreateVersion7();
        var executedAt = DateTimeOffset.UtcNow;

        await using (var insCmd = new NpgsqlCommand("""
            INSERT INTO sync.failover_drills (
                id, institution_id, branch_id, old_primary_node, promoted_standby_node,
                witness_quorum_ok, old_primary_fenced, rpo_zero_verified, reconciled_serial, outcome, recorded_by_user_id, executed_at
            ) VALUES (
                @id, @inst, @branch, @old, @new, @wit, @fen, @rpo, @ser, @out, @actor, @at
            );
            """, conn))
        {
            insCmd.Parameters.AddWithValue("id", drillId);
            insCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            insCmd.Parameters.AddWithValue("branch", request.BranchId);
            insCmd.Parameters.AddWithValue("old", request.OldPrimaryNode.Trim());
            insCmd.Parameters.AddWithValue("new", request.PromotedStandbyNode.Trim());
            insCmd.Parameters.AddWithValue("wit", request.WitnessQuorumOk);
            insCmd.Parameters.AddWithValue("fen", request.OldPrimaryFenced);
            insCmd.Parameters.AddWithValue("rpo", request.StandbyLsnCaughtUp);
            insCmd.Parameters.AddWithValue("ser", reconciledSerial);
            insCmd.Parameters.AddWithValue("out", outcome);
            insCmd.Parameters.AddWithValue("actor", currentUser.UserId);
            insCmd.Parameters.AddWithValue("at", executedAt);
            await insCmd.ExecuteNonQueryAsync(ct);
        }

        var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vault.AppendAsync(conn, new VaultAuditEntryInput(
            currentUser.InstitutionId, request.BranchId, currentUser.UserId, "FAILOVER_DRILL_RECORDED",
            "FailoverDrill", drillId.ToString(), currentUser.ClientIp,
            $$"""{"outcome":"{{outcome}}","reconciledSerial":{{reconciledSerial}}}"""), ct);

        return new FailoverDrillResultDto(drillId, request.BranchId, outcome, summary, reconciledSerial, executedAt);
    }

    private void RequirePermission(string permissionCode)
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");
        if (!currentUser.HasPermission(permissionCode))
            throw new ForbiddenDomainException("PERMISSION_DENIED", $"Missing permission: {permissionCode}");
    }
}
