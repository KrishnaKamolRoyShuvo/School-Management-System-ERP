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
using Sms.Contracts.Accounting;
using Sms.Contracts.Fees;
using Sms.Contracts.Foundation;
using Sms.Contracts.People;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Testcontainers.PostgreSql;

namespace Sms.ConcurrencyTests;

public sealed class P10ConcurrencyPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("sms_erp_p10_conc")
            .WithUsername("sms_p10_c")
            .WithPassword("sms_p10_c_pwd")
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

public sealed class P10FeeCheckoutConcurrencyTests(P10ConcurrencyPostgresFixture fixture)
    : IClassFixture<P10ConcurrencyPostgresFixture>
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
    public async Task CON_TwentyParallelAdmissionFeeCheckoutsForSameEnrollment_StrictlyAllowOneInv13()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var totp = new Rfc6238TotpService();

        var boot = await (await client.PostAsJsonAsync("/api/v1/bootstrap", new BootstrapRequest(
            "Fee Race School", "ফি রেস স্কুল", "108951", "CloudOnly",
            "GEN", "General", "সাধারণ",
            "DHKF", "Fee Branch", "শাখা",
            "sa_p10c", "sa_p10c@school.edu.bd", "+8801711000110", "StrongPass#11", "VaultPass#111",
            "owner_p10c", "owner_p10c@school.edu.bd", "+8801711000111", "OwnerPass#11"))).Content.ReadFromJsonAsync<BootstrapResponse>();

        var login = await (await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("sa_p10c", "StrongPass#11", "MobileJwt"))).Content.ReadFromJsonAsync<LoginResponse>();
        var tokens = await (await client.PostAsJsonAsync("/api/v1/auth/2fa/verify",
            new VerifyTwoFactorRequest(login!.PendingSessionId!.Value, totp.ComputeCurrentCode(boot!.SuperAdminTotpSecretBase32))))
            .Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens!.AccessToken);

        var cp = await client.GetFromJsonAsync<SuperAdminControlPlaneDto>("/api/v1/superadmin/control-plane");
        var wingId = cp!.Wings[0].Id;

        await client.PostAsJsonAsync("/api/v1/accounting/accounts", new CreateAccountRequest("1010", "Cash", "নগদ", "Asset"));
        await client.PostAsJsonAsync("/api/v1/accounting/accounts", new CreateAccountRequest("4010", "Tuition", "টিউশন", "Income"));

        var setup = await (await client.PostAsJsonAsync("/api/v1/academics/setup", new CreateAcademicSetupRequest(
            boot.InitialBranchId, wingId, "2026", "Session 2026", "২০২৬",
            new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31),
            "CLS05", "Class 5", "পঞ্চম", 5,
            "MORN", "Morning", "প্রভাত", "5-A", 40, "CoEducation"))).Content.ReadFromJsonAsync<AcademicSetupResultDto>();

        var stu = await (await client.PostAsJsonAsync("/api/v1/people/students", new CreateStudentRequest(
            boot.InitialBranchId, wingId, "Nabil Ahmed", "নাবিল আহমেদ", new DateOnly(2015, 1, 1),
            "Male", "O+", "Islam", "Dhaka", "ঢাকা", "+8801711400001", null, null, "FEE-CON-01"))).Content.ReadFromJsonAsync<StudentProfileDto>();

        var enr = await (await client.PostAsJsonAsync("/api/v1/academics/enrollments", new CreateEnrollmentRequest(
            stu!.StudentId, setup!.SessionId, setup.ClassId, setup.SectionId, null, 1, [])))
            .Content.ReadFromJsonAsync<EnrollmentDto>();

        var schedule = await (await client.PostAsJsonAsync("/api/v1/fees/schedules/generate",
            new GenerateStudentFeeScheduleRequest(boot.InitialBranchId, enr!.EnrollmentId, "2026-C5", 2026, 1, 12, 1, "FromAdmissionMonthOnly", 5000m, 1000m)))
            .Content.ReadFromJsonAsync<List<FeeScheduleItemDto>>();
        var admId = schedule!.Single(s => s.FeeType == "ADMISSION").ScheduleId;

        using var gate = new ManualResetEventSlim(false);
        var statuses = new ConcurrentBag<HttpStatusCode>();
        var tasks = Enumerable.Range(0, 20).Select(i => Task.Run(async () =>
        {
            gate.Wait();
            var res = await client.PostAsJsonAsync("/api/v1/fees/checkout", new CheckoutFeesRequest(
                boot.InitialBranchId, stu.StudentId, enr.EnrollmentId, $"race-adm-{i}", "CounterCash", [admId], 0m, true));
            statuses.Add(res.StatusCode);
        })).ToArray();

        gate.Set();
        await Task.WhenAll(tasks);

        Assert.Equal(1, statuses.Count(s => s == HttpStatusCode.OK));
        Assert.Equal(19, statuses.Count(s => s == HttpStatusCode.Conflict));

        await using var conn = new NpgsqlConnection(fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cnt = new NpgsqlCommand(
            "SELECT COUNT(*) FROM finance.student_fee_schedules WHERE enrollment_id = @eid AND fee_type = 'ADMISSION' AND status = 'PAID';", conn);
        cnt.Parameters.AddWithValue("eid", enr.EnrollmentId);
        Assert.Equal(1L, (long)(await cnt.ExecuteScalarAsync())!);
    }
}
