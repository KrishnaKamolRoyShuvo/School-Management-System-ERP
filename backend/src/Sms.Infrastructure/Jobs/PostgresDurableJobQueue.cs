using Npgsql;

namespace Sms.Infrastructure.Jobs;

public sealed record ClaimedJob(
    Guid Id,
    Guid InstitutionId,
    string JobType,
    string PayloadJson,
    int AttemptCount,
    int MaxAttempts);

/// <summary>
/// PostgreSQL FOR UPDATE SKIP LOCKED durable background job queue (Spike P-004).
/// Survives restarts, prevents duplicate execution across concurrent workers,
/// and transitions exhausted jobs cleanly into DeadLetter state.
/// </summary>
public sealed class PostgresDurableJobQueue
{
    public async Task<Guid> EnqueueAsync(
        NpgsqlConnection connection,
        Guid institutionId,
        string jobType,
        string payloadJson,
        int maxAttempts = 5,
        DateTimeOffset? runAtUtc = null,
        CancellationToken cancellationToken = default)
    {
        var jobId = Guid.CreateVersion7();

        await using var cmd = new NpgsqlCommand("""
            INSERT INTO core.job_records (
                id, institution_id, job_type, payload_json, status, attempt_count, max_attempts, next_run_at
            ) VALUES (
                @id, @inst, @type, @payload::jsonb, 'Pending', 0, @max, COALESCE(@next, NOW())
            );
            """, connection);

        cmd.Parameters.AddWithValue("id", jobId);
        cmd.Parameters.AddWithValue("inst", institutionId);
        cmd.Parameters.AddWithValue("type", jobType);
        cmd.Parameters.AddWithValue("payload", payloadJson);
        cmd.Parameters.AddWithValue("max", maxAttempts);
        var nextParam = new NpgsqlParameter("next", NpgsqlTypes.NpgsqlDbType.TimestampTz)
        {
            Value = runAtUtc.HasValue ? runAtUtc.Value.ToUniversalTime() : DBNull.Value
        };
        cmd.Parameters.Add(nextParam);
        await cmd.ExecuteNonQueryAsync(cancellationToken);

        return jobId;
    }

    public async Task<ClaimedJob?> ClaimNextDueJobAsync(
        NpgsqlConnection connection,
        string workerId,
        CancellationToken cancellationToken = default)
    {
        await using var cmd = new NpgsqlCommand("""
            UPDATE core.job_records
               SET status = 'Processing',
                   locked_by = @worker,
                   locked_at = NOW(),
                   attempt_count = attempt_count + 1
             WHERE id = (
                 SELECT id
                   FROM core.job_records
                  WHERE status IN ('Pending', 'Failed')
                    AND next_run_at <= NOW()
                  ORDER BY next_run_at ASC, id ASC
                  FOR UPDATE SKIP LOCKED
                  LIMIT 1
             )
            RETURNING id, institution_id, job_type, payload_json::text, attempt_count, max_attempts;
            """, connection);

        cmd.Parameters.AddWithValue("worker", workerId);

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
            return null;

        return new ClaimedJob(
            Id: reader.GetGuid(0),
            InstitutionId: reader.GetGuid(1),
            JobType: reader.GetString(2),
            PayloadJson: reader.GetString(3),
            AttemptCount: reader.GetInt32(4),
            MaxAttempts: reader.GetInt32(5));
    }

    public async Task MarkCompletedAsync(
        NpgsqlConnection connection,
        Guid jobId,
        CancellationToken cancellationToken = default)
    {
        await using var cmd = new NpgsqlCommand("""
            UPDATE core.job_records
               SET status = 'Completed',
                   completed_at = NOW(),
                   last_error = NULL
             WHERE id = @id;
            """, connection);
        cmd.Parameters.AddWithValue("id", jobId);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task MarkFailedOrDeadLetterAsync(
        NpgsqlConnection connection,
        ClaimedJob job,
        string errorMessage,
        CancellationToken cancellationToken = default)
    {
        var isExhausted = job.AttemptCount >= job.MaxAttempts;
        var nextStatus = isExhausted ? "DeadLetter" : "Failed";
        var backoffSeconds = Math.Pow(2, Math.Min(job.AttemptCount, 8));
        var nextRun = DateTimeOffset.UtcNow.AddSeconds(backoffSeconds);

        await using var cmd = new NpgsqlCommand("""
            UPDATE core.job_records
               SET status = @status,
                   last_error = @err,
                   next_run_at = @next
             WHERE id = @id;
            """, connection);
        cmd.Parameters.AddWithValue("status", nextStatus);
        cmd.Parameters.AddWithValue("err", errorMessage);
        cmd.Parameters.AddWithValue("next", nextRun);
        cmd.Parameters.AddWithValue("id", job.Id);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }
}
