namespace LoyaltyPlatform.Domain.Common;

/// <summary>Base for every persisted entity.</summary>
public abstract class BaseEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset? UpdatedAt { get; set; }
}

/// <summary>
/// Marker for entities that belong to exactly one tenant. The DbContext applies a global
/// query filter on every implementation, so a tenant can never read another tenant's rows.
/// </summary>
public interface ITenantOwned
{
    Guid TenantId { get; set; }
}

/// <summary>Base for tenant-owned entities.</summary>
public abstract class TenantEntity : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; set; }
}
