using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Sms.Contracts.Exams;
using Sms.Contracts.Foundation;
using Sms.Contracts.People;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Testcontainers.PostgreSql;

namespace Sms.ConcurrencyTests;

public sealed class P7ConcurrencyPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("sms_erp_p7_conc")
            .WithUsername("sms_p7_c")
            .WithPassword("sms_p7_c_pwd")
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

public sealed class P7ExamPublishConcurrencyTests(P7ConcurrencyPostgresFixture fixture)
    : IClassFixture<P7ConcurrencyPostgresFixture>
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
    public async Task CON_FifteenParallelExamPublishRequests_ProduceStrictlyOnePublishedResultPerStudent()
    {
        await using var factory = CreateFactory();
        using var saClient = factory.CreateClient();
        using var ownerClient = factory.CreateClient();
        var totp = new Rfc6238TotpService();

        var boot = await (await saClient.PostAsJsonAsync("/api/v1/bootstrap", new BootstrapRequest(
            "Exam Race School", "এক্সাম রেস স্কুল", "108700", "CloudOnly",
            "GEN", "General Wing", "সাধারণ",
            "DHKE", "Exam Branch", "শাখা",
            "sa_p7c", "sa_p7c@school.edu.bd", "+8801711000078", "StrongPass#78", "VaultPass#788",
            "owner_p7c", "owner_p7c@school.edu.bd", "+8801711000079", "OwnerPass#78"))).Content.ReadFromJsonAsync<BootstrapResponse>();

        var saLogin = await (await saClient.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("sa_p7c", "StrongPass#78", "MobileJwt"))).Content.ReadFromJsonAsync<LoginResponse>();
        var saTokens = await (await saClient.PostAsJsonAsync("/api/v1/auth/2fa/verify",
            new VerifyTwoFactorRequest(saLogin!.PendingSessionId!.Value, totp.ComputeCurrentCode(boot!.SuperAdminTotpSecretBase32))))
            .Content.ReadFromJsonAsync<LoginResponse>();
        saClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", saTokens!.AccessToken);

        var ownLogin = await (await ownerClient.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("owner_p7c", "OwnerPass#78", "MobileJwt"))).Content.ReadFromJsonAsync<LoginResponse>();
        var ownTokens = await (await ownerClient.PostAsJsonAsync("/api/v1/auth/2fa/verify",
            new VerifyTwoFactorRequest(ownLogin!.PendingSessionId!.Value, totp.ComputeCurrentCode(boot.OwnerTotpSecretBase32))))
            .Content.ReadFromJsonAsync<LoginResponse>();
        ownerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownTokens!.AccessToken);

        var cp = await saClient.GetFromJsonAsync<SuperAdminControlPlaneDto>("/api/v1/superadmin/control-plane");
        var wingId = cp!.Wings[0].Id;

        var setup = await (await saClient.PostAsJsonAsync("/api/v1/academics/setup", new CreateAcademicSetupRequest(
            boot.InitialBranchId, wingId, "2026", "Session 2026", "২০২৬",
            new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31),
            "CLS10", "Class 10", "দশম শ্রেণি", 10,
            "MORN", "Morning", "প্রভাত", "10-A", 40, "CoEducation"))).Content.ReadFromJsonAsync<AcademicSetupResultDto>();

        var sub = await (await saClient.PostAsJsonAsync("/api/v1/academics/subjects",
            new CreateSubjectRequest("ENG", "English", "ইংরেজি", "SinglePaper", "NumericMarks"))).Content.ReadFromJsonAsync<SubjectDto>();

        var stu = await (await saClient.PostAsJsonAsync("/api/v1/people/students", new CreateStudentRequest(
            boot.InitialBranchId, wingId, "Rafiul Karim", "রফিউল করিম", new DateOnly(2010, 1, 1),
            "Male", "O+", "Islam", "Dhaka", "ঢাকা", "+8801711200001", null, null, "EXM-CON-01"))).Content.ReadFromJsonAsync<StudentProfileDto>();

        await saClient.PostAsJsonAsync("/api/v1/exams/grading-scales", new CreateGradingScaleRequest(
            wingId, "Standard", "মানদণ্ড", 5.00m, 2.00m,
            [new("A+", 5.00m, 80m, 100m, false), new("F", 0.00m, 0m, 79.99m, true)]));

        var term = await (await saClient.PostAsJsonAsync("/api/v1/exams/terms", new CreateExamTermRequest(
            boot.InitialBranchId, wingId, setup!.SessionId, setup.ClassId, "FIN-2026", "Final 2026", "বার্ষিক ২০২৬")))
            .Content.ReadFromJsonAsync<ExamTermDto>();

        await saClient.PutAsJsonAsync($"/api/v1/exams/terms/{term!.ExamTermId}/subjects",
            new ConfigureExamSubjectRequest(sub!.Id, null, false, 70, 23, 30, 10, 0, 0, 1));
        await saClient.PostAsJsonAsync($"/api/v1/exams/terms/{term.ExamTermId}/marks",
            new EnterStudentMarksRequest(stu!.StudentId, sub.Id, false, 60, 25, 0));

        await saClient.PostAsync($"/api/v1/exams/terms/{term.ExamTermId}/verify", null);
        await ownerClient.PostAsync($"/api/v1/exams/terms/{term.ExamTermId}/approve", null);

        using var gate = new ManualResetEventSlim(false);
        var statuses = new ConcurrentBag<HttpStatusCode>();
        var tasks = Enumerable.Range(0, 15).Select(_ => Task.Run(async () =>
        {
            gate.Wait();
            var res = await ownerClient.PostAsync($"/api/v1/exams/terms/{term.ExamTermId}/publish", null);
            statuses.Add(res.StatusCode);
        })).ToArray();

        gate.Set();
        await Task.WhenAll(tasks);

        Assert.Equal(15, statuses.Count(s => s == HttpStatusCode.OK));

        await using var conn = new NpgsqlConnection(fixture.ConnectionString);
        await conn.OpenAsync();
        await using var countCmd = new NpgsqlCommand("SELECT COUNT(*) FROM exams.published_results;", conn);
        Assert.Equal(1L, (long)(await countCmd.ExecuteScalarAsync())!);
    }
}
