using LoyaltyPlatform.Domain.Entities;

namespace LoyaltyPlatform.Application.Abstractions;

public sealed record AccessToken(string Value, DateTimeOffset ExpiresAt);

public interface ITokenService
{
    AccessToken CreateAccessToken(
        User user,
        IEnumerable<string> roles,
        IEnumerable<string> permissions,
        Guid? employeeId,
        Guid? branchId);

    /// <summary>Creates a refresh token value and the hash that is stored in its place.</summary>
    (string Token, string Hash) CreateRefreshToken();

    string HashRefreshToken(string token);
}
