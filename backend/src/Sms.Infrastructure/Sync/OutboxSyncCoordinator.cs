using Npgsql;

namespace Sms.Infrastructure.Sync;

public sealed record IncomingSyncEvent(
    Guid EventId,
    Guid OriginNodeId,
    string SenderBranchCode,
    string ExpectedOwnerBranchCode,
    string EntityType,
    Guid EntityId,
    long RowVersion,
    string PayloadJson);

public enum SyncApplyOutcome
{
    Applied = 1,
    DuplicateIgnored = 2,
    RoutedToConflictQueue = 3
}

/// <summary>
/// Outbox/Inbox HTTPS sync coordinator enforcing the One-Owner rule (D-022),
/// replay idempotency, conflict-queue routing, and post-restore serial counter jump (Spike P-001).
/// </summary>
public sealed class OutboxSyncCoordinator
{
    public async Task<SyncApplyOutcome> ApplyIncomingEventAsync(
        NpgsqlConnection connection,
        IncomingSyncEvent evt,
        CancellationToken cancellationToken = default)
    {
        await using var tx = await connection.BeginTransactionAsync(cancellationToken);

        await using (var lockCmd = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended('sync_evt_' || @id::text, 1301));", connection, tx))
        {
            lockCmd.Parameters.AddWithValue("id", evt.EventId);
            await lockCmd.ExecuteNonQueryAsync(cancellationToken);
        }

        // 1. Replay / duplicate delivery check
        await using (var dupCmd = new NpgsqlCommand(
            "SELECT 1 FROM sync.sync_inbox_applied WHERE event_id = @id;", connection, tx))
        {
            dupCmd.Parameters.AddWithValue("id", evt.EventId);
            if (await dupCmd.ExecuteScalarAsync(cancellationToken) is not null)
            {
                await tx.RollbackAsync(cancellationToken);
                return SyncApplyOutcome.DuplicateIgnored;
            }
        }

        // 2. One-Owner enforcement: non-owner writes never overwrite; route to conflict queue
        if (!string.Equals(evt.SenderBranchCode.Trim(), evt.ExpectedOwnerBranchCode.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            await using var conflictCmd = new NpgsqlCommand("""
                INSERT INTO sync.sync_conflicts (
                    id, event_id, origin_node_id, expected_owner_branch, sender_branch,
                    entity_type, entity_id, conflict_reason, incoming_payload, status
                ) VALUES (
                    @cid, @eid, @node, @expected, @sender,
                    @etype, @entid, 'NON_OWNER_WRITE_REJECTED', @payload::jsonb, 'OPEN'
                );
                """, connection, tx);

            conflictCmd.Parameters.AddWithValue("cid", Guid.CreateVersion7());
            conflictCmd.Parameters.AddWithValue("eid", evt.EventId);
            conflictCmd.Parameters.AddWithValue("node", evt.OriginNodeId);
            conflictCmd.Parameters.AddWithValue("expected", evt.ExpectedOwnerBranchCode.Trim().ToUpperInvariant());
            conflictCmd.Parameters.AddWithValue("sender", evt.SenderBranchCode.Trim().ToUpperInvariant());
            conflictCmd.Parameters.AddWithValue("etype", evt.EntityType);
            conflictCmd.Parameters.AddWithValue("entid", evt.EntityId);
            conflictCmd.Parameters.AddWithValue("payload", evt.PayloadJson);
            await conflictCmd.ExecuteNonQueryAsync(cancellationToken);

            await RecordInboxAppliedAsync(connection, tx, evt, cancellationToken);
            await tx.CommitAsync(cancellationToken);
            return SyncApplyOutcome.RoutedToConflictQueue;
        }

        await RecordInboxAppliedAsync(connection, tx, evt, cancellationToken);
        await tx.CommitAsync(cancellationToken);
        return SyncApplyOutcome.Applied;
    }

    /// <summary>
    /// Post-restore safeguard: ensures a restored branch server jumps its counter past any serial
    /// already synced to Central before opening cash operations.
    /// </summary>
    public async Task<long> ReconcileBranchCounterAfterRestoreAsync(
        NpgsqlConnection connection,
        string branchCode,
        long centralMaxSerial,
        CancellationToken cancellationToken = default)
    {
        var cleanCode = branchCode.Trim().ToUpperInvariant();
        await using var cmd = new NpgsqlCommand("""
            INSERT INTO finance.number_counters (branch_code, last_serial, updated_at)
            VALUES (@code, @centralMax, NOW())
            ON CONFLICT (branch_code) DO UPDATE
               SET last_serial = GREATEST(finance.number_counters.last_serial, EXCLUDED.last_serial),
                   updated_at = NOW()
            RETURNING last_serial;
            """, connection);

        cmd.Parameters.AddWithValue("code", cleanCode);
        cmd.Parameters.AddWithValue("centralMax", Math.Max(0, centralMaxSerial));

        return (long)(await cmd.ExecuteScalarAsync(cancellationToken))!;
    }

    private static async Task RecordInboxAppliedAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction tx,
        IncomingSyncEvent evt,
        CancellationToken cancellationToken)
    {
        await using var cmd = new NpgsqlCommand("""
            INSERT INTO sync.sync_inbox_applied (event_id, origin_node_id, entity_type, entity_id)
            VALUES (@id, @node, @etype, @entid);
            """, connection, tx);
        cmd.Parameters.AddWithValue("id", evt.EventId);
        cmd.Parameters.AddWithValue("node", evt.OriginNodeId);
        cmd.Parameters.AddWithValue("etype", evt.EntityType);
        cmd.Parameters.AddWithValue("entid", evt.EntityId);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }
}
