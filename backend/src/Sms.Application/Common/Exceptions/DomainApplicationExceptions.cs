namespace Sms.Application.Common.Exceptions;

public class DomainRuleException(string code, string message, int statusCode = 400) : Exception(message)
{
    public string Code { get; } = code;
    public int StatusCode { get; } = statusCode;
}

public sealed class ConflictDomainException(string code, string message)
    : DomainRuleException(code, message, 409);

public sealed class UnauthorizedDomainException(string code, string message)
    : DomainRuleException(code, message, 401);

public sealed class ForbiddenDomainException(string code, string message)
    : DomainRuleException(code, message, 403);
