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
using Sms.Contracts.Timetable;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Testcontainers.PostgreSql;

namespace Sms.IntegrationTests;

public sealed class P8IsolatedPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("sms_erp_p8")
            .WithUsername("sms_p8")
            .WithPassword("sms_p8_pwd")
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

public sealed class P8TimetableTests(P8IsolatedPostgresFixture fixture)
    : IClassFixture<P8IsolatedPostgresFixture>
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
    public async Task P8_TimetableGeneration_BreakExclusion_HolidayGate_And_SubstituteConflictDetection_EndToEnd()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var totp = new Rfc6238TotpService();

        var boot = await (await client.PostAsJsonAsync("/api/v1/bootstrap", new BootstrapRequest(
            "Timetable Model School", "টাইমটেবিল স্কুল", "108200", "Hybrid",
            "GEN", "General Wing", "সাধারণ",
            "DHKU", "Main Campus", "মূল শাখা",
            "sa_p8", "sa_p8@school.edu.bd", "+8801711000080", "StrongPass#80", "VaultPass#800",
            "owner_p8", "owner_p8@school.edu.bd", "+8801711000081", "OwnerPass#80"))).Content.ReadFromJsonAsync<BootstrapResponse>();

        var login = await (await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("sa_p8", "StrongPass#80", "MobileJwt"))).Content.ReadFromJsonAsync<LoginResponse>();
        var tokens = await (await client.PostAsJsonAsync("/api/v1/auth/2fa/verify",
            new VerifyTwoFactorRequest(login!.PendingSessionId!.Value, totp.ComputeCurrentCode(boot!.SuperAdminTotpSecretBase32))))
            .Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens!.AccessToken);

        var cp = await client.GetFromJsonAsync<SuperAdminControlPlaneDto>("/api/v1/superadmin/control-plane");
        var wingId = cp!.Wings[0].Id;
        var branchId = boot.InitialBranchId;

        var secA = await (await client.PostAsJsonAsync("/api/v1/academics/setup", new CreateAcademicSetupRequest(
            branchId, wingId, "2026", "Session 2026", "২০২৬",
            new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31),
            "CLS08", "Class 8", "অষ্টম শ্রেণি", 8,
            "MORN", "Morning", "প্রভাত", "8-A", 40, "CoEducation"))).Content.ReadFromJsonAsync<AcademicSetupResultDto>();

        var secB = await (await client.PostAsJsonAsync("/api/v1/academics/setup", new CreateAcademicSetupRequest(
            branchId, wingId, "2026", "Session 2026", "২০২৬",
            new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31),
            "CLS08", "Class 8", "অষ্টম শ্রেণি", 8,
            "MORN", "Morning", "প্রভাত", "8-B", 40, "CoEducation"))).Content.ReadFromJsonAsync<AcademicSetupResultDto>();

        var subMath = await (await client.PostAsJsonAsync("/api/v1/academics/subjects",
            new CreateSubjectRequest("MATH", "Math", "গণিত", "SinglePaper", "NumericMarks"))).Content.ReadFromJsonAsync<SubjectDto>();
        var subSci = await (await client.PostAsJsonAsync("/api/v1/academics/subjects",
            new CreateSubjectRequest("SCI", "Science", "বিজ্ঞান", "SinglePaper", "NumericMarks"))).Content.ReadFromJsonAsync<SubjectDto>();

        var t1 = await (await client.PostAsJsonAsync("/api/v1/people/employees", new CreateEmployeeRequest(
            branchId, "Teacher One", "শিক্ষক ১", new DateOnly(1985, 1, 1), "Male",
            "Dhaka", "ঢাকা", "+8801712200001", null, "T-001", "Permanent", "Math", "Lecturer", null))).Content.ReadFromJsonAsync<EmployeeProfileDto>();
        var t2 = await (await client.PostAsJsonAsync("/api/v1/people/employees", new CreateEmployeeRequest(
            branchId, "Teacher Two", "শিক্ষক ২", new DateOnly(1986, 1, 1), "Female",
            "Dhaka", "ঢাকা", "+8801712200002", null, "T-002", "Permanent", "Science", "Lecturer", null))).Content.ReadFromJsonAsync<EmployeeProfileDto>();
        var tFree = await (await client.PostAsJsonAsync("/api/v1/people/employees", new CreateEmployeeRequest(
            branchId, "Reserve Teacher", "বদলি শিক্ষক", new DateOnly(1987, 1, 1), "Male",
            "Dhaka", "ঢাকা", "+8801712200003", null, "T-003", "Permanent", "General", "Assistant Teacher", null))).Content.ReadFromJsonAsync<EmployeeProfileDto>();

        // Create 2 class periods + 1 break period (break MUST be excluded from scheduling)
        await client.PostAsJsonAsync("/api/v1/timetable/shift-periods",
            new CreateShiftPeriodRequest(secA!.ShiftId, 1, "1st Period", new TimeOnly(8, 0), new TimeOnly(8, 45), false));
        var breakPeriod = await (await client.PostAsJsonAsync("/api/v1/timetable/shift-periods",
            new CreateShiftPeriodRequest(secA.ShiftId, 2, "Tiffin Break", new TimeOnly(8, 45), new TimeOnly(9, 15), true))).Content.ReadFromJsonAsync<ShiftPeriodDto>();
        await client.PostAsJsonAsync("/api/v1/timetable/shift-periods",
            new CreateShiftPeriodRequest(secA.ShiftId, 3, "2nd Period", new TimeOnly(9, 15), new TimeOnly(10, 0), false));

        var r1 = await (await client.PostAsJsonAsync("/api/v1/timetable/classrooms",
            new CreateClassroomRequest(branchId, "Main Building", "R-101", "Classroom", 45))).Content.ReadFromJsonAsync<ClassroomDto>();
        var r2 = await (await client.PostAsJsonAsync("/api/v1/timetable/classrooms",
            new CreateClassroomRequest(branchId, "Main Building", "R-102", "Classroom", 45))).Content.ReadFromJsonAsync<ClassroomDto>();

        var holidayDate = new DateOnly(2026, 2, 22); // Sunday holiday
        await client.PostAsJsonAsync("/api/v1/timetable/holidays",
            new CreateSchoolHolidayRequest(branchId, holidayDate, "School Holiday", "ছুটির দিন"));

        // Auto-generate timetable: both Teacher 1 and Teacher 2 teach 1 period on Sunday, so they clash if scheduled simultaneously
        var tt = await (await client.PostAsJsonAsync("/api/v1/timetable/auto-generate", new AutoGenerateTimetableRequest(
            branchId, secA.SessionId, secA.ShiftId, ["Sunday"],
            [
                new TimetableDemandDto(secA.SectionId, subMath!.Id, t1!.EmployeeId, 1, r1!.RoomId),
                new TimetableDemandDto(secB!.SectionId, subSci!.Id, t2!.EmployeeId, 1, r2!.RoomId)
            ], "Initial Term 1 Timetable"))).Content.ReadFromJsonAsync<TimetableGenerationResultDto>();

        Assert.Equal(1, tt!.RevisionNo);
        Assert.Equal(2, tt.ScheduledCount);
        Assert.Equal(0, tt.UnscheduledCount);
        Assert.DoesNotContain(tt.Slots, s => s.PeriodId == breakPeriod!.PeriodId);

        var slotA = tt.Slots.Single(s => s.SectionId == secA.SectionId);
        var slotB = tt.Slots.Single(s => s.SectionId == secB.SectionId);

        // 1. Substitute on declared holiday MUST be blocked (409 HOLIDAY_NO_CLASSES)
        var holRes = await client.PostAsJsonAsync("/api/v1/timetable/substitutes",
            new AssignSubstituteRequest(slotA.SlotId, holidayDate, tFree!.EmployeeId, "Regular teacher sick"));
        Assert.Equal(HttpStatusCode.Conflict, holRes.StatusCode);

        // 2. If slotA & slotB are in the same period, assigning t2 as substitute for slotA MUST fail (409 SUBSTITUTE_TEACHER_BUSY)
        var workingSunday = new DateOnly(2026, 3, 1);
        if (slotA.PeriodId == slotB.PeriodId)
        {
            var busyRes = await client.PostAsJsonAsync("/api/v1/timetable/substitutes",
                new AssignSubstituteRequest(slotA.SlotId, workingSunday, t2.EmployeeId, "Cover class"));
            Assert.Equal(HttpStatusCode.Conflict, busyRes.StatusCode);
        }

        // 3. Free reserve teacher succeeds (200 OK)
        var subRes = await client.PostAsJsonAsync("/api/v1/timetable/substitutes",
            new AssignSubstituteRequest(slotA.SlotId, workingSunday, tFree.EmployeeId, "Medical leave coverage"));
        Assert.Equal(HttpStatusCode.OK, subRes.StatusCode);
    }
}
