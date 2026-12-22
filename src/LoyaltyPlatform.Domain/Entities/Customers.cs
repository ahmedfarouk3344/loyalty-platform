using LoyaltyPlatform.Domain.Common;
using LoyaltyPlatform.Domain.Enums;

namespace LoyaltyPlatform.Domain.Entities;

public class Customer : TenantEntity
{
    public string FullName { get; set; } = string.Empty;

    /// <summary>E.164. Unique inside the tenant; this is the manual-entry fallback on the scanner.</summary>
    public string Phone { get; set; } = string.Empty;

    public string? Email { get; set; }

    public DateOnly? DateOfBirth { get; set; }

    public string? Gender { get; set; }

    public string? Notes { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>Set when the customer enrolled themselves through the public page.</summary>
    public bool SelfEnrolled { get; set; }

    public DateTimeOffset? LastVisitAt { get; set; }

    public ICollection<CustomerCard> Cards { get; set; } = new List<CustomerCard>();
}

/// <summary>
/// One customer's membership of one program. <see cref="CardNumber"/> is the only card reference
/// that ever leaves the server, and it is opaque.
/// </summary>
public class CustomerCard : TenantEntity
{
    public Guid CustomerId { get; set; }

    public Customer? Customer { get; set; }

    public Guid LoyaltyProgramId { get; set; }

    public LoyaltyProgram? LoyaltyProgram { get; set; }

    public string CardNumber { get; set; } = string.Empty;

    public CustomerCardStatus Status { get; set; } = CustomerCardStatus.Active;

    public DateTimeOffset IssuedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset? ExpiresAt { get; set; }

    public DateTimeOffset? LastScanAt { get; set; }

    public LoyaltyLedger? Ledger { get; set; }
}
