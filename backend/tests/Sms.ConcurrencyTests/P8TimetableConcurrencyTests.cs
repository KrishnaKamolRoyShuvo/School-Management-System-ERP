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
using Sms.Contracts.Foundation;
using Sms.Contracts.People;
using Sms.Contracts.Timetable;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Testcontainers.PostgreSql;

namespace Sms.ConcurrencyTests;

public sealed class P8ConcurrencyPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("sms_erp_p8_conc")
            .WithUsername("sms_p8_c")
            .WithPassword("sms_p8_c_pwd")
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

public sealed class P8TimetableConcurrencyTests(P8ConcurrencyPostgresFixture fixture)
    : IClassFixture<P8ConcurrencyPostgresFixture>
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
    public async Task CON_TwentyParallelSubstituteAssignmentsForSameSlotAndDate_StrictlyAllowOne()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var totp = new Rfc6238TotpService();

        var boot = await (await client.PostAsJsonAsync("/api/v1/bootstrap", new BootstrapRequest(
            "Timetable Race School", "টাইমটেবিল রেস", "108201", "CloudOnly",
            "GEN", "General", "সাধারণ",
            "DHKT", "Main", "মূল",
            "sa_p8c", "sa_p8c@school.edu.bd", "+8801711000088", "StrongPass#88", "VaultPass#888",
            "owner_p8c", "owner_p8c@school.edu.bd", "+8801711000089", "OwnerPass#88"))).Content.ReadFromJsonAsync<BootstrapResponse>();

        var login = await (await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("sa_p8c", "StrongPass#88", "MobileJwt"))).Content.ReadFromJsonAsync<LoginResponse>();
        var tokens = await (await client.PostAsJsonAsync("/api/v1/auth/2fa/verify",
            new VerifyTwoFactorRequest(login!.PendingSessionId!.Value, totp.ComputeCurrentCode(boot!.SuperAdminTotpSecretBase32))))
            .Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens!.AccessToken);

        var cp = await client.GetFromJsonAsync<SuperAdminControlPlaneDto>("/api/v1/superadmin/control-plane");
        var wingId = cp!.Wings[0].Id;

        var setup = await (await client.PostAsJsonAsync("/api/v1/academics/setup", new CreateAcademicSetupRequest(
            boot.InitialBranchId, wingId, "2026", "Session 2026", "২০২৬",
            new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31),
            "CLS06", "Class 6", "ষষ্ঠ", 6,
            "MORN", "Morning", "প্রভাত", "6-A", 40, "CoEducation"))).Content.ReadFromJsonAsync<AcademicSetupResultDto>();

        var sub = await (await client.PostAsJsonAsync("/api/v1/academics/subjects",
            new CreateSubjectRequest("BAN", "Bangla", "বাংলা", "SinglePaper", "NumericMarks"))).Content.ReadFromJsonAsync<SubjectDto>();

        var tReg = await (await client.PostAsJsonAsync("/api/v1/people/employees", new CreateEmployeeRequest(
            boot.InitialBranchId, "Regular Teacher", "নিয়মিত", new DateOnly(1985, 1, 1), "Male",
            "Dhaka", "ঢাকা", "+8801712300001", null, "TR-1", "Permanent", "Bangla", "Teacher", null))).Content.ReadFromJsonAsync<EmployeeProfileDto>();
        var tSub = await (await client.PostAsJsonAsync("/api/v1/people/employees", new CreateEmployeeRequest(
            boot.InitialBranchId, "Sub Teacher", "বদলি", new DateOnly(1986, 1, 1), "Female",
            "Dhaka", "ঢাকা", "+8801712300002", null, "TR-2", "Permanent", "Bangla", "Teacher", null))).Content.ReadFromJsonAsync<EmployeeProfileDto>();

        await client.PostAsJsonAsync("/api/v1/timetable/shift-periods",
            new CreateShiftPeriodRequest(setup!.ShiftId, 1, "P1", new TimeOnly(8, 0), new TimeOnly(8, 45), false));
        var room = await (await client.PostAsJsonAsync("/api/v1/timetable/classrooms",
            new CreateClassroomRequest(boot.InitialBranchId, "B1", "R1", "Classroom", 40))).Content.ReadFromJsonAsync<ClassroomDto>();

        var tt = await (await client.PostAsJsonAsync("/api/v1/timetable/auto-generate", new AutoGenerateTimetableRequest(
            boot.InitialBranchId, setup.SessionId, setup.ShiftId, ["Sunday"],
            [new TimetableDemandDto(setup.SectionId, sub!.Id, tReg!.EmployeeId, 1, room!.RoomId)], "Rev 1")))
            .Content.ReadFromJsonAsync<TimetableGenerationResultDto>();

        var slotId = tt!.Slots[0].SlotId;
        var req = new AssignSubstituteRequest(slotId, new DateOnly(2026, 4, 5), tSub!.EmployeeId, "Parallel substitute race");

        using var gate = new ManualResetEventSlim(false);
        var statuses = new ConcurrentBag<HttpStatusCode>();
        var tasks = Enumerable.Range(0, 20).Select(_ => Task.Run(async () =>
        {
            gate.Wait();
            var res = await client.PostAsJsonAsync("/api/v1/timetable/substitutes", req);
            statuses.Add(res.StatusCode);
        })).ToArray();

        gate.Set();
        await Task.WhenAll(tasks);

        Assert.Equal(1, statuses.Count(s => s == HttpStatusCode.OK));
        Assert.Equal(19, statuses.Count(s => s == HttpStatusCode.Conflict));

        await using var conn = new NpgsqlConnection(fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cnt = new NpgsqlCommand("SELECT COUNT(*) FROM academics.substitute_assignments;", conn);
        Assert.Equal(1L, (long)(await cnt.ExecuteScalarAsync())!);
    }
}
