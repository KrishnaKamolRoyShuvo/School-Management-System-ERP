using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Sms.Contracts.Admin;
using Sms.Contracts.Attendance;
using Sms.Contracts.Exams;
using Sms.Contracts.Foundation;
using Sms.Contracts.People;
using Sms.Contracts.Timetable;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Testcontainers.PostgreSql;

namespace Sms.IntegrationTests;

public sealed class P20IsolatedPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("sms_erp_p20")
            .WithUsername("sms_p20")
            .WithPassword("sms_p20_pwd")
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

public sealed class P20Wave2ReadEndpointsTests(P20IsolatedPostgresFixture fixture)
    : IClassFixture<P20IsolatedPostgresFixture>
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

    private async Task<string> LoginWithDecryptedTotpAsync(
        HttpClient client,
        string username,
        string password,
        AesGcmFieldEncryptionService enc)
    {
        var loginResp = await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest(username, password, "MobileJwt"));
        loginResp.EnsureSuccessStatusCode();
        var login = await loginResp.Content.ReadFromJsonAsync<LoginResponse>();

        string totpSecret;
        await using (var conn = new NpgsqlConnection(fixture.ConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                "SELECT totp_secret_encrypted FROM security.user_accounts WHERE username = @u;", conn);
            cmd.Parameters.AddWithValue("u", username);
            var cipher = (byte[])(await cmd.ExecuteScalarAsync())!;
            totpSecret = enc.Decrypt(cipher);
        }

        var code = new Rfc6238TotpService().ComputeCurrentCode(totpSecret);
        var twoFa = await client.PostAsJsonAsync("/api/v1/auth/2fa/verify",
            new VerifyTwoFactorRequest(login!.PendingSessionId!.Value, code));
        twoFa.EnsureSuccessStatusCode();
        var tokenResp = await twoFa.Content.ReadFromJsonAsync<LoginResponse>();
        return tokenResp!.AccessToken!;
    }

    [Fact]
    public async Task Wave2OverviewEndpoints_ReturnSeededAndCreatedData_And_BlockStudentRole()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var enc = factory.Services.GetRequiredService<AesGcmFieldEncryptionService>();

        var bootstrapResp = await client.PostAsJsonAsync("/api/v1/bootstrap", new BootstrapRequest(
            "Dhaka Wave2 School", "ঢাকা ওয়েভ২ স্কুল", "108920",
            "Hybrid", "MAIN", "Main Wing", "মূল শাখা",
            "DHKT", "Main Branch", "প্রধান শাখা",
            "p20superadmin", "p20sa@school.edu.bd", "+8801720000001",
            "StrongPass#2026!", "VaultMasterPass#2026!",
            "p20owner", "p20owner@school.edu.bd", "+8801720000002",
            "OwnerPass#2026!"));
        bootstrapResp.EnsureSuccessStatusCode();
        var boot = await bootstrapResp.Content.ReadFromJsonAsync<BootstrapResponse>();

        var adminToken = await LoginWithDecryptedTotpAsync(client, "p20superadmin", "StrongPass#2026!", enc);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        (await client.PostAsync("/api/v1/dev/seed-sample-data", null)).EnsureSuccessStatusCode();

        var acad = await client.GetFromJsonAsync<AcademicOverviewDto>("/api/v1/academics/overview");
        Assert.NotNull(acad);

        // Create holiday, shift period, classroom for timetable overview
        (await client.PostAsJsonAsync("/api/v1/timetable/holidays", new CreateSchoolHolidayRequest(
            boot!.InitialBranchId, new DateOnly(2027, 12, 16), "Victory Day", "বিজয় দিবস"))).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync("/api/v1/timetable/shift-periods", new CreateShiftPeriodRequest(
            acad!.Shifts[0].Id, 1, "Period 1", new TimeOnly(8, 0), new TimeOnly(8, 45), false))).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync("/api/v1/timetable/classrooms", new CreateClassroomRequest(
            boot.InitialBranchId, "Main", "RM-201", "Classroom", 40))).EnsureSuccessStatusCode();

        // Create exam term
        (await client.PostAsJsonAsync("/api/v1/exams/terms", new CreateExamTermRequest(
            boot.InitialBranchId, acad.Sessions[0].WingId, acad.Sessions[0].Id, acad.Classes[0].Id,
            "HALF-P20", "Half Yearly", "অর্ধবার্ষিক"))).EnsureSuccessStatusCode();

        var attOv = await client.GetFromJsonAsync<AttendanceOverviewDto>("/api/v1/attendance/overview");
        Assert.NotNull(attOv);
        Assert.NotEmpty(attOv!.RecentSessions);
        Assert.Equal(6, attOv.RecentRecords.Count);

        var exOv = await client.GetFromJsonAsync<ExamsOverviewDto>("/api/v1/exams/overview");
        Assert.NotNull(exOv);
        Assert.Single(exOv!.Terms);
        Assert.Equal("HALF-P20", exOv.Terms[0].Code);

        var ttOv = await client.GetFromJsonAsync<TimetableOverviewDto>("/api/v1/timetable/overview");
        Assert.NotNull(ttOv);
        Assert.Single(ttOv!.Holidays);
        Assert.Single(ttOv.ShiftPeriods);
        Assert.Single(ttOv.Classrooms);

        // STUDENT role is strictly blocked (403 Forbidden)
        var createStu = await client.PostAsJsonAsync("/api/v1/admin/users", new CreateBasicAdminUserRequest(
            boot.InitialBranchId, "p20student", "p20stu@school.edu.bd", "+8801720000099",
            "Student User", "শিক্ষার্থী", "StudentPass#2026!", "STUDENT"));
        createStu.EnsureSuccessStatusCode();

        var stuToken = await LoginWithDecryptedTotpAsync(client, "p20student", "StudentPass#2026!", enc);
        using var stuClient = factory.CreateClient();
        stuClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", stuToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await stuClient.GetAsync("/api/v1/attendance/overview")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await stuClient.GetAsync("/api/v1/exams/overview")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await stuClient.GetAsync("/api/v1/timetable/overview")).StatusCode);
    }
}
