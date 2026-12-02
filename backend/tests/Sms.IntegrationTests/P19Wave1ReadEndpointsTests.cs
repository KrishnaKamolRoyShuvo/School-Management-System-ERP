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
using Sms.Contracts.Foundation;
using Sms.Contracts.People;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Testcontainers.PostgreSql;

namespace Sms.IntegrationTests;

public sealed class P19IsolatedPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("sms_erp_p19")
            .WithUsername("sms_p19")
            .WithPassword("sms_p19_pwd")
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

public sealed class P19Wave1ReadEndpointsTests(P19IsolatedPostgresFixture fixture)
    : IClassFixture<P19IsolatedPostgresFixture>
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
    public async Task AcademicsOverview_And_ListEmployees_ReturnTenantData_And_BlockStudentRole()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var enc = factory.Services.GetRequiredService<AesGcmFieldEncryptionService>();

        var bootstrapResp = await client.PostAsJsonAsync("/api/v1/bootstrap", new BootstrapRequest(
            "Dhaka Wave1 School", "ঢাকা ওয়েভ১ স্কুল", "108919",
            "Hybrid", "MAIN", "Main Wing", "মূল শাখা",
            "DHKW", "Main Branch", "প্রধান শাখা",
            "p19superadmin", "p19sa@school.edu.bd", "+8801719000001",
            "StrongPass#2026!", "VaultMasterPass#2026!",
            "p19owner", "p19owner@school.edu.bd", "+8801719000002",
            "OwnerPass#2026!"));
        bootstrapResp.EnsureSuccessStatusCode();
        var boot = await bootstrapResp.Content.ReadFromJsonAsync<BootstrapResponse>();

        var adminToken = await LoginWithDecryptedTotpAsync(client, "p19superadmin", "StrongPass#2026!", enc);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        // Seed sample school data (2 sections, 4 subjects, 6 students/enrollments)
        var seedResp = await client.PostAsync("/api/v1/dev/seed-sample-data", null);
        seedResp.EnsureSuccessStatusCode();

        // Create an employee
        var empResp = await client.PostAsJsonAsync("/api/v1/people/employees", new CreateEmployeeRequest(
            boot!.InitialBranchId, "Nasrin Sultana", "নাসরিন সুলতানা", new DateOnly(1985, 6, 12),
            "Female", "Banani, Dhaka", "বনানী, ঢাকা", "+8801719000055", null,
            "EMP-P19-01", "Permanent", "Mathematics", "Senior Teacher", null));
        empResp.EnsureSuccessStatusCode();

        // Verify GET /api/v1/academics/overview
        var ovResp = await client.GetAsync("/api/v1/academics/overview");
        ovResp.EnsureSuccessStatusCode();
        var ov = await ovResp.Content.ReadFromJsonAsync<AcademicOverviewDto>();
        Assert.NotNull(ov);
        Assert.Single(ov!.Sessions);
        Assert.Equal(2, ov.Classes.Count);
        Assert.Single(ov.Shifts);
        Assert.Equal(2, ov.Sections.Count);
        Assert.Equal(3, ov.Sections[0].ActiveEnrolled);
        Assert.Equal(4, ov.Subjects.Count);
        Assert.Single(ov.SubjectGroups);
        Assert.Equal(6, ov.Enrollments.Count);

        // Verify GET /api/v1/people/employees
        var empListResp = await client.GetAsync("/api/v1/people/employees");
        empListResp.EnsureSuccessStatusCode();
        var empList = await empListResp.Content.ReadFromJsonAsync<IReadOnlyList<EmployeeProfileDto>>();
        Assert.NotNull(empList);
        Assert.Single(empList!);
        Assert.Equal("EMP-P19-01", empList[0].EmployeeCode);

        // Verify STUDENT role receives 403 Forbidden on both read endpoints
        var createStu = await client.PostAsJsonAsync("/api/v1/admin/users", new CreateBasicAdminUserRequest(
            boot.InitialBranchId, "p19student", "p19stu@school.edu.bd", "+8801719000099",
            "Student User", "শিক্ষার্থী", "StudentPass#2026!", "STUDENT"));
        createStu.EnsureSuccessStatusCode();

        var stuToken = await LoginWithDecryptedTotpAsync(client, "p19student", "StudentPass#2026!", enc);
        using var stuClient = factory.CreateClient();
        stuClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", stuToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await stuClient.GetAsync("/api/v1/academics/overview")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await stuClient.GetAsync("/api/v1/people/employees")).StatusCode);
    }
}
