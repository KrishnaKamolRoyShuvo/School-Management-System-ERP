using Sms.Application.Security;
using Sms.Infrastructure.Foundation;
using Sms.Infrastructure.Security;

namespace Sms.Api.Middleware;

public sealed class SessionAuthenticationMiddleware(RequestDelegate next)
{
    public const string SessionCookieName = "sms_session";

    public async Task InvokeAsync(
        HttpContext context,
        IAuthService authService,
        JwtTokenService jwtTokenService,
        ICurrentUserContext currentUser)
    {
        if (currentUser is HttpCurrentUserContext mutableContext)
        {
            var clientIp = context.Connection.RemoteIpAddress?.ToString();
            mutableContext.SetClientIpOnly(clientIp);

            var authHeader = context.Request.Headers.Authorization.FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(authHeader) &&
                authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                var jwt = authHeader["Bearer ".Length..].Trim();
                var parsed = jwtTokenService.ValidateMobileAccessToken(jwt);
                if (parsed is not null)
                {
                    var profile = await authService.ResolveJwtProfileAsync(parsed.Value.UserId, parsed.Value.SessionId, context.RequestAborted);
                    if (profile is not null)
                    {
                        mutableContext.SetAuthenticated(
                            profile.UserId, parsed.Value.SessionId, profile.InstitutionId,
                            profile.Username, clientIp, profile.Roles, profile.Permissions, profile.AllowedBranchIds);
                    }
                }
            }
            else if (context.Request.Cookies.TryGetValue(SessionCookieName, out var rawCookie) &&
                     !string.IsNullOrWhiteSpace(rawCookie))
            {
                var profile = await authService.ResolveSessionProfileAsync(rawCookie, context.RequestAborted);
                if (profile is not null && authService is AuthService concreteAuth)
                {
                    var sid = await concreteAuth.ResolveWebSessionIdAsync(rawCookie, context.RequestAborted);
                    if (sid.HasValue)
                    {
                        mutableContext.SetAuthenticated(
                            profile.UserId, sid.Value, profile.InstitutionId,
                            profile.Username, clientIp, profile.Roles, profile.Permissions, profile.AllowedBranchIds);
                    }
                }
            }
        }

        await next(context);
    }
}
