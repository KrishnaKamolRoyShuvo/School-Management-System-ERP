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
using Sms.Contracts.Admin;
using Sms.Contracts.Foundation;
using Sms.Contracts.People;
using Sms.Contracts.Transport;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Testcontainers.PostgreSql;

namespace Sms.IntegrationTests;

public sealed class P22IsolatedPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("sms_erp_p22")
            .WithUsername("sms_p22")
            .WithPassword("sms_p22_pwd")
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

public sealed class P22Wave4TransportAndReadTests(P22IsolatedPostgresFixture fixture)
    : IClassFixture<P22IsolatedPostgresFixture>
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
    public async Task TransportEndToEnd_EnforcesCapacity_IdempotentInvoicing_ExpenseVoucher_And_Overview()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var enc = factory.Services.GetRequiredService<AesGcmFieldEncryptionService>();

        var bootstrapResp = await client.PostAsJsonAsync("/api/v1/bootstrap", new BootstrapRequest(
            "Dhaka Wave4 School", "ঢাকা ওয়েভ৪ স্কুল", "108922",
            "Hybrid", "MAIN", "Main Wing", "মূল শাখা",
            "DHKT", "Main Branch", "প্রধান শাখা",
            "p22superadmin", "p22sa@school.edu.bd", "+8801722000001",
            "StrongPass#2026!", "VaultMasterPass#2026!",
            "p22owner", "p22owner@school.edu.bd", "+8801722000002",
            "OwnerPass#2026!"));
        bootstrapResp.EnsureSuccessStatusCode();
        var boot = await bootstrapResp.Content.ReadFromJsonAsync<BootstrapResponse>();
        var branchId = boot!.InitialBranchId;

        var adminToken = await LoginWithDecryptedTotpAsync(client, "p22superadmin", "StrongPass#2026!", enc);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        // Production readiness: core operating CoA accounts exist immediately after /setup bootstrap
        var preSeedAcc = await client.GetFromJsonAsync<AccountingOverviewDto>("/api/v1/accounting/overview");
        Assert.NotNull(preSeedAcc);
        Assert.Contains(preSeedAcc!.Accounts, a => a.Code == "1010");
        Assert.Contains(preSeedAcc.Accounts, a => a.Code == "4010");
        Assert.Contains(preSeedAcc.Accounts, a => a.Code == "5010");

        (await client.PostAsync("/api/v1/dev/seed-sample-data", null)).EnsureSuccessStatusCode();

        var acad = await client.GetFromJsonAsync<AcademicOverviewDto>("/api/v1/academics/overview");
        Assert.NotNull(acad);
        Assert.True(acad!.Enrollments.Count >= 2);
        var firstRider = acad.Enrollments[0];
        var secondRider = acad.Enrollments[1];

        var acc = await client.GetFromJsonAsync<AccountingOverviewDto>("/api/v1/accounting/overview");
        Assert.NotNull(acc);
        var expenseAcc = acc!.Accounts.First(a => a.AccountType == "Expense");
        var assetAcc = acc.Accounts.First(a => a.AccountType == "Asset");

        // 1. Create 1-seat vehicle + driver + 2-stop route
        var vehResp = await client.PostAsJsonAsync("/api/v1/transport/vehicles", new CreateVehicleRequest(
            branchId, "DHK-METRO-BA-99-2027", "Microbus", 1, new DateOnly(2028, 12, 31)));
        vehResp.EnsureSuccessStatusCode();
        var vehicle = (await vehResp.Content.ReadFromJsonAsync<VehicleDto>())!;

        var drvResp = await client.PostAsJsonAsync("/api/v1/transport/drivers", new CreateDriverRequest(
            branchId, null, "Abdul Halim", "আবদুল হালিম", "+8801711009988",
            "DL-DHK-2027-01", new DateOnly(2029, 12, 31)));
        drvResp.EnsureSuccessStatusCode();
        var driver = (await drvResp.Content.ReadFromJsonAsync<DriverDto>())!;

        var rtResp = await client.PostAsJsonAsync("/api/v1/transport/routes", new CreateRouteRequest(
            branchId, "RT-UTTARA-01", "Uttara Sector 7", "উত্তরা সেক্টর ৭",
            vehicle.Id, driver.Id, 2200m,
            [
                new RouteStopInput(1, "Sector 7 Mor", "সেক্টর ৭ মোড়", new TimeOnly(7, 30), new TimeOnly(14, 30), 2200m),
                new RouteStopInput(2, "Jasimuddin", "জসিমউদ্দিন", new TimeOnly(7, 45), new TimeOnly(14, 15), 2400m)
            ]));
        rtResp.EnsureSuccessStatusCode();
        var route = (await rtResp.Content.ReadFromJsonAsync<RouteDto>())!;
        Assert.Equal(2, route.Stops.Count);

        // 2. Assign first student -> 200 OK; second student on 1-seat vehicle -> 409 Conflict
        var asg1 = await client.PostAsJsonAsync("/api/v1/transport/assignments", new AssignStudentTransportRequest(
            branchId, firstRider.StudentId, firstRider.EnrollmentId, route.Id, route.Stops[0].Id, new DateOnly(2027, 2, 1)));
        asg1.EnsureSuccessStatusCode();

        var asg2 = await client.PostAsJsonAsync("/api/v1/transport/assignments", new AssignStudentTransportRequest(
            branchId, secondRider.StudentId, secondRider.EnrollmentId, route.Id, route.Stops[1].Id, new DateOnly(2027, 2, 1)));
        Assert.Equal(HttpStatusCode.Conflict, asg2.StatusCode);

        // 3. Idempotent monthly transport invoice generation
        var inv1 = await (await client.PostAsJsonAsync("/api/v1/transport/invoices/generate",
            new GenerateTransportInvoicesRequest(branchId, "2027-02"))).Content.ReadFromJsonAsync<TransportInvoiceBatchResultDto>();
        Assert.NotNull(inv1);
        Assert.Equal(1, inv1!.GeneratedCount);
        Assert.Equal(0, inv1.SkippedAlreadyBilledCount);
        Assert.Equal(2200m, inv1.TotalBilledBdt);

        var inv2 = await (await client.PostAsJsonAsync("/api/v1/transport/invoices/generate",
            new GenerateTransportInvoicesRequest(branchId, "2027-02"))).Content.ReadFromJsonAsync<TransportInvoiceBatchResultDto>();
        Assert.NotNull(inv2);
        Assert.Equal(0, inv2!.GeneratedCount);
        Assert.Equal(1, inv2.SkippedAlreadyBilledCount);

        // 4. Vehicle expense linked to finance.expense_vouchers
        var expResp = await client.PostAsJsonAsync("/api/v1/transport/expenses", new RecordVehicleExpenseRequest(
            branchId, vehicle.Id, expenseAcc.AccountId, assetAcc.AccountId, "Fuel", 2500m, 12450,
            new DateOnly(2027, 2, 15), "Diesel refill Uttara pump"));
        expResp.EnsureSuccessStatusCode();
        var expense = (await expResp.Content.ReadFromJsonAsync<VehicleExpenseDto>())!;
        Assert.NotEqual(Guid.Empty, expense.ExpenseVoucherId);

        // 5. Overview endpoint returns complete Wave 4 Transport snapshot
        var overview = await client.GetFromJsonAsync<TransportOverviewDto>($"/api/v1/transport/overview?branchId={branchId}");
        Assert.NotNull(overview);
        Assert.Single(overview!.Vehicles);
        Assert.Single(overview.Drivers);
        Assert.Single(overview.Routes);
        Assert.Equal(2, overview.Routes[0].Stops.Count);
        Assert.Single(overview.Assignments);
        Assert.Equal(firstRider.StudentCode, overview.Assignments[0].StudentCode);
        Assert.Single(overview.Expenses);
        Assert.Equal(vehicle.RegistrationNo, overview.Expenses[0].VehicleRegistrationNo);
    }

    [Fact]
    public async Task PasswordRecoveryWithTotp_RejectsBadCode_RecoversAndClearsLockout()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        // Ensure fresh DB state or unique institution/user via isolated fixture:
        // Note: fixture already shares DB with first fact if run in same class, so check bootstrap status first.
        var status = await client.GetFromJsonAsync<BootstrapStatusResponse>("/api/v1/bootstrap/status");
        string username;
        string currentPassword;
        string totpSecret;

        if (status is { IsBootstrapped: false })
        {
            var bootstrapResp = await client.PostAsJsonAsync("/api/v1/bootstrap", new BootstrapRequest(
                "Dhaka Recovery School", "ঢাকা রিকভারি স্কুল", "108923",
                "Hybrid", "MAIN", "Main Wing", "মূল শাখা",
                "DHKR", "Main Branch", "প্রধান শাখা",
                "p22recoveradmin", "p22rec@school.edu.bd", "+8801722000011",
                "StrongPass#2026!", "VaultMasterPass#2026!",
                "p22recowner", "p22recowner@school.edu.bd", "+8801722000012",
                "OwnerPass#2026!"));
            bootstrapResp.EnsureSuccessStatusCode();
            var boot = (await bootstrapResp.Content.ReadFromJsonAsync<BootstrapResponse>())!;
            username = "p22recoveradmin";
            currentPassword = "StrongPass#2026!";
            totpSecret = boot.SuperAdminTotpSecretBase32;
        }
        else
        {
            username = "p22owner";
            currentPassword = "OwnerPass#2026!";
            var enc = factory.Services.GetRequiredService<AesGcmFieldEncryptionService>();
            await using var conn = new NpgsqlConnection(fixture.ConnectionString);
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                "SELECT totp_secret_encrypted FROM security.user_accounts WHERE username = @u;", conn);
            cmd.Parameters.AddWithValue("u", username);
            totpSecret = enc.Decrypt((byte[])(await cmd.ExecuteScalarAsync())!);
        }

        // Wrong TOTP is rejected with 401
        var badRecover = await client.PostAsJsonAsync("/api/v1/auth/password/recover",
            new RecoverPasswordWithTotpRequest(username, "000000", "NewStrongPass#2026!"));
        Assert.Equal(HttpStatusCode.Unauthorized, badRecover.StatusCode);

        // Trigger failed login attempt, then recover with valid TOTP
        var badLogin = await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest(username, "WrongPassword!99", "WebCookie"));
        Assert.Equal(HttpStatusCode.Unauthorized, badLogin.StatusCode);

        var validTotp = new Rfc6238TotpService().ComputeCurrentCode(totpSecret);
        var okRecover = await client.PostAsJsonAsync("/api/v1/auth/password/recover",
            new RecoverPasswordWithTotpRequest(username, validTotp, "NewStrongPass#2026!"));
        Assert.Equal(HttpStatusCode.NoContent, okRecover.StatusCode);

        // Old password no longer works
        var oldLogin = await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest(username, currentPassword, "WebCookie"));
        Assert.Equal(HttpStatusCode.Unauthorized, oldLogin.StatusCode);

        // New password works and proceeds to 2FA
        var newLogin = await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest(username, "NewStrongPass#2026!", "WebCookie"));
        newLogin.EnsureSuccessStatusCode();
        var loginPayload = await newLogin.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.True(loginPayload!.RequiresTwoFactor);
    }
}

