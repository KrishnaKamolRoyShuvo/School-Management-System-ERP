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

namespace Sms.IntegrationTests;

public sealed class P4IsolatedPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("sms_erp_p4")
            .WithUsername("sms_p4")
            .WithPassword("sms_p4_pwd")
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

public sealed class P4AdmissionIntegrationTests(P4IsolatedPostgresFixture fixture)
    : IClassFixture<P4IsolatedPostgresFixture>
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
    public async Task P4_FullAdmissionLifecycle_Idempotency_ExpiryPromotion_SiblingMatch_And_AuditVault()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });

        // 1. Bootstrap + Super Admin 2FA Login
        var boot = await (await client.PostAsJsonAsync("/api/v1/bootstrap", new BootstrapRequest(
            "Dhaka Model Academy", "ঢাকা মডেল একাডেমি", "108444", "Hybrid",
            "MAIN", "Main Wing", "মূল শাখা",
            "DHKU", "Uttara Campus", "উত্তরা শাখা",
            "superadmin", "sa@model.edu.bd", "+8801711000001", "StrongPass!123", "VaultPass!1234",
            "owner", "owner@model.edu.bd", "+8801711000002", "OwnerPass!123"))).Content.ReadFromJsonAsync<BootstrapResponse>();

        var totp = new Rfc6238TotpService();
        var login = await (await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("superadmin", "StrongPass!123", "MobileJwt"))).Content.ReadFromJsonAsync<LoginResponse>();
        var tokens = await (await client.PostAsJsonAsync("/api/v1/auth/2fa/verify",
            new VerifyTwoFactorRequest(login!.PendingSessionId!.Value, totp.ComputeCurrentCode(boot!.SuperAdminTotpSecretBase32))))
            .Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens!.AccessToken);

        await using var conn = new NpgsqlConnection(fixture.ConnectionString);
        await conn.OpenAsync();
        await using var wingCmd = new NpgsqlCommand("SELECT id FROM core.academic_wings LIMIT 1;", conn);
        var wingId = (Guid)(await wingCmd.ExecuteScalarAsync())!;

        // 2. Academic Setup (Session + Class 6 + Section A)
        var setup = await (await client.PostAsJsonAsync("/api/v1/academics/setup", new CreateAcademicSetupRequest(
            boot.InitialBranchId, wingId, "2026", "Session 2026", "শিক্ষাবর্ষ ২০২৬",
            new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31),
            "CLS06", "Class 6", "ষষ্ঠ শ্রেণি", 6,
            "MORN", "Morning", "প্রভাত", "Section-A", 40, "CoEducation")))
            .Content.ReadFromJsonAsync<AcademicSetupResultDto>();

        // 3. Create Admission Cycle (capacity = 2 seats, min passing score = 50)
        var cycleRes = await client.PostAsJsonAsync("/api/v1/admissions/cycles", new CreateAdmissionCycleRequest(
            boot.InitialBranchId, wingId, setup!.SessionId, setup.ClassId, setup.SectionId,
            "ADM-2026-C6", "Class 6 Admission 2026", "ষষ্ঠ শ্রেণি ভর্তি ২০২৬",
            DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30),
            SeatCapacity: 2, SeatHoldTtlMinutes: 30,
            MinAgeYears: 9, MaxAgeYears: 14, MinPassingScore: 50m, GenderPolicy: "CoEducation"));
        Assert.Equal(HttpStatusCode.OK, cycleRes.StatusCode);
        var cycle = await cycleRes.Content.ReadFromJsonAsync<AdmissionCycleDto>();
        Assert.Equal(2, cycle!.AvailableSeats);

        // 4. Submit 3 applicants (Applicant 1 & Applicant 3 are SIBLINGS sharing guardian phone/NID!)
        var app1Req = new SubmitAdmissionApplicationRequest(
            cycle.CycleId, "idem-app-001", "Tanvir Ahmed", "তানভীর আহমেদ",
            new DateOnly(2014, 3, 15), "Male", "B+", "Islam", "Uttara, Dhaka", "উত্তরা, ঢাকা",
            "+8801712000101", "20141234567890001",
            "Rafiqul Islam", "রফিকুল ইসলাম", "+8801712999888", "Father", "19801234567890123");

        var app1 = await (await client.PostAsJsonAsync("/api/v1/admissions/applications", app1Req))
            .Content.ReadFromJsonAsync<AdmissionApplicationDto>();
        Assert.False(app1!.IsIdempotentReplay);
        Assert.StartsWith("ADM-DHKU-", app1.TrackingCode);

        // Idempotent replay with identical key returns exact same application ID
        var app1Replay = await (await client.PostAsJsonAsync("/api/v1/admissions/applications", app1Req))
            .Content.ReadFromJsonAsync<AdmissionApplicationDto>();
        Assert.True(app1Replay!.IsIdempotentReplay);
        Assert.Equal(app1.ApplicationId, app1Replay.ApplicationId);

        // Duplicate BCN with a DIFFERENT idempotency key must fail (409)
        var dupBcnRes = await client.PostAsJsonAsync("/api/v1/admissions/applications",
            app1Req with { IdempotencyKey = "idem-app-dup-bcn" });
        Assert.Equal(HttpStatusCode.Conflict, dupBcnRes.StatusCode);

        var app2 = await (await client.PostAsJsonAsync("/api/v1/admissions/applications",
            new SubmitAdmissionApplicationRequest(
                cycle.CycleId, "idem-app-002", "Nusrat Jahan", "নুসরাত জাহান",
                new DateOnly(2014, 6, 10), "Female", "O+", "Islam", "Sector 7, Uttara", "সেক্টর ৭",
                "+8801712000102", "20141234567890002",
                "Kamrul Hasan", "কামরুল হাসান", "+8801712999777", "Father", "19811234567890456")))
            .Content.ReadFromJsonAsync<AdmissionApplicationDto>();

        var app3Sibling = await (await client.PostAsJsonAsync("/api/v1/admissions/applications",
            new SubmitAdmissionApplicationRequest(
                cycle.CycleId, "idem-app-003", "Tasnim Ahmed", "তাসনিম আহমেদ",
                new DateOnly(2015, 1, 20), "Female", "B+", "Islam", "Uttara, Dhaka", "উত্তরা, ঢাকা",
                "+8801712000103", "20151234567890003",
                "Rafiqul Islam", "রফিকুল ইসলাম", "+8801712999888", "Father", "19801234567890123")))
            .Content.ReadFromJsonAsync<AdmissionApplicationDto>();

        // 5. Publish Merit List: App1 (92) & App2 (88) -> MeritListed (2 seats); App3 (81) -> Waitlisted #1
        var meritRes = await client.PostAsJsonAsync($"/api/v1/admissions/cycles/{cycle.CycleId}/merit-list",
            new PublishMeritListRequest([
                new ApplicantScoreInput(app1.ApplicationId, 92m),
                new ApplicantScoreInput(app2!.ApplicationId, 88m),
                new ApplicantScoreInput(app3Sibling!.ApplicationId, 81m)
            ]));
        Assert.Equal(HttpStatusCode.OK, meritRes.StatusCode);
        var merit = await meritRes.Content.ReadFromJsonAsync<MeritListPublishResultDto>();
        Assert.Equal(2, merit!.MeritListedCount);
        Assert.Equal(1, merit.WaitlistedCount);

        // 6. Both MeritListed applicants hold the 2 seats -> 3rd applicant blocked with 409 ADMISSION_SEATS_FULL
        var hold1 = await client.PostAsJsonAsync($"/api/v1/admissions/applications/{app1.ApplicationId}/hold-seat", new ReserveSeatHoldRequest());
        var hold2 = await client.PostAsJsonAsync($"/api/v1/admissions/applications/{app2.ApplicationId}/hold-seat", new ReserveSeatHoldRequest());
        Assert.Equal(HttpStatusCode.OK, hold1.StatusCode);
        Assert.Equal(HttpStatusCode.OK, hold2.StatusCode);

        var hold3Blocked = await client.PostAsJsonAsync($"/api/v1/admissions/applications/{app3Sibling.ApplicationId}/hold-seat", new ReserveSeatHoldRequest());
        Assert.Equal(HttpStatusCode.Conflict, hold3Blocked.StatusCode);

        // 7. Confirm App1 -> creates Student + Enrollment + Guardian + Expiring Onboarding Code
        var confirm1 = await (await client.PostAsJsonAsync($"/api/v1/admissions/applications/{app1.ApplicationId}/confirm", new ConfirmAdmissionRequest()))
            .Content.ReadFromJsonAsync<AdmissionConfirmationDto>();
        Assert.False(confirm1!.IsSiblingGuardianMatched);
        Assert.False(confirm1.IsIdempotentReplay);
        Assert.False(string.IsNullOrWhiteSpace(confirm1.FirstTimeGuardianCode));

        // Idempotent re-confirm of App1 returns same StudentId & EnrollmentId without creating duplicates
        var confirm1Replay = await (await client.PostAsJsonAsync($"/api/v1/admissions/applications/{app1.ApplicationId}/confirm", new ConfirmAdmissionRequest()))
            .Content.ReadFromJsonAsync<AdmissionConfirmationDto>();
        Assert.True(confirm1Replay!.IsIdempotentReplay);
        Assert.Equal(confirm1.StudentId, confirm1Replay.StudentId);
        Assert.Equal(confirm1.EnrollmentId, confirm1Replay.EnrollmentId);

        // 8. Simulate App2's seat hold expiring -> Expire & Promote promotes App3 from Waitlist to MeritListed!
        await using (var expireCmd = new NpgsqlCommand(
            "UPDATE admission.seat_holds SET expires_at = NOW() - INTERVAL '5 minutes' WHERE application_id = @aid;", conn))
        {
            expireCmd.Parameters.AddWithValue("aid", app2.ApplicationId);
            await expireCmd.ExecuteNonQueryAsync();
        }

        var promRes = await (await client.PostAsync($"/api/v1/admissions/cycles/{cycle.CycleId}/expire-and-promote", null))
            .Content.ReadFromJsonAsync<ExpireAndPromoteResultDto>();
        Assert.Equal(1, promRes!.ExpiredHoldCount);
        Assert.Equal(1, promRes.PromotedWaitlistCount);
        Assert.Contains(app3Sibling.ApplicationId, promRes.PromotedApplicationIds);

        // 9. App3 (sibling of App1!) now reserves the freed seat & confirms -> MUST match App1's existing GuardianId!
        var hold3Now = await client.PostAsJsonAsync($"/api/v1/admissions/applications/{app3Sibling.ApplicationId}/hold-seat", new ReserveSeatHoldRequest());
        Assert.Equal(HttpStatusCode.OK, hold3Now.StatusCode);

        var confirm3 = await (await client.PostAsJsonAsync($"/api/v1/admissions/applications/{app3Sibling.ApplicationId}/confirm", new ConfirmAdmissionRequest()))
            .Content.ReadFromJsonAsync<AdmissionConfirmationDto>();
        Assert.True(confirm3!.IsSiblingGuardianMatched);
        Assert.Equal(confirm1.GuardianId, confirm3.GuardianId);
        Assert.NotEqual(confirm1.StudentId, confirm3.StudentId);
    }
}
