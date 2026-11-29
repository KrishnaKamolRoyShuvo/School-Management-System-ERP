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
using Sms.Contracts.Lifecycle;
using Sms.Contracts.People;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Testcontainers.PostgreSql;

namespace Sms.ConcurrencyTests;

public sealed class P5ConcurrencyPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("sms_erp_p5_conc")
            .WithUsername("sms_p5_c")
            .WithPassword("sms_p5_c_pwd")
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

public sealed class P5LifecycleConcurrencyTests(P5ConcurrencyPostgresFixture fixture)
    : IClassFixture<P5ConcurrencyPostgresFixture>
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
    public async Task CON_ParallelStudentIdAllocation_And_SectionTransfers_MaintainGaplessIdsAndStrictCapacity()
    {
        await using var factory = CreateFactory();
        using var admin = factory.CreateClient();
        var totp = new Rfc6238TotpService();

        var boot = await (await admin.PostAsJsonAsync("/api/v1/bootstrap", new BootstrapRequest(
            "Lifecycle Race School", "লাইফসাইকেল স্কুল", "108888", "CloudOnly",
            "GEN", "General Wing", "সাধারণ",
            "DHKL", "Race Branch", "শাখা",
            "sa_p5c", "sa_p5c@school.edu.bd", "+8801711000080", "StrongPass#88", "VaultPass#888",
            "owner_p5c", "owner_p5c@school.edu.bd", "+8801711000081", "OwnerPass#88"))).Content.ReadFromJsonAsync<BootstrapResponse>();

        var login = await (await admin.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("sa_p5c", "StrongPass#88", "MobileJwt"))).Content.ReadFromJsonAsync<LoginResponse>();
        var tokens = await (await admin.PostAsJsonAsync("/api/v1/auth/2fa/verify",
            new VerifyTwoFactorRequest(login!.PendingSessionId!.Value, totp.ComputeCurrentCode(boot!.SuperAdminTotpSecretBase32))))
            .Content.ReadFromJsonAsync<LoginResponse>();
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens!.AccessToken);

        var cp = await admin.GetFromJsonAsync<SuperAdminControlPlaneDto>("/api/v1/superadmin/control-plane");
        var wingId = cp!.Wings[0].Id;

        // 1. 25-way parallel Student ID allocation -> strictly 25 unique gapless serials (0001..0025)
        using var idGate = new ManualResetEventSlim(false);
        var allocatedCodes = new ConcurrentBag<string>();
        var idTasks = Enumerable.Range(0, 25).Select(_ => Task.Run(async () =>
        {
            idGate.Wait();
            var res = await admin.PostAsJsonAsync("/api/v1/lifecycle/student-id/allocate",
                new AllocateStudentIdRequest(boot.InitialBranchId, wingId, 2026));
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            var dto = await res.Content.ReadFromJsonAsync<AllocatedStudentIdDto>();
            allocatedCodes.Add(dto!.StudentCode);
        })).ToArray();

        idGate.Set();
        await Task.WhenAll(idTasks);

        Assert.Equal(25, allocatedCodes.Count);
        Assert.Equal(25, allocatedCodes.Distinct().Count());
        Assert.Contains("STU-DHKL-2026-0001", allocatedCodes);
        Assert.Contains("STU-DHKL-2026-0025", allocatedCodes);

        // 2. 20-way parallel Section Transfer into a section with capacity = 2 -> strictly 2 succeed, 18 get 409 SECTION_FULL
        var srcSetup = await (await admin.PostAsJsonAsync("/api/v1/academics/setup", new CreateAcademicSetupRequest(
            boot.InitialBranchId, wingId, "2026", "Session 2026", "২০২৬",
            new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31),
            "CLS07", "Class 7", "সপ্তম শ্রেণি", 7,
            "MORN", "Morning", "প্রভাত", "7-Source", 30, "CoEducation"))).Content.ReadFromJsonAsync<AcademicSetupResultDto>();

        var tgtSetup = await (await admin.PostAsJsonAsync("/api/v1/academics/setup", new CreateAcademicSetupRequest(
            boot.InitialBranchId, wingId, "2026", "Session 2026", "২০২৬",
            new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31),
            "CLS07", "Class 7", "সপ্তম শ্রেণি", 7,
            "MORN", "Morning", "প্রভাত", "7-Target-Cap2", 2, "CoEducation"))).Content.ReadFromJsonAsync<AcademicSetupResultDto>();

        var studentIds = new List<Guid>(20);
        for (var i = 0; i < 20; i++)
        {
            var stu = await (await admin.PostAsJsonAsync("/api/v1/people/students", new CreateStudentRequest(
                boot.InitialBranchId, wingId, $"Transfer Kid {i}", $"শিক্ষার্থী {i}",
                new DateOnly(2013, 1, 1).AddDays(i), "Male", "O+", "Islam", "Dhaka", "ঢাকা",
                $"+880171900{i:D4}", null, null, $"RACE-STU-{i:D4}"))).Content.ReadFromJsonAsync<StudentProfileDto>();
            studentIds.Add(stu!.StudentId);

            await admin.PostAsJsonAsync("/api/v1/academics/enrollments", new CreateEnrollmentRequest(
                stu.StudentId, srcSetup!.SessionId, srcSetup.ClassId, srcSetup.SectionId, null, i + 1, []));
        }

        using var trGate = new ManualResetEventSlim(false);
        var transferStatuses = new ConcurrentBag<HttpStatusCode>();
        var transferTasks = studentIds.Select(sid => Task.Run(async () =>
        {
            trGate.Wait();
            var res = await admin.PostAsJsonAsync("/api/v1/lifecycle/transfers/section",
                new SectionTransferRequest(sid, srcSetup!.SessionId, tgtSetup!.SectionId, "Parallel transfer storm"));
            transferStatuses.Add(res.StatusCode);
        })).ToArray();

        trGate.Set();
        await Task.WhenAll(transferTasks);

        Assert.Equal(2, transferStatuses.Count(s => s == HttpStatusCode.OK));
        Assert.Equal(18, transferStatuses.Count(s => s == HttpStatusCode.Conflict));

        await using var conn = new NpgsqlConnection(fixture.ConnectionString);
        await conn.OpenAsync();
        await using var verifyTargetCount = new NpgsqlCommand(
            "SELECT COUNT(*) FROM academics.enrollments WHERE section_id = @sec AND status = 'Active';", conn);
        verifyTargetCount.Parameters.AddWithValue("sec", tgtSetup!.SectionId);
        Assert.Equal(2L, (long)(await verifyTargetCount.ExecuteScalarAsync())!);
    }
}
