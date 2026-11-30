using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Sms.Contracts.Accounting;
using Sms.Contracts.Admission;
using Sms.Contracts.Attendance;
using Sms.Contracts.Exams;
using Sms.Contracts.Fees;
using Sms.Contracts.Foundation;
using Sms.Contracts.People;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Testcontainers.PostgreSql;

namespace Sms.IntegrationTests;

public sealed class GoldenPathPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("sms_erp_golden")
            .WithUsername("sms_gold")
            .WithPassword("sms_gold_pwd")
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

/// <summary>
/// Full cross-module golden-path test running one student across P2..P10
/// on a single live PostgreSQL 16 database to catch cross-module regressions early.
/// </summary>
public sealed class CrossModuleGoldenPathTests(GoldenPathPostgresFixture fixture)
    : IClassFixture<GoldenPathPostgresFixture>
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
    public async Task GOLDEN_EndToEnd_Bootstrap_Admission_Attendance_Exams_Fees_And_CashClose_OnSingleDb()
    {
        await using var factory = CreateFactory();
        using var sa = factory.CreateClient();
        using var owner = factory.CreateClient();
        var totp = new Rfc6238TotpService();

        var boot = await (await sa.PostAsJsonAsync("/api/v1/bootstrap", new BootstrapRequest(
            "Golden Path School", "গোল্ডেন পাথ স্কুল", "108999", "Hybrid",
            "GEN", "General", "সাধারণ",
            "DHKU", "Uttara", "উত্তরা",
            "sa_gold", "sa@gold.edu.bd", "+8801711900001", "StrongPass#99", "VaultPass#999",
            "owner_gold", "owner@gold.edu.bd", "+8801711900002", "OwnerPass#99"))).Content.ReadFromJsonAsync<BootstrapResponse>();

        async Task Auth(HttpClient c, string u, string p, string secret)
        {
            var l = await (await c.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(u, p, "MobileJwt"))).Content.ReadFromJsonAsync<LoginResponse>();
            var t = await (await c.PostAsJsonAsync("/api/v1/auth/2fa/verify", new VerifyTwoFactorRequest(l!.PendingSessionId!.Value, totp.ComputeCurrentCode(secret)))).Content.ReadFromJsonAsync<LoginResponse>();
            c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", t!.AccessToken);
        }

        await Auth(sa, "sa_gold", "StrongPass#99", boot!.SuperAdminTotpSecretBase32);
        await Auth(owner, "owner_gold", "OwnerPass#99", boot.OwnerTotpSecretBase32);

        var cp = await sa.GetFromJsonAsync<SuperAdminControlPlaneDto>("/api/v1/superadmin/control-plane");
        var wingId = cp!.Wings[0].Id;
        var branchId = boot.InitialBranchId;

        // 1. Academics Setup (P3)
        var setup = await (await sa.PostAsJsonAsync("/api/v1/academics/setup", new CreateAcademicSetupRequest(
            branchId, wingId, "2026", "Session 2026", "২০২৬",
            new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31),
            "CLS08", "Class 8", "অষ্টম", 8,
            "MORN", "Morning", "প্রভাত", "8-A", 40, "CoEducation"))).Content.ReadFromJsonAsync<AcademicSetupResultDto>();
        var subject = await (await sa.PostAsJsonAsync("/api/v1/academics/subjects",
            new CreateSubjectRequest("MATH8", "Math", "গণিত", "SinglePaper", "NumericMarks"))).Content.ReadFromJsonAsync<SubjectDto>();

        // 2. Admission -> Seat Hold -> Confirm Student (P4)
        var cycle = await (await sa.PostAsJsonAsync("/api/v1/admissions/cycles", new CreateAdmissionCycleRequest(
            branchId, wingId, setup!.SessionId, setup.ClassId, setup.SectionId,
            "ADM-GOLD", "Class 8 Admission", "ভর্তি",
            DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30),
            10, 30, 10, 16, 40m, "CoEducation"))).Content.ReadFromJsonAsync<AdmissionCycleDto>();

        var app = await (await sa.PostAsJsonAsync("/api/v1/admissions/applications", new SubmitAdmissionApplicationRequest(
            cycle!.CycleId, "gold-app-1", "Zayan Mahmud", "জায়ান মাহমুদ",
            new DateOnly(2013, 1, 1), "Male", "O+", "Islam", "Dhaka", "ঢাকা", "+8801711900010", "20130000000000001",
            "Mahmudul Hasan", "মাহমুদুল হাসান", "+8801711900011", "Father", "19820000000000001")))
            .Content.ReadFromJsonAsync<AdmissionApplicationDto>();

        await sa.PostAsJsonAsync($"/api/v1/admissions/applications/{app!.ApplicationId}/hold-seat", new ReserveSeatHoldRequest());
        var confirmed = await (await sa.PostAsJsonAsync($"/api/v1/admissions/applications/{app.ApplicationId}/confirm", new ConfirmAdmissionRequest()))
            .Content.ReadFromJsonAsync<AdmissionConfirmationDto>();

        // 3. Attendance (P6)
        var att = await sa.PostAsJsonAsync("/api/v1/attendance/students/mark", new MarkStudentAttendanceRequest(
            branchId, setup.SessionId, setup.SectionId, null, new DateOnly(2026, 2, 1), "Daily", false,
            [new StudentAttendanceEntryInput(confirmed!.StudentId, "Present", null)]));
        Assert.Equal(HttpStatusCode.OK, att.StatusCode);

        // 4. Exams -> Verify -> Approve -> Publish (P7)
        await sa.PostAsJsonAsync("/api/v1/exams/grading-scales", new CreateGradingScaleRequest(
            wingId, "NCTB", "এনসিটিবি", 5.00m, 2.00m,
            [new("A+", 5.00m, 80m, 100m, false), new("F", 0.00m, 0m, 79.99m, true)]));
        var term = await (await sa.PostAsJsonAsync("/api/v1/exams/terms", new CreateExamTermRequest(
            branchId, wingId, setup.SessionId, setup.ClassId, "MID-26", "Mid 26", "অর্ধ-বার্ষিক")))
            .Content.ReadFromJsonAsync<ExamTermDto>();
        await sa.PutAsJsonAsync($"/api/v1/exams/terms/{term!.ExamTermId}/subjects",
            new ConfigureExamSubjectRequest(subject!.Id, null, false, 70, 23, 30, 10, 0, 0, 1));
        await sa.PostAsJsonAsync($"/api/v1/exams/terms/{term.ExamTermId}/marks",
            new EnterStudentMarksRequest(confirmed.StudentId, subject.Id, false, 60, 25, 0));
        await sa.PostAsync($"/api/v1/exams/terms/{term.ExamTermId}/verify", null);
        await owner.PostAsync($"/api/v1/exams/terms/{term.ExamTermId}/approve", null);
        var published = await (await owner.PostAsync($"/api/v1/exams/terms/{term.ExamTermId}/publish", null))
            .Content.ReadFromJsonAsync<List<PublishedStudentResultDto>>();
        Assert.True(published!.Single().Passed);

        // 5. Accounting COA + P10 Fee Checkout + P9 Cash Close & Balanced Trial Balance (P9 + P10)
        await sa.PostAsJsonAsync("/api/v1/accounting/accounts", new CreateAccountRequest("1010", "Cash", "নগদ", "Asset"));
        await sa.PostAsJsonAsync("/api/v1/accounting/accounts", new CreateAccountRequest("4010", "Tuition", "টিউশন", "Income"));

        var sched = await (await sa.PostAsJsonAsync("/api/v1/fees/schedules/generate",
            new GenerateStudentFeeScheduleRequest(branchId, confirmed.EnrollmentId, "2026-C8", 2026, 1, 12, 1, "FromAdmissionMonthOnly", 5000m, 1500m)))
            .Content.ReadFromJsonAsync<List<FeeScheduleItemDto>>();
        var admId = sched!.Single(s => s.FeeType == "ADMISSION").ScheduleId;

        var checkout = await (await sa.PostAsJsonAsync("/api/v1/fees/checkout", new CheckoutFeesRequest(
            branchId, confirmed.StudentId, confirmed.EnrollmentId, "gold-chk-1", "CounterCash", [admId], 0m, true)))
            .Content.ReadFromJsonAsync<FeeCheckoutResultDto>();
        Assert.Equal(5000m, checkout!.TotalPaidBdt);

        var close = await (await sa.PostAsJsonAsync("/api/v1/accounting/cash-close",
            new CloseCashDayRequest(branchId, DateOnly.FromDateTime(DateTime.UtcNow.AddHours(6)), 5000m, "Balanced")))
            .Content.ReadFromJsonAsync<CashCloseDto>();
        Assert.Equal("ClosedBalanced", close!.Status);

        var tb = await sa.GetFromJsonAsync<List<TrialBalanceLineDto>>($"/api/v1/accounting/trial-balance?branchId={branchId}");
        Assert.Equal(5000m, tb!.Sum(x => x.TotalDebit));
        Assert.Equal(5000m, tb.Sum(x => x.TotalCredit));
    }
}
