using Sms.Application.Common.Exceptions;
using Sms.Application.Security;
using Sms.Domain.Security;

namespace Sms.Api.Middleware;

/// <summary>
/// Enforces Super-Admin-configured per-role feature toggles at the backend API boundary.
/// Prevents disabled features from being accessed directly via forged requests.
/// </summary>
public sealed class RoleFeaturePolicyMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(
        HttpContext context,
        ICurrentUserContext currentUser,
        IRolePolicyService rolePolicyService)
    {
        if (!currentUser.IsAuthenticated)
        {
            await next(context);
            return;
        }

        var userRoles = currentUser.Roles.ToList();
        var featureCode = RoleFeatureCatalog.ResolveFeatureCodeForApiRoute(
            context.Request.Path.Value,
            userRoles);

        if (featureCode is not null)
        {
            var isEnabled = await rolePolicyService.IsFeatureEnabledAsync(
                currentUser.InstitutionId,
                userRoles,
                featureCode,
                context.RequestAborted);

            if (!isEnabled)
            {
                throw new ForbiddenDomainException("FEATURE_LOCKED_BY_SUPERADMIN",
                    $"Feature '{featureCode}' has been disabled for your role by the Super Admin.");
            }
        }

        await next(context);
    }
}
