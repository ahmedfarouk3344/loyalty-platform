using LoyaltyPlatform.Domain.Common;
using LoyaltyPlatform.Domain.Enums;

namespace LoyaltyPlatform.Domain.Entities;

/// <summary>
/// Per-tenant wallet credentials metadata. Secret material (service account key, Apple
/// certificate + password) is never stored here: only the name of the secret in the secret store.
/// </summary>
public class WalletIssuer : TenantEntity
{
    public WalletPlatform Platform { get; set; }

    public WalletIssuerStatus Status { get; set; } = WalletIssuerStatus.NotConfigured;

    /// <summary>Google Wallet issuer id, e.g. "3388000000012345678".</summary>
    public string? IssuerId { get; set; }

    public string? ServiceAccountEmail { get; set; }

    /// <summary>Name of the secret holding the Google service account JSON key.</summary>
    public string? PrivateKeySecretName { get; set; }

    /// <summary>Apple pass type identifier, e.g. "pass.com.example.loyalty".</summary>
    public string? PassTypeIdentifier { get; set; }

    /// <summary>Apple team identifier.</summary>
    public string? TeamIdentifier { get; set; }

    /// <summary>Name of the secret holding the Apple .p12 signing certificate.</summary>
    public string? CertificateSecretName { get; set; }

    /// <summary>Name of the secret holding the certificate password.</summary>
    public string? CertificatePasswordSecretName { get; set; }

    public string? WebServiceUrl { get; set; }
}

/// <summary>Which wallet a given card is published to, and the platform-side id of that pass.</summary>
public class WalletPass : TenantEntity
{
    public Guid CustomerCardId { get; set; }

    public CustomerCard? CustomerCard { get; set; }

    public WalletPlatform Platform { get; set; }

    /// <summary>Google object id or Apple serial number.</summary>
    public string ExternalId { get; set; } = string.Empty;

    public WalletPassStatus Status { get; set; } = WalletPassStatus.Pending;

    public DateTimeOffset? LastSyncedAt { get; set; }

    public string? LastError { get; set; }

    public int SyncVersion { get; set; }
}

/// <summary>The Google Wallet "loyalty class" for one program, with the exact JSON sent to Google.</summary>
public class GoogleWalletClass : TenantEntity
{
    public Guid LoyaltyProgramId { get; set; }

    public string ClassId { get; set; } = string.Empty;

    public string Json { get; set; } = "{}";

    public DateTimeOffset? PublishedAt { get; set; }

    public string? LastError { get; set; }
}

/// <summary>The Google Wallet "loyalty object" for one card, with the exact JSON sent to Google.</summary>
public class GoogleWalletObject : TenantEntity
{
    public Guid CustomerCardId { get; set; }

    public string ObjectId { get; set; } = string.Empty;

    public string Json { get; set; } = "{}";

    public DateTimeOffset? PublishedAt { get; set; }

    public string? LastError { get; set; }
}

/// <summary>
/// An Apple Wallet pass for a card. <see cref="AuthenticationTokenHash"/> is stored as a hash; the
/// plain token is embedded in the pass the device holds.
/// </summary>
public class ApplePass : TenantEntity
{
    public Guid CustomerCardId { get; set; }

    public CustomerCard? CustomerCard { get; set; }

    public string SerialNumber { get; set; } = string.Empty;

    public string PassTypeIdentifier { get; set; } = string.Empty;

    public string AuthenticationTokenHash { get; set; } = string.Empty;

    /// <summary>Changes whenever the pass content changes; the device refetches when it differs.</summary>
    public string UpdateTag { get; set; } = string.Empty;

    public WalletPassStatus Status { get; set; } = WalletPassStatus.Pending;
}

/// <summary>A device that registered to receive push updates for a pass type.</summary>
public class ApplePassDevice : TenantEntity
{
    public string DeviceLibraryIdentifier { get; set; } = string.Empty;

    public string PushToken { get; set; } = string.Empty;

    public string? Platform { get; set; }
}

public class ApplePassRegistration : TenantEntity
{
    public Guid ApplePassId { get; set; }

    public ApplePass? ApplePass { get; set; }

    public Guid ApplePassDeviceId { get; set; }

    public ApplePassDevice? Device { get; set; }
}

/// <summary>
/// The outbox row that decouples wallet synchronisation from the loyalty transaction. It is
/// written inside the same database transaction as the ledger entry, then a background worker
/// talks to Google and Apple outside of it. A wallet outage can never roll back a stamp.
/// </summary>
public class WalletSyncJob : TenantEntity
{
    public Guid CustomerCardId { get; set; }

    public WalletPlatform Platform { get; set; }

    public WalletSyncOperation Operation { get; set; } = WalletSyncOperation.Update;

    public WalletSyncJobStatus Status { get; set; } = WalletSyncJobStatus.Pending;

    public int Attempts { get; set; }

    public DateTimeOffset NextAttemptAt { get; set; } = DateTimeOffset.UtcNow;

    public string? LastError { get; set; }

    public DateTimeOffset? ProcessedAt { get; set; }
}
