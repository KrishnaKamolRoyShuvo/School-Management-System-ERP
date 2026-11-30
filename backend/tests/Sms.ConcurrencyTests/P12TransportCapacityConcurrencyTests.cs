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
using Sms.Contracts.Transport;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Testcontainers.PostgreSql;

namespace Sms.ConcurrencyTests;

public sealed class P12ConcurrencyPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("sms_erp_p12_conc")
            .WithUsername("sms_p12_c")
            .WithPassword("sms_p12_c_pwd")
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

public sealed class P12TransportCapacityConcurrencyTests(P12ConcurrencyPostgresFixture fixture)
    : IClassFixture<P12ConcurrencyPostgresFixture>
{
    private WebApplicationFactory<Program> CreateFactory()
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<SmsDbContext>>();
                services.AddDbContext<SmsDbContext>(opt => opt.UseNpgsql(fixture.ConnectionString));
            });
        });
    }

    [Fact]
    public async Task CON_15ParallelTransportAssignmentsOn3SeatMicrobus_Only3Succeed()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var totp = new Rfc6238TotpService();

        var boot = await (await client.PostAsJsonAsync("/api/v1/bootstrap", new BootstrapRequest(
            "P12 Conc School", "পি১২ সমান্তরাল স্কুল", "108913", "Hybrid",
            "GEN", "General", "সাধারণ", "DHKA", "Main", "মূল",
            "sa_p12c", "sa_p12c@school.edu.bd", "+8801711000130", "StrongPass#13", "VaultPass#130",
            "owner_p12c", "owner_p12c@school.edu.bd", "+8801711000131", "OwnerPass#13"))).Content.ReadFromJsonAsync<BootstrapResponse>();
        var login = await (await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("sa_p12c", "StrongPass#13", "MobileJwt"))).Content.ReadFromJsonAsync<LoginResponse>();
        var tokens = await (await client.PostAsJsonAsync("/api/v1/auth/2fa/verify",
            new VerifyTwoFactorRequest(login!.PendingSessionId!.Value, totp.ComputeCurrentCode(boot!.SuperAdminTotpSecretBase32))))
            .Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens!.AccessToken);

        var cp = await client.GetFromJsonAsync<SuperAdminControlPlaneDto>("/api/v1/superadmin/control-plane");
        var wingId = cp!.Wings[0].Id;
        var branchId = boot.InitialBranchId;

        var setup = await (await client.PostAsJsonAsync("/api/v1/academics/setup", new CreateAcademicSetupRequest(
            branchId, wingId, "2026", "Session 2026", "২০২৬",
            new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31),
            "CLS06", "Class 6", "ষষ্ঠ", 6,
            "MORN", "Morning", "প্রভাত", "6-A", 40, "CoEducation"))).Content.ReadFromJsonAsync<AcademicSetupResultDto>();

        var veh = await (await client.PostAsJsonAsync("/api/v1/transport/vehicles", new CreateVehicleRequest(
            branchId, "DHK-MICRO-03", "Microbus", 3, new DateOnly(2027, 12, 31)))).Content.ReadFromJsonAsync<VehicleDto>();
        var drv = await (await client.PostAsJsonAsync("/api/v1/transport/drivers", new CreateDriverRequest(
            branchId, null, "Driver Rahim", "চালক রহিম", "+8801711500099", "DL-CONC-03", new DateOnly(2028, 12, 31)))).Content.ReadFromJsonAsync<DriverDto>();
        var route = await (await client.PostAsJsonAsync("/api/v1/transport/routes", new CreateRouteRequest(
            branchId, "R-03", "Mirpur", "মিরপুর", veh!.Id, drv!.Id, 1500m,
            [new RouteStopInput(1, "Mirpur 10", "মিরপুর ১০", new TimeOnly(7, 30), new TimeOnly(13, 30), null)]))).Content.ReadFromJsonAsync<RouteDto>();

        var riders = new List<(Guid StudentId, Guid EnrollmentId)>(15);
        for (var i = 1; i <= 15; i++)
        {
            var stu = await (await client.PostAsJsonAsync("/api/v1/people/students", new CreateStudentRequest(
                branchId, wingId, $"Rider {i}", $"যাত্রী {i}", new DateOnly(2014, 1, 1),
                "Male", "O+", "Islam", "Mirpur", "মিরপুর", $"+8801711500{i:D3}", null, null, $"TRN-C-{i:D2}")))
                .Content.ReadFromJsonAsync<StudentProfileDto>();
            var enr = await (await client.PostAsJsonAsync("/api/v1/academics/enrollments", new CreateEnrollmentRequest(
                stu!.StudentId, setup!.SessionId, setup.ClassId, setup.SectionId, null, i, [])))
                .Content.ReadFromJsonAsync<EnrollmentDto>();
            riders.Add((stu.StudentId, enr!.EnrollmentId));
        }

        var statuses = new ConcurrentBag<HttpStatusCode>();
        using var gate = new ManualResetEventSlim(false);
        var tasks = riders.Select(r => Task.Run(async () =>
        {
            gate.Wait();
            var resp = await client.PostAsJsonAsync("/api/v1/transport/assignments", new AssignStudentTransportRequest(
                branchId, r.StudentId, r.EnrollmentId, route!.Id, route.Stops[0].Id, new DateOnly(2026, 4, 1)));
            statuses.Add(resp.StatusCode);
        })).ToArray();

        gate.Set();
        await Task.WhenAll(tasks);

        Assert.Equal(3, statuses.Count(s => s == HttpStatusCode.OK));
        Assert.Equal(12, statuses.Count(s => s == HttpStatusCode.Conflict));

        await using var conn = new NpgsqlConnection(fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cnt = new NpgsqlCommand(
            "SELECT COUNT(*) FROM transport.student_assignments WHERE route_id = @rid AND status = 'Active';", conn);
        cnt.Parameters.AddWithValue("rid", route!.Id);
        Assert.Equal(3L, (long)(await cnt.ExecuteScalarAsync())!);
    }
}
