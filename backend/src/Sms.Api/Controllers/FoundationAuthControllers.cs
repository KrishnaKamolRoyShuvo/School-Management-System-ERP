using Microsoft.AspNetCore.Mvc;
using Sms.Application.Security;
using Sms.Contracts.Foundation;

namespace Sms.Api.Controllers;

[ApiController]
[Route("api/v1/bootstrap")]
public sealed class BootstrapController(IBootstrapService bootstrapService) : ControllerBase
{
    [HttpGet("status")]
    public async Task<ActionResult<BootstrapStatusResponse>> GetStatus(CancellationToken ct)
        => Ok(await bootstrapService.GetStatusAsync(ct));

    [HttpPost]
    public async Task<ActionResult<BootstrapResponse>> Initialize([FromBody] BootstrapRequest request, CancellationToken ct)
        => Ok(await bootstrapService.InitializeAsync(request, ct));
}

[ApiController]
[Route("api/v1/auth")]
public sealed class AuthController(IAuthService authService, ICurrentUserContext currentUser) : ControllerBase
{
    [HttpPost("login")]
    public async Task<ActionResult<LoginResponse>> Login([FromBody] LoginRequest request, CancellationToken ct)
    {
        var result = await authService.LoginAsync(request, HttpContext.Connection.RemoteIpAddress?.ToString(), ct);
        if (!string.IsNullOrEmpty(result.WebSessionCookieToken))
        {
            AppendSessionCookie(result.WebSessionCookieToken);
        }
        return Ok(result.Response);
    }

    [HttpPost("2fa/verify")]
    public async Task<ActionResult<LoginResponse>> VerifyTwoFactor([FromBody] VerifyTwoFactorRequest request, CancellationToken ct)
    {
        var result = await authService.VerifyTwoFactorAsync(request, HttpContext.Connection.RemoteIpAddress?.ToString(), ct);
        if (!string.IsNullOrEmpty(result.WebSessionCookieToken))
        {
            AppendSessionCookie(result.WebSessionCookieToken);
        }
        return Ok(result.Response);
    }

    [HttpPost("mobile/refresh")]
    public async Task<ActionResult<LoginResponse>> RefreshMobile([FromBody] RefreshTokenRequest request, CancellationToken ct)
    {
        var result = await authService.RefreshMobileTokenAsync(request, HttpContext.Connection.RemoteIpAddress?.ToString(), ct);
        return Ok(result.Response);
    }

    [HttpGet("me")]
    public async Task<ActionResult<UserProfileDto>> Me(CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated)
            return Unauthorized(new { code = "AUTH_REQUIRED", detail = "Sign in required." });

        var cookie = Request.Cookies[Middleware.SessionAuthenticationMiddleware.SessionCookieName];
        if (!string.IsNullOrEmpty(cookie))
        {
            var profile = await authService.ResolveSessionProfileAsync(cookie, ct);
            return profile is null ? Unauthorized(new { code = "AUTH_REQUIRED", detail = "Sign in required." }) : Ok(profile);
        }

        var jwtProfile = await authService.ResolveJwtProfileAsync(currentUser.UserId, currentUser.SessionId, ct);
        return jwtProfile is null ? Unauthorized(new { code = "AUTH_REQUIRED", detail = "Sign in required." }) : Ok(jwtProfile);
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        if (currentUser.IsAuthenticated)
        {
            await authService.LogoutAsync(currentUser.SessionId, currentUser.UserId, ct);
        }
        Response.Cookies.Delete(Middleware.SessionAuthenticationMiddleware.SessionCookieName);
        return NoContent();
    }

    [HttpPost("users/{userId:guid}/disable")]
    public async Task<IActionResult> DisableUser(Guid userId, [FromBody] string reason, CancellationToken ct)
    {
        if (!currentUser.HasPermission(Sms.Domain.Security.PermissionCodes.SecurityUsersDisableLocal))
            return Forbid();

        await authService.DisableUserAsync(userId, reason, ct);
        return NoContent();
    }

    [HttpPost("password/recover")]
    public async Task<IActionResult> RecoverPassword([FromBody] RecoverPasswordWithTotpRequest request, CancellationToken ct)
    {
        await authService.RecoverPasswordWithTotpAsync(request, HttpContext.Connection.RemoteIpAddress?.ToString(), ct);
        return NoContent();
    }

    [HttpPost("users/{userId:guid}/reset-password")]
    public async Task<IActionResult> ResetUserPassword(Guid userId, [FromBody] AdminResetPasswordRequest request, CancellationToken ct)
    {
        await authService.AdminResetPasswordAsync(userId, request, HttpContext.Connection.RemoteIpAddress?.ToString(), ct);
        return NoContent();
    }

    private void AppendSessionCookie(string token)
    {
        Response.Cookies.Append(Middleware.SessionAuthenticationMiddleware.SessionCookieName, token, new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            Secure = Request.IsHttps,
            Expires = DateTimeOffset.UtcNow.AddDays(1)
        });
    }
}
