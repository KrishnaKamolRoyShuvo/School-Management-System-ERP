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
using Sms.Domain.Licensing;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Testcontainers.PostgreSql;

namespace Sms.IntegrationTests;

public sealed class P12IsolatedPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("sms_erp_p12")
            .WithUsername("sms_p12")
            .WithPassword("sms_p12_pwd")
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

public sealed class P12TransportTests(P12IsolatedPostgresFixture fixture)
    : IClassFixture<P12IsolatedPostgresFixture>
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
    public async Task P12_Fleet_Routes_CapacityGuard_IdempotentInvoicing_Expenses_And_LicenseGate_EndToEnd()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var totp = new Rfc6238TotpService();

        var bootResp = await client.PostAsJsonAsync("/api/v1/bootstrap", new BootstrapRequest(
            "Uttara High School", "উত্তরা হাই স্কুল", "108912", "Hybrid",
            "GEN", "General Wing", "সাধারণ",
            "DHKA", "Main Campus", "মূল শাখা",
            "sa_p12", "sa_p12@school.edu.bd", "+8801711000120", "StrongPass#12", "VaultPass#120",
            "owner_p12", "owner_p12@school.edu.bd", "+8801711000121", "OwnerPass#12"));
        bootResp.EnsureSuccessStatusCode();
        var boot = await bootResp.Content.ReadFromJsonAsync<BootstrapResponse>();
        Assert.NotNull(boot);

        var login = await (await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("sa_p12", "StrongPass#12", "MobileJwt"))).Content.ReadFromJsonAsync<LoginResponse>();
        var tokens = await (await client.PostAsJsonAsync("/api/v1/auth/2fa/verify",
            new VerifyTwoFactorRequest(login!.PendingSessionId!.Value, totp.ComputeCurrentCode(boot.SuperAdminTotpSecretBase32))))
            .Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens!.AccessToken);

        var cp = await client.GetFromJsonAsync<SuperAdminControlPlaneDto>("/api/v1/superadmin/control-plane");
        var wingId = cp!.Wings[0].Id;
        var branchId = boot.InitialBranchId;

        var cashAcc = await (await client.PostAsJsonAsync("/api/v1/accounting/accounts",
            new CreateAccountRequest("1010", "Cash in Hand", "নগদ", "Asset"))).Content.ReadFromJsonAsync<AccountDto>();
        var fuelAcc = await (await client.PostAsJsonAsync("/api/v1/accounting/accounts",
            new CreateAccountRequest("5050", "Transport Fuel & Maint", "পরিবহন খরচ", "Expense"))).Content.ReadFromJsonAsync<AccountDto>();

        // 1. Academic setup + 2 students
        var setup = await (await client.PostAsJsonAsync("/api/v1/academics/setup", new CreateAcademicSetupRequest(
            branchId, wingId, "2026", "Session 2026", "২০২৬",
            new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31),
            "CLS08", "Class 8", "অষ্টম", 8,
            "MORN", "Morning", "প্রভাত", "8-A", 40, "CoEducation"))).Content.ReadFromJsonAsync<AcademicSetupResultDto>();

        var stu1 = await (await client.PostAsJsonAsync("/api/v1/people/students", new CreateStudentRequest(
            branchId, wingId, "Rafi Ahmed", "রাফি আহমেদ", new DateOnly(2012, 5, 1),
            "Male", "A+", "Islam", "Uttara", "উত্তরা", "+8801711400001", null, null, "TRN-STU-01"))).Content.ReadFromJsonAsync<StudentProfileDto>();
        var enr1 = await (await client.PostAsJsonAsync("/api/v1/academics/enrollments", new CreateEnrollmentRequest(
            stu1!.StudentId, setup!.SessionId, setup.ClassId, setup.SectionId, null, 1, []))).Content.ReadFromJsonAsync<EnrollmentDto>();

        var stu2 = await (await client.PostAsJsonAsync("/api/v1/people/students", new CreateStudentRequest(
            branchId, wingId, "Sadia Islam", "সাদিয়া ইসলাম", new DateOnly(2012, 7, 1),
            "Female", "B+", "Islam", "Airport", "বিমানবন্দর", "+8801711400002", null, null, "TRN-STU-02"))).Content.ReadFromJsonAsync<StudentProfileDto>();
        var enr2 = await (await client.PostAsJsonAsync("/api/v1/academics/enrollments", new CreateEnrollmentRequest(
            stu2!.StudentId, setup.SessionId, setup.ClassId, setup.SectionId, null, 2, []))).Content.ReadFromJsonAsync<EnrollmentDto>();

        // 2. Create 1-seat Van, Driver, and Route with Stop fee override
        var vehResp = await client.PostAsJsonAsync("/api/v1/transport/vehicles", new CreateVehicleRequest(
            branchId, "DHK-METRO-11-9901", "Van", 1, new DateOnly(2027, 6, 30)));
        vehResp.EnsureSuccessStatusCode();
        var veh = await vehResp.Content.ReadFromJsonAsync<VehicleDto>();
        Assert.NotNull(veh);

        var drvResp = await client.PostAsJsonAsync("/api/v1/transport/drivers", new CreateDriverRequest(
            branchId, null, "Kamal Mia", "কামাল মিয়া", "+8801711400099", "DL-DHK-9901", new DateOnly(2028, 12, 31)));
        drvResp.EnsureSuccessStatusCode();
        var drv = await drvResp.Content.ReadFromJsonAsync<DriverDto>();
        Assert.NotNull(drv);

        var routeResp = await client.PostAsJsonAsync("/api/v1/transport/routes", new CreateRouteRequest(
            branchId, "R-UTT-01", "Uttara Sector 10", "উত্তরা সেক্টর ১০", veh.Id, drv.Id, 1800m,
            [
                new RouteStopInput(1, "Sector 10 Gate", "সেক্টর ১০ গেট", new TimeOnly(7, 15), new TimeOnly(13, 30), 2200m),
                new RouteStopInput(2, "House Building", "হাউজ বিল্ডিং", new TimeOnly(7, 25), new TimeOnly(13, 20), null)
            ]));
        routeResp.EnsureSuccessStatusCode();
        var route = await routeResp.Content.ReadFromJsonAsync<RouteDto>();
        Assert.NotNull(route);
        Assert.Equal(2, route.Stops.Count);

        // 3. Assign Student 1 (succeeds, uses stop fee override 2200) & Student 2 (blocked 409 capacity=1)
        var asg1Resp = await client.PostAsJsonAsync("/api/v1/transport/assignments", new AssignStudentTransportRequest(
            branchId, stu1.StudentId, enr1!.EnrollmentId, route.Id, route.Stops[0].Id, new DateOnly(2026, 4, 1)));
        asg1Resp.EnsureSuccessStatusCode();
        var asg1 = await asg1Resp.Content.ReadFromJsonAsync<StudentTransportAssignmentDto>();
        Assert.NotNull(asg1);
        Assert.Equal(2200m, asg1.EffectiveMonthlyFeeBdt);

        var asg2Resp = await client.PostAsJsonAsync("/api/v1/transport/assignments", new AssignStudentTransportRequest(
            branchId, stu2.StudentId, enr2!.EnrollmentId, route.Id, route.Stops[1].Id, new DateOnly(2026, 4, 1)));
        Assert.Equal(HttpStatusCode.Conflict, asg2Resp.StatusCode);

        // 4. Idempotent Monthly Transport Invoicing
        var inv1Resp = await client.PostAsJsonAsync("/api/v1/transport/invoices/generate",
            new GenerateTransportInvoicesRequest(branchId, "2026-04"));
        inv1Resp.EnsureSuccessStatusCode();
        var inv1 = await inv1Resp.Content.ReadFromJsonAsync<TransportInvoiceBatchResultDto>();
        Assert.NotNull(inv1);
        Assert.Equal(1, inv1.GeneratedCount);
        Assert.Equal(0, inv1.SkippedAlreadyBilledCount);
        Assert.Equal(2200m, inv1.TotalBilledBdt);

        var inv2Resp = await client.PostAsJsonAsync("/api/v1/transport/invoices/generate",
            new GenerateTransportInvoicesRequest(branchId, "2026-04"));
        inv2Resp.EnsureSuccessStatusCode();
        var inv2 = await inv2Resp.Content.ReadFromJsonAsync<TransportInvoiceBatchResultDto>();
        Assert.NotNull(inv2);
        Assert.Equal(0, inv2.GeneratedCount);
        Assert.Equal(1, inv2.SkippedAlreadyBilledCount);
        Assert.Equal(0m, inv2.TotalBilledBdt);

        // 5. Fuel Expense creates linked finance.expense_vouchers row
        var expResp = await client.PostAsJsonAsync("/api/v1/transport/expenses", new RecordVehicleExpenseRequest(
            branchId, veh.Id, fuelAcc!.AccountId, cashAcc!.AccountId, "Fuel", 3500m, 45200,
            new DateOnly(2026, 4, 10), "Octane refill 27L"));
        expResp.EnsureSuccessStatusCode();
        var exp = await expResp.Content.ReadFromJsonAsync<VehicleExpenseDto>();
        Assert.NotNull(exp);

        await using (var conn = new NpgsqlConnection(fixture.ConnectionString))
        {
            await conn.OpenAsync();
            await using var vCmd = new NpgsqlCommand(
                "SELECT amount_bdt, status FROM finance.expense_vouchers WHERE id = @id;", conn);
            vCmd.Parameters.AddWithValue("id", exp.ExpenseVoucherId);
            await using var vr = await vCmd.ExecuteReaderAsync();
            Assert.True(await vr.ReadAsync());
            Assert.Equal(3500m, vr.GetDecimal(0));
            Assert.Equal("Pending", vr.GetString(1));
        }

        // 6. P11.5 ECDSA License Gate blocks /api/v1/transport/* when TRANSPORT is not licensed
        var bundle = await (await client.PostAsJsonAsync("/api/v1/superadmin/license/issue-signed",
            new IssueSignedLicenseRequest([ModuleCatalog.Fees, ModuleCatalog.Accounting], 2, 1000, DateTimeOffset.UtcNow.AddDays(30))))
            .Content.ReadFromJsonAsync<SignedLicenseBundleDto>();
        await client.PutAsJsonAsync("/api/v1/superadmin/license",
            new InstallLicenseRequest(bundle!.PayloadJson, bundle.SignatureBase64, bundle.KeyId));

        var blockedTransport = await client.PostAsJsonAsync("/api/v1/transport/vehicles", new CreateVehicleRequest(
            branchId, "DHK-METRO-11-9902", "Bus", 40, new DateOnly(2027, 6, 30)));
        Assert.Equal(HttpStatusCode.Forbidden, blockedTransport.StatusCode);
    }
}
