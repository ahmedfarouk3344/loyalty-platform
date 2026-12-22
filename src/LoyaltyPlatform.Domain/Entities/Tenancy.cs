using LoyaltyPlatform.Domain.Common;
using LoyaltyPlatform.Domain.Enums;

namespace LoyaltyPlatform.Domain.Entities;

/// <summary>A business using the platform. Every other tenant-owned row hangs off this.</summary>
public class Tenant : BaseEntity
{
    public string Name { get; set; } = string.Empty;

    /// <summary>Public URL segment, e.g. /enroll/{slug}. Globally unique.</summary>
    public string Slug { get; set; } = string.Empty;

    public TenantStatus Status { get; set; } = TenantStatus.Active;

    public string ContactEmail { get; set; } = string.Empty;

    public string? ContactPhone { get; set; }

    public string TimeZone { get; set; } = "Africa/Cairo";

    public string DefaultLanguage { get; set; } = "ar";

    public TenantSettings? Settings { get; set; }
}

/// <summary>One-to-one branding and behaviour switches for a tenant.</summary>
public class TenantSettings : TenantEntity
{
    public string BrandName { get; set; } = string.Empty;

    public string BrandColorHex { get; set; } = "#111827";

    public string AccentColorHex { get; set; } = "#F59E0B";

    public string? LogoUrl { get; set; }

    public string? WalletLogoUrl { get; set; }

    public string? WalletIconUrl { get; set; }

    public string? SupportEmail { get; set; }

    public string? SupportPhone { get; set; }

    /// <summary>How long a signed QR token stays valid. Short by design: the browser cannot be trusted.</summary>
    public int QrTokenLifetimeSeconds { get; set; } = 60;

    public bool AllowSelfEnrollment { get; set; } = true;

    /// <summary>Null means points never expire.</summary>
    public int? PointsExpiryDays { get; set; }

    public int MaxStampsPerScan { get; set; } = 5;

    public int MaxPointsPerScan { get; set; } = 500;
}

public class Subscription : TenantEntity
{
    public string PlanCode { get; set; } = "starter";

    public SubscriptionStatus Status { get; set; } = SubscriptionStatus.Trialing;

    public DateTimeOffset CurrentPeriodStart { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset CurrentPeriodEnd { get; set; } = DateTimeOffset.UtcNow.AddDays(30);

    public DateTimeOffset? TrialEndsAt { get; set; }

    public DateTimeOffset? CancelledAt { get; set; }

    public int Seats { get; set; } = 3;

    public int MaxBranches { get; set; } = 1;

    public int MaxCustomers { get; set; } = 500;

    public decimal PriceAmount { get; set; }

    public string Currency { get; set; } = "EGP";
}
