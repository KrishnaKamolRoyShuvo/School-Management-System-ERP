using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Sms.Contracts.Foundation;
using Sms.Contracts.People;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Testcontainers.PostgreSql;

namespace Sms.ConcurrencyTests;

public sealed class P3ConcurrencyPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("sms_erp_p3_conc")
            .WithUsername("sms_p3c")
            .WithPassword("sms_p3c_pwd")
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

public sealed class P3GuardianAndEnrollmentConcurrencyTests(P3ConcurrencyPostgresFixture fixture)
    : IClassFixture<P3ConcurrencyPostgresFixture>
{
    [Fact]
    public async Task CON_ParallelEnrollmentAndGuardianLimit_NeverExceedsDbConstraints()
    {
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<SmsDbContext>>();
                services.AddDbContext<SmsDbContext>(opts => opts.UseNpgsql(fixture.ConnectionString));
            });
        });

        using var client = factory.CreateClient();
        var totp = new Rfc6238TotpService();

        var boot = await (await client.PostAsJsonAsync("/api/v1/bootstrap", new BootstrapRequest(
            "Conc School", "কনকারেন্সি স্কুল", "100002", "CloudOnly",
            "BV", "Bangla Version", "বাংলা ভার্সন", "DHKU", "Uttara", "উত্তরা",
            "sa_c3", "sa_c3@school.edu.bd", "+8801700000021", "StrongPassword#123", "VaultPassword#123",
            "own_c3", "own_c3@school.edu.bd", "+8801700000022", "OwnerPassword#123"))).Content.ReadFromJsonAsync<BootstrapResponse>();

        var login = await (await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("sa_c3", "StrongPassword#123", "MobileJwt"))).Content.ReadFromJsonAsync<LoginResponse>();
        var tokens = await (await client.PostAsJsonAsync("/api/v1/auth/2fa/verify",
            new VerifyTwoFactorRequest(login!.PendingSessionId!.Value, totp.ComputeCurrentCode(boot!.SuperAdminTotpSecretBase32))))
            .Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens!.AccessToken);

        var cp = await client.GetFromJsonAsync<SuperAdminControlPlaneDto>("/api/v1/superadmin/control-plane");
        var wingId = cp!.Wings[0].Id;
        var branchId = boot.InitialBranchId;

        var student = await (await client.PostAsJsonAsync("/api/v1/people/students", new CreateStudentRequest(
            branchId, wingId, "Race Student", "রেস শিক্ষার্থী", new DateOnly(2011, 1, 1),
            "Male", "A+", "Islam", "Uttara", "উত্তরা", "+8801711111111", "20111234567890123", null, "STU-C-001")))
            .Content.ReadFromJsonAsync<StudentProfileDto>();

        var setup = await (await client.PostAsJsonAsync("/api/v1/academics/setup", new CreateAcademicSetupRequest(
            branchId, wingId, "2026", "2026", "২০২৬",
            new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31),
            "CLS08", "Class 8", "অষ্টম শ্রেণি", 8,
            "MORN", "Morning", "প্রভাত", "A", 40, "CoEducation")))
            .Content.ReadFromJsonAsync<AcademicSetupResultDto>();

        // 1. 8 parallel enrollment requests for the same student + session -> exactly 1 succeeds, 7 get Conflict
        using var gate1 = new ManualResetEventSlim(false);
        var enrTasks = Enumerable.Range(1, 8).Select(i => Task.Run(async () =>
        {
            gate1.Wait();
            return await client.PostAsJsonAsync("/api/v1/academics/enrollments", new CreateEnrollmentRequest(
                student!.StudentId, setup!.SessionId, setup.ClassId, setup.SectionId, null, i, []));
        })).ToArray();
        gate1.Set();
        var enrResponses = await Task.WhenAll(enrTasks);

        Assert.Equal(1, enrResponses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(7, enrResponses.Count(r => r.StatusCode == HttpStatusCode.Conflict));

        // 2. 6 parallel guardian additions for the same student -> exactly 2 succeed, 4 get Conflict
        using var gate2 = new ManualResetEventSlim(false);
        var gTasks = Enumerable.Range(1, 6).Select(i => Task.Run(async () =>
        {
            gate2.Wait();
            return await client.PostAsJsonAsync($"/api/v1/people/students/{student!.StudentId}/guardians",
                new LinkGuardianRequest($"Guardian {i}", $"অভিভাবক {i}", new DateOnly(1980, 1, i), "Male", "Uttara", "উত্তরা", $"+880170000090{i}", $"198000000000{i}", "LegalGuardian", true, null));
        })).ToArray();
        gate2.Set();
        var gResponses = await Task.WhenAll(gTasks);

        Assert.Equal(2, gResponses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(4, gResponses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
    }
}
