using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Sms.Contracts.Accounting;
using Sms.Contracts.Fees;
using Sms.Contracts.Foundation;
using Sms.Contracts.People;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Testcontainers.PostgreSql;

namespace Sms.IntegrationTests;

public sealed class P10IsolatedPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("sms_erp_p10")
            .WithUsername("sms_p10")
            .WithPassword("sms_p10_pwd")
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

public sealed class P10FeesAndCashbackTests(P10IsolatedPostgresFixture fixture)
    : IClassFixture<P10IsolatedPostgresFixture>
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
    public async Task P10_DynamicForm_MidYearBilling_WholeYearCheckout_Inv13Guard_BanglaPdf_And_3WayCashback_EndToEnd()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var totp = new Rfc6238TotpService();

        var boot = await (await client.PostAsJsonAsync("/api/v1/bootstrap", new BootstrapRequest(
            "Dhaka Commerce School", "ঢাকা কমার্স স্কুল", "108950", "Hybrid",
            "GEN", "General Wing", "সাধারণ",
            "DHKU", "Main Campus", "মূল শাখা",
            "sa_p10", "sa_p10@school.edu.bd", "+8801711000100", "StrongPass#10", "VaultPass#100",
            "owner_p10", "owner_p10@school.edu.bd", "+8801711000101", "OwnerPass#10"))).Content.ReadFromJsonAsync<BootstrapResponse>();

        var login = await (await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("sa_p10", "StrongPass#10", "MobileJwt"))).Content.ReadFromJsonAsync<LoginResponse>();
        var tokens = await (await client.PostAsJsonAsync("/api/v1/auth/2fa/verify",
            new VerifyTwoFactorRequest(login!.PendingSessionId!.Value, totp.ComputeCurrentCode(boot!.SuperAdminTotpSecretBase32))))
            .Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens!.AccessToken);

        var cp = await client.GetFromJsonAsync<SuperAdminControlPlaneDto>("/api/v1/superadmin/control-plane");
        var wingId = cp!.Wings[0].Id;
        var branchId = boot.InitialBranchId;

        var accCash = await (await client.PostAsJsonAsync("/api/v1/accounting/accounts",
            new CreateAccountRequest("1010", "Cash in Hand", "নগদ", "Asset"))).Content.ReadFromJsonAsync<AccountDto>();
        var accTuition = await (await client.PostAsJsonAsync("/api/v1/accounting/accounts",
            new CreateAccountRequest("4010", "Tuition Income", "টিউশন", "Income"))).Content.ReadFromJsonAsync<AccountDto>();
        await client.PostAsJsonAsync("/api/v1/accounting/accounts",
            new CreateAccountRequest("4090", "Advance Credit", "অগ্রিম", "Liability"));

        // 1. Blank-Canvas Dynamic Fee Form Builder (XSS blocked 400; valid published 200)
        var xssFormRes = await client.PostAsJsonAsync("/api/v1/fees/forms", new CreateFeeFormTemplateRequest(
            branchId, wingId, "LAB-FEE", "Lab Fee", "ল্যাব ফি", "CUSTOM", accTuition!.AccountId,
            100m, 2000m, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31),
            [new("note", "<script>alert(1)</script>", "নোট", "Text", true, null)]));
        Assert.Equal(HttpStatusCode.BadRequest, xssFormRes.StatusCode);

        var formRes = await client.PostAsJsonAsync("/api/v1/fees/forms", new CreateFeeFormTemplateRequest(
            branchId, wingId, "LAB-FEE", "Lab Fee", "ল্যাব ফি", "CUSTOM", accTuition.AccountId,
            100m, 2000m, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31),
            [new("words", "Amount in Words", "কথায় পরিমাণ", "AmountInWords", true, null)]));
        Assert.Equal(HttpStatusCode.OK, formRes.StatusCode);

        // 2. Setup Student + Enrollment + Mid-Year Schedule (Admitted in Month 4 -> Jan..Mar NOT_APPLICABLE, Apr..Dec BILLED)
        var setup = await (await client.PostAsJsonAsync("/api/v1/academics/setup", new CreateAcademicSetupRequest(
            branchId, wingId, "2026", "Session 2026", "২০২৬",
            new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31),
            "CLS07", "Class 7", "সপ্তম", 7,
            "MORN", "Morning", "প্রভাত", "7-A", 40, "CoEducation"))).Content.ReadFromJsonAsync<AcademicSetupResultDto>();

        var stu = await (await client.PostAsJsonAsync("/api/v1/people/students", new CreateStudentRequest(
            branchId, wingId, "Tahmid Hasan", "তাহমিদ হাসান", new DateOnly(2013, 1, 1),
            "Male", "O+", "Islam", "Dhaka", "ঢাকা", "+8801711300001", null, null, "FEE-STU-01"))).Content.ReadFromJsonAsync<StudentProfileDto>();

        var enr = await (await client.PostAsJsonAsync("/api/v1/academics/enrollments", new CreateEnrollmentRequest(
            stu!.StudentId, setup!.SessionId, setup.ClassId, setup.SectionId, null, 1, [])))
            .Content.ReadFromJsonAsync<EnrollmentDto>();

        var schedule = await (await client.PostAsJsonAsync("/api/v1/fees/schedules/generate",
            new GenerateStudentFeeScheduleRequest(branchId, enr!.EnrollmentId, "2026-C7", 2026, 1, 12, 4, "FromAdmissionMonthOnly", 5000m, 1500m)))
            .Content.ReadFromJsonAsync<List<FeeScheduleItemDto>>();
        Assert.Equal(3, schedule!.Count(s => s.Status == "NOT_APPLICABLE"));
        Assert.Equal(9, schedule.Count(s => s.FeeType == "MONTHLY_TUITION" && s.Status == "BILLED"));

        // 3. Pay Admission Fee + 2 Months together + Idempotent replay + INV-13 blocks duplicate Admission Fee
        var admItem = schedule.Single(s => s.FeeType == "ADMISSION");
        var aprMay = schedule.Where(s => s.BillingYearMonth is "2026-04" or "2026-05").Select(s => s.ScheduleId).ToList();
        var checkoutReq = new CheckoutFeesRequest(
            branchId, stu.StudentId, enr.EnrollmentId, "chk-001", "CounterCash",
            [admItem.ScheduleId, .. aprMay], 500m, true);

        var paid = await (await client.PostAsJsonAsync("/api/v1/fees/checkout", checkoutReq))
            .Content.ReadFromJsonAsync<FeeCheckoutResultDto>();
        Assert.False(paid!.IsIdempotentReplay);
        Assert.Equal(8500m, paid.TotalPaidBdt); // 5000 + 1500 + 1500 + 500 advance
        Assert.StartsWith("DHKU-", paid.ReceiptNumber);

        var replay = await (await client.PostAsJsonAsync("/api/v1/fees/checkout", checkoutReq))
            .Content.ReadFromJsonAsync<FeeCheckoutResultDto>();
        Assert.True(replay!.IsIdempotentReplay);
        Assert.Equal(paid.ReceiptNumber, replay.ReceiptNumber);

        // INV-13: Attempting to pay Admission Fee again with a new idempotency key fails (409)
        var dupAdm = await client.PostAsJsonAsync("/api/v1/fees/checkout",
            checkoutReq with { IdempotencyKey = "chk-dup-adm", ScheduleIds = [admItem.ScheduleId] });
        Assert.Equal(HttpStatusCode.Conflict, dupAdm.StatusCode);

        // Download QR-signed Bangla Receipt PDF (%PDF-)
        var pdf = await client.GetByteArrayAsync($"/api/v1/fees/payments/{paid.PaymentId}/receipt.pdf");
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(pdf, 0, 5));

        // 4. 3-Way Double-Payment Resolution
        var dp1 = await (await client.PostAsJsonAsync("/api/v1/fees/double-payments",
            new CreateDoublePaymentCaseRequest(branchId, stu.StudentId, enr.EnrollmentId, paid.ReceiptNumber, 1500m)))
            .Content.ReadFromJsonAsync<DoublePaymentCaseDto>();
        var resCredit = await (await client.PostAsJsonAsync($"/api/v1/fees/double-payments/{dp1!.CaseId}/resolve",
            new ResolveDoublePaymentRequest("NextMonthCredit", false))).Content.ReadFromJsonAsync<DoublePaymentResolutionDto>();
        Assert.Equal("Resolved", resCredit!.Status);

        var dp2 = await (await client.PostAsJsonAsync("/api/v1/fees/double-payments",
            new CreateDoublePaymentCaseRequest(branchId, stu.StudentId, enr.EnrollmentId, paid.ReceiptNumber, 1500m)))
            .Content.ReadFromJsonAsync<DoublePaymentCaseDto>();
        var resOfflineOnline = await (await client.PostAsJsonAsync($"/api/v1/fees/double-payments/{dp2!.CaseId}/resolve",
            new ResolveDoublePaymentRequest("OnlineCashback", true))).Content.ReadFromJsonAsync<DoublePaymentResolutionDto>();
        Assert.Equal("QueuedOffline", resOfflineOnline!.Status);

        var dp3 = await (await client.PostAsJsonAsync("/api/v1/fees/double-payments",
            new CreateDoublePaymentCaseRequest(branchId, stu.StudentId, enr.EnrollmentId, paid.ReceiptNumber, 1500m)))
            .Content.ReadFromJsonAsync<DoublePaymentCaseDto>();
        var resCounter = await (await client.PostAsJsonAsync($"/api/v1/fees/double-payments/{dp3!.CaseId}/resolve",
            new ResolveDoublePaymentRequest("OfflineCounterCashback", false))).Content.ReadFromJsonAsync<DoublePaymentResolutionDto>();
        Assert.Equal("AwaitingCashierCode", resCounter!.Status);
        Assert.Equal(4, resCounter.OneTimeFourDigitCode!.Length);

        var wrongVerify = await client.PostAsJsonAsync($"/api/v1/fees/double-payments/{dp3.CaseId}/verify-cashback",
            new VerifyOfflineCashbackRequest("0000"));
        if (resCounter.OneTimeFourDigitCode != "0000")
            Assert.Equal(HttpStatusCode.Conflict, wrongVerify.StatusCode);

        var rightVerify = await (await client.PostAsJsonAsync($"/api/v1/fees/double-payments/{dp3.CaseId}/verify-cashback",
            new VerifyOfflineCashbackRequest(resCounter.OneTimeFourDigitCode)))
            .Content.ReadFromJsonAsync<DoublePaymentResolutionDto>();
        Assert.Equal("Resolved", rightVerify!.Status);
    }
}
