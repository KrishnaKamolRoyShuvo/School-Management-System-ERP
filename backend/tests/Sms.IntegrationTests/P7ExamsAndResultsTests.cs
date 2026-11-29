using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Sms.Contracts.Exams;
using Sms.Contracts.Foundation;
using Sms.Contracts.People;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Testcontainers.PostgreSql;

namespace Sms.IntegrationTests;

public sealed class P7IsolatedPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("sms_erp_p7")
            .WithUsername("sms_p7")
            .WithPassword("sms_p7_pwd")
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

public sealed class P7ExamsAndResultsTests(P7IsolatedPostgresFixture fixture)
    : IClassFixture<P7IsolatedPostgresFixture>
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
    public async Task P7_GradingScaleGate_RoutineSuggester_PairedAnd4thGpa_VerifyApprovePublish_And_BanglaPdfs()
    {
        await using var factory = CreateFactory();
        using var saClient = factory.CreateClient();
        using var ownerClient = factory.CreateClient();
        var totp = new Rfc6238TotpService();

        var boot = await (await saClient.PostAsJsonAsync("/api/v1/bootstrap", new BootstrapRequest(
            "Dhaka Collegiate School", "ঢাকা কলেজিয়েট স্কুল", "108111", "Hybrid",
            "GEN", "General Wing", "সাধারণ",
            "DHKU", "Main Campus", "মূল শাখা",
            "sa_p7", "sa_p7@school.edu.bd", "+8801711000070", "StrongPass#77", "VaultPass#777",
            "owner_p7", "owner_p7@school.edu.bd", "+8801711000071", "OwnerPass#77"))).Content.ReadFromJsonAsync<BootstrapResponse>();

        var saLogin = await (await saClient.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("sa_p7", "StrongPass#77", "MobileJwt"))).Content.ReadFromJsonAsync<LoginResponse>();
        var saTokens = await (await saClient.PostAsJsonAsync("/api/v1/auth/2fa/verify",
            new VerifyTwoFactorRequest(saLogin!.PendingSessionId!.Value, totp.ComputeCurrentCode(boot!.SuperAdminTotpSecretBase32))))
            .Content.ReadFromJsonAsync<LoginResponse>();
        saClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", saTokens!.AccessToken);

        var ownLogin = await (await ownerClient.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("owner_p7", "OwnerPass#77", "MobileJwt"))).Content.ReadFromJsonAsync<LoginResponse>();
        var ownTokens = await (await ownerClient.PostAsJsonAsync("/api/v1/auth/2fa/verify",
            new VerifyTwoFactorRequest(ownLogin!.PendingSessionId!.Value, totp.ComputeCurrentCode(boot.OwnerTotpSecretBase32))))
            .Content.ReadFromJsonAsync<LoginResponse>();
        ownerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownTokens!.AccessToken);

        var cp = await saClient.GetFromJsonAsync<SuperAdminControlPlaneDto>("/api/v1/superadmin/control-plane");
        var wingId = cp!.Wings[0].Id;
        var branchId = boot.InitialBranchId;

        var setup = await (await saClient.PostAsJsonAsync("/api/v1/academics/setup", new CreateAcademicSetupRequest(
            branchId, wingId, "2026", "Session 2026", "২০২৬",
            new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31),
            "CLS09", "Class 9", "নবম শ্রেণি", 9,
            "MORN", "Morning", "প্রভাত", "9-Sci", 40, "CoEducation"))).Content.ReadFromJsonAsync<AcademicSetupResultDto>();

        var subBan1 = await (await saClient.PostAsJsonAsync("/api/v1/academics/subjects",
            new CreateSubjectRequest("BAN1", "Bangla 1st", "বাংলা ১ম", "FirstPaper", "NumericMarks"))).Content.ReadFromJsonAsync<SubjectDto>();
        var subBan2 = await (await saClient.PostAsJsonAsync("/api/v1/academics/subjects",
            new CreateSubjectRequest("BAN2", "Bangla 2nd", "বাংলা ২য়", "SecondPaper", "NumericMarks"))).Content.ReadFromJsonAsync<SubjectDto>();
        var subPhy = await (await saClient.PostAsJsonAsync("/api/v1/academics/subjects",
            new CreateSubjectRequest("PHY", "Physics", "পদার্থবিজ্ঞান", "SinglePaper", "NumericMarks"))).Content.ReadFromJsonAsync<SubjectDto>();
        var subHMath = await (await saClient.PostAsJsonAsync("/api/v1/academics/subjects",
            new CreateSubjectRequest("HMATH", "Higher Math", "উচ্চতর গণিত", "SinglePaper", "NumericMarks"))).Content.ReadFromJsonAsync<SubjectDto>();

        var stu1 = await (await saClient.PostAsJsonAsync("/api/v1/people/students", new CreateStudentRequest(
            branchId, wingId, "Ariful Islam", "আরিফুল ইসলাম", new DateOnly(2011, 2, 1), "Male", "O+", "Islam",
            "Dhaka", "ঢাকা", "+8801711100001", null, null, "EXM-STU-01"))).Content.ReadFromJsonAsync<StudentProfileDto>();
        var stu2 = await (await saClient.PostAsJsonAsync("/api/v1/people/students", new CreateStudentRequest(
            branchId, wingId, "Nusrat Akter", "নুসরাত আক্তার", new DateOnly(2011, 3, 1), "Female", "A+", "Islam",
            "Dhaka", "ঢাকা", "+8801711100002", null, null, "EXM-STU-02"))).Content.ReadFromJsonAsync<StudentProfileDto>();

        // 1. Create Exam Term + configure paired Bangla 1st/2nd, Physics (CQ+MCQ+Practical), Higher Math (4th Optional)
        var term = await (await saClient.PostAsJsonAsync("/api/v1/exams/terms", new CreateExamTermRequest(
            branchId, wingId, setup!.SessionId, setup.ClassId, "MID-2026", "Mid-Term 2026", "অর্ধ-বার্ষিক ২০২৬")))
            .Content.ReadFromJsonAsync<ExamTermDto>();

        await saClient.PutAsJsonAsync($"/api/v1/exams/terms/{term!.ExamTermId}/subjects",
            new ConfigureExamSubjectRequest(subBan1!.Id, "BAN", false, 70, 23, 30, 10, 0, 0, 1));
        await saClient.PutAsJsonAsync($"/api/v1/exams/terms/{term.ExamTermId}/subjects",
            new ConfigureExamSubjectRequest(subBan2!.Id, "BAN", false, 70, 23, 30, 10, 0, 0, 0));
        await saClient.PutAsJsonAsync($"/api/v1/exams/terms/{term.ExamTermId}/subjects",
            new ConfigureExamSubjectRequest(subPhy!.Id, null, false, 50, 17, 25, 8, 25, 8, 2));
        await saClient.PutAsJsonAsync($"/api/v1/exams/terms/{term.ExamTermId}/subjects",
            new ConfigureExamSubjectRequest(subHMath!.Id, null, true, 50, 17, 25, 8, 25, 8, 2));

        // 2. Suggest Holiday-Aware Routine (skipping Fridays & a custom holiday 2026-06-03)
        var customHoliday = new DateOnly(2026, 6, 3);
        var routine = await (await saClient.PostAsJsonAsync($"/api/v1/exams/terms/{term.ExamTermId}/routine/suggest",
            new SuggestExamRoutineRequest(
                new DateOnly(2026, 6, 1), ["Friday", "Saturday"], [customHoliday],
                new TimeOnly(10, 0), new TimeOnly(13, 0))))
            .Content.ReadFromJsonAsync<List<ExamRoutineEntryDto>>();
        Assert.Equal(4, routine!.Count);
        Assert.DoesNotContain(routine, r => r.ExamDate == customHoliday || r.ExamDate.DayOfWeek is DayOfWeek.Friday or DayOfWeek.Saturday);

        // 3. Enter Marks: Stu1 passes with 4th-subject bonus; Stu2 fails Physics MCQ component (7 < 8)
        await saClient.PostAsJsonAsync($"/api/v1/exams/terms/{term.ExamTermId}/marks", new EnterStudentMarksRequest(stu1!.StudentId, subBan1.Id, false, 50, 20, 0));
        await saClient.PostAsJsonAsync($"/api/v1/exams/terms/{term.ExamTermId}/marks", new EnterStudentMarksRequest(stu1.StudentId, subBan2.Id, false, 50, 20, 0));
        await saClient.PostAsJsonAsync($"/api/v1/exams/terms/{term.ExamTermId}/marks", new EnterStudentMarksRequest(stu1.StudentId, subPhy.Id, false, 45, 20, 20));
        await saClient.PostAsJsonAsync($"/api/v1/exams/terms/{term.ExamTermId}/marks", new EnterStudentMarksRequest(stu1.StudentId, subHMath.Id, false, 45, 20, 20));

        await saClient.PostAsJsonAsync($"/api/v1/exams/terms/{term.ExamTermId}/marks", new EnterStudentMarksRequest(stu2!.StudentId, subBan1.Id, false, 55, 25, 0));
        await saClient.PostAsJsonAsync($"/api/v1/exams/terms/{term.ExamTermId}/marks", new EnterStudentMarksRequest(stu2.StudentId, subBan2.Id, false, 55, 25, 0));
        await saClient.PostAsJsonAsync($"/api/v1/exams/terms/{term.ExamTermId}/marks", new EnterStudentMarksRequest(stu2.StudentId, subPhy.Id, false, 48, 7, 25)); // MCQ 7 < 8!
        await saClient.PostAsJsonAsync($"/api/v1/exams/terms/{term.ExamTermId}/marks", new EnterStudentMarksRequest(stu2.StudentId, subHMath.Id, false, 45, 20, 20));

        // 4. Verify -> Self-Approve blocked (409) -> Owner Approves
        var verifyRes = await saClient.PostAsync($"/api/v1/exams/terms/{term.ExamTermId}/verify", null);
        Assert.Equal(HttpStatusCode.OK, verifyRes.StatusCode);

        var selfApprove = await saClient.PostAsync($"/api/v1/exams/terms/{term.ExamTermId}/approve", null);
        Assert.Equal(HttpStatusCode.Conflict, selfApprove.StatusCode);

        var ownerApprove = await ownerClient.PostAsync($"/api/v1/exams/terms/{term.ExamTermId}/approve", null);
        Assert.Equal(HttpStatusCode.OK, ownerApprove.StatusCode);

        // 5. Publish MUST be blocked (409 GRADING_SCALE_REQUIRED) before a grading scale is configured!
        var pubNoScale = await ownerClient.PostAsync($"/api/v1/exams/terms/{term.ExamTermId}/publish", null);
        Assert.Equal(HttpStatusCode.Conflict, pubNoScale.StatusCode);

        // Configure NCTB Grading Scale & Publish
        await saClient.PostAsJsonAsync("/api/v1/exams/grading-scales", new CreateGradingScaleRequest(
            wingId, "NCTB Standard", "জাতীয় শিক্ষাক্রম স্কেল", 5.00m, 2.00m,
            [
                new("A+", 5.00m, 80m, 100m, false),
                new("A", 4.00m, 70m, 79.99m, false),
                new("A-", 3.50m, 60m, 69.99m, false),
                new("B", 3.00m, 50m, 59.99m, false),
                new("C", 2.00m, 40m, 49.99m, false),
                new("D", 1.00m, 33m, 39.99m, false),
                new("F", 0.00m, 0m, 32.99m, true)
            ]));

        var pubRes = await ownerClient.PostAsync($"/api/v1/exams/terms/{term.ExamTermId}/publish", null);
        Assert.Equal(HttpStatusCode.OK, pubRes.StatusCode);
        var published = await pubRes.Content.ReadFromJsonAsync<List<PublishedStudentResultDto>>();
        Assert.Equal(2, published!.Count);

        var r1 = published.Single(p => p.StudentId == stu1.StudentId);
        Assert.True(r1.Passed);
        Assert.Equal(5.00m, r1.Gpa);
        Assert.Equal(1, r1.MeritPosition);

        var r2 = published.Single(p => p.StudentId == stu2.StudentId);
        Assert.False(r2.Passed);
        Assert.Equal(0.00m, r2.Gpa);
        Assert.Null(r2.MeritPosition);

        // 6. Download Bangla Report Card PDF & Admit Card PDF (%PDF-)
        var reportPdf = await saClient.GetByteArrayAsync($"/api/v1/exams/terms/{term.ExamTermId}/results/{stu1.StudentId}/report-card.pdf");
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(reportPdf, 0, 5));

        var admitPdf = await saClient.GetByteArrayAsync($"/api/v1/exams/terms/{term.ExamTermId}/admit-card/{stu1.StudentId}.pdf");
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(admitPdf, 0, 5));
    }
}
