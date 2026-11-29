using System.Collections.Concurrent;
using System.Text;
using Npgsql;
using Sms.Infrastructure.Jobs;
using Sms.Infrastructure.Sync;
using Sms.Infrastructure.Vault;

namespace Sms.IntegrationTests;

public sealed class Stage1DatabaseInvariantsAndSpikesTests(PostgresTestFixture fixture)
    : IClassFixture<PostgresTestFixture>
{
    private async Task EnsureStage1SqlAppliedAsync(NpgsqlConnection conn)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "database", "schema", "01_stage1_foundation_and_invariants.sql")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        var sqlPath = Path.Combine(dir.FullName, "database", "schema", "01_stage1_foundation_and_invariants.sql");
        var ddl = await File.ReadAllTextAsync(sqlPath);

        await using var cmd = new NpgsqlCommand(ddl, conn);
        await cmd.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task DB_INV01_INV02_DeferrableDoubleEntryTrigger_AllowsBalancedJournalAndRejectsUnbalancedOrMutation()
    {
        await using var conn = new NpgsqlConnection(fixture.ConnectionString);
        await conn.OpenAsync();
        await EnsureStage1SqlAppliedAsync(conn);

        var instId = Guid.CreateVersion7();
        var branchId = Guid.CreateVersion7();
        var cashAccountId = Guid.CreateVersion7();
        var tuitionAccountId = Guid.CreateVersion7();

        await using (var seedAccounts = new NpgsqlCommand("""
            INSERT INTO finance.accounts (id, institution_id, code, name_en, name_bn, account_type)
            VALUES
                (@cash, @inst, '1010', 'Cash in Hand', 'নগদ তহবিল', 'Asset'),
                (@tuition, @inst, '4010', 'Tuition Income', 'টিউশন আয়', 'Income');
            """, conn))
        {
            seedAccounts.Parameters.AddWithValue("cash", cashAccountId);
            seedAccounts.Parameters.AddWithValue("tuition", tuitionAccountId);
            seedAccounts.Parameters.AddWithValue("inst", instId);
            await seedAccounts.ExecuteNonQueryAsync();
        }

        // 1. Valid balanced entry commits cleanly even though line 1 alone is temporarily unbalanced mid-transaction
        var validEntryId = Guid.CreateVersion7();
        var validLine1Id = Guid.CreateVersion7();
        await using (var tx = await conn.BeginTransactionAsync())
        {
            await using var insertEntry = new NpgsqlCommand("""
                INSERT INTO finance.journal_entries (
                    id, institution_id, branch_id, reference_code, reference_serial,
                    source_type, source_id, business_date, status
                ) VALUES (@id, @inst, @branch, 'DHKU', 1001, 'PAYMENT', @src, '2026-11-30', 'POSTED');
                """, conn, tx);
            insertEntry.Parameters.AddWithValue("id", validEntryId);
            insertEntry.Parameters.AddWithValue("inst", instId);
            insertEntry.Parameters.AddWithValue("branch", branchId);
            insertEntry.Parameters.AddWithValue("src", Guid.CreateVersion7());
            await insertEntry.ExecuteNonQueryAsync();

            await using var insertLines = new NpgsqlCommand("""
                INSERT INTO finance.journal_lines (id, journal_entry_id, institution_id, branch_id, account_id, debit, credit)
                VALUES
                    (@l1, @entry, @inst, @branch, @cash, 5000.00, 0.00),
                    (@l2, @entry, @inst, @branch, @tuition, 0.00, 5000.00);
                """, conn, tx);
            insertLines.Parameters.AddWithValue("l1", validLine1Id);
            insertLines.Parameters.AddWithValue("l2", Guid.CreateVersion7());
            insertLines.Parameters.AddWithValue("entry", validEntryId);
            insertLines.Parameters.AddWithValue("inst", instId);
            insertLines.Parameters.AddWithValue("branch", branchId);
            insertLines.Parameters.AddWithValue("cash", cashAccountId);
            insertLines.Parameters.AddWithValue("tuition", tuitionAccountId);
            await insertLines.ExecuteNonQueryAsync();

            await tx.CommitAsync();
        }

        // 2. Unbalanced entry (5000 debit vs 4500 credit) MUST fail at COMMIT via DEFERRABLE trigger
        await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await using var badTx = await conn.BeginTransactionAsync();
            var badEntryId = Guid.CreateVersion7();

            await using var insertBadEntry = new NpgsqlCommand("""
                INSERT INTO finance.journal_entries (
                    id, institution_id, branch_id, reference_code, reference_serial,
                    source_type, source_id, business_date, status
                ) VALUES (@id, @inst, @branch, 'DHKU', 1002, 'PAYMENT', @src, '2026-11-30', 'POSTED');
                """, conn, badTx);
            insertBadEntry.Parameters.AddWithValue("id", badEntryId);
            insertBadEntry.Parameters.AddWithValue("inst", instId);
            insertBadEntry.Parameters.AddWithValue("branch", branchId);
            insertBadEntry.Parameters.AddWithValue("src", Guid.CreateVersion7());
            await insertBadEntry.ExecuteNonQueryAsync();

            await using var insertBadLines = new NpgsqlCommand("""
                INSERT INTO finance.journal_lines (id, journal_entry_id, institution_id, branch_id, account_id, debit, credit)
                VALUES
                    (@l1, @entry, @inst, @branch, @cash, 5000.00, 0.00),
                    (@l2, @entry, @inst, @branch, @tuition, 0.00, 4500.00);
                """, conn, badTx);
            insertBadLines.Parameters.AddWithValue("l1", Guid.CreateVersion7());
            insertBadLines.Parameters.AddWithValue("l2", Guid.CreateVersion7());
            insertBadLines.Parameters.AddWithValue("entry", badEntryId);
            insertBadLines.Parameters.AddWithValue("inst", instId);
            insertBadLines.Parameters.AddWithValue("branch", branchId);
            insertBadLines.Parameters.AddWithValue("cash", cashAccountId);
            insertBadLines.Parameters.AddWithValue("tuition", tuitionAccountId);
            await insertBadLines.ExecuteNonQueryAsync();

            await badTx.CommitAsync();
        });

        // 3. INV-02: Attempting UPDATE or DELETE on a posted journal line fails immediately
        await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await using var mutate = new NpgsqlCommand(
                "UPDATE finance.journal_lines SET debit = 9999.00 WHERE id = @id;", conn);
            mutate.Parameters.AddWithValue("id", validLine1Id);
            await mutate.ExecuteNonQueryAsync();
        });
    }

    [Fact]
    public async Task DB_INV13_AdmissionFeePartialUniqueIndex_BlocksSecondPaidAdmissionFeeForSameEnrollment()
    {
        await using var conn = new NpgsqlConnection(fixture.ConnectionString);
        await conn.OpenAsync();
        await EnsureStage1SqlAppliedAsync(conn);

        var instId = Guid.CreateVersion7();
        var branchId = Guid.CreateVersion7();
        var enrollmentId = Guid.CreateVersion7();

        await using (var first = new NpgsqlCommand("""
            INSERT INTO finance.student_fee_schedules (
                id, institution_id, branch_id, enrollment_id, cohort_code,
                fee_type, billing_year_month, net_amount, paid_amount, status, paid_receipt_number
            ) VALUES (
                @id, @inst, @branch, @enr, 'SSC-2028',
                'ADMISSION', NULL, 5000.00, 5000.00, 'PAID', 'ONLN-000001'
            );
            """, conn))
        {
            first.Parameters.AddWithValue("id", Guid.CreateVersion7());
            first.Parameters.AddWithValue("inst", instId);
            first.Parameters.AddWithValue("branch", branchId);
            first.Parameters.AddWithValue("enr", enrollmentId);
            await first.ExecuteNonQueryAsync();
        }

        // Attempting a second PAID ADMISSION row for the same enrollment is rejected by PostgreSQL
        await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await using var duplicate = new NpgsqlCommand("""
                INSERT INTO finance.student_fee_schedules (
                    id, institution_id, branch_id, enrollment_id, cohort_code,
                    fee_type, billing_year_month, net_amount, paid_amount, status, paid_receipt_number
                ) VALUES (
                    @id, @inst, @branch, @enr, 'SSC-2028',
                    'ADMISSION', NULL, 5000.00, 5000.00, 'PAID', 'ONLN-000002'
                );
                """, conn);
            duplicate.Parameters.AddWithValue("id", Guid.CreateVersion7());
            duplicate.Parameters.AddWithValue("inst", instId);
            duplicate.Parameters.AddWithValue("branch", branchId);
            duplicate.Parameters.AddWithValue("enr", enrollmentId);
            await duplicate.ExecuteNonQueryAsync();
        });
    }

    [Fact]
    public async Task DB_D043_TamperEvidentVault_EncryptsSensitivePayloadAndVerifiesHashChain()
    {
        await using var conn = new NpgsqlConnection(fixture.ConnectionString);
        await conn.OpenAsync();
        await EnsureStage1SqlAppliedAsync(conn);

        var encKey = Encoding.UTF8.GetBytes("0123456789abcdef0123456789abcdef");
        var hmacKey = Encoding.UTF8.GetBytes("fedcba9876543210fedcba9876543210");
        var vault = new TamperEvidentVaultService(encKey, hmacKey);
        var instId = Guid.CreateVersion7();

        for (var i = 1; i <= 5; i++)
        {
            await vault.AppendAsync(conn, new VaultAuditEntryInput(
                InstitutionId: instId,
                BranchId: null,
                ActorUserId: Guid.CreateVersion7(),
                ActionCode: $"FORM_FIELD_CREATED_{i}",
                EntityType: "FormField",
                EntityId: $"field-{i}",
                ClientIpPlaintext: $"103.112.44.{i}",
                SensitiveJsonPayload: $$"""{"creatorIp":"103.112.44.{{i}}","pcName":"ACCOUNTS-PC-01"}"""));
        }

        // Verify plaintext IP does NOT appear in raw database bytes
        await using (var rawCheck = new NpgsqlCommand(
            "SELECT encrypted_sensitive_payload FROM vault.security_audit_logs WHERE institution_id = @inst LIMIT 1;", conn))
        {
            rawCheck.Parameters.AddWithValue("inst", instId);
            var rawBytes = (byte[])(await rawCheck.ExecuteScalarAsync())!;
            var asUtf8 = Encoding.UTF8.GetString(rawBytes);
            Assert.DoesNotContain("103.112.44", asUtf8);
            Assert.Contains("ACCOUNTS-PC-01", vault.DecryptPayload(rawBytes));
        }

        var report = await vault.VerifyChainIntegrityAsync(conn, instId);
        Assert.True(report.IsIntact);
        Assert.Equal(5, report.VerifiedRowCount);
    }

    [Fact]
    public async Task DB_D037_HelpSearchPgTrgm_MatchesPhoneticTransliterationAndTypos()
    {
        await using var conn = new NpgsqlConnection(fixture.ConnectionString);
        await conn.OpenAsync();
        await EnsureStage1SqlAppliedAsync(conn);

        await using (var seed = new NpgsqlCommand("""
            INSERT INTO comms.help_articles (
                id, slug, module_code, title_en, title_bn, keywords_search, summary_en, summary_bn, related_slugs
            ) VALUES (
                @id, 'pay-whole-year-fee', 'FEE',
                'How to Pay Whole-Year School Fees Online',
                'অনলাইনে পুরো বছরের বেতন পরিশোধের নিয়ম',
                'beton tuition fee payment whole year বেতন ফি পরিশোধ',
                'Select unpaid months and pay in one receipt.',
                'অপরিশোধিত মাসগুলো নির্বাচন করে এক রসিদে পরিশোধ করুন।',
                ARRAY['double-payment-cashback', 'download-receipt']
            ) ON CONFLICT (slug) DO NOTHING;
            """, conn))
        {
            seed.Parameters.AddWithValue("id", Guid.CreateVersion7());
            await seed.ExecuteNonQueryAsync();
        }

        // Search using misspelled/transliterated query 'beton tuiton' via pg_trgm word_similarity
        await using var query = new NpgsqlCommand("""
            SELECT slug
              FROM comms.help_articles
             WHERE word_similarity(@q, title_en || ' ' || title_bn || ' ' || keywords_search) > 0.35
             ORDER BY word_similarity(@q, title_en || ' ' || title_bn || ' ' || keywords_search) DESC
             LIMIT 1;
            """, conn);
        query.Parameters.AddWithValue("q", "beton tuiton");

        var matchedSlug = await query.ExecuteScalarAsync() as string;
        Assert.Equal("pay-whole-year-fee", matchedSlug);
    }

    [Fact]
    public async Task SPIKE_P001_P004_SyncConflictCounterJumpAndParallelSkipLockedJobWorkers_PassAllInvariants()
    {
        await using var conn = new NpgsqlConnection(fixture.ConnectionString);
        await conn.OpenAsync();
        await EnsureStage1SqlAppliedAsync(conn);

        // --- Spike P-001: Sync Replay + Non-Owner Conflict + Post-Restore Counter Jump ---
        var sync = new OutboxSyncCoordinator();
        var evtId = Guid.CreateVersion7();
        var originNode = Guid.CreateVersion7();
        var entityId = Guid.CreateVersion7();

        var validEvent = new IncomingSyncEvent(
            evtId, originNode, SenderBranchCode: "DHKU", ExpectedOwnerBranchCode: "DHKU",
            EntityType: "Attendance", EntityId: entityId, RowVersion: 1, PayloadJson: """{"status":"Present"}""");

        Assert.Equal(SyncApplyOutcome.Applied, await sync.ApplyIncomingEventAsync(conn, validEvent));
        Assert.Equal(SyncApplyOutcome.DuplicateIgnored, await sync.ApplyIncomingEventAsync(conn, validEvent));

        var rogueNonOwnerEvent = new IncomingSyncEvent(
            Guid.CreateVersion7(), originNode, SenderBranchCode: "CTGA", ExpectedOwnerBranchCode: "DHKU",
            EntityType: "Student", EntityId: Guid.CreateVersion7(), RowVersion: 2, PayloadJson: """{"tamper":true}""");

        Assert.Equal(SyncApplyOutcome.RoutedToConflictQueue, await sync.ApplyIncomingEventAsync(conn, rogueNonOwnerEvent));

        // Simulate branch counter restored to 85 when Central already has DHKU-000140
        await sync.ReconcileBranchCounterAfterRestoreAsync(conn, "DHKU", 85);
        var jumpedSerial = await sync.ReconcileBranchCounterAfterRestoreAsync(conn, "DHKU", 140);
        Assert.Equal(140, jumpedSerial);

        // --- Spike P-004: 20 Parallel Workers Claiming 20 Durable Jobs via FOR UPDATE SKIP LOCKED ---
        var jobQueue = new PostgresDurableJobQueue();
        var instId = Guid.CreateVersion7();
        var enqueuedIds = new List<Guid>();
        for (var i = 0; i < 20; i++)
        {
            enqueuedIds.Add(await jobQueue.EnqueueAsync(conn, instId, "SEND_ABSENCE_SMS", $$"""{"idx":{{i}}}""", maxAttempts: 2));
        }

        var claimedIds = new ConcurrentBag<Guid>();
        await Task.WhenAll(Enumerable.Range(0, 20).Select(async workerIdx =>
        {
            await using var workerConn = new NpgsqlConnection(fixture.ConnectionString);
            await workerConn.OpenAsync();
            var claimed = await jobQueue.ClaimNextDueJobAsync(workerConn, $"worker-{workerIdx}");
            if (claimed is not null && enqueuedIds.Contains(claimed.Id))
            {
                claimedIds.Add(claimed.Id);
                await jobQueue.MarkCompletedAsync(workerConn, claimed.Id);
            }
        }));

        Assert.Equal(20, claimedIds.Distinct().Count());

        // Exhausting max_attempts moves job cleanly to DeadLetter
        var failingJobId = await jobQueue.EnqueueAsync(conn, instId, "WEBHOOK_DELIVERY", "{}", maxAttempts: 1);
        var claimedFail = await jobQueue.ClaimNextDueJobAsync(conn, "worker-dlq");
        while (claimedFail is not null && claimedFail.Id != failingJobId)
        {
            await jobQueue.MarkCompletedAsync(conn, claimedFail.Id);
            claimedFail = await jobQueue.ClaimNextDueJobAsync(conn, "worker-dlq");
        }

        Assert.NotNull(claimedFail);
        await jobQueue.MarkFailedOrDeadLetterAsync(conn, claimedFail, "Remote SMS gateway HTTP 502");

        await using var statusCmd = new NpgsqlCommand("SELECT status FROM core.job_records WHERE id = @id;", conn);
        statusCmd.Parameters.AddWithValue("id", failingJobId);
        Assert.Equal("DeadLetter", await statusCmd.ExecuteScalarAsync() as string);
    }
}
