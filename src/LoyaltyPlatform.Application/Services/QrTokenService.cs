using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using LoyaltyPlatform.Application.Abstractions;
using LoyaltyPlatform.Application.Common;
using LoyaltyPlatform.Application.Models;

namespace LoyaltyPlatform.Application.Services;

/// <summary>
/// HMAC-SHA256 signed QR tokens.
///
/// The payload is deliberately tiny: the card reference, a nonce and an expiry. No customer id,
/// no tenant id, no balance, nothing that is worth reading off a photograph of a phone screen.
/// The card reference is only a lookup key; the server decides what it is worth.
///
/// Token shape: base64url(json payload) "." base64url(hmac)
/// </summary>
public sealed class QrTokenService : IQrTokenService
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly byte[] _key;
    private readonly QrOptions _options;
    private readonly IClock _clock;

    public QrTokenService(IOptions<QrOptions> options, IClock clock)
    {
        _options = options.Value;
        _clock = clock;

        if (string.IsNullOrWhiteSpace(_options.SigningKey))
            throw new InvalidOperationException(
                "Qr:SigningKey is not configured. Set it from configuration or the secret store; " +
                "QR tokens cannot be signed without it.");

        if (_options.SigningKey.Length < 32)
            throw new InvalidOperationException(
                "Qr:SigningKey must be at least 32 characters. A short key makes the QR signature forgeable.");

        _key = Encoding.UTF8.GetBytes(_options.SigningKey);
    }

    public QrToken Issue(string cardNumber, TimeSpan lifetime)
    {
        if (string.IsNullOrWhiteSpace(cardNumber))
            throw new ArgumentException("A card number is required to issue a QR token.", nameof(cardNumber));

        var now = _clock.UtcNow;
        var expires = now.Add(lifetime <= TimeSpan.Zero ? TimeSpan.FromSeconds(_options.DefaultLifetimeSeconds) : lifetime);
        var nonce = Base64Url.Encode(RandomNumberGenerator.GetBytes(16));

        var payload = new QrPayload
        {
            C = cardNumber,
            N = nonce,
            E = expires.ToUnixTimeSeconds(),
            V = 1
        };

        var payloadSegment = Base64Url.Encode(JsonSerializer.Serialize(payload, Json));
        var signature = Sign(payloadSegment);
        return new QrToken($"{payloadSegment}.{signature}", nonce, expires);
    }

    public QrTokenValidation Validate(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
            return QrTokenValidation.Fail(QrValidationFailure.Malformed);

        var parts = token.Trim().Split('.');
        if (parts.Length != 2 || parts[0].Length == 0 || parts[1].Length == 0)
            return QrTokenValidation.Fail(QrValidationFailure.Malformed);

        var expected = Encoding.ASCII.GetBytes(Sign(parts[0]));
        var provided = Encoding.ASCII.GetBytes(parts[1]);

        // Fixed-time comparison: a token must not be forgeable by timing the signature check.
        if (provided.Length != expected.Length || !CryptographicOperations.FixedTimeEquals(provided, expected))
            return QrTokenValidation.Fail(QrValidationFailure.BadSignature);

        byte[] raw;
        if (!Base64Url.TryDecode(parts[0], out raw))
            return QrTokenValidation.Fail(QrValidationFailure.Malformed);

        QrPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<QrPayload>(raw, Json);
        }
        catch (JsonException)
        {
            return QrTokenValidation.Fail(QrValidationFailure.Malformed);
        }

        if (payload is null || string.IsNullOrWhiteSpace(payload.C) || string.IsNullOrWhiteSpace(payload.N) || payload.E <= 0)
            return QrTokenValidation.Fail(QrValidationFailure.MissingClaim);

        var expiresAt = DateTimeOffset.FromUnixTimeSeconds(payload.E);
        if (_clock.UtcNow > expiresAt.AddSeconds(_options.ClockSkewSeconds))
            return QrTokenValidation.Fail(QrValidationFailure.Expired);

        return QrTokenValidation.Ok(payload.C, payload.N, expiresAt);
    }

    private string Sign(string payloadSegment)
    {
        using var hmac = new HMACSHA256(_key);
        return Base64Url.Encode(hmac.ComputeHash(Encoding.ASCII.GetBytes(payloadSegment)));
    }

    private sealed class QrPayload
    {
        public string C { get; set; } = string.Empty;

        public string N { get; set; } = string.Empty;

        public long E { get; set; }

        public int V { get; set; } = 1;
    }
}
