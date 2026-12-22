using LoyaltyPlatform.Application.Models;

namespace LoyaltyPlatform.Application.Abstractions;

/// <summary>
/// Issues and validates the short-lived QR token a customer's wallet pass carries.
/// The token holds an opaque card reference, a nonce and an expiry, and nothing else.
/// </summary>
public interface IQrTokenService
{
    QrToken Issue(string cardNumber, TimeSpan lifetime);

    QrTokenValidation Validate(string token);
}

public sealed class QrOptions
{
    public const string SectionName = "Qr";

    /// <summary>HMAC key. Supplied by configuration or the secret store, never hardcoded.</summary>
    public string SigningKey { get; set; } = string.Empty;

    public int DefaultLifetimeSeconds { get; set; } = 60;

    /// <summary>Tolerated clock difference when validating expiry.</summary>
    public int ClockSkewSeconds { get; set; } = 5;
}
