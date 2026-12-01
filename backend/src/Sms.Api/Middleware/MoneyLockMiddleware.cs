using Sms.Application.Common.Exceptions;
using Sms.Application.Security;
using Sms.Application.Sync;
using Sms.Domain.Sync;

namespace Sms.Api.Middleware;

/// <summary>
/// Enforces the 7-day offline MONEY_LOCK policy (D-021) for Hybrid branch servers.
/// Adds X-Sms-Offline-Warning header on Day 5-6 and blocks financial/admin mutations on Day >= 7.
/// </summary>
public sealed class MoneyLockMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(
        HttpContext context,
        ICurrentUserContext currentUser,
        ISyncService syncService)
    {
        if (!currentUser.IsAuthenticated)
        {
            await next(context);
            return;
        }

        var (isWarningActive, isMoneyLocked) = await syncService.EvaluateBranchMoneyLockAsync(
            currentUser.InstitutionId, currentUser.AllowedBranchIds, context.RequestAborted);

        if (isWarningActive)
        {
            context.Response.Headers["X-Sms-Offline-Warning"] = "true";
        }

        if (isMoneyLocked &&
            MoneyLockPolicy.IsRouteBlockedByMoneyLock(context.Request.Path.Value, context.Request.Method))
        {
            throw new ForbiddenDomainException(
                "OFFLINE_MONEY_LOCK_ACTIVE",
                "Branch server has been offline for >= 7 days. Financial and role mutations are locked until sync with Central completes.");
        }

        await next(context);
    }
}