public sealed class P23AdminRbacUserTests(P22IsolatedPostgresFixture fixture) : IClassFixture<P22IsolatedPostgresFixture>
{
    private WebApplicationFactory<Program> CreateFactory()
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<SmsDbContext>>();
                services.AddDbContext<SmsDbContext>(opt => opt.UseNpgsql(fixture.ConnectionString));
            });
        });
    }

    [Fact]
    public async Task AdminUsers_CreateReturnsOneTimeQr_ListOmitsSecret_AndRolesHaveExpectedPermissions()
    {
        using var factory = CreateFactory();
        using var adminClient = factory.CreateClient();

        var totpSvc = new Rfc6238TotpService();
        var enc = factory.Services.GetRequiredService<AesGcmFieldEncryptionService>();

        var bootResp = await adminClient.PostAsJsonAsync("/api/v1/bootstrap", new BootstrapRequest(
            "RBAC School", "আরবিএসি স্কুল", "108924",
            "Hybrid", "MAIN", "Main Wing", "মূল শাখা",
            "RBAC", "Main Branch", "প্রধান শাখা",
            "rbacadmin", "rbacadmin@school.edu.bd", "+8801711000801", "StrongPass#2026!", "VaultMasterPass#2026!",
            "rbacowner", "rbacowner@school.edu.bd", "+8801711000802", "OwnerPass#2026!"));
        bootResp.EnsureSuccessStatusCode();
        var boot = (await bootResp.Content.ReadFromJsonAsync<BootstrapResponse>())!;

        var adminLogin = await (await adminClient.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("rbacadmin", "StrongPass#2026!", "MobileJwt"))).Content.ReadFromJsonAsync<LoginResponse>();
        var adminVerify = await (await adminClient.PostAsJsonAsync("/api/v1/auth/2fa/verify",
            new VerifyTwoFactorRequest(adminLogin!.PendingSessionId!.Value, totpSvc.ComputeCurrentCode(boot.SuperAdminTotpSecretBase32))))
            .Content.ReadFromJsonAsync<LoginResponse>();
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminVerify!.AccessToken);

        // 1. Create TEACHER -> returns one-time TOTP secret + QR PNG data URI
        var createTeacherResp = await adminClient.PostAsJsonAsync("/api/v1/admin/users", new CreateBasicAdminUserRequest(
            boot.InitialBranchId, "rbac_teacher", "teacher@school.edu.bd", "+8801711000803",
            "Teacher Amina", "শিক্ষিকা আমিনা", "TeacherPass#2026!", "TEACHER"));
        createTeacherResp.EnsureSuccessStatusCode();
        var createdTeacher = await createTeacherResp.Content.ReadFromJsonAsync<BasicAdminUserDto>();
        Assert.NotNull(createdTeacher);
        Assert.False(string.IsNullOrWhiteSpace(createdTeacher.TotpSecretBase32));
        Assert.StartsWith("data:image/png;base64,", createdTeacher.TotpQrDataUri);
        Assert.Equal("RBAC", createdTeacher.BranchCode);

        // 2. Teacher logs in using the returned Base32 secret and has academic teaching permissions
        using var teacherClient = factory.CreateClient();
        var tLogin = await (await teacherClient.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("rbac_teacher", "TeacherPass#2026!", "MobileJwt"))).Content.ReadFromJsonAsync<LoginResponse>();
        var tVerify = await (await teacherClient.PostAsJsonAsync("/api/v1/auth/2fa/verify",
            new VerifyTwoFactorRequest(tLogin!.PendingSessionId!.Value, totpSvc.ComputeCurrentCode(createdTeacher.TotpSecretBase32!))))
            .Content.ReadFromJsonAsync<LoginResponse>();
        Assert.Contains("attendance.mark", tVerify!.User!.Permissions);
        Assert.Contains("exams.manage", tVerify.User.Permissions);
        Assert.Contains("timetable.manage", tVerify.User.Permissions);
        Assert.DoesNotContain("finance.ledger.post", tVerify.User.Permissions);

        // 3. Create AUDITOR -> has read-only reports/ops permissions without academics.structure.manage
        var createAuditorResp = await adminClient.PostAsJsonAsync("/api/v1/admin/users", new CreateBasicAdminUserRequest(
            boot.InitialBranchId, "rbac_auditor", "auditor@school.edu.bd", "+8801711000804",
            "School Auditor", "বিদ্যালয় নিরীক্ষক", "AuditorPass#2026!", "AUDITOR"));
        createAuditorResp.EnsureSuccessStatusCode();
        var createdAuditor = await createAuditorResp.Content.ReadFromJsonAsync<BasicAdminUserDto>();
        using var auditorClient = factory.CreateClient();
        var aLogin = await (await auditorClient.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("rbac_auditor", "AuditorPass#2026!", "MobileJwt"))).Content.ReadFromJsonAsync<LoginResponse>();
        var aVerify = await (await auditorClient.PostAsJsonAsync("/api/v1/auth/2fa/verify",
            new VerifyTwoFactorRequest(aLogin!.PendingSessionId!.Value, totpSvc.ComputeCurrentCode(createdAuditor!.TotpSecretBase32!))))
            .Content.ReadFromJsonAsync<LoginResponse>();
        Assert.Contains("reports.view", aVerify!.User!.Permissions);
        Assert.Contains("finance.archive.view", aVerify.User.Permissions);
        Assert.DoesNotContain("academics.structure.manage", aVerify.User.Permissions);

        // 4. GET /api/v1/admin/users lists users WITHOUT exposing TOTP secrets or QR URIs
        var listedUsers = await adminClient.GetFromJsonAsync<List<BasicAdminUserDto>>("/api/v1/admin/users");
        Assert.NotNull(listedUsers);
        Assert.Contains(listedUsers, u => u.Username == "rbac_teacher" && u.TotpSecretBase32 is null && u.TotpQrDataUri is null);
        Assert.Contains(listedUsers, u => u.Username == "rbac_auditor" && u.TotpSecretBase32 is null && u.TotpQrDataUri is null);
        Assert.Contains(listedUsers, u => u.Username == "rbacowner" && u.RoleCode == "OWNER");

        // 5. OWNER has academics.structure.manage
        string ownerTotp;
        await using (var conn = new NpgsqlConnection(fixture.ConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                "SELECT totp_secret_encrypted FROM security.user_accounts WHERE username = 'rbacowner';", conn);
            ownerTotp = enc.Decrypt((byte[])(await cmd.ExecuteScalarAsync())!);
        }
        using var ownerClient = factory.CreateClient();
        var oLogin = await (await ownerClient.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("rbacowner", "OwnerPass#2026!", "MobileJwt"))).Content.ReadFromJsonAsync<LoginResponse>();
        var oVerify = await (await ownerClient.PostAsJsonAsync("/api/v1/auth/2fa/verify",
            new VerifyTwoFactorRequest(oLogin!.PendingSessionId!.Value, totpSvc.ComputeCurrentCode(ownerTotp))))
            .Content.ReadFromJsonAsync<LoginResponse>();
        Assert.Contains("academics.structure.manage", oVerify!.User!.Permissions);
    }
}
