using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using Sms.Application.Security;

namespace Sms.Infrastructure.Security;

public sealed class JwtTokenService(IConfiguration configuration)
{
    private const string DefaultDevKey = "dev-only-jwt-signing-key-replace-before-production-min-32-chars";

    public string IssueMobileAccessToken(Guid userId, Guid sessionId, Guid institutionId, string username)
    {
        var keyBytes = GetSigningKeyBytes();
        var creds = new SigningCredentials(new SymmetricSecurityKey(keyBytes), SecurityAlgorithms.HmacSha256);

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new Claim("sid", sessionId.ToString()),
            new Claim("inst", institutionId.ToString()),
            new Claim(JwtRegisteredClaimNames.UniqueName, username),
            new Claim("typ", "mobile_access")
        };

        var token = new JwtSecurityToken(
            issuer: "sms-erp",
            audience: "sms-mobile",
            claims: claims,
            notBefore: DateTime.UtcNow,
            expires: DateTime.UtcNow.AddMinutes(15),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public (Guid UserId, Guid SessionId)? ValidateMobileAccessToken(string jwt)
    {
        try
        {
            var handler = new JwtSecurityTokenHandler();
            var parameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = "sms-erp",
                ValidateAudience = true,
                ValidAudience = "sms-mobile",
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(GetSigningKeyBytes()),
                ValidateLifetime = true,
                ClockSkew = TimeSpan.FromSeconds(15)
            };

            var principal = handler.ValidateToken(jwt, parameters, out _);
            var sub = principal.FindFirst(JwtRegisteredClaimNames.Sub)?.Value ?? principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            var sid = principal.FindFirst("sid")?.Value;

            if (Guid.TryParse(sub, out var userId) && Guid.TryParse(sid, out var sessionId))
                return (userId, sessionId);

            return null;
        }
        catch
        {
            return null;
        }
    }

    public static string GenerateOpaqueToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');

    public static string HashToken(string rawToken) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));

    private byte[] GetSigningKeyBytes()
    {
        var raw = configuration["JWT_SIGNING_KEY"];
        var source = string.IsNullOrWhiteSpace(raw) ? DefaultDevKey : raw.Trim();
        return SHA256.HashData(Encoding.UTF8.GetBytes(source));
    }
}

public sealed class HttpCurrentUserContext : ICurrentUserContext
{
    public bool IsAuthenticated { get; private set; }
    public Guid UserId { get; private set; }
    public Guid SessionId { get; private set; }
    public Guid InstitutionId { get; private set; }
    public string Username { get; private set; } = string.Empty;
    public string? ClientIp { get; private set; }
    public IReadOnlySet<string> Roles { get; private set; } = new HashSet<string>();
    public IReadOnlySet<string> Permissions { get; private set; } = new HashSet<string>();
    public IReadOnlySet<Guid> AllowedBranchIds { get; private set; } = new HashSet<Guid>();

    public void SetAuthenticated(
        Guid userId,
        Guid sessionId,
        Guid institutionId,
        string username,
        string? clientIp,
        IEnumerable<string> roles,
        IEnumerable<string> permissions,
        IEnumerable<Guid> allowedBranches)
    {
        IsAuthenticated = true;
        UserId = userId;
        SessionId = sessionId;
        InstitutionId = institutionId;
        Username = username;
        ClientIp = clientIp;
        Roles = new HashSet<string>(roles, StringComparer.OrdinalIgnoreCase);
        Permissions = new HashSet<string>(permissions, StringComparer.OrdinalIgnoreCase);
        AllowedBranchIds = new HashSet<Guid>(allowedBranches);
    }

    public void SetClientIpOnly(string? clientIp) => ClientIp = clientIp;

    public bool HasPermission(string permissionCode) =>
        IsAuthenticated && Permissions.Contains(permissionCode);

    public bool CanAccessBranch(Guid branchId) =>
        IsAuthenticated && (AllowedBranchIds.Count == 0 || AllowedBranchIds.Contains(branchId));
}
