using Microsoft.AspNetCore.Identity;
using LoyaltyPlatform.Domain.Common;
using LoyaltyPlatform.Domain.Enums;

namespace LoyaltyPlatform.Domain.Entities;

/// <summary>
/// A platform user. Users are tenant-owned; email is globally unique so sign-in can find the
/// tenant from the user record instead of trusting anything the client sends.
/// </summary>
public class User : IdentityUser<Guid>, ITenantOwned
{
    public Guid TenantId { get; set; }

    public string FullName { get; set; } = string.Empty;

    public bool IsTenantOwner { get; set; }

    public UserStatus Status { get; set; } = UserStatus.Active;

    public string PreferredLanguage { get; set; } = "ar";

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset? UpdatedAt { get; set; }

    public DateTimeOffset? LastLoginAt { get; set; }
}

public class Role : IdentityRole<Guid>, ITenantOwned
{
    public Guid TenantId { get; set; }

    public string? Description { get; set; }

    /// <summary>System roles cannot be deleted by a tenant.</summary>
    public bool IsSystemRole { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<RolePermission> Permissions { get; set; } = new List<RolePermission>();
}

/// <summary>A named capability, e.g. "scanner.scan" or "customers.read".</summary>
public class Permission : BaseEntity
{
    public string Code { get; set; } = string.Empty;

    public string Module { get; set; } = string.Empty;

    public string? Description { get; set; }
}

public class RolePermission : TenantEntity
{
    public Guid RoleId { get; set; }

    public Role? Role { get; set; }

    public Guid PermissionId { get; set; }

    public Permission? Permission { get; set; }
}

/// <summary>A refresh token. Only the SHA-256 hash is stored; rotation links old to new.</summary>
public class RefreshToken : TenantEntity
{
    public Guid UserId { get; set; }

    public string TokenHash { get; set; } = string.Empty;

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    public string? ReplacedByTokenHash { get; set; }

    public string? RevokedReason { get; set; }

    public string? CreatedByIp { get; set; }

    public string? CreatedByUserAgent { get; set; }

    public bool IsActive(DateTimeOffset now) => RevokedAt is null && ExpiresAt > now;
}
