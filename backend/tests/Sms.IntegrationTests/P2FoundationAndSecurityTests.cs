using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Sms.Contracts.Foundation;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Testcontainers.PostgreSql;

namespace Sms.IntegrationTests;

public sealed class P2IsolatedPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("sms_erp_p2_integration")
            .WithUsername("sms_p2")
            .WithPassword("sms_p2_pwd")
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

public sealed class P2FoundationAndSecurityTests(P2IsolatedPostgresFixture fixture)
    : IClassFixture<P2IsolatedPostgresFixture>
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
    public async Task P2_EndToEndSecurity_Bootstrap_2FA_MobileRotation_RBAC_FeatureGate_Vault_And_HelpSearch()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var totp = new Rfc6238TotpService();

        // 1. Pre-bootstrap status is false
        var initialStatus = await client.GetFromJsonAsync<BootstrapStatusResponse>("/api/v1/bootstrap/status");
        Assert.NotNull(initialStatus);
        Assert.False(initialStatus.IsBootstrapped);

        // 2. SEC_001: Bootstrap succeeds once and blocks second run with 409 Conflict
        var bootstrapReq = new BootstrapRequest(
            InstitutionNameEn: "Ideal Model School & College",
            InstitutionNameBn: "আইডিয়াল মডেল স্কুল অ্যান্ড কলেজ",
            Eiin: "108234",
            TopologyMode: "Hybrid",
            InitialWingCode: "BV",
            InitialWingNameEn: "Bangla Version",
            InitialWingNameBn: "বাংলা ভার্সন",
            InitialBranchCode: "DHKU",
            InitialBranchNameEn: "Uttara Campus",
            InitialBranchNameBn: "উত্তরা শাখা",
            SuperAdminUsername: "superadmin",
            SuperAdminEmail: "sa@school.edu.bd",
            SuperAdminPhoneE164: "+8801711000001",
            SuperAdminPassword: "SuperStrongPassword#1",
            SuperAdminVaultPassphrase: "VaultMasterSecret#99",
            OwnerUsername: "owner",
            OwnerEmail: "owner@school.edu.bd",
            OwnerPhoneE164: "+8801711000002",
            OwnerPassword: "OwnerStrongPassword#1");

        var bootRes = await client.PostAsJsonAsync("/api/v1/bootstrap", bootstrapReq);
        Assert.Equal(HttpStatusCode.OK, bootRes.StatusCode);
        var bootData = await bootRes.Content.ReadFromJsonAsync<BootstrapResponse>();
        Assert.NotNull(bootData);

        var secondBootRes = await client.PostAsJsonAsync("/api/v1/bootstrap", bootstrapReq);
        Assert.Equal(HttpStatusCode.Conflict, secondBootRes.StatusCode);

        // 3. SEC_003 & SEC_005: Mobile login + 2FA + Refresh Token Rotation + Reuse Revocation
        var saLogin = await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("superadmin", "SuperStrongPassword#1", "MobileJwt"));
        Assert.Equal(HttpStatusCode.OK, saLogin.StatusCode);
        var saLoginBody = await saLogin.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.True(saLoginBody!.RequiresTwoFactor);

        var saCode = totp.ComputeCurrentCode(bootData.SuperAdminTotpSecretBase32);
        var sa2fa = await client.PostAsJsonAsync("/api/v1/auth/2fa/verify",
            new VerifyTwoFactorRequest(saLoginBody.PendingSessionId!.Value, saCode));
        Assert.Equal(HttpStatusCode.OK, sa2fa.StatusCode);
        var saTokens = await sa2fa.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.False(string.IsNullOrWhiteSpace(saTokens!.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(saTokens.RefreshToken));

        // Rotate refresh token once
        var rotatedRes = await client.PostAsJsonAsync("/api/v1/auth/mobile/refresh",
            new RefreshTokenRequest(saTokens.RefreshToken!));
        Assert.Equal(HttpStatusCode.OK, rotatedRes.StatusCode);
        var rotatedTokens = await rotatedRes.Content.ReadFromJsonAsync<LoginResponse>();

        // Replaying the OLD already-used refresh token MUST fail AND revoke the entire session family!
        var replayRes = await client.PostAsJsonAsync("/api/v1/auth/mobile/refresh",
            new RefreshTokenRequest(saTokens.RefreshToken!));
        Assert.Equal(HttpStatusCode.Unauthorized, replayRes.StatusCode);

        // Using the newly issued access token after family revocation MUST also fail
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", rotatedTokens!.AccessToken);
        var meAfterRevoke = await client.GetAsync("/api/v1/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, meAfterRevoke.StatusCode);

        // 4. Fresh Super Admin login to test Branch Directory, Feature Gate, and Security Vault
        client.DefaultRequestHeaders.Authorization = null;
        var saLogin2 = await (await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("superadmin", "SuperStrongPassword#1", "MobileJwt"))).Content.ReadFromJsonAsync<LoginResponse>();
        var saTokens2 = await (await client.PostAsJsonAsync("/api/v1/auth/2fa/verify",
            new VerifyTwoFactorRequest(saLogin2!.PendingSessionId!.Value, totp.ComputeCurrentCode(bootData.SuperAdminTotpSecretBase32))))
            .Content.ReadFromJsonAsync<LoginResponse>();

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", saTokens2!.AccessToken);

        // FND_002: Reject ONLN branch code; accept DHKD and list in directory
        var badBranch = await client.PostAsJsonAsync("/api/v1/branches",
            new CreateBranchRequest("ONLN", "Reserved", "সংরক্ষিত"));
        Assert.Equal(HttpStatusCode.BadRequest, badBranch.StatusCode);

        var goodBranch = await client.PostAsJsonAsync("/api/v1/branches",
            new CreateBranchRequest("DHKD", "Dhanmondi Campus", "ধানমন্ডি শাখা"));
        Assert.Equal(HttpStatusCode.OK, goodBranch.StatusCode);

        var directory = await client.GetFromJsonAsync<List<BranchDirectoryItemDto>>("/api/v1/branches/directory");
        Assert.Contains(directory!, b => b.BranchCode == "DHKU");
        Assert.Contains(directory!, b => b.BranchCode == "DHKD");

        // FND_005: Disabling a sub-feature blocks its backend endpoint with 404 Not Found (zero trace)
        var toggleRes = await client.PutAsJsonAsync("/api/v1/superadmin/features",
            new UpdateFeatureFlagRequest("finance.dynamic_form_builder", "FINANCE", false, "{}"));
        Assert.Equal(HttpStatusCode.NoContent, toggleRes.StatusCode);

        var probeDisabled = await client.GetAsync("/api/v1/help/feature-probe/finance.dynamic_form_builder");
        Assert.Equal(HttpStatusCode.NotFound, probeDisabled.StatusCode);

        // D-043: Security Vault logs stay masked until Step-Up Vault Passphrase + TOTP + Reason
        var maskedLogs = await client.GetFromJsonAsync<List<VaultAuditEntryDto>>("/api/v1/superadmin/vault/logs");
        Assert.NotEmpty(maskedLogs!);
        Assert.All(maskedLogs!, l => Assert.False(l.IsDecrypted));

        var unlockRes = await client.PostAsJsonAsync("/api/v1/superadmin/vault/unlock",
            new VaultUnlockRequest("VaultMasterSecret#99", totp.ComputeCurrentCode(bootData.SuperAdminTotpSecretBase32), "Routine P2 security audit"));
        Assert.Equal(HttpStatusCode.OK, unlockRes.StatusCode);

        var decryptedLogs = await client.GetFromJsonAsync<List<VaultAuditEntryDto>>("/api/v1/superadmin/vault/logs");
        Assert.Contains(decryptedLogs!, l => l.IsDecrypted && l.ActionCode == "VAULT_UNLOCKED_FOR_INSPECTION");

        var integrity = await (await client.PostAsync("/api/v1/superadmin/integrity/verify", null))
            .Content.ReadFromJsonAsync<VaultIntegrityResultDto>();
        Assert.True(integrity!.IsIntact);
        Assert.True(integrity.VerifiedRowCount >= 2);

        // D-037: 3-tier Help Search handles transliterated query "beton"
        var help = await client.GetFromJsonAsync<HelpSearchResponse>("/api/v1/help/search?q=beton");
        Assert.NotNull(help);
        Assert.Contains(help.CloseMatches, h => h.Slug == "pay-whole-year-fee");
        Assert.Contains(help.RelatedTopics, h => h.Slug == "double-payment-cashback");

        // 5. SEC_N03 / N04: Owner cannot call Super Admin feature toggle endpoint
        using var ownerClient = factory.CreateClient();
        var ownerLogin = await (await ownerClient.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("owner", "OwnerStrongPassword#1", "MobileJwt"))).Content.ReadFromJsonAsync<LoginResponse>();
        var ownerTokens = await (await ownerClient.PostAsJsonAsync("/api/v1/auth/2fa/verify",
            new VerifyTwoFactorRequest(ownerLogin!.PendingSessionId!.Value, totp.ComputeCurrentCode(bootData.OwnerTotpSecretBase32))))
            .Content.ReadFromJsonAsync<LoginResponse>();

        ownerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerTokens!.AccessToken);
        var ownerSaProbe = await ownerClient.GetAsync("/api/v1/superadmin/control-plane");
        Assert.Equal(HttpStatusCode.Forbidden, ownerSaProbe.StatusCode);
    }
}
