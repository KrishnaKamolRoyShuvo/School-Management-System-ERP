namespace Sms.Contracts.Common;

/// <summary>
/// Uniform RFC 9457 Problem Details error body returned across all 4xx and 5xx API responses.
/// </summary>
public sealed record ApiErrorResponse(
    string Type,
    string Title,
    int Status,
    string Code,
    string Detail,
    IReadOnlyDictionary<string, string[]> Errors,
    string TraceId);
