using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Sms.Contracts.Foundation;
using Sms.Contracts.Portal;
using Sms.Contracts.Reports;
using Sms.Infrastructure.Persistence;
using Testcontainers.PostgreSql;

namespace Sms.IntegrationTests;

public sealed class P24IsolatedPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("sms_erp_p24")
            .WithUsername("sms_p24")
            .WithPassword("sms_p24_pwd")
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

public sealed class P24RolePolicyAndDemoWorkspaceTests(P24IsolatedPostgresFixture fixture)
    : IClassFixture<P24IsolatedPostgresFixture>
{
    private WebApplicationFactory<Program> CreateDemoFactory()
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, cfg) =>
            {
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["DEMO_MODE"] = "true"
                });
            });
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<SmsDbContext>>();
                services.AddDbContext<SmsDbContext>(opt => opt.UseNpgsql(fixture.ConnectionString));
            });
        });
    }

    private static async Task<LoginResponse> LoginWithDemoBypassAsync(
        HttpClient client,
        string workspaceCode,
        string roleCode,
        string username,
        string password)
    {
        var loginResp = await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest(username, password, "MobileJwt", workspaceCode, roleCode));
        loginResp.EnsureSuccessStatusCode();
        var login = await loginResp.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(login);
        Assert.True(login!.RequiresTwoFactor);

        var verifyResp = await client.PostAsJsonAsync("/api/v1/auth/2fa/verify",
            new VerifyTwoFactorRequest(login.PendingSessionId!.Value, "000000"));
        verifyResp.EnsureSuccessStatusCode();
        var verified = await verifyResp.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(verified);
        Assert.False(string.IsNullOrWhiteSpace(verified!.AccessToken));
        return verified;
    }

    [Fact]
    public async Task DemoWorkspaces_AreIsolated_CrossRoleFeeSyncWorks_AndSuperAdminPolicyLockEnforcesHard403()
    {
        using var factory = CreateDemoFactory();
        using var client = factory.CreateClient();

        // 1. Initialize two separate visitor workspaces: Workspace A and Workspace B
        var wsAResp = await client.PostAsJsonAsync("/api/v1/demo/workspace/init", new InitDemoWorkspaceRequest());
        wsAResp.EnsureSuccessStatusCode();
        var wsA = await wsAResp.Content.ReadFromJsonAsync<DemoWorkspaceInfoDto>();

        var wsBResp = await client.PostAsJsonAsync("/api/v1/demo/workspace/init", new InitDemoWorkspaceRequest());
        wsBResp.EnsureSuccessStatusCode();
        var wsB = await wsBResp.Content.ReadFromJsonAsync<DemoWorkspaceInfoDto>();
        Assert.NotNull(wsA);
        Assert.NotNull(wsB);
        Assert.NotEqual(wsA!.WorkspaceCode, wsB!.WorkspaceCode);
        Assert.NotEqual(wsA.InstitutionId, wsB.InstitutionId);
        Assert.Equal(10, wsA.DemoCredentials.Count);

        // 2. Visitor A signs up a custom Parent account in Workspace A and logs in with 000000
        var signupResp = await client.PostAsJsonAsync("/api/v1/demo/signup", new DemoSignUpRequest(
            wsA.WorkspaceCode, "GUARDIAN", "parent_visitor_a", "parenta@example.com",
            "+8801711223344", "Parent Visitor A", "অভিভাবক ক", "ParentPass#2026!"));
        signupResp.EnsureSuccessStatusCode();
        var signedUp = await signupResp.Content.ReadFromJsonAsync<DemoSignUpResponse>();
        Assert.NotNull(signedUp);
        Assert.Equal("000000", signedUp!.DemoBypassCode);
        Assert.StartsWith("data:image/png;base64,", signedUp.TotpQrDataUri);

        // Wrong role portal is rejected (GUARDIAN cannot log into SUPER_ADMIN portal)
        var mismatchResp = await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("parent_visitor_a", "ParentPass#2026!", "MobileJwt", wsA.WorkspaceCode, "SUPER_ADMIN"));
        Assert.Equal(HttpStatusCode.Forbidden, mismatchResp.StatusCode);

        using var parentClientA = factory.CreateClient();
        var parentLogin = await LoginWithDemoBypassAsync(
            parentClientA, wsA.WorkspaceCode, "GUARDIAN", "parent_visitor_a", "ParentPass#2026!");
        parentClientA.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", parentLogin.AccessToken);

        // 3. Parent A loads portal -> sees Class Routine, Exam Routine, 2 Term Results, and UNPAID fee schedules
        var parentPortal = await parentClientA.GetFromJsonAsync<ParentPortalWorkspaceDto>("/api/v1/portal/parent");
        Assert.NotNull(parentPortal);
        Assert.False(parentPortal!.ResultsLocked);
        Assert.False(parentPortal.FeesPayLocked);
        Assert.NotEmpty(parentPortal.Children);
        var child = parentPortal.Children[0];
        Assert.NotEmpty(child.ClassRoutine);
        Assert.NotEmpty(child.ExamRoutine);
        Assert.Equal(2, child.TermResults.Count);
        var unpaidFee = child.FeeSchedules.First(f => f.RemainingDue > 0);

        // 4. Parent A pays the unpaid fee -> receipt generated & ledger updated
        var payResp = await parentClientA.PostAsJsonAsync("/api/v1/portal/parent/pay-fee",
            new PayStudentFeeFromPortalRequest(unpaidFee.ScheduleId, unpaidFee.RemainingDue, "bKash_Simulated"));
        payResp.EnsureSuccessStatusCode();
        var payResult = await payResp.Content.ReadFromJsonAsync<PayStudentFeeFromPortalResponse>();
        Assert.NotNull(payResult);
        Assert.Equal("PAID", payResult!.Status);
        Assert.StartsWith($"{wsA.BranchCode}-", payResult.ReceiptNumber);

        // 5. Visitor A logs in as Accounts in Workspace A -> sees the increased fee collection!
        var accCredA = wsA.DemoCredentials.First(c => c.RoleCode == "ACCOUNTANT");
        using var accClientA = factory.CreateClient();
        var accLoginA = await LoginWithDemoBypassAsync(
            accClientA, wsA.WorkspaceCode, "ACCOUNTANT", accCredA.Username, accCredA.DemoPassword);
        accClientA.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accLoginA.AccessToken);
        var dashA = await accClientA.GetFromJsonAsync<ExecutiveDashboardDto>("/api/v1/reports/dashboard");

        // Visitor B's Accounts in Workspace B is completely isolated (still at baseline)
        var accCredB = wsB.DemoCredentials.First(c => c.RoleCode == "ACCOUNTANT");
        using var accClientB = factory.CreateClient();
        var accLoginB = await LoginWithDemoBypassAsync(
            accClientB, wsB.WorkspaceCode, "ACCOUNTANT", accCredB.Username, accCredB.DemoPassword);
        accClientB.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accLoginB.AccessToken);
        var dashB = await accClientB.GetFromJsonAsync<ExecutiveDashboardDto>("/api/v1/reports/dashboard");

        Assert.True(dashA!.Collection.TotalCollected > dashB!.Collection.TotalCollected);

        // 6. Super Admin disables guardian.fees_pay & guardian.results and signs ECDSA policy lock
        var saCredA = wsA.DemoCredentials.First(c => c.RoleCode == "SUPER_ADMIN");
        using var saClientA = factory.CreateClient();
        var saLoginA = await LoginWithDemoBypassAsync(
            saClientA, wsA.WorkspaceCode, "SUPER_ADMIN", saCredA.Username, saCredA.DemoPassword);
        saClientA.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", saLoginA.AccessToken);

        await saClientA.PutAsJsonAsync("/api/v1/superadmin/role-policy/batch", new BatchUpdateRolePolicyRequest(
        [
            new UpdateRoleFeatureToggleRequest("GUARDIAN", "guardian.fees_pay", false),
            new UpdateRoleFeatureToggleRequest("GUARDIAN", "guardian.results", false)
        ]));
        var lockResp = await saClientA.PostAsync("/api/v1/superadmin/role-policy/lock", null);
        lockResp.EnsureSuccessStatusCode();
        var lockState = await lockResp.Content.ReadFromJsonAsync<SignedPolicyLockDto>();
        Assert.True(lockState!.IsLocked);
        Assert.True(lockState.IsSignatureValid);

        // Parent A now sees ResultsLocked == true & gets 404 Not Found (zero leak) on pay-fee
        var lockedPortal = await parentClientA.GetFromJsonAsync<ParentPortalWorkspaceDto>("/api/v1/portal/parent");
        Assert.True(lockedPortal!.ResultsLocked);
        Assert.True(lockedPortal.FeesPayLocked);
        Assert.Empty(lockedPortal.Children[0].TermResults);

        var nextUnpaid = lockedPortal.Children[0].FeeSchedules.First(f => f.RemainingDue > 0);
        var blockedPay = await parentClientA.PostAsJsonAsync("/api/v1/portal/parent/pay-fee",
            new PayStudentFeeFromPortalRequest(nextUnpaid.ScheduleId, nextUnpaid.RemainingDue));
        Assert.Equal(HttpStatusCode.NotFound, blockedPay.StatusCode);
        var blockedBody = await blockedPay.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Super Admin", blockedBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("guardian.fees_pay", blockedBody, StringComparison.OrdinalIgnoreCase);

        // 7. Super Admin re-enables guardian.fees_pay with 1 click -> Parent immediately regains access
        await saClientA.PutAsJsonAsync("/api/v1/superadmin/role-policy/feature",
            new UpdateRoleFeatureToggleRequest("GUARDIAN", "guardian.fees_pay", true));
        var restoredPay = await parentClientA.PostAsJsonAsync("/api/v1/portal/parent/pay-fee",
            new PayStudentFeeFromPortalRequest(nextUnpaid.ScheduleId, nextUnpaid.RemainingDue));
        restoredPay.EnsureSuccessStatusCode();

        // 8. Operational RBAC read/write boundaries: Accountant, Teacher, and HR Manager
        Assert.Equal(HttpStatusCode.OK, (await accClientA.GetAsync("/api/v1/academics/overview")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await accClientA.GetAsync("/api/v1/hr/overview")).StatusCode);
        var accForbiddenWrite = await accClientA.PostAsJsonAsync("/api/v1/academics/subjects",
            new { Code = "TST", NameEn = "Test", NameBn = "টেস্ট", PaperType = "Single", EvaluationMode = "Numeric" });
        Assert.Equal(HttpStatusCode.Forbidden, accForbiddenWrite.StatusCode);

        var teacherCredA = wsA.DemoCredentials.First(c => c.RoleCode == "TEACHER");
        using var teacherClientA = factory.CreateClient();
        var teacherLoginA = await LoginWithDemoBypassAsync(
            teacherClientA, wsA.WorkspaceCode, "TEACHER", teacherCredA.Username, teacherCredA.DemoPassword);
        teacherClientA.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherLoginA.AccessToken);

        Assert.Equal(HttpStatusCode.OK, (await teacherClientA.GetAsync("/api/v1/academics/overview")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await teacherClientA.GetAsync("/api/v1/people/students")).StatusCode);
        var teacherForbiddenStaff = await teacherClientA.PostAsJsonAsync("/api/v1/attendance/staff/mark",
            new { BranchId = wsA.BranchId, EmployeeId = Guid.NewGuid(), AttendanceDate = "2026-12-10", Status = "Present" });
        Assert.Equal(HttpStatusCode.Forbidden, teacherForbiddenStaff.StatusCode);

        var hrCredA = wsA.DemoCredentials.First(c => c.RoleCode == "HR_MANAGER");
        using var hrClientA = factory.CreateClient();
        var hrLoginA = await LoginWithDemoBypassAsync(
            hrClientA, wsA.WorkspaceCode, "HR_MANAGER", hrCredA.Username, hrCredA.DemoPassword);
        hrClientA.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", hrLoginA.AccessToken);

        Assert.Equal(HttpStatusCode.OK, (await hrClientA.GetAsync("/api/v1/attendance/overview")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await hrClientA.GetAsync("/api/v1/people/employees")).StatusCode);
    }
}
