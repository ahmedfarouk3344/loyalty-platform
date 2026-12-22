using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using LoyaltyPlatform.Application.Abstractions;
using LoyaltyPlatform.Application.Common;
using LoyaltyPlatform.Application.Models;
using LoyaltyPlatform.Domain.Entities;

namespace LoyaltyPlatform.Infrastructure.Identity;

/// <summary>
/// Issues the access token as a compact JWS (HS256) and mints opaque refresh tokens whose hash is
/// what gets stored. Claims carry the tenant, the permissions and the employee link, so no
/// request has to trust a client-supplied tenant id.
/// </summary>
public sealed class TokenService : ITokenService
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly JwtOptions _options;
    private readonly IClock _clock;
    private readonly byte[] _key;

    public TokenService(IOptions<JwtOptions> options, IClock clock)
    {
        _options = options.Value;
        _clock = clock;

        if (string.IsNullOrWhiteSpace(_options.SigningKey) || _options.SigningKey.Length < 32)
            throw new InvalidOperationException(
                "Jwt:SigningKey must be configured with at least 32 characters. Tokens cannot be signed without it.");

        _key = Encoding.UTF8.GetBytes(_options.SigningKey);
    }

    public AccessToken CreateAccessToken(
        User user,
        IEnumerable<string> roles,
        IEnumerable<string> permissions,
        Guid? employeeId,
        Guid? branchId)
    {
        var now = _clock.UtcNow;
        var expires = now.AddMinutes(_options.AccessTokenMinutes);

        var header = new Dictionary<string, object> { ["alg"] = "HS256", ["typ"] = "JWT" };

        var payload = new Dictionary<string, object>
        {
            ["iss"] = _options.Issuer,
            ["aud"] = _options.Audience,
            ["sub"] = user.Id.ToString(),
            ["jti"] = Guid.NewGuid().ToString("N"),
            ["email"] = user.Email ?? string.Empty,
            ["name"] = user.FullName,
            ["tenant_id"] = user.TenantId.ToString(),
            ["iat"] = now.ToUnixTimeSeconds(),
            ["nbf"] = now.ToUnixTimeSeconds(),
            ["exp"] = expires.ToUnixTimeSeconds()
        };

        var roleList = roles.Where(r => !string.IsNullOrWhiteSpace(r)).Distinct().ToArray();
        if (roleList.Length > 0)
            payload["role"] = roleList;

        var permissionList = permissions.Where(p => !string.IsNullOrWhiteSpace(p)).Distinct().ToArray();
        if (permissionList.Length > 0)
            payload["perm"] = permissionList;

        if (employeeId is not null)
            payload["employee_id"] = employeeId.Value.ToString();

        if (branchId is not null)
            payload["branch_id"] = branchId.Value.ToString();

        var headerSegment = Base64Url.Encode(JsonSerializer.Serialize(header, Json));
        var payloadSegment = Base64Url.Encode(JsonSerializer.Serialize(payload, Json));
        var signingInput = $"{headerSegment}.{payloadSegment}";

        using var hmac = new HMACSHA256(_key);
        var signature = Base64Url.Encode(hmac.ComputeHash(Encoding.ASCII.GetBytes(signingInput)));

        return new AccessToken($"{signingInput}.{signature}", expires);
    }

    public (string Token, string Hash) CreateRefreshToken()
    {
        var token = Base64Url.Encode(RandomNumberGenerator.GetBytes(48));
        return (token, HashRefreshToken(token));
    }

    public string HashRefreshToken(string token)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        return Convert.ToHexString(hash);
    }
}
