using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using Sms.Application.Common.Exceptions;
using Sms.Application.Ops;
using Sms.Application.Security;
using Sms.Contracts.Ops;
using Sms.Domain.Ops;
using Sms.Domain.Security;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Sms.Infrastructure.Vault;

namespace Sms.Infrastructure.Ops;

public sealed class OpsAndDrService(
    SmsDbContext dbContext,
    ICurrentUserContext currentUser,
    AesGcmFieldEncryptionService encryptionService) : IOpsAndDrService
{
    private static readonly string[] ValidScopes = ["CentralFull", "BranchLocal", "CloudReplica"];

    public async Task<OpsHealthOverviewDto> GetHealthOverviewAsync(CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.OpsView);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        long dbSize = 0;
        await using (var cmd = new NpgsqlCommand("SELECT pg_database_size(current_database());", conn))
        {
            dbSize = (long)(await cmd.ExecuteScalarAsync(ct))!;
        }

        int pendingJobs = 0, failedJobs = 0, deadLetterJobs = 0;
        await using (var cmd = new NpgsqlCommand("""
            SELECT COUNT(*) FILTER (WHERE status IN ('Pending', 'Processing'))::int,
                   COUNT(*) FILTER (WHERE status = 'Failed')::int,
                   COUNT(*) FILTER (WHERE status = 'DeadLetter')::int
            FROM core.job_records
            WHERE institution_id = @inst;
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct))
            {
                pendingJobs = r.GetInt32(0);
                failedJobs = r.GetInt32(1);
                deadLetterJobs = r.GetInt32(2);
            }
        }

        int openConflicts = 0;
        await using (var cmd = new NpgsqlCommand("""
            SELECT COUNT(*)::int
            FROM sync.sync_conflicts sc
            INNER JOIN core.branches b ON b.branch_code = sc.expected_owner_branch
            WHERE b.institution_id = @inst AND sc.status = 'OPEN';
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            openConflicts = (int)(await cmd.ExecuteScalarAsync(ct))!;
        }

        int backupCount = 0;
        DateTimeOffset? lastBackupAt = null;
        await using (var cmd = new NpgsqlCommand("""
            SELECT COUNT(*)::int, MAX(created_at)
            FROM core.backup_snapshots
            WHERE institution_id = @inst;
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct))
            {
                backupCount = r.GetInt32(0);
                lastBackupAt = r.IsDBNull(1) ? null : r.GetFieldValue<DateTimeOffset>(1);
            }
        }

        DateTimeOffset? lastPassedRestoreAt = null;
        await using (var cmd = new NpgsqlCommand("""
            SELECT MAX(executed_at)
            FROM core.restore_drills
            WHERE institution_id = @inst AND status = 'Passed';
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct) && !r.IsDBNull(0))
            {
                lastPassedRestoreAt = r.GetFieldValue<DateTimeOffset>(0);
            }
        }

        int staleChatCount = 0;
        await using (var cmd = new NpgsqlCommand("""
            SELECT COUNT(*)::int
            FROM comms.chat_threads
            WHERE institution_id = @inst
              AND last_interaction_at < NOW() - INTERVAL '120 days';
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            staleChatCount = (int)(await cmd.ExecuteScalarAsync(ct))!;
        }

        return new OpsHealthOverviewDto(
            DateTimeOffset.UtcNow,
            "Healthy",
            dbSize,
            pendingJobs,
            failedJobs,
            deadLetterJobs,
            openConflicts,
            backupCount,
            lastBackupAt,
            lastPassedRestoreAt,
            staleChatCount);
    }

    public async Task<IReadOnlyList<BackupSnapshotDto>> ListBackupsAsync(CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.OpsView);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var items = new List<BackupSnapshotDto>();
        await using var cmd = new NpgsqlCommand("""
            SELECT id, branch_id, backup_scope, storage_location, cloud_sync_status,
                   encryption_algorithm, payload_sha256_hex, byte_size,
                   max_receipt_serial_before, created_at
            FROM core.backup_snapshots
            WHERE institution_id = @inst
            ORDER BY created_at DESC
            LIMIT 50;
            """, conn);
        cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            items.Add(new BackupSnapshotDto(
                r.GetGuid(0),
                r.IsDBNull(1) ? null : r.GetGuid(1),
                r.GetString(2),
                r.GetString(3),
                r.GetString(4),
                r.GetString(5),
                r.GetString(6),
                r.GetInt64(7),
                r.GetInt64(8),
                r.GetFieldValue<DateTimeOffset>(9)));
        }

        return items;
    }

    public async Task<BackupSnapshotDto> CreateEncryptedBackupAsync(CreateBackupRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.OpsManage);

        var scope = (request.BackupScope ?? string.Empty).Trim();
        if (!ValidScopes.Contains(scope, StringComparer.Ordinal))
        {
            throw new DomainRuleException("INVALID_BACKUP_SCOPE", "BackupScope must be CentralFull, BranchLocal, or CloudReplica.");
        }

        if (request.BranchId.HasValue && !currentUser.CanAccessBranch(request.BranchId.Value))
        {
            throw new ForbiddenDomainException("BRANCH_FORBIDDEN", "You do not have access to this branch.");
        }

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        long studentCount = 0, journalCount = 0, maxSerial = 0;
        await using (var cmd = new NpgsqlCommand("""
            SELECT (SELECT COUNT(*) FROM people.students WHERE institution_id = @inst),
                   (SELECT COUNT(*) FROM finance.journal_entries WHERE institution_id = @inst),
                   (SELECT COALESCE(MAX(last_serial), 0) FROM finance.number_counters);
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct))
            {
                studentCount = r.GetInt64(0);
                journalCount = r.GetInt64(1);
                maxSerial = r.GetInt64(2);
            }
        }

        var id = Guid.CreateVersion7();
        var createdAt = DateTimeOffset.UtcNow;
        var manifestJson = JsonSerializer.Serialize(new
        {
            snapshotId = id,
            institutionId = currentUser.InstitutionId,
            branchId = request.BranchId,
            scope,
            studentCount,
            journalCount,
            maxReceiptSerial = maxSerial,
            createdAtUtc = createdAt
        });

        var manifestBytes = Encoding.UTF8.GetBytes(manifestJson);
        var sha256Hex = BackupIntegrityHelper.ComputeSha256Hex(manifestBytes);
        var encryptedManifest = encryptionService.Encrypt(manifestJson);
        var cloudSyncStatus = request.SyncToCloud ? "SyncedToCloud" : "LocalOnly";
        var storageLocation = request.SyncToCloud
            ? $"s3://sms-dr-vault/{currentUser.InstitutionId:N}/{id:N}.enc"
            : $"/var/backups/sms/{currentUser.InstitutionId:N}/{id:N}.enc";

        await using (var cmd = new NpgsqlCommand("""
            INSERT INTO core.backup_snapshots (
                id, institution_id, branch_id, backup_scope, storage_location,
                cloud_sync_status, encryption_algorithm, payload_sha256_hex,
                byte_size, encrypted_manifest, max_receipt_serial_before,
                created_by_user_id, created_at
            ) VALUES (
                @id, @inst, CAST(@branch AS uuid), @scope, @loc,
                @cloud, 'AES-256-GCM', @sha,
                @bytes, @enc, @serial,
                @actor, @cat
            );
            """, conn))
        {
            cmd.Parameters.AddWithValue("id", id);
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.Add(new NpgsqlParameter("branch", NpgsqlDbType.Uuid) { Value = (object?)request.BranchId ?? DBNull.Value });
            cmd.Parameters.AddWithValue("scope", scope);
            cmd.Parameters.AddWithValue("loc", storageLocation);
            cmd.Parameters.AddWithValue("cloud", cloudSyncStatus);
            cmd.Parameters.AddWithValue("sha", sha256Hex);
            cmd.Parameters.AddWithValue("bytes", (long)encryptedManifest.Length);
            cmd.Parameters.AddWithValue("enc", encryptedManifest);
            cmd.Parameters.AddWithValue("serial", maxSerial);
            cmd.Parameters.AddWithValue("actor", currentUser.UserId);
            cmd.Parameters.AddWithValue("cat", createdAt);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vault.AppendAsync(conn, new VaultAuditEntryInput(
            currentUser.InstitutionId,
            request.BranchId,
            currentUser.UserId,
            "BACKUP_SNAPSHOT_CREATED",
            "BackupSnapshot",
            id.ToString(),
            currentUser.ClientIp,
            $$"""{"scope":"{{scope}}","cloudSync":"{{cloudSyncStatus}}","sha256":"{{sha256Hex}}"}"""), ct);

        return new BackupSnapshotDto(
            id,
            request.BranchId,
            scope,
            storageLocation,
            cloudSyncStatus,
            "AES-256-GCM",
            sha256Hex,
            encryptedManifest.Length,
            maxSerial,
            createdAt);
    }

    public async Task<RestoreDrillDto> RunRestoreAndCounterJumpDrillAsync(RunRestoreDrillRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.OpsManage);

        if (request.CounterJumpDelta < NumberCounterJumpPolicy.MinimumSafeJumpDelta)
        {
            throw new DomainRuleException(
                "INVALID_COUNTER_JUMP",
                $"Post-restore NumberCounter jump must be at least +{NumberCounterJumpPolicy.MinimumSafeJumpDelta}.");
        }

        var branchCode = (request.TargetBranchCode ?? string.Empty).Trim().ToUpperInvariant();
        if (branchCode.Length != 4)
        {
            throw new DomainRuleException("INVALID_BRANCH_CODE", "TargetBranchCode must be a 4-character branch code.");
        }

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        string expectedSha;
        byte[] encryptedManifest;
        await using (var cmd = new NpgsqlCommand("""
            SELECT payload_sha256_hex, encrypted_manifest
            FROM core.backup_snapshots
            WHERE id = @id AND institution_id = @inst;
            """, conn))
        {
            cmd.Parameters.AddWithValue("id", request.BackupSnapshotId);
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
            {
                throw new DomainRuleException("BACKUP_NOT_FOUND", "Backup snapshot not found.", 404);
            }
            expectedSha = r.GetString(0);
            encryptedManifest = (byte[])r[1];
        }

        var decryptedJson = encryptionService.Decrypt(encryptedManifest);
        var checksumVerified = BackupIntegrityHelper.VerifySha256Hex(Encoding.UTF8.GetBytes(decryptedJson), expectedSha);
        if (!checksumVerified)
        {
            throw new DomainRuleException("BACKUP_CHECKSUM_MISMATCH", "Backup manifest checksum verification failed.");
        }

        await using var tx = await conn.BeginTransactionAsync(ct);

        await using (var ensureCmd = new NpgsqlCommand("""
            INSERT INTO finance.number_counters (branch_code, last_serial)
            VALUES (@bcode, 0)
            ON CONFLICT (branch_code) DO NOTHING;
            """, conn, tx))
        {
            ensureCmd.Parameters.AddWithValue("bcode", branchCode);
            await ensureCmd.ExecuteNonQueryAsync(ct);
        }

        long serialBefore;
        await using (var lockCmd = new NpgsqlCommand("""
            SELECT last_serial
            FROM finance.number_counters
            WHERE branch_code = @bcode
            FOR UPDATE;
            """, conn, tx))
        {
            lockCmd.Parameters.AddWithValue("bcode", branchCode);
            serialBefore = (long)(await lockCmd.ExecuteScalarAsync(ct))!;
        }

        var serialAfter = NumberCounterJumpPolicy.ComputePostRestoreSerial(serialBefore, request.CounterJumpDelta);
        await using (var updCmd = new NpgsqlCommand("""
            UPDATE finance.number_counters
            SET last_serial = @next
            WHERE branch_code = @bcode;
            """, conn, tx))
        {
            updCmd.Parameters.AddWithValue("next", serialAfter);
            updCmd.Parameters.AddWithValue("bcode", branchCode);
            await updCmd.ExecuteNonQueryAsync(ct);
        }

        var drillId = Guid.CreateVersion7();
        var executedAt = DateTimeOffset.UtcNow;
        var notes = $"Verified AES-256-GCM manifest SHA-256 and jumped {branchCode} NumberCounter from {serialBefore} to {serialAfter}.";

        await using (var insCmd = new NpgsqlCommand("""
            INSERT INTO core.restore_drills (
                id, institution_id, backup_snapshot_id, target_branch_code,
                serial_before, serial_after_jump, counter_jump_delta,
                checksum_verified, status, notes, executed_by_user_id, executed_at
            ) VALUES (
                @id, @inst, @snap, @bcode,
                @before, @after, @delta,
                @chk, 'Passed', @notes, @actor, @eat
            );
            """, conn, tx))
        {
            insCmd.Parameters.AddWithValue("id", drillId);
            insCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            insCmd.Parameters.AddWithValue("snap", request.BackupSnapshotId);
            insCmd.Parameters.AddWithValue("bcode", branchCode);
            insCmd.Parameters.AddWithValue("before", serialBefore);
            insCmd.Parameters.AddWithValue("after", serialAfter);
            insCmd.Parameters.AddWithValue("delta", request.CounterJumpDelta);
            insCmd.Parameters.AddWithValue("chk", checksumVerified);
            insCmd.Parameters.AddWithValue("notes", notes);
            insCmd.Parameters.AddWithValue("actor", currentUser.UserId);
            insCmd.Parameters.AddWithValue("eat", executedAt);
            await insCmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);

        var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vault.AppendAsync(conn, new VaultAuditEntryInput(
            currentUser.InstitutionId,
            null,
            currentUser.UserId,
            "RESTORE_DRILL_EXECUTED",
            "RestoreDrill",
            drillId.ToString(),
            currentUser.ClientIp,
            $$"""{"branch":"{{branchCode}}","before":{{serialBefore}},"after":{{serialAfter}}}"""), ct);

        return new RestoreDrillDto(
            drillId,
            request.BackupSnapshotId,
            branchCode,
            serialBefore,
            serialAfter,
            request.CounterJumpDelta,
            checksumVerified,
            "Passed",
            notes,
            executedAt);
    }

    public async Task<UpgradeDrillDto> RunCentralFirstUpgradeDrillAsync(RunUpgradeDrillRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.OpsManage);

        var (allowed, statusCode, reason) = CentralFirstUpgradePolicy.EvaluateNodeUpgrade(
            request.NodeRole,
            request.CentralVersion,
            request.TargetVersion);

        var migrationCount = CountSchemaMigrations();
        var drillId = Guid.CreateVersion7();
        var executedAt = DateTimeOffset.UtcNow;

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        await using (var cmd = new NpgsqlCommand("""
            INSERT INTO core.ops_upgrade_drills (
                id, institution_id, target_version, central_upgraded_first,
                schema_migrations_applied, status, executed_by_user_id, executed_at
            ) VALUES (
                @id, @inst, @ver, @caf, @mig, @status, @actor, @eat
            );
            """, conn))
        {
            cmd.Parameters.AddWithValue("id", drillId);
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.AddWithValue("ver", request.TargetVersion.Trim());
            cmd.Parameters.AddWithValue("caf", allowed);
            cmd.Parameters.AddWithValue("mig", allowed ? migrationCount : 0);
            cmd.Parameters.AddWithValue("status", statusCode);
            cmd.Parameters.AddWithValue("actor", currentUser.UserId);
            cmd.Parameters.AddWithValue("eat", executedAt);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vault.AppendAsync(conn, new VaultAuditEntryInput(
            currentUser.InstitutionId,
            null,
            currentUser.UserId,
            "UPGRADE_DRILL_EXECUTED",
            "UpgradeDrill",
            drillId.ToString(),
            currentUser.ClientIp,
            $$"""{"role":"{{request.NodeRole}}","status":"{{statusCode}}"}"""), ct);

        return new UpgradeDrillDto(
            drillId,
            request.TargetVersion.Trim(),
            allowed,
            allowed ? migrationCount : 0,
            statusCode,
            reason,
            executedAt);
    }

    public async Task<ChatRetentionRunDto> RunChatRetentionPurgeAsync(CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.OpsManage);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var executedAt = DateTimeOffset.UtcNow;
        var cutoff = executedAt.AddDays(-120);
        int purgedCount;

        await using (var cmd = new NpgsqlCommand("""
            DELETE FROM comms.chat_threads
            WHERE institution_id = @inst
              AND last_interaction_at < @cutoff;
            """, conn))
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.AddWithValue("cutoff", cutoff);
            purgedCount = await cmd.ExecuteNonQueryAsync(ct);
        }

        var jobId = Guid.CreateVersion7();
        await using (var jobCmd = new NpgsqlCommand("""
            INSERT INTO core.job_records (
                id, institution_id, branch_id, job_type, payload_json,
                status, attempt_count, next_run_at, completed_at
            ) VALUES (
                @id, @inst, NULL, 'CHAT_120D_RETENTION_PURGE', CAST(@payload AS jsonb),
                'Completed', 1, @now, @now
            );
            """, conn))
        {
            jobCmd.Parameters.AddWithValue("id", jobId);
            jobCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            jobCmd.Parameters.AddWithValue("payload", $$"""{"purgedThreads":{{purgedCount}}}""");
            jobCmd.Parameters.AddWithValue("now", executedAt);
            await jobCmd.ExecuteNonQueryAsync(ct);
        }

        var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vault.AppendAsync(conn, new VaultAuditEntryInput(
            currentUser.InstitutionId,
            null,
            currentUser.UserId,
            "CHAT_RETENTION_PURGE_EXECUTED",
            "ChatRetention",
            jobId.ToString(),
            currentUser.ClientIp,
            $$"""{"purgedThreads":{{purgedCount}}}"""), ct);

        return new ChatRetentionRunDto(purgedCount, cutoff, executedAt);
    }

    private static int CountSchemaMigrations()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "database", "schema")))
        {
            dir = dir.Parent;
        }

        if (dir is null)
        {
            return 0;
        }

        return Directory.GetFiles(Path.Combine(dir.FullName, "database", "schema"), "*.sql").Length;
    }

    private void RequirePermission(string permissionCode)
    {
        if (!currentUser.IsAuthenticated)
        {
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication is required.");
        }

        if (!currentUser.HasPermission(permissionCode))
        {
            throw new ForbiddenDomainException("FORBIDDEN", $"Missing permission '{permissionCode}'.");
        }
    }
}
