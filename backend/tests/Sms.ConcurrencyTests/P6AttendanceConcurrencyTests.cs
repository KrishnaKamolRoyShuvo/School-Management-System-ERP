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
using Sms.Contracts.Attendance;
using Sms.Contracts.Foundation;
using Sms.Contracts.People;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Testcontainers.PostgreSql;

namespace Sms.ConcurrencyTests;

public sealed class P6ConcurrencyPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("sms_erp_p6_conc")
            .WithUsername("sms_p6_c")
            .WithPassword("sms_p6_c_pwd")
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

public sealed class P6AttendanceConcurrencyTests(P6ConcurrencyPostgresFixture fixture)
    : IClassFixture<P6ConcurrencyPostgresFixture>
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
    public async Task CON_TwentyParallelAttendanceSubmissionsForSameSectionDate_CreateStrictlyOneSessionAndOneAbsenceJob()
    {
        await using var factory = CreateFactory();
        using var admin = factory.CreateClient();
        var totp = new Rfc6238TotpService();

        var boot = await (await admin.PostAsJsonAsync("/api/v1/bootstrap", new BootstrapRequest(
            "Attendance Race Academy", "অ্যাটেনডেন্স একাডেমি", "108666", "CloudOnly",
            "MAIN", "Main Wing", "মূল",
            "DHKA", "Race Campus", "শাখা",
            "sa_p6c", "sa_p6c@school.edu.bd", "+8801711000068", "StrongPass#68", "VaultPass#688",
            "owner_p6c", "owner_p6c@school.edu.bd", "+8801711000069", "OwnerPass#68"))).Content.ReadFromJsonAsync<BootstrapResponse>();

        var login = await (await admin.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("sa_p6c", "StrongPass#68", "MobileJwt"))).Content.ReadFromJsonAsync<LoginResponse>();
        var tokens = await (await admin.PostAsJsonAsync("/api/v1/auth/2fa/verify",
            new VerifyTwoFactorRequest(login!.PendingSessionId!.Value, totp.ComputeCurrentCode(boot!.SuperAdminTotpSecretBase32))))
            .Content.ReadFromJsonAsync<LoginResponse>();
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens!.AccessToken);

        var cp = await admin.GetFromJsonAsync<SuperAdminControlPlaneDto>("/api/v1/superadmin/control-plane");
        var wingId = cp!.Wings[0].Id;

        var setup = await (await admin.PostAsJsonAsync("/api/v1/academics/setup", new CreateAcademicSetupRequest(
            boot.InitialBranchId, wingId, "2026", "Session 2026", "২০২৬",
            new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31),
            "CLS05", "Class 5", "পঞ্চম শ্রেণি", 5,
            "MORN", "Morning", "প্রভাত", "5-A", 40, "CoEducation"))).Content.ReadFromJsonAsync<AcademicSetupResultDto>();

        var stuPresent = await (await admin.PostAsJsonAsync("/api/v1/people/students", new CreateStudentRequest(
            boot.InitialBranchId, wingId, "Present Kid", "উপস্থিত শিক্ষার্থী", new DateOnly(2015, 1, 1),
            "Male", "O+", "Islam", "Dhaka", "ঢাকা", "+8801717000001", null, null, "ATT-CON-01"))).Content.ReadFromJsonAsync<StudentProfileDto>();

        var stuAbsent = await (await admin.PostAsJsonAsync("/api/v1/people/students", new CreateStudentRequest(
            boot.InitialBranchId, wingId, "Absent Kid", "অনুপস্থিত শিক্ষার্থী", new DateOnly(2015, 2, 1),
            "Female", "A+", "Islam", "Dhaka", "ঢাকা", "+8801717000002", null, null, "ATT-CON-02"))).Content.ReadFromJsonAsync<StudentProfileDto>();

        var payload = new MarkStudentAttendanceRequest(
            boot.InitialBranchId, setup!.SessionId, setup.SectionId, null,
            new DateOnly(2026, 3, 10), "Daily", false,
            [
                new StudentAttendanceEntryInput(stuPresent!.StudentId, "Present", null),
                new StudentAttendanceEntryInput(stuAbsent!.StudentId, "Absent", "Not present")
            ]);

        using var gate = new ManualResetEventSlim(false);
        var statuses = new ConcurrentBag<HttpStatusCode>();
        var tasks = Enumerable.Range(0, 20).Select(_ => Task.Run(async () =>
        {
            gate.Wait();
            var res = await admin.PostAsJsonAsync("/api/v1/attendance/students/mark", payload);
            statuses.Add(res.StatusCode);
        })).ToArray();

        gate.Set();
        await Task.WhenAll(tasks);

        Assert.Equal(20, statuses.Count(s => s == HttpStatusCode.OK));

        await using var conn = new NpgsqlConnection(fixture.ConnectionString);
        await conn.OpenAsync();

        await using (var sCount = new NpgsqlCommand("SELECT COUNT(*) FROM attendance.student_attendance_sessions;", conn))
            Assert.Equal(1L, (long)(await sCount.ExecuteScalarAsync())!);

        await using (var rCount = new NpgsqlCommand("SELECT COUNT(*) FROM attendance.student_attendance_records;", conn))
            Assert.Equal(2L, (long)(await rCount.ExecuteScalarAsync())!);

        await using (var jCount = new NpgsqlCommand(
            "SELECT COUNT(*) FROM core.job_records WHERE job_type = 'SEND_ABSENCE_NOTIFICATION';", conn))
            Assert.Equal(1L, (long)(await jCount.ExecuteScalarAsync())!);
    }
}
