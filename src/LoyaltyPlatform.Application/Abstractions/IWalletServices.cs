using LoyaltyPlatform.Application.Models;

namespace LoyaltyPlatform.Application.Abstractions;

/// <summary>
/// Google Wallet. Save-to-Wallet JWT generation is pure signing and works as soon as the issuer
/// and service account are configured. Class/object publishing needs a Google Wallet issuer
/// account that Google has approved; without one these throw instead of pretending to work.
/// </summary>
public interface IGoogleWalletService
{
    bool IsConfigured { get; }

    string BuildLoyaltyClassJson(GoogleWalletClassContext context);

    string BuildLoyaltyObjectJson(GoogleWalletObjectContext context);

    /// <summary>
    /// The signed JWT behind the "Add to Google Wallet" link. RS256 over the service account key.
    /// </summary>
    string CreateSaveToWalletJwt(GoogleWalletObjectContext context);

    Task PublishClassAsync(GoogleWalletClassContext context, CancellationToken cancellationToken);

    Task PublishObjectAsync(GoogleWalletObjectContext context, CancellationToken cancellationToken);

    Task DeleteObjectAsync(string objectId, CancellationToken cancellationToken);
}

/// <summary>
/// Apple Wallet. pass.json and manifest.json generation are real. Signing needs a Pass Type ID
/// certificate from an Apple Developer Program membership; without one, signing throws
/// <see cref="WalletNotConfiguredException"/> rather than returning an unsigned pass.
/// </summary>
public interface IAppleWalletService
{
    bool IsConfigured { get; }

    string BuildPassJson(ApplePassContext context);

    /// <summary>SHA-1 manifest of the package files, exactly as Apple's spec requires.</summary>
    byte[] BuildManifest(IReadOnlyDictionary<string, byte[]> files);

    Task<byte[]> BuildSignedPassAsync(ApplePassContext context, CancellationToken cancellationToken);
}
