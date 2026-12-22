using LoyaltyPlatform.Domain.Common;
using LoyaltyPlatform.Domain.Enums;

namespace LoyaltyPlatform.Domain.Entities;

public class LoyaltyProgram : TenantEntity
{
    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public LoyaltyProgramType Type { get; set; } = LoyaltyProgramType.Stamp;

    public LoyaltyProgramStatus Status { get; set; } = LoyaltyProgramStatus.Draft;

    /// <summary>Exactly one program per tenant may be the default.</summary>
    public bool IsDefault { get; set; }

    /// <summary>Target for a stamp card (e.g. 10 stamps = reward). Zero for points programs.</summary>
    public int StampGoal { get; set; }

    public string BrandColorHex { get; set; } = "#111827";

    public string? TermsUrl { get; set; }

    /// <summary>Overrides TenantSettings.PointsExpiryDays when set.</summary>
    public int? PointsExpiryDays { get; set; }

    public ICollection<LoyaltyRule> Rules { get; set; } = new List<LoyaltyRule>();

    public ICollection<Reward> Rewards { get; set; } = new List<Reward>();
}

public class LoyaltyRule : TenantEntity
{
    public Guid LoyaltyProgramId { get; set; }

    public LoyaltyProgram? LoyaltyProgram { get; set; }

    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public LoyaltyRuleKind Kind { get; set; } = LoyaltyRuleKind.EarnPerScan;

    public int PointsPerScan { get; set; }

    /// <summary>Points awarded per one unit of currency spent, for amount-based earning.</summary>
    public decimal PointsPerCurrencyUnit { get; set; }

    public int StampsPerScan { get; set; } = 1;

    public int VisitsPerScan { get; set; } = 1;

    public decimal? MinSpend { get; set; }

    public int? MaxPerDay { get; set; }

    public int Priority { get; set; }

    public bool IsActive { get; set; } = true;
}

public class Reward : TenantEntity
{
    public Guid LoyaltyProgramId { get; set; }

    public LoyaltyProgram? LoyaltyProgram { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public int CostPoints { get; set; }

    public int CostStamps { get; set; }

    public RewardStatus Status { get; set; } = RewardStatus.Draft;

    /// <summary>Null means unlimited.</summary>
    public int? InventoryCount { get; set; }

    public int? PerCustomerLimit { get; set; }

    public string? ImageUrl { get; set; }

    public DateTimeOffset? ValidFrom { get; set; }

    public DateTimeOffset? ValidUntil { get; set; }
}

public class RewardRedemption : TenantEntity
{
    public Guid RewardId { get; set; }

    public Reward? Reward { get; set; }

    public Guid CustomerId { get; set; }

    public Customer? Customer { get; set; }

    public Guid CustomerCardId { get; set; }

    public CustomerCard? CustomerCard { get; set; }

    public Guid? BranchId { get; set; }

    public Guid? EmployeeId { get; set; }

    public int CostPoints { get; set; }

    public int CostStamps { get; set; }

    public RewardRedemptionStatus Status { get; set; } = RewardRedemptionStatus.Pending;

    /// <summary>Short code the customer shows to collect a pending reward.</summary>
    public string Code { get; set; } = string.Empty;

    public DateTimeOffset RedeemedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset? FulfilledAt { get; set; }

    /// <summary>The ledger entry that debited the balance.</summary>
    public Guid? LoyaltyTransactionId { get; set; }
}

/// <summary>
/// Append-only. Every balance change is one row here; nothing is ever updated or deleted.
/// A correction is a new <see cref="LoyaltyTransactionType.Reversal"/> row pointing back.
/// </summary>
public class LoyaltyTransaction : TenantEntity
{
    public Guid CustomerCardId { get; set; }

    public CustomerCard? CustomerCard { get; set; }

    public Guid CustomerId { get; set; }

    public Guid LoyaltyProgramId { get; set; }

    public Guid? BranchId { get; set; }

    public Guid? EmployeeId { get; set; }

    public LoyaltyTransactionType Type { get; set; }

    public int PointsDelta { get; set; }

    public int StampsDelta { get; set; }

    public int VisitsDelta { get; set; }

    public int PointsBalanceAfter { get; set; }

    public int StampsBalanceAfter { get; set; }

    public int VisitsCountAfter { get; set; }

    /// <summary>Free-text business reference: order id, receipt number, reason.</summary>
    public string? Reference { get; set; }

    /// <summary>Set on mutations that came through an idempotent endpoint.</summary>
    public string? IdempotencyKey { get; set; }

    public Guid? ReversalOfTransactionId { get; set; }

    /// <summary>When the points from this entry lapse. Null means they never do.</summary>
    public DateTimeOffset? ExpiresAt { get; set; }

    public string? Note { get; set; }

    public DateTimeOffset OccurredAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// The current balance for a card. It is a cache of the ledger, rebuilt from it, never edited
/// directly outside a ledger write. <see cref="Version"/> is the optimistic concurrency token.
/// </summary>
public class LoyaltyLedger : TenantEntity
{
    public Guid CustomerCardId { get; set; }

    public CustomerCard? CustomerCard { get; set; }

    public int PointsBalance { get; set; }

    public int StampsBalance { get; set; }

    public int VisitsCount { get; set; }

    public int LifetimePoints { get; set; }

    public int LifetimeStamps { get; set; }

    public int LifetimeVisits { get; set; }

    public DateTimeOffset? LastTransactionAt { get; set; }

    public long Version { get; set; }
}

/// <summary>
/// A consumed QR nonce. The unique (TenantId, Nonce) constraint is what makes a replay fail.
/// </summary>
public class QrTokenUsage : TenantEntity
{
    public string Nonce { get; set; } = string.Empty;

    public string CardNumber { get; set; } = string.Empty;

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset ConsumedAt { get; set; } = DateTimeOffset.UtcNow;

    public Guid? ConsumedByEmployeeId { get; set; }
}
