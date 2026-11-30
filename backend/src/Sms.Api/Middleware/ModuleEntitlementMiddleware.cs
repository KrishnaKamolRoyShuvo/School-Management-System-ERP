using Sms.Application.Admin;
using Sms.Application.Common.Exceptions;
using Sms.Application.Security;
using Sms.Domain.Licensing;

namespace Sms.Api.Middleware;

/// <summary>
/// Enforces signed ECDSA module entitlements on optional module API routes.
/// Runs after SessionAuthenticationMiddleware and inside ApiExceptionMiddleware.
/// </summary>
public sealed class ModuleEntitlementMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(
        HttpContext context,
        ICurrentUserContext currentUser,
        IBasicAdminService basicAdminService)
    {
        var moduleCode = LicenseEntitlementEvaluator.ResolveModuleFromApiPath(context.Request.Path.Value);
        if (moduleCode is null || !currentUser.IsAuthenticated)
        {
            await next(context);
            return;
        }

        var license = await basicAdminService.EvaluateInstitutionLicenseAsync(
            currentUser.InstitutionId, context.RequestAborted);

        if (license.HasInstalledLicense)
        {
            if (!license.IsSignatureValid)
                throw new ForbiddenDomainException("LICENSE_TAMPERED", "License signature verification failed. Contact vendor support.");

            if (license.IsExpired)
                throw new ForbiddenDomainException("LICENSE_EXPIRED", "Institution license has expired.");

            if (!license.EnabledModules.Contains(moduleCode, StringComparer.OrdinalIgnoreCase))
                throw new ForbiddenDomainException("MODULE_NOT_LICENSED", $"Module '{moduleCode}' is not included in your active license.");
        }

        await next(context);
    }
}
