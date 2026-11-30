using FsCheck.Xunit;
using Microsoft.Extensions.Configuration;
using Sms.Domain.Licensing;
using Sms.Infrastructure.Security;

namespace Sms.UnitTests;

public sealed class BasicAdminAndLicensingDomainTests
{
    [Property(MaxTest = 100)]
    public bool LIC_IntersectBasicAdminModules_NeverExposesDisabledModules(bool disableHr, bool disableFees)
    {
        var licensed = new[] { ModuleCatalog.Fees, ModuleCatalog.Accounting, ModuleCatalog.Hr };
        var disabled = new List<string>();
        if (disableHr) disabled.Add(ModuleCatalog.Hr);
        if (disableFees) disabled.Add(ModuleCatalog.Fees);

        var result = LicenseEntitlementEvaluator.IntersectBasicAdminModules(licensed, disabled);
        var hrExposed = disableHr && result.Contains(ModuleCatalog.Hr, StringComparer.OrdinalIgnoreCase);
        var feesExposed = disableFees && result.Contains(ModuleCatalog.Fees, StringComparer.OrdinalIgnoreCase);
        return !hrExposed && !feesExposed;
    }

    [Fact]
    public void LIC_ResolveModuleFromApiPath_SeparatesCoreAndOptionalRoutes()
    {
        Assert.Null(LicenseEntitlementEvaluator.ResolveModuleFromApiPath("/api/v1/auth/login"));
        Assert.Null(LicenseEntitlementEvaluator.ResolveModuleFromApiPath("/api/v1/superadmin/control-plane"));
        Assert.Null(LicenseEntitlementEvaluator.ResolveModuleFromApiPath("/api/v1/admin/workspace"));
        Assert.Equal(ModuleCatalog.Fees, LicenseEntitlementEvaluator.ResolveModuleFromApiPath("/api/v1/fees/checkout"));
        Assert.Equal(ModuleCatalog.Hr, LicenseEntitlementEvaluator.ResolveModuleFromApiPath("/api/v1/hr/payroll-runs"));
        Assert.Equal(ModuleCatalog.Transport, LicenseEntitlementEvaluator.ResolveModuleFromApiPath("/api/v1/transport/routes"));
    }

    [Fact]
    public void LIC_ValidateNonSuperAdminRoleAssignment_BlocksSuperAdmin()
    {
        Assert.False(LicenseEntitlementEvaluator.ValidateNonSuperAdminRoleAssignment(["SUPER_ADMIN"]));
        Assert.False(LicenseEntitlementEvaluator.ValidateNonSuperAdminRoleAssignment(["branch_admin", "super_admin"]));
        Assert.True(LicenseEntitlementEvaluator.ValidateNonSuperAdminRoleAssignment(["BRANCH_ADMIN", "INSTITUTION_ADMIN"]));
    }

    [Fact]
    public void LIC_EcdsaSignature_DetectsSingleByteTamper()
    {
        var crypto = new EcdsaLicenseCryptoService(new ConfigurationBuilder().Build());
        const string payload = """{"institutionId":"01941234-0000-7000-8000-000000000001","enabledModules":["FEES"]}""";
        var sig = crypto.SignPayload(payload);

        Assert.True(crypto.VerifyPayload(payload, sig));

        var tamperedPayload = payload.Replace("FEES", "HR  ", StringComparison.Ordinal);
        Assert.False(crypto.VerifyPayload(tamperedPayload, sig));
    }
}
