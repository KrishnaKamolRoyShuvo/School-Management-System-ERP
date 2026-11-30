using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Sms.Contracts.Accounting;
using Sms.Contracts.Foundation;
using Sms.Contracts.Hr;
using Sms.Contracts.People;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Testcontainers.PostgreSql;

namespace Sms.IntegrationTests;

public sealed class P11IsolatedPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("sms_erp_p11")
            .WithUsername("sms_p11")
            .WithPassword("sms_p11_pwd")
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

public sealed class P11HrAndPayrollTests(P11IsolatedPostgresFixture fixture)
    : IClassFixture<P11IsolatedPostgresFixture>
{
    private WebApplicationFactory<Program> CreateFactory()
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<SmsDbContext>>();
                services.AddDbContext<SmsDbContext>(opt => opt.UseNpgsql(fixture.ConnectionString));
            });
        });
    }

    private static async Task<string> LoginAndGetTokenAsync(
        HttpClient client, string username, string password, string totpSecretBase32)
    {
        var loginResp = await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest(username, password, "MobileJwt"));
        loginResp.EnsureSuccessStatusCode();
        var loginBody = await loginResp.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(loginBody);

        var code = new Rfc6238TotpService().ComputeCurrentCode(totpSecretBase32);
        var twoFaResp = await client.PostAsJsonAsync("/api/v1/auth/2fa/verify",
            new VerifyTwoFactorRequest(loginBody.PendingSessionId!.Value, code));
        twoFaResp.EnsureSuccessStatusCode();
        var authBody = await twoFaResp.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(authBody);
        return authBody.AccessToken!;
    }

    [Fact]
    public async Task P11_Contracts_Leave_Incentives_PinLockout_And_2ApproverBulkPay_EndToEnd()
    {
        await using var factory = CreateFactory();
        using var superAdminClient = factory.CreateClient();
        using var ownerClient = factory.CreateClient();

        // 1. Bootstrap & login both SuperAdmin and Owner (for 2-approver Bulk Pay)
        var bootResp = await superAdminClient.PostAsJsonAsync("/api/v1/bootstrap", new BootstrapRequest(
            InstitutionNameEn: "Bangladesh Model School",
            InstitutionNameBn: "বাংলাদেশ মডেল স্কুল",
            Eiin: "108811",
            TopologyMode: "Hybrid",
            InitialWingCode: "MAIN",
            InitialWingNameEn: "Main Wing",
            InitialWingNameBn: "মূল শাখা",
            InitialBranchCode: "DHKA",
            InitialBranchNameEn: "Dhaka Branch",
            InitialBranchNameBn: "ঢাকা শাখা",
            SuperAdminUsername: "superadmin_p11",
            SuperAdminEmail: "sa11@school.edu.bd",
            SuperAdminPhoneE164: "+8801700000111",
            SuperAdminPassword: "SuperStrong#111",
            SuperAdminVaultPassphrase: "VaultStrong#111",
            OwnerUsername: "owner_p11",
            OwnerEmail: "owner11@school.edu.bd",
            OwnerPhoneE164: "+8801700000112",
            OwnerPassword: "OwnerStrong#112"));
        bootResp.EnsureSuccessStatusCode();
        var boot = await bootResp.Content.ReadFromJsonAsync<BootstrapResponse>();
        Assert.NotNull(boot);

        var saToken = await LoginAndGetTokenAsync(superAdminClient, "superadmin_p11", "SuperStrong#111", boot.SuperAdminTotpSecretBase32);
        superAdminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", saToken);

        var ownerToken = await LoginAndGetTokenAsync(ownerClient, "owner_p11", "OwnerStrong#112", boot.OwnerTotpSecretBase32);
        ownerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);

        // Seed COA accounts (1010 Cash, 1020 Bank, 5010 Salary Expense, 5020 Incentives Expense)
        await superAdminClient.PostAsJsonAsync("/api/v1/accounting/accounts",
            new CreateAccountRequest("1010", "Cash in Hand", "হাতে নগদ", "Asset"));
        await superAdminClient.PostAsJsonAsync("/api/v1/accounting/accounts",
            new CreateAccountRequest("1020", "Bank Account", "ব্যাংক হিসাব", "Asset"));
        await superAdminClient.PostAsJsonAsync("/api/v1/accounting/accounts",
            new CreateAccountRequest("5010", "Salary Expense", "বেতন ব্যয়", "Expense"));
        await superAdminClient.PostAsJsonAsync("/api/v1/accounting/accounts",
            new CreateAccountRequest("5020", "Incentives Expense", "ইনসেনটিভ ব্যয়", "Expense"));

        // 2. Create 2 Employees: Teacher 1 (CASH + PIN) and Teacher 2 (DIGITAL BEFTN)
        var emp1Resp = await superAdminClient.PostAsJsonAsync("/api/v1/people/employees", new CreateEmployeeRequest(
            boot.InitialBranchId, "Karim Uddin", "করিম উদ্দিন", new DateOnly(1988, 3, 12), "Male",
            "Mirpur, Dhaka", "মিরপুর, ঢাকা", "+8801711110111", "19881234567890111",
            "EMP-1101", "Permanent", "Science", "Senior Teacher", null));
        emp1Resp.EnsureSuccessStatusCode();
        var emp1 = await emp1Resp.Content.ReadFromJsonAsync<EmployeeProfileDto>();
        Assert.NotNull(emp1);

        var emp2Resp = await superAdminClient.PostAsJsonAsync("/api/v1/people/employees", new CreateEmployeeRequest(
            boot.InitialBranchId, "Nusrat Jahan", "নুসরাত জাহান", new DateOnly(1992, 8, 22), "Female",
            "Dhanmondi, Dhaka", "ধানমন্ডি, ঢাকা", "+8801711110112", "19921234567890112",
            "EMP-1102", "MpoEnlisted", "Mathematics", "Assistant Teacher", null));
        emp2Resp.EnsureSuccessStatusCode();
        var emp2 = await emp2Resp.Content.ReadFromJsonAsync<EmployeeProfileDto>();
        Assert.NotNull(emp2);

        // 3. Create Contracts & verify encrypted digital payout details in PostgreSQL
        var c1Resp = await superAdminClient.PostAsJsonAsync("/api/v1/hr/contracts", new CreateEmploymentContractRequest(
            boot.InitialBranchId, emp1.EmployeeId, new DateOnly(2026, 1, 1),
            30000m, 0m, 30000m, 5000m, 1500m, 1500m, 0m, "CASH", "CASH", null));
        c1Resp.EnsureSuccessStatusCode();

        const string plainBankAcc = "DBBL-1102-99886789";
        var c2Resp = await superAdminClient.PostAsJsonAsync("/api/v1/hr/contracts", new CreateEmploymentContractRequest(
            boot.InitialBranchId, emp2.EmployeeId, new DateOnly(2026, 1, 1),
            24000m, 12000m, 12000m, 4000m, 1000m, 1000m, 500m, "DIGITAL", "BEFTN", plainBankAcc));
        c2Resp.EnsureSuccessStatusCode();
        var c2 = await c2Resp.Content.ReadFromJsonAsync<EmploymentContractDto>();
        Assert.NotNull(c2);
        Assert.Equal("****6789", c2.PayoutAccountMasked);

        await using (var conn = new NpgsqlConnection(fixture.ConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                "SELECT payout_account_encrypted FROM hr.employment_contracts WHERE id = @id;", conn);
            cmd.Parameters.AddWithValue("id", c2.Id);
            var cipherBytes = (byte[])(await cmd.ExecuteScalarAsync())!;
            Assert.DoesNotContain(plainBankAcc, Encoding.UTF8.GetString(cipherBytes));
        }

        // 4. Leave Type, Balance Allocation, Approval & Over-Quota Rejection
        var ltResp = await superAdminClient.PostAsJsonAsync("/api/v1/hr/leave-types",
            new CreateLeaveTypeRequest("CASUAL", "Casual Leave", "নৈমিত্তিক ছুটি", 10, true));
        ltResp.EnsureSuccessStatusCode();
        var lt = await ltResp.Content.ReadFromJsonAsync<LeaveTypeDto>();
        Assert.NotNull(lt);

        var lbResp = await superAdminClient.PostAsJsonAsync("/api/v1/hr/leave-balances",
            new AllocateLeaveBalanceRequest(emp1.EmployeeId, lt.Id, 2026, 5m));
        lbResp.EnsureSuccessStatusCode();

        var lr1Resp = await superAdminClient.PostAsJsonAsync("/api/v1/hr/leaves",
            new CreateLeaveRequest(boot.InitialBranchId, emp1.EmployeeId, lt.Id, new DateOnly(2026, 4, 5), new DateOnly(2026, 4, 7), 3m, "Family wedding"));
        lr1Resp.EnsureSuccessStatusCode();
        var lr1 = await lr1Resp.Content.ReadFromJsonAsync<LeaveRequestDto>();
        Assert.NotNull(lr1);

        var dec1 = await superAdminClient.PostAsJsonAsync($"/api/v1/hr/leaves/{lr1.Id}/decision", new LeaveDecisionRequest(true));
        dec1.EnsureSuccessStatusCode();

        var lr2Resp = await superAdminClient.PostAsJsonAsync("/api/v1/hr/leaves",
            new CreateLeaveRequest(boot.InitialBranchId, emp1.EmployeeId, lt.Id, new DateOnly(2026, 4, 15), new DateOnly(2026, 4, 17), 3m, "Extra leave"));
        lr2Resp.EnsureSuccessStatusCode();
        var lr2 = await lr2Resp.Content.ReadFromJsonAsync<LeaveRequestDto>();
        Assert.NotNull(lr2);

        var dec2 = await superAdminClient.PostAsJsonAsync($"/api/v1/hr/leaves/{lr2.Id}/decision", new LeaveDecisionRequest(true));
        Assert.Equal(HttpStatusCode.Conflict, dec2.StatusCode);

        // 5. Set Payout PIN & Add Anytime Incentive for Teacher 1
        var pinResp = await superAdminClient.PostAsJsonAsync($"/api/v1/hr/employees/{emp1.EmployeeId}/payout-pin", new SetPayoutPinRequest("4829"));
        pinResp.EnsureSuccessStatusCode();

        var inc1Resp = await superAdminClient.PostAsJsonAsync("/api/v1/hr/incentives",
            new CreateIncentiveRequest(boot.InitialBranchId, emp1.EmployeeId, "EXAM_DUTY", "Board Exam Invigilation", 2500m));
        inc1Resp.EnsureSuccessStatusCode();

        // 6. Create & Approve Payroll Run
        var runResp = await superAdminClient.PostAsJsonAsync("/api/v1/hr/payroll-runs", new CreatePayrollRunRequest(
            boot.InitialBranchId, 2026, 4, 30,
            [
                new PayrollEmployeeWorkInput(emp1.EmployeeId, 30, 1000m, 0m),
                new PayrollEmployeeWorkInput(emp2.EmployeeId, 30, 0m, 0m)
            ]));
        runResp.EnsureSuccessStatusCode();
        var draftRun = await runResp.Content.ReadFromJsonAsync<PayrollRunDto>();
        Assert.NotNull(draftRun);
        Assert.Equal(2, draftRun.Items.Count);

        var appResp = await superAdminClient.PostAsync($"/api/v1/hr/payroll-runs/{draftRun.Id}/approve", null);
        appResp.EnsureSuccessStatusCode();
        var approvedRun = await appResp.Content.ReadFromJsonAsync<PayrollRunDto>();
        Assert.NotNull(approvedRun);

        var cashItem = approvedRun.Items.Single(i => i.EmployeeId == emp1.EmployeeId);
        var digitalItem = approvedRun.Items.Single(i => i.EmployeeId == emp2.EmployeeId);

        // Verify DB trigger blocks silent recalculation of approved payroll item
        await using (var conn = new NpgsqlConnection(fixture.ConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                "UPDATE hr.payroll_items SET fixed_salary_bdt = fixed_salary_bdt + 500 WHERE id = @id;", conn);
            cmd.Parameters.AddWithValue("id", cashItem.Id);
            var ex = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
            Assert.Contains("APPROVED_PAYROLL_IMMUTABLE", ex.Message);
        }

        // 7. Counter Cash PIN: 5 failed attempts lock out (423), HR resets PIN, valid PIN pays salary + incentive
        for (var attempt = 1; attempt <= 4; attempt++)
        {
            var bad = await superAdminClient.PostAsJsonAsync($"/api/v1/hr/payroll-items/{cashItem.Id}/pay-cash",
                new PaySalaryCashRequest("9999"));
            Assert.Equal(HttpStatusCode.Unauthorized, bad.StatusCode);
        }

        var fifthBad = await superAdminClient.PostAsJsonAsync($"/api/v1/hr/payroll-items/{cashItem.Id}/pay-cash",
            new PaySalaryCashRequest("9999"));
        Assert.Equal((HttpStatusCode)423, fifthBad.StatusCode);

        var lockedEvenWithGoodPin = await superAdminClient.PostAsJsonAsync($"/api/v1/hr/payroll-items/{cashItem.Id}/pay-cash",
            new PaySalaryCashRequest("4829"));
        Assert.Equal((HttpStatusCode)423, lockedEvenWithGoodPin.StatusCode);

        var resetResp = await superAdminClient.PostAsJsonAsync($"/api/v1/hr/employees/{emp1.EmployeeId}/payout-pin/reset",
            new ResetPayoutPinRequest("7391"));
        resetResp.EnsureSuccessStatusCode();

        var payCashResp = await superAdminClient.PostAsJsonAsync($"/api/v1/hr/payroll-items/{cashItem.Id}/pay-cash",
            new PaySalaryCashRequest("7391", "idem-cash-1101"));
        payCashResp.EnsureSuccessStatusCode();
        var cashPayment = await payCashResp.Content.ReadFromJsonAsync<SalaryPaymentDto>();
        Assert.NotNull(cashPayment);
        Assert.True(cashPayment.PinVerified);
        Assert.Equal(2500m, cashPayment.IncentivesBdt);
        // 30000 (basic) + 5000 (house) + 1500 (med) + 1000 (extra) - 1500 (pf) + 2500 (incentive) = 38500
        Assert.Equal(38500m, cashPayment.NetPaidBdt);

        // Idempotency replay returns same payment without duplicate ledger
        var replayCash = await superAdminClient.PostAsJsonAsync($"/api/v1/hr/payroll-items/{cashItem.Id}/pay-cash",
            new PaySalaryCashRequest("7391", "idem-cash-1101"));
        replayCash.EnsureSuccessStatusCode();
        var replayedDto = await replayCash.Content.ReadFromJsonAsync<SalaryPaymentDto>();
        Assert.NotNull(replayedDto);
        Assert.Equal(cashPayment.Id, replayedDto.Id);

        // Post-payout incentive stays Pending for next payroll run
        var postIncResp = await superAdminClient.PostAsJsonAsync("/api/v1/hr/incentives",
            new CreateIncentiveRequest(boot.InitialBranchId, emp1.EmployeeId, "EXTRA_CLASS", "Next cycle bonus", 1200m));
        postIncResp.EnsureSuccessStatusCode();
        var postInc = await postIncResp.Content.ReadFromJsonAsync<IncentiveDto>();
        Assert.NotNull(postInc);
        Assert.Equal("Pending", postInc.Status);

        // Download Bangla/English Payslip PDF
        var pdfBytes = await superAdminClient.GetByteArrayAsync($"/api/v1/hr/salary-payments/{cashPayment.Id}/payslip.pdf");
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(pdfBytes.Take(5).ToArray()));

        // 8. 2-Approver Bulk Pay: self-approval blocked (403), Owner executes DIGITAL via SIM_BEFTN
        var reqBulk = await superAdminClient.PostAsync($"/api/v1/hr/payroll-runs/{approvedRun.Id}/bulk-request", null);
        reqBulk.EnsureSuccessStatusCode();

        var selfApprove = await superAdminClient.PostAsJsonAsync($"/api/v1/hr/payroll-runs/{approvedRun.Id}/bulk-approve",
            new BulkApprovePayrollRequest("SIM_BEFTN"));
        Assert.Equal(HttpStatusCode.Forbidden, selfApprove.StatusCode);

        var ownerApprove = await ownerClient.PostAsJsonAsync($"/api/v1/hr/payroll-runs/{approvedRun.Id}/bulk-approve",
            new BulkApprovePayrollRequest("SIM_BEFTN"));
        ownerApprove.EnsureSuccessStatusCode();
        var bulkResult = await ownerApprove.Content.ReadFromJsonAsync<BulkPayrollResultDto>();
        Assert.NotNull(bulkResult);
        Assert.Equal(1, bulkResult.PaidDigitalCount);
        Assert.Equal(0, bulkResult.SkippedCashCount); // emp1 already paid via counter PIN
        Assert.Equal(digitalItem.EmployeeId, bulkResult.Payments[0].EmployeeId);
        Assert.True(bulkResult.Payments[0].IsSimulated);

        // Verify Trial Balance is balanced (Debits == Credits)
        var tb = await superAdminClient.GetFromJsonAsync<List<TrialBalanceLineDto>>($"/api/v1/accounting/trial-balance?branchId={boot.InitialBranchId}");
        Assert.NotNull(tb);
        Assert.Equal(tb.Sum(l => l.TotalDebit), tb.Sum(l => l.TotalCredit));
    }
}
