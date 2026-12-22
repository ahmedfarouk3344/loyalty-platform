namespace LoyaltyPlatform.Application.Models;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "loyalty-platform";

    public string Audience { get; set; } = "loyalty-platform";

    /// <summary>HMAC key, at least 32 bytes. Comes from configuration or the secret store.</summary>
    public string SigningKey { get; set; } = string.Empty;

    public int AccessTokenMinutes { get; set; } = 30;

    public int RefreshTokenDays { get; set; } = 30;
}

/// <summary>
/// Google Wallet settings. The service account key is read from configuration (or the secret
/// store, injected as an environment variable). It is never committed and never logged.
/// </summary>
public sealed class GoogleWalletOptions
{
    public const string SectionName = "Wallet:Google";

    public string IssuerId { get; set; } = string.Empty;

    public string ServiceAccountEmail { get; set; } = string.Empty;

    /// <summary>PEM encoded RSA private key of the service account.</summary>
    public string ServiceAccountPrivateKeyPem { get; set; } = string.Empty;

    public string ApiBaseUrl { get; set; } = "https://walletobjects.googleapis.com/walletobjects/v1";

    public string SaveToWalletUrl { get; set; } = "https://pay.google.com/gp/v/save/";

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(IssuerId) &&
        !string.IsNullOrWhiteSpace(ServiceAccountEmail) &&
        !string.IsNullOrWhiteSpace(ServiceAccountPrivateKeyPem);
}

/// <summary>
/// Apple Wallet settings. Signing needs a Pass Type ID certificate from an Apple Developer
/// Program membership. Without it the service throws instead of emitting an unsigned pass.
/// </summary>
public sealed class AppleWalletOptions
{
    public const string SectionName = "Wallet:Apple";

    public string PassTypeIdentifier { get; set; } = string.Empty;

    public string TeamIdentifier { get; set; } = string.Empty;

    public string WebServiceUrl { get; set; } = string.Empty;

    /// <summary>Base64 of the .p12 signing certificate exported from Keychain.</summary>
    public string SigningCertificateBase64 { get; set; } = string.Empty;

    public string SigningCertificatePassword { get; set; } = string.Empty;

    /// <summary>Base64 of Apple's WWDR intermediate certificate.</summary>
    public string WwdrCertificateBase64 { get; set; } = string.Empty;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(PassTypeIdentifier) &&
        !string.IsNullOrWhiteSpace(TeamIdentifier) &&
        !string.IsNullOrWhiteSpace(SigningCertificateBase64) &&
        !string.IsNullOrWhiteSpace(WwdrCertificateBase64);
}
