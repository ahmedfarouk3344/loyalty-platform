namespace LoyaltyPlatform.Application.Abstractions;

/// <summary>
/// The tenant of the current request. It is resolved from the authenticated principal only.
/// A tenant id supplied by a client in a header, query string or body is never read.
/// </summary>
public interface ITenantContext
{
    /// <summary>Guid.Empty when no tenant has been resolved, which makes every filtered query return nothing.</summary>
    Guid TenantId { get; }

    string? TenantSlug { get; }

    bool IsResolved { get; }

    void Resolve(Guid tenantId, string? slug);

    /// <summary>Used only by trusted background work that runs outside a request.</summary>
    void ResolveForSystem(Guid tenantId);
}

public sealed class TenantContext : ITenantContext
{
    public Guid TenantId { get; private set; } = Guid.Empty;

    public string? TenantSlug { get; private set; }

    public bool IsResolved => TenantId != Guid.Empty;

    public void Resolve(Guid tenantId, string? slug)
    {
        TenantId = tenantId;
        TenantSlug = slug;
    }

    public void ResolveForSystem(Guid tenantId) => TenantId = tenantId;
}
