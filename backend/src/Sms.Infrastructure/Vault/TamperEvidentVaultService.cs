using System.Security.Cryptography;
using System.Text;
using Npgsql;

namespace Sms.Infrastructure.Vault;

public sealed record VaultAuditEntryInput(
    Guid InstitutionId,
    Guid? BranchId,
    Guid? ActorUserId,
    string ActionCode,
    string EntityType,
    string EntityId,
    string? ClientIpPlaintext,
    string SensitiveJsonPayload);

public sealed record VaultIntegrityReport(
    bool IsIntact,
    long VerifiedRowCount,
    long? FirstBrokenSequenceNo = null,
    string? FailureReason = null);

/// <summary>
/// Writes append-only, AES-256-GCM envelope-encrypted, SHA-256 hash-chained security vault entries
/// and verifies cryptographic chain integrity across the entire vault (D-043).
/// </summary>
public sealed class TamperEvidentVaultService(byte[] encryptionKey32Bytes, byte[] blindIndexHmacKey)
{
    private const string GenesisHash = "0000000000000000000000000000000000000000000000000000000000000000";

    public async Task<Guid> AppendAsync(
        NpgsqlConnection connection,
        VaultAuditEntryInput input,
        CancellationToken cancellationToken = default)
    {
        await using var tx = await connection.BeginTransactionAsync(cancellationToken);

        // Serialize chain head updates per institution using transaction-scoped advisory lock
        await using (var lockCmd = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtext(@k));", connection, tx))
        {
            lockCmd.Parameters.AddWithValue("k", $"vault_chain:{input.InstitutionId}");
            await lockCmd.ExecuteNonQueryAsync(cancellationToken);
        }

        var prevHash = GenesisHash;
        await using (var prevCmd = new NpgsqlCommand(
            "SELECT row_hash FROM vault.security_audit_logs WHERE institution_id = @inst ORDER BY sequence_no DESC LIMIT 1;",
            connection, tx))
        {
            prevCmd.Parameters.AddWithValue("inst", input.InstitutionId);
            var existing = await prevCmd.ExecuteScalarAsync(cancellationToken) as string;
            if (!string.IsNullOrEmpty(existing))
            {
                prevHash = existing;
            }
        }

        var id = Guid.CreateVersion7();
        var occurredAt = DateTimeOffset.UtcNow;
        // Truncate to microseconds to match PostgreSQL TIMESTAMPTZ storage resolution
        occurredAt = new DateTimeOffset(occurredAt.Ticks - (occurredAt.Ticks % 10), TimeSpan.Zero);

        var encryptedPayload = EncryptAesGcm(Encoding.UTF8.GetBytes(input.SensitiveJsonPayload));
        var ipBlindHash = string.IsNullOrWhiteSpace(input.ClientIpPlaintext)
            ? null
            : ComputeHmacHex(input.ClientIpPlaintext.Trim());

        var rowHash = ComputeRowHash(id, input.InstitutionId, input.ActionCode, input.EntityId, occurredAt, encryptedPayload, prevHash);

        await using (var insertCmd = new NpgsqlCommand("""
            INSERT INTO vault.security_audit_logs (
                id, institution_id, branch_id, actor_user_id, action_code,
                entity_type, entity_id, ip_blind_hash, encrypted_sensitive_payload,
                occurred_at, prev_row_hash, row_hash
            ) VALUES (
                @id, @inst, @branch, @actor, @action,
                @etype, @eid, @iphash, @payload,
                @occurred, @prev, @curr
            );
            """, connection, tx))
        {
            insertCmd.Parameters.AddWithValue("id", id);
            insertCmd.Parameters.AddWithValue("inst", input.InstitutionId);
            insertCmd.Parameters.AddWithValue("branch", (object?)input.BranchId ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("actor", (object?)input.ActorUserId ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("action", input.ActionCode);
            insertCmd.Parameters.AddWithValue("etype", input.EntityType);
            insertCmd.Parameters.AddWithValue("eid", input.EntityId);
            insertCmd.Parameters.AddWithValue("iphash", (object?)ipBlindHash ?? DBNull.Value);
            insertCmd.Parameters.AddWithValue("payload", encryptedPayload);
            insertCmd.Parameters.AddWithValue("occurred", occurredAt);
            insertCmd.Parameters.AddWithValue("prev", prevHash);
            insertCmd.Parameters.AddWithValue("curr", rowHash);
            await insertCmd.ExecuteNonQueryAsync(cancellationToken);
        }

        await tx.CommitAsync(cancellationToken);
        return id;
    }

    public async Task<VaultIntegrityReport> VerifyChainIntegrityAsync(
        NpgsqlConnection connection,
        Guid institutionId,
        CancellationToken cancellationToken = default)
    {
        await using var cmd = new NpgsqlCommand("""
            SELECT sequence_no, id, action_code, entity_id, encrypted_sensitive_payload,
                   occurred_at, prev_row_hash, row_hash
              FROM vault.security_audit_logs
             WHERE institution_id = @inst
             ORDER BY sequence_no ASC;
            """, connection);
        cmd.Parameters.AddWithValue("inst", institutionId);

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        var expectedPrev = GenesisHash;
        long count = 0;

        while (await reader.ReadAsync(cancellationToken))
        {
            count++;
            var seqNo = reader.GetInt64(0);
            var id = reader.GetGuid(1);
            var action = reader.GetString(2);
            var entityId = reader.GetString(3);
            var payload = (byte[])reader[4];
            var occurredAt = reader.GetFieldValue<DateTimeOffset>(5).ToUniversalTime();
            var prevHash = reader.GetString(6);
            var storedRowHash = reader.GetString(7);

            if (!string.Equals(prevHash, expectedPrev, StringComparison.Ordinal))
            {
                return new VaultIntegrityReport(false, count - 1, seqNo, "PREVIOUS_HASH_CHAIN_BROKEN_OR_ROW_MISSING");
            }

            var recomputed = ComputeRowHash(id, institutionId, action, entityId, occurredAt, payload, prevHash);
            if (!string.Equals(recomputed, storedRowHash, StringComparison.Ordinal))
            {
                return new VaultIntegrityReport(false, count - 1, seqNo, "ROW_CONTENT_HASH_MISMATCH");
            }

            expectedPrev = storedRowHash;
        }

        return new VaultIntegrityReport(true, count);
    }

    public string DecryptPayload(byte[] envelopeBytes)
    {
        var nonce = envelopeBytes.AsSpan(0, 12);
        var tag = envelopeBytes.AsSpan(12, 16);
        var ciphertext = envelopeBytes.AsSpan(28);
        var plaintext = new byte[ciphertext.Length];

        using var aes = new AesGcm(encryptionKey32Bytes, 16);
        aes.Decrypt(nonce, ciphertext, tag, plaintext);
        return Encoding.UTF8.GetString(plaintext);
    }

    private byte[] EncryptAesGcm(ReadOnlySpan<byte> plaintext)
    {
        var output = new byte[12 + 16 + plaintext.Length];
        var nonce = output.AsSpan(0, 12);
        var tag = output.AsSpan(12, 16);
        var ciphertext = output.AsSpan(28);

        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(encryptionKey32Bytes, 16);
        aes.Encrypt(nonce, plaintext, ciphertext, tag);
        return output;
    }

    private string ComputeHmacHex(string value)
    {
        var hash = HMACSHA256.HashData(blindIndexHmacKey, Encoding.UTF8.GetBytes(value));
        return Convert.ToHexStringLower(hash);
    }

    private static string ComputeRowHash(
        Guid id,
        Guid institutionId,
        string actionCode,
        string entityId,
        DateTimeOffset occurredAtUtc,
        byte[] encryptedPayload,
        string prevHash)
    {
        var payloadHex = Convert.ToHexStringLower(encryptedPayload);
        var canonical = $"{id:D}|{institutionId:D}|{actionCode}|{entityId}|{occurredAtUtc.UtcTicks}|{payloadHex}|{prevHash}";
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
        return Convert.ToHexStringLower(digest);
    }
}
