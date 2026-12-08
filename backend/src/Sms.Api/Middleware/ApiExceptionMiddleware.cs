using System.Text.Json;
using System.Text.RegularExpressions;
using Sms.Application.Common.Exceptions;
using Sms.Contracts.Common;

namespace Sms.Api.Middleware;

/// <summary>
/// Catches unhandled exceptions and returns a uniform RFC 9457 Problem Details JSON response
/// without leaking internal stack traces, SQL text, or server file paths.
/// </summary>
public sealed partial class ApiExceptionMiddleware(
    RequestDelegate next,
    ILogger<ApiExceptionMiddleware> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [GeneratedRegex("/+")]
    private static partial Regex DuplicateSlashesRegex();

    public async Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path.HasValue && context.Request.Path.Value.Contains("//"))
        {
            context.Request.Path = DuplicateSlashesRegex().Replace(context.Request.Path.Value, "/");
        }

        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        context.Response.Headers["X-Frame-Options"] = "DENY";
        context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";

        try
        {
            await next(context);
        }
        catch (DomainRuleException ex)
        {
            logger.LogWarning(ex, "Domain rule rejection {Code} on {Method} {Path}.", ex.Code, context.Request.Method, context.Request.Path);
            await WriteErrorAsync(
                context,
                statusCode: ex.StatusCode,
                type: ex.StatusCode == 404 ? "not_found" : ex.StatusCode == 403 ? "forbidden" : ex.StatusCode == 401 ? "unauthorized" : ex.StatusCode == 409 ? "conflict" : "validation_error",
                title: ex.StatusCode == 404 ? "Not Found" : ex.StatusCode == 403 ? "Forbidden" : ex.StatusCode == 401 ? "Unauthorized" : ex.StatusCode == 409 ? "Conflict" : "Rule validation failed",
                code: ex.Code,
                detail: ex.Message);
        }
        catch (ArgumentException ex)
        {
            logger.LogWarning(ex, "Domain validation error on {Method} {Path}.", context.Request.Method, context.Request.Path);
            await WriteErrorAsync(
                context,
                statusCode: StatusCodes.Status400BadRequest,
                type: "validation_error",
                title: "Validation failed",
                code: "DOMAIN_VALIDATION_ERROR",
                detail: ex.Message);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled server error on {Method} {Path} (TraceId: {TraceId}).",
                context.Request.Method, context.Request.Path, context.TraceIdentifier);

            await WriteErrorAsync(
                context,
                statusCode: StatusCodes.Status500InternalServerError,
                type: "server_error",
                title: "Unexpected error",
                code: "INTERNAL_SERVER_ERROR",
                detail: "Something went wrong while processing your request. Please try again.");
        }
    }

    private static async Task WriteErrorAsync(
        HttpContext context,
        int statusCode,
        string type,
        string title,
        string code,
        string detail)
    {
        if (context.Response.HasStarted)
            return;

        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/problem+json";

        var payload = new ApiErrorResponse(
            Type: type,
            Title: title,
            Status: statusCode,
            Code: code,
            Detail: detail,
            Errors: new Dictionary<string, string[]>(),
            TraceId: context.TraceIdentifier);

        await context.Response.WriteAsync(JsonSerializer.Serialize(payload, JsonOptions));
    }
}
