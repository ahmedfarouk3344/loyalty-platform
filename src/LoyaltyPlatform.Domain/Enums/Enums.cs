namespace LoyaltyPlatform.Domain.Enums;

public enum TenantStatus { Active = 0, Suspended = 1, Cancelled = 2 }

public enum UserStatus { Active = 0, Invited = 1, Suspended = 2, Disabled = 3 }

public enum SubscriptionStatus { Trialing = 0, Active = 1, PastDue = 2, Cancelled = 3 }

public enum LoyaltyProgramStatus { Draft = 0, Active = 1, Paused = 2, Archived = 3 }

/// <summary>How a program earns. Stamp and Visit count discrete events; Points counts value.</summary>
public enum LoyaltyProgramType { Stamp = 0, Points = 1, Visit = 2 }

public enum LoyaltyRuleKind
{
    EarnPerScan = 0,
    EarnPerAmount = 1,
    VisitThreshold = 2,
    Bonus = 3
}

/// <summary>The append-only ledger's entry kinds. A reversal is its own entry, never an edit.</summary>
public enum LoyaltyTransactionType
{
    Stamp = 0,
    Points = 1,
    Visit = 2,
    Redemption = 3,
    Reversal = 4,
    Expiry = 5,
    Adjustment = 6
}

public enum RewardStatus { Draft = 0, Active = 1, Paused = 2, Archived = 3 }

public enum RewardRedemptionStatus { Pending = 0, Fulfilled = 1, Cancelled = 2 }

public enum CustomerCardStatus { Active = 0, Suspended = 1, Revoked = 2, Expired = 3 }

public enum WalletPlatform { Google = 0, Apple = 1 }

public enum WalletIssuerStatus { NotConfigured = 0, Pending = 1, Active = 2, Disabled = 3 }

public enum WalletPassStatus { Pending = 0, Active = 1, Suspended = 2, Removed = 3, Failed = 4 }

public enum WalletSyncOperation { Create = 0, Update = 1, Delete = 2 }

public enum WalletSyncJobStatus { Pending = 0, Processing = 1, Succeeded = 2, Failed = 3, Dead = 4 }

public enum CampaignStatus { Draft = 0, Scheduled = 1, Running = 2, Completed = 3, Cancelled = 4 }

public enum NotificationChannel { InApp = 0, Push = 1, Email = 2, Sms = 3, WhatsApp = 4 }

public enum NotificationStatus { Queued = 0, Sent = 1, Failed = 2, Read = 3 }

public enum WebhookEventStatus { Received = 0, Processing = 1, Processed = 2, Failed = 3, Ignored = 4 }
