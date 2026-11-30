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
using Sms.Contracts.Hr;
using Sms.Domain.Licensing;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Testcontainers.PostgreSql;

namespace Sms.IntegrationTests;

public sealed class P11_5IsolatedPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("sms_erp_p11_5")
            .WithUsername("sms_p11_5")
            .WithPassword("sms_p11_5_pwd")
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

public sealed class P11_5BasicAdminAndLicensingTests(P11_5IsolatedPostgresFixture fixture)
    : IClassFixture<P11_5IsolatedPostgresFixture>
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

    private static async Task<string> LoginAsync(HttpClient client, string username, string password, string totpSecretBase32)
    {
        var loginResp = await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest(username, password, "MobileJwt"));
        loginResp.EnsureSuccessStatusCode();
        var login = await loginResp.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(login);

        var code = new Rfc6238TotpService().ComputeCurrentCode(totpSecretBase32);
        var twoFaResp = await client.PostAsJsonAsync("/api/v1/auth/2fa/verify",
            new VerifyTwoFactorRequest(login.PendingSessionId!.Value, code));
        twoFaResp.EnsureSuccessStatusCode();
        var auth = await twoFaResp.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(auth);
        return auth.AccessToken!;
    }

    [Fact]
    public async Task P11_5_SignedLicense_BasicAdminIsolation_AntiEscalationTrigger_And_UpgradeFlow()
    {
        await using var factory = CreateFactory();
        using var superAdminClient = factory.CreateClient();
        using var basicAdminClient = factory.CreateClient();

        var bootResp = await superAdminClient.PostAsJsonAsync("/api/v1/bootstrap", new BootstrapRequest(
            "Model Academy", "মডেল একাডেমি", "108855", "Hybrid",
            "MAIN", "Main Wing", "মূল",
            "DHKA", "Dhaka Branch", "ঢাকা শাখা",
            "sa_p115", "sa115@school.edu.bd", "+8801700000151", "SuperStrong#151", "VaultStrong#151",
            "owner_p115", "owner115@school.edu.bd", "+8801700000152", "OwnerStrong#152"));
        bootResp.EnsureSuccessStatusCode();
        var boot = await bootResp.Content.ReadFromJsonAsync<BootstrapResponse>();
        Assert.NotNull(boot);

        var saToken = await LoginAsync(superAdminClient, "sa_p115", "SuperStrong#151", boot.SuperAdminTotpSecretBase32);
        superAdminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", saToken);

        var ownerToken = await LoginAsync(basicAdminClient, "owner_p115", "OwnerStrong#152", boot.OwnerTotpSecretBase32);
        basicAdminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);

        // 1. Super Admin issues & installs signed ECDSA license for ONLY [FEES, ACCOUNTING] (no HR)
        var issueResp = await superAdminClient.PostAsJsonAsync("/api/v1/superadmin/license/issue-signed",
            new IssueSignedLicenseRequest([ModuleCatalog.Fees, ModuleCatalog.Accounting], 2, 1500, DateTimeOffset.UtcNow.AddDays(365)));
        issueResp.EnsureSuccessStatusCode();
        var bundle = await issueResp.Content.ReadFromJsonAsync<SignedLicenseBundleDto>();
        Assert.NotNull(bundle);

        var installResp = await superAdminClient.PutAsJsonAsync("/api/v1/superadmin/license",
            new InstallLicenseRequest(bundle.PayloadJson, bundle.SignatureBase64, bundle.KeyId));
        installResp.EnsureSuccessStatusCode();

        // 2. Unlicensed HR route returns 403 MODULE_NOT_LICENSED
        var hrBlocked = await basicAdminClient.PostAsJsonAsync("/api/v1/hr/leave-types",
            new CreateLeaveTypeRequest("CASUAL", "Casual", "নৈমিত্তিক", 10, true));
        Assert.Equal(HttpStatusCode.Forbidden, hrBlocked.StatusCode);

        // 3. Basic Admin workspace shows ONLY FEES and ACCOUNTING, allows configuring FEES, blocks HR
        var ws = await basicAdminClient.GetFromJsonAsync<BasicAdminWorkspaceDto>("/api/v1/admin/workspace");
        Assert.NotNull(ws);
        Assert.Equal(2, ws.EntitledModules.Count);
        Assert.DoesNotContain(ws.EntitledModules, m => m.ModuleCode == ModuleCatalog.Hr);

        var updFees = await basicAdminClient.PutAsJsonAsync("/api/v1/admin/modules/FEES/settings",
            new UpdateBasicAdminModuleSettingsRequest(null, true, """{"lateFeeGraceDays":5}"""));
        updFees.EnsureSuccessStatusCode();

        var updHr = await basicAdminClient.PutAsJsonAsync("/api/v1/admin/modules/HR/settings",
            new UpdateBasicAdminModuleSettingsRequest(null, true, "{}"));
        Assert.Equal(HttpStatusCode.Forbidden, updHr.StatusCode);

        // 4. Basic Admin cannot access Super Admin control plane
        var saBlocked = await basicAdminClient.GetAsync("/api/v1/superadmin/control-plane");
        Assert.Equal(HttpStatusCode.Forbidden, saBlocked.StatusCode);

        // 5. Basic Admin cannot create SUPER_ADMIN user, but can create BRANCH_ADMIN
        var escResp = await basicAdminClient.PostAsJsonAsync("/api/v1/admin/users", new CreateBasicAdminUserRequest(
            boot.InitialBranchId, "rogue_sa", "rogue@school.edu.bd", "+8801711110153",
            "Rogue User", "রোগ ইউজার", "StrongPass#153", "SUPER_ADMIN"));
        Assert.Equal(HttpStatusCode.Forbidden, escResp.StatusCode);

        var okUser = await basicAdminClient.PostAsJsonAsync("/api/v1/admin/users", new CreateBasicAdminUserRequest(
            boot.InitialBranchId, "branch_mgr1", "mgr1@school.edu.bd", "+8801711110154",
            "Branch Manager", "শাখা ম্যানেজার", "StrongPass#154", "BRANCH_ADMIN"));
        okUser.EnsureSuccessStatusCode();

        // 6. Direct SQL attempt to leak superadmin.* permission onto BRANCH_ADMIN is blocked by PG16 trigger
        await using (var conn = new NpgsqlConnection(fixture.ConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand("""
                INSERT INTO security.role_permissions (role_id, permission_code)
                SELECT id, 'superadmin.features.manage'
                  FROM security.roles
                 WHERE institution_id = @inst AND code = 'BRANCH_ADMIN';
                """, conn);
            cmd.Parameters.AddWithValue("inst", boot.InstitutionId);
            var ex = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
            Assert.Contains("SUPERADMIN_PERMISSION_LOCKED", ex.Message);

            // 7. Tampering license payload_json directly in DB breaks signature -> 403 LICENSE_TAMPERED
            await using var tamperCmd = new NpgsqlCommand("""
                UPDATE core.license_entitlements
                   SET payload_json = REPLACE(payload_json, 'FEES', 'FEES","HR')
                 WHERE institution_id = @inst;
                """, conn);
            tamperCmd.Parameters.AddWithValue("inst", boot.InstitutionId);
            await tamperCmd.ExecuteNonQueryAsync();
        }

        var tamperedHr = await basicAdminClient.PostAsJsonAsync("/api/v1/hr/leave-types",
            new CreateLeaveTypeRequest("SICK", "Sick", "অসুস্থতা", 10, true));
        Assert.Equal(HttpStatusCode.Forbidden, tamperedHr.StatusCode);

        // 8. Super Admin upgrades license to include HR -> HR immediately unlocks (200)
        var upgradeIssue = await superAdminClient.PostAsJsonAsync("/api/v1/superadmin/license/issue-signed",
            new IssueSignedLicenseRequest([ModuleCatalog.Fees, ModuleCatalog.Accounting, ModuleCatalog.Hr], 2, 1500, DateTimeOffset.UtcNow.AddDays(365)));
        upgradeIssue.EnsureSuccessStatusCode();
        var upgradeBundle = await upgradeIssue.Content.ReadFromJsonAsync<SignedLicenseBundleDto>();
        Assert.NotNull(upgradeBundle);

        var upgradeInstall = await superAdminClient.PutAsJsonAsync("/api/v1/superadmin/license",
            new InstallLicenseRequest(upgradeBundle.PayloadJson, upgradeBundle.SignatureBase64, upgradeBundle.KeyId));
        upgradeInstall.EnsureSuccessStatusCode();

        var hrUnlocked = await basicAdminClient.PostAsJsonAsync("/api/v1/hr/leave-types",
            new CreateLeaveTypeRequest("SICK", "Sick Leave", "অসুস্থতা ছুটি", 10, true));
        hrUnlocked.EnsureSuccessStatusCode();
    }
}
