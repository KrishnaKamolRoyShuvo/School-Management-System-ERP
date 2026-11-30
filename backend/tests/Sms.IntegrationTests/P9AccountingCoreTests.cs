using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Sms.Contracts.Accounting;
using Sms.Contracts.Foundation;
using Sms.Domain.Security;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Testcontainers.PostgreSql;

namespace Sms.IntegrationTests;

public sealed class P9IsolatedPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("sms_erp_p9")
            .WithUsername("sms_p9")
            .WithPassword("sms_p9_pwd")
            .Build();
        await _container.StartAsync();
        ConnectionString = _container.GetConnectionString();

        var options = new DbContextOptionsBuilder<SmsDbContext>()
            .UseNpgsql(ConnectionString)
            .Options;
        await using var db = new SmsDbContext(options);
        await db.EnsureBoundedSchemasCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        if (_container is not null)
            await _container.DisposeAsync();
    }
}

public sealed class P9AccountingCoreTests(P9IsolatedPostgresFixture fixture)
    : IClassFixture<P9IsolatedPostgresFixture>
{
    private WebApplicationFactory<Program> CreateFactory()
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<SmsDbContext>>();
                services.AddDbContext<SmsDbContext>(opts => opts.UseNpgsql(fixture.ConnectionString));
            });
        });
    }

    [Fact]
    public async Task P9_CashCloseGate_MismatchAlerts_Expenses_TwoApproverDeletionArchive_And_YearClose_EndToEnd()
    {
        await using var factory = CreateFactory();
        using var saClient = factory.CreateClient();
        using var ownerClient = factory.CreateClient();
        using var branchAdminClient = factory.CreateClient();
        var totp = new Rfc6238TotpService();

        var boot = await (await saClient.PostAsJsonAsync("/api/v1/bootstrap", new BootstrapRequest(
            "Dhaka Ledger Academy", "ঢাকা লেজার একাডেমি", "108900", "Hybrid",
            "MAIN", "Main Wing", "মূল",
            "DHKU", "Main Campus", "মূল শাখা",
            "sa_p9", "sa_p9@school.edu.bd", "+8801711000090", "StrongPass#90", "VaultPass#900",
            "owner_p9", "owner_p9@school.edu.bd", "+8801711000091", "OwnerPass#90"))).Content.ReadFromJsonAsync<BootstrapResponse>();

        // Provision a 3rd distinct user (Branch Admin) directly for 2-Approver Deletion testing
        var baTotp = totp.GenerateBase32Secret();
        var hasher = new Pbkdf2PasswordHasher();
        var enc = new AesGcmFieldEncryptionService(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build());
        await using (var conn = new NpgsqlConnection(fixture.ConnectionString))
        {
            await conn.OpenAsync();
            await using var instCmd = new NpgsqlCommand("SELECT institution_id FROM security.user_accounts LIMIT 1;", conn);
            var instId = (Guid)(await instCmd.ExecuteScalarAsync())!;

            await using var roleCmd = new NpgsqlCommand(
                "SELECT id FROM security.roles WHERE institution_id = @inst AND code = @code;", conn);
            roleCmd.Parameters.AddWithValue("inst", instId);
            roleCmd.Parameters.AddWithValue("code", RoleCodes.BranchAdmin);
            var baRoleId = (Guid)(await roleCmd.ExecuteScalarAsync())!;

            var baUserId = Guid.CreateVersion7();
            await using var insUser = new NpgsqlCommand("""
                INSERT INTO security.user_accounts (
                    id, institution_id, username, email, phone_e164, full_name_en, full_name_bn,
                    password_hash, is_active, two_factor_enabled, two_factor_channel, totp_secret_encrypted
                ) VALUES (
                    @id, @inst, 'ba_p9', 'ba_p9@school.edu.bd', '+8801711000092', 'Branch Admin', 'শাখা অ্যাডমিন',
                    @pw, TRUE, TRUE, 'AuthenticatorTotp', @totp
                );
                INSERT INTO security.user_roles (user_id, role_id) VALUES (@id, @rid);
                """, conn);
            insUser.Parameters.AddWithValue("id", baUserId);
            insUser.Parameters.AddWithValue("inst", instId);
            insUser.Parameters.AddWithValue("pw", hasher.HashSecret("BranchPass#90"));
            insUser.Parameters.AddWithValue("totp", enc.Encrypt(baTotp));
            insUser.Parameters.AddWithValue("rid", baRoleId);
            await insUser.ExecuteNonQueryAsync();
        }

        // Authenticate all 3 users
        async Task AuthenticateAsync(HttpClient c, string u, string p, string secret)
        {
            var l = await (await c.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(u, p, "MobileJwt"))).Content.ReadFromJsonAsync<LoginResponse>();
            var t = await (await c.PostAsJsonAsync("/api/v1/auth/2fa/verify", new VerifyTwoFactorRequest(l!.PendingSessionId!.Value, totp.ComputeCurrentCode(secret)))).Content.ReadFromJsonAsync<LoginResponse>();
            c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", t!.AccessToken);
        }

        await AuthenticateAsync(saClient, "sa_p9", "StrongPass#90", boot!.SuperAdminTotpSecretBase32);
        await AuthenticateAsync(ownerClient, "owner_p9", "OwnerPass#90", boot.OwnerTotpSecretBase32);
        await AuthenticateAsync(branchAdminClient, "ba_p9", "BranchPass#90", baTotp);

        var branchId = boot.InitialBranchId;

        // 1. Create Financial Year & Chart of Accounts
        var fy = await (await saClient.PostAsJsonAsync("/api/v1/accounting/financial-years",
            new CreateFinancialYearRequest("FY2026", new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31))))
            .Content.ReadFromJsonAsync<FinancialYearDto>();

        var accCash = await (await saClient.PostAsJsonAsync("/api/v1/accounting/accounts",
            new CreateAccountRequest("1010", "Cash in Hand", "নগদ তহবিল", "Asset"))).Content.ReadFromJsonAsync<AccountDto>();
        var accTuition = await (await saClient.PostAsJsonAsync("/api/v1/accounting/accounts",
            new CreateAccountRequest("4010", "Tuition Income", "টিউশন আয়", "Income"))).Content.ReadFromJsonAsync<AccountDto>();
        var accExpense = await (await saClient.PostAsJsonAsync("/api/v1/accounting/accounts",
            new CreateAccountRequest("5020", "Utilities Expense", "বিদ্যুৎ ও পানি খরচ", "Expense"))).Content.ReadFromJsonAsync<AccountDto>();

        // 2. Post Day 1 Cash Receipt (BDT 5000)
        var day1 = new DateOnly(2026, 2, 10);
        var day2 = new DateOnly(2026, 2, 11);

        var j1 = await (await saClient.PostAsJsonAsync("/api/v1/accounting/journals", new PostJournalEntryRequest(
            branchId, null, "FEE_PAYMENT", Guid.CreateVersion7(), day1, false,
            [new JournalLineInput(accCash!.AccountId, 5000m, 0m), new JournalLineInput(accTuition!.AccountId, 0m, 5000m)])))
            .Content.ReadFromJsonAsync<JournalEntryDto>();
        Assert.StartsWith("DHKU-", j1!.ReferenceNumber);

        // 3. Strict Yesterday-Closed Hard Gate: Day 2 Cash posting MUST fail (409 YESTERDAY_CASH_NOT_CLOSED) before Day 1 is closed!
        var blockedDay2 = await saClient.PostAsJsonAsync("/api/v1/accounting/journals", new PostJournalEntryRequest(
            branchId, null, "FEE_PAYMENT", Guid.CreateVersion7(), day2, false,
            [new JournalLineInput(accCash.AccountId, 3000m, 0m), new JournalLineInput(accTuition.AccountId, 0m, 3000m)]));
        Assert.Equal(HttpStatusCode.Conflict, blockedDay2.StatusCode);

        // 4. Close Day 1 with BDT 4500 counted (BDT 500 shortage -> ClosedWithMismatch + 2 alert jobs queued!)
        var close1 = await (await saClient.PostAsJsonAsync("/api/v1/accounting/cash-close",
            new CloseCashDayRequest(branchId, day1, 4500m, "Shortage investigated"))).Content.ReadFromJsonAsync<CashCloseDto>();
        Assert.Equal("ClosedWithMismatch", close1!.Status);
        Assert.Equal(-500m, close1.VarianceBdt);
        Assert.Equal(2, close1.AlertJobsEnqueued);

        await using (var conn = new NpgsqlConnection(fixture.ConnectionString))
        {
            await conn.OpenAsync();
            await using var jobCmd = new NpgsqlCommand(
                "SELECT COUNT(*) FROM core.job_records WHERE job_type IN ('ALERT_BRANCH_ADMIN_CASH_MISMATCH', 'ALERT_OWNER_CASH_MISMATCH_6H');", conn);
            Assert.Equal(2L, (long)(await jobCmd.ExecuteScalarAsync())!);
        }

        // Day 2 Cash posting now succeeds!
        var j2 = await saClient.PostAsJsonAsync("/api/v1/accounting/journals", new PostJournalEntryRequest(
            branchId, null, "FEE_PAYMENT", Guid.CreateVersion7(), day2, false,
            [new JournalLineInput(accCash.AccountId, 3000m, 0m), new JournalLineInput(accTuition.AccountId, 0m, 3000m)]));
        Assert.Equal(HttpStatusCode.OK, j2.StatusCode);

        // 5. Maker-Checker Expense Voucher (sa creates -> owner approves -> posts balanced journal)
        var exp = await (await saClient.PostAsJsonAsync("/api/v1/accounting/expenses",
            new CreateExpenseVoucherRequest(branchId, accExpense!.AccountId, accCash.AccountId, 1000m, "Electricity bill", day2)))
            .Content.ReadFromJsonAsync<ExpenseVoucherDto>();
        var expApproved = await (await ownerClient.PostAsync($"/api/v1/accounting/expenses/{exp!.VoucherId}/approve?approve=true", null))
            .Content.ReadFromJsonAsync<ExpenseVoucherDto>();
        Assert.Equal("Approved", expApproved!.Status);
        Assert.NotNull(expApproved.PostedJournalEntryId);

        // 6. D-012 2-Approver Deletion Reversal of j1: sa requests -> owner 1st approve -> branchAdmin 2nd approve -> Reversal + Deletion Archive!
        var delReq = await (await saClient.PostAsJsonAsync("/api/v1/accounting/deletion-requests",
            new RequestJournalDeletionRequest(j1.EntryId, "Duplicate manual receipt entry"))).Content.ReadFromJsonAsync<DeletionRequestDto>();
        Assert.Equal("PendingFirstApproval", delReq!.Status);

        var app1 = await (await ownerClient.PostAsJsonAsync($"/api/v1/accounting/deletion-requests/{delReq.RequestId}/approve",
            new ApproveJournalDeletionRequest(true, "Verified duplicate"))).Content.ReadFromJsonAsync<DeletionRequestDto>();
        Assert.Equal("PendingSecondApproval", app1!.Status);

        // Same approver (owner) cannot give 2nd approval (409)
        var dupApp = await ownerClient.PostAsJsonAsync($"/api/v1/accounting/deletion-requests/{delReq.RequestId}/approve",
            new ApproveJournalDeletionRequest(true, "Try self second"));
        Assert.Equal(HttpStatusCode.Conflict, dupApp.StatusCode);

        var app2 = await (await branchAdminClient.PostAsJsonAsync($"/api/v1/accounting/deletion-requests/{delReq.RequestId}/approve",
            new ApproveJournalDeletionRequest(true, "Second approval confirmed"))).Content.ReadFromJsonAsync<DeletionRequestDto>();
        Assert.Equal("Executed", app2!.Status);
        Assert.NotNull(app2.ReversalJournalEntryId);

        var archive = await ownerClient.GetFromJsonAsync<List<DeletionArchiveEntryDto>>($"/api/v1/accounting/deletion-archive?branchId={branchId}");
        Assert.Single(archive!);
        Assert.Equal(j1.EntryId, archive![0].OriginalJournalEntryId);

        // Trial Balance must strictly balance (SUM(Debit) == SUM(Credit))
        var tb = await saClient.GetFromJsonAsync<List<TrialBalanceLineDto>>($"/api/v1/accounting/trial-balance?branchId={branchId}");
        Assert.Equal(tb!.Sum(x => x.TotalDebit), tb!.Sum(x => x.TotalCredit));

        // 7. Close Financial Year -> posting into closed year blocked (409 FINANCIAL_YEAR_CLOSED)
        await saClient.PostAsync($"/api/v1/accounting/financial-years/{fy!.FinancialYearId}/close", null);
        var closedYearPost = await saClient.PostAsJsonAsync("/api/v1/accounting/journals", new PostJournalEntryRequest(
            branchId, null, "OPENING_BALANCE", Guid.CreateVersion7(), day2, false,
            [new JournalLineInput(accCash.AccountId, 100m, 0m), new JournalLineInput(accTuition.AccountId, 0m, 100m)]));
        Assert.Equal(HttpStatusCode.Conflict, closedYearPost.StatusCode);
    }
}
