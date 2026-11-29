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
using Sms.Contracts.Admission;
using Sms.Contracts.Foundation;
using Sms.Contracts.People;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Testcontainers.PostgreSql;

namespace Sms.ConcurrencyTests;

public sealed class P4ConcurrencyPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("sms_erp_p4_conc")
            .WithUsername("sms_p4_c")
            .WithPassword("sms_p4_c_pwd")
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

public sealed class P4AdmissionConcurrencyTests(P4ConcurrencyPostgresFixture fixture)
    : IClassFixture<P4ConcurrencyPostgresFixture>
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
    public async Task CON01_FiftyParallelSeatHoldsForThreeSeats_StrictlyAllowThreeAndZeroOverbooking()
    {
        await using var factory = CreateFactory();
        using var admin = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });

        var boot = await (await admin.PostAsJsonAsync("/api/v1/bootstrap", new BootstrapRequest(
            "Race Academy", "রেস একাডেমি", "108555", "CloudOnly",
            "MAIN", "Main Wing", "মূল শাখা",
            "DHKR", "Race Campus", "রেস শাখা",
            "superadmin", "sa@race.edu.bd", "+8801711000010", "StrongPass!123", "VaultPass!1234",
            "owner", "owner@race.edu.bd", "+8801711000011", "OwnerPass!123"))).Content.ReadFromJsonAsync<BootstrapResponse>();

        var totp = new Rfc6238TotpService();
        var login = await (await admin.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("superadmin", "StrongPass!123", "MobileJwt"))).Content.ReadFromJsonAsync<LoginResponse>();
        var tokens = await (await admin.PostAsJsonAsync("/api/v1/auth/2fa/verify",
            new VerifyTwoFactorRequest(login!.PendingSessionId!.Value, totp.ComputeCurrentCode(boot!.SuperAdminTotpSecretBase32))))
            .Content.ReadFromJsonAsync<LoginResponse>();
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens!.AccessToken);

        await using var conn = new NpgsqlConnection(fixture.ConnectionString);
        await conn.OpenAsync();
        await using var wingCmd = new NpgsqlCommand("SELECT id FROM core.academic_wings LIMIT 1;", conn);
        var wingId = (Guid)(await wingCmd.ExecuteScalarAsync())!;

        var setup = await (await admin.PostAsJsonAsync("/api/v1/academics/setup", new CreateAcademicSetupRequest(
            boot.InitialBranchId, wingId, "2026", "Session 2026", "শিক্ষাবর্ষ ২০২৬",
            new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31),
            "CLS06", "Class 6", "ষষ্ঠ শ্রেণি", 6,
            "MORN", "Morning", "প্রভাত", "Race-A", 50, "CoEducation")))
            .Content.ReadFromJsonAsync<AcademicSetupResultDto>();

        const int seatCapacity = 3;
        const int stormCount = 50;

        var cycle = await (await admin.PostAsJsonAsync("/api/v1/admissions/cycles", new CreateAdmissionCycleRequest(
            boot.InitialBranchId, wingId, setup!.SessionId, setup.ClassId, setup.SectionId,
            "CON01-CYCLE", "CON01 Seat Storm", "আসন প্রতিযোগিতা",
            DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(10),
            SeatCapacity: seatCapacity, SeatHoldTtlMinutes: 30,
            MinAgeYears: 8, MaxAgeYears: 16, MinPassingScore: 0m, GenderPolicy: "CoEducation")))
            .Content.ReadFromJsonAsync<AdmissionCycleDto>();

        // Create 50 valid submitted applications
        var appIds = new List<Guid>(stormCount);
        for (var i = 0; i < stormCount; i++)
        {
            var app = await (await admin.PostAsJsonAsync("/api/v1/admissions/applications",
                new SubmitAdmissionApplicationRequest(
                    cycle!.CycleId, $"storm-{i}", $"Applicant {i}", $"আবেদনকারী {i}",
                    new DateOnly(2014, 1, 1).AddDays(i), "Male", "O+", "Islam", "Dhaka", "ঢাকা",
                    $"+880171300{i:D4}", $"2014000000000{i:D4}",
                    $"Guardian {i}", $"অভিভাবক {i}", $"+880171400{i:D4}", "Father", null)))
                .Content.ReadFromJsonAsync<AdmissionApplicationDto>();
            appIds.Add(app!.ApplicationId);
        }

        // Fire all 50 seat-hold requests simultaneously across parallel clients
        using var gate = new ManualResetEventSlim(false);
        var statuses = new ConcurrentBag<HttpStatusCode>();
        var holdTasks = appIds.Select(aid => Task.Run(async () =>
        {
            using var c = factory.CreateClient();
            gate.Wait();
            var res = await c.PostAsJsonAsync($"/api/v1/admissions/applications/{aid}/hold-seat", new ReserveSeatHoldRequest());
            statuses.Add(res.StatusCode);
        })).ToArray();

        gate.Set();
        await Task.WhenAll(holdTasks);

        Assert.Equal(seatCapacity, statuses.Count(s => s == HttpStatusCode.OK));
        Assert.Equal(stormCount - seatCapacity, statuses.Count(s => s == HttpStatusCode.Conflict));

        await using (var verifyHolds = new NpgsqlCommand(
            "SELECT COUNT(*) FROM admission.seat_holds WHERE cycle_id = @cid AND status = 'Active';", conn))
        {
            verifyHolds.Parameters.AddWithValue("cid", cycle!.CycleId);
            Assert.Equal(seatCapacity, (long)(await verifyHolds.ExecuteScalarAsync())!);
        }

        // CON-02: Fire 15 parallel ConfirmAdmission requests for the SAME winning seat-held application!
        await using var winCmd = new NpgsqlCommand(
            "SELECT application_id FROM admission.seat_holds WHERE cycle_id = @cid AND status = 'Active' LIMIT 1;", conn);
        winCmd.Parameters.AddWithValue("cid", cycle.CycleId);
        var winningAppId = (Guid)(await winCmd.ExecuteScalarAsync())!;

        var cookieHeader = admin.DefaultRequestHeaders.Contains("Cookie")
            ? string.Join("; ", admin.DefaultRequestHeaders.GetValues("Cookie"))
            : null;
        _ = cookieHeader;

        using var confirmGate = new ManualResetEventSlim(false);
        var confirmResults = new ConcurrentBag<AdmissionConfirmationDto>();
        var confirmTasks = Enumerable.Range(0, 15).Select(_ => Task.Run(async () =>
        {
            confirmGate.Wait();
            var res = await admin.PostAsJsonAsync(
                $"/api/v1/admissions/applications/{winningAppId}/confirm",
                new ConfirmAdmissionRequest());
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            var dto = await res.Content.ReadFromJsonAsync<AdmissionConfirmationDto>();
            confirmResults.Add(dto!);
        })).ToArray();

        confirmGate.Set();
        await Task.WhenAll(confirmTasks);

        Assert.Equal(15, confirmResults.Count);
        Assert.Single(confirmResults.Select(r => r.StudentId).Distinct());
        Assert.Single(confirmResults.Select(r => r.EnrollmentId).Distinct());
        Assert.Equal(1, confirmResults.Count(r => !r.IsIdempotentReplay));
        Assert.Equal(14, confirmResults.Count(r => r.IsIdempotentReplay));

        await using var verifyStudents = new NpgsqlCommand("SELECT COUNT(*) FROM people.students;", conn);
        Assert.Equal(1L, (long)(await verifyStudents.ExecuteScalarAsync())!);
    }
}
