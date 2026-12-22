using System.Linq.Expressions;
using System.Reflection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using LoyaltyPlatform.Application.Abstractions;
using LoyaltyPlatform.Domain.Common;
using LoyaltyPlatform.Domain.Entities;

namespace LoyaltyPlatform.Infrastructure.Persistence;

/// <summary>
/// One context for the whole platform. Two things are enforced here rather than in controllers:
///
/// 1. Tenant isolation. Every entity implementing <see cref="ITenantOwned"/> gets a global query
///    filter on <see cref="CurrentTenantId"/>. When no tenant is resolved the value is
///    <see cref="Guid.Empty"/>, which matches no row, so a request that loses its tenant sees
///    nothing instead of everything.
/// 2. Append-only ledger. <see cref="LoyaltyTransaction"/> rows can only be added; any attempt to
///    update or delete one throws before it reaches the database.
/// </summary>
public class AppDbContext : IdentityDbContext<User, Role, Guid>
{
    private readonly ITenantContext? _tenantContext;
    private readonly IClock? _clock;

    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    public AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenantContext, IClock clock)
        : base(options)
    {
        _tenantContext = tenantContext;
        _clock = clock;
    }

    /// <summary>
    /// The tenant every filtered query is scoped to. Guid.Empty means "no tenant", which yields no
    /// rows. It is read from <see cref="ITenantContext"/>, which is populated from the JWT only.
    /// </summary>
    public Guid CurrentTenantId => _tenantContext?.TenantId ?? Guid.Empty;

    public DbSet<Tenant> Tenants => Set<Tenant>();

    public DbSet<TenantSettings> TenantSettings => Set<TenantSettings>();

    public DbSet<Subscription> Subscriptions => Set<Subscription>();

    public DbSet<Permission> Permissions => Set<Permission>();

    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<Branch> Branches => Set<Branch>();

    public DbSet<Employee> Employees => Set<Employee>();

    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<CustomerCard> CustomerCards => Set<CustomerCard>();

    public DbSet<LoyaltyProgram> LoyaltyPrograms => Set<LoyaltyProgram>();

    public DbSet<LoyaltyRule> LoyaltyRules => Set<LoyaltyRule>();

    public DbSet<Reward> Rewards => Set<Reward>();

    public DbSet<RewardRedemption> RewardRedemptions => Set<RewardRedemption>();

    public DbSet<LoyaltyTransaction> LoyaltyTransactions => Set<LoyaltyTransaction>();

    public DbSet<LoyaltyLedger> LoyaltyLedgers => Set<LoyaltyLedger>();

    public DbSet<QrTokenUsage> QrTokenUsages => Set<QrTokenUsage>();

    public DbSet<WalletIssuer> WalletIssuers => Set<WalletIssuer>();

    public DbSet<WalletPass> WalletPasses => Set<WalletPass>();

    public DbSet<GoogleWalletClass> GoogleWalletClasses => Set<GoogleWalletClass>();

    public DbSet<GoogleWalletObject> GoogleWalletObjects => Set<GoogleWalletObject>();

    public DbSet<ApplePass> ApplePasses => Set<ApplePass>();

    public DbSet<ApplePassDevice> ApplePassDevices => Set<ApplePassDevice>();

    public DbSet<ApplePassRegistration> ApplePassRegistrations => Set<ApplePassRegistration>();

    public DbSet<WalletSyncJob> WalletSyncJobs => Set<WalletSyncJob>();

    public DbSet<Campaign> Campaigns => Set<Campaign>();

    public DbSet<Notification> Notifications => Set<Notification>();

    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    public DbSet<WebhookEvent> WebhookEvents => Set<WebhookEvent>();

    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // Identity's default table names, shortened and snake_cased to match the rest of the schema.
        builder.Entity<User>().ToTable("users");
        builder.Entity<Role>().ToTable("roles");
        builder.Entity<IdentityUserRole<Guid>>().ToTable("user_roles");
        builder.Entity<IdentityUserClaim<Guid>>().ToTable("user_claims");
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("user_logins");
        builder.Entity<IdentityUserToken<Guid>>().ToTable("user_tokens");
        builder.Entity<IdentityRoleClaim<Guid>>().ToTable("role_claims");

        builder.Entity<User>(e =>
        {
            e.Property(x => x.FullName).HasMaxLength(120).IsRequired();
            e.Property(x => x.PreferredLanguage).HasMaxLength(8).IsRequired();
            e.HasIndex(x => x.NormalizedEmail).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.Status });
            e.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Role>(e =>
        {
            e.Property(x => x.Description).HasMaxLength(256);

            // Identity ships a global unique index on NormalizedName. Every tenant needs its own
            // "Owner" and "Staff", so that index has to be relaxed and replaced with a per-tenant one.
            e.HasIndex(x => x.NormalizedName).IsUnique(false);
            e.HasIndex(x => new { x.TenantId, x.NormalizedName }).IsUnique();
        });

        builder.Entity<Permission>(e =>
        {
            e.Property(x => x.Code).HasMaxLength(120).IsRequired();
            e.Property(x => x.Module).HasMaxLength(60).IsRequired();
            e.Property(x => x.Description).HasMaxLength(256);
            e.HasIndex(x => x.Code).IsUnique();
        });

        builder.Entity<RolePermission>(e =>
        {
            e.HasIndex(x => new { x.RoleId, x.PermissionId }).IsUnique();
            e.HasOne(x => x.Role).WithMany(r => r.Permissions).HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Permission).WithMany().HasForeignKey(x => x.PermissionId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Tenant>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.Property(x => x.Slug).HasMaxLength(60).IsRequired();
            e.Property(x => x.ContactEmail).HasMaxLength(256).IsRequired();
            e.Property(x => x.ContactPhone).HasMaxLength(32);
            e.Property(x => x.TimeZone).HasMaxLength(64).IsRequired();
            e.Property(x => x.DefaultLanguage).HasMaxLength(8).IsRequired();
            e.HasIndex(x => x.Slug).IsUnique();
        });

        builder.Entity<TenantSettings>(e =>
        {
            e.Property(x => x.BrandName).HasMaxLength(120).IsRequired();
            e.Property(x => x.BrandColorHex).HasMaxLength(9).IsRequired();
            e.Property(x => x.AccentColorHex).HasMaxLength(9).IsRequired();
            e.HasIndex(x => x.TenantId).IsUnique();
            e.HasOne<Tenant>().WithOne(t => t.Settings).HasForeignKey<TenantSettings>(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Subscription>(e =>
        {
            e.Property(x => x.PlanCode).HasMaxLength(40).IsRequired();
            e.Property(x => x.PriceAmount).HasPrecision(18, 2);
            e.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            e.HasIndex(x => x.TenantId);
        });

        builder.Entity<RefreshToken>(e =>
        {
            e.Property(x => x.TokenHash).HasMaxLength(88).IsRequired();
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasIndex(x => new { x.UserId, x.ExpiresAt });
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Branch>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.Property(x => x.Code).HasMaxLength(20).IsRequired();
            e.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.IsActive });
        });

        builder.Entity<Employee>(e =>
        {
            e.Property(x => x.JobTitle).HasMaxLength(80).IsRequired();
            e.Property(x => x.EmployeeCode).HasMaxLength(20).IsRequired();
            e.HasIndex(x => new { x.TenantId, x.EmployeeCode }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.UserId }).IsUnique();
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<Customer>(e =>
        {
            e.Property(x => x.FullName).HasMaxLength(120).IsRequired();
            e.Property(x => x.Phone).HasMaxLength(20).IsRequired();
            e.Property(x => x.Email).HasMaxLength(256);
            e.HasIndex(x => new { x.TenantId, x.Phone }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.FullName });
        });

        builder.Entity<CustomerCard>(e =>
        {
            e.Property(x => x.CardNumber).HasMaxLength(32).IsRequired();
            e.HasIndex(x => new { x.TenantId, x.CardNumber }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.CustomerId, x.LoyaltyProgramId }).IsUnique();
            e.HasOne(x => x.Customer).WithMany(c => c.Cards).HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.LoyaltyProgram).WithMany().HasForeignKey(x => x.LoyaltyProgramId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<LoyaltyProgram>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.Property(x => x.BrandColorHex).HasMaxLength(9).IsRequired();
            e.HasIndex(x => new { x.TenantId, x.Name }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.Status });
        });

        builder.Entity<LoyaltyRule>(e =>
        {
            e.Property(x => x.Code).HasMaxLength(60).IsRequired();
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.Property(x => x.PointsPerCurrencyUnit).HasPrecision(18, 4);
            e.Property(x => x.MinSpend).HasPrecision(18, 2);
            e.HasIndex(x => new { x.TenantId, x.LoyaltyProgramId, x.Code }).IsUnique();
            e.HasOne(x => x.LoyaltyProgram).WithMany(p => p.Rules).HasForeignKey(x => x.LoyaltyProgramId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Reward>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.HasIndex(x => new { x.TenantId, x.LoyaltyProgramId, x.Status });
            e.HasOne(x => x.LoyaltyProgram).WithMany(p => p.Rewards).HasForeignKey(x => x.LoyaltyProgramId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<RewardRedemption>(e =>
        {
            e.Property(x => x.Code).HasMaxLength(24).IsRequired();
            e.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.CustomerId, x.RewardId });
            e.HasOne(x => x.Reward).WithMany().HasForeignKey(x => x.RewardId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.CustomerCard).WithMany().HasForeignKey(x => x.CustomerCardId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<LoyaltyTransaction>(e =>
        {
            e.Property(x => x.Reference).HasMaxLength(120);
            e.Property(x => x.IdempotencyKey).HasMaxLength(120);
            e.Property(x => x.Note).HasMaxLength(512);
            // One ledger entry per idempotency key per tenant. This is what makes a retried
            // stamp idempotent even under a race: the second insert fails and is replayed.
            e.HasIndex(x => new { x.TenantId, x.IdempotencyKey }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.CustomerCardId, x.OccurredAt });
            e.HasIndex(x => new { x.TenantId, x.CustomerCardId, x.Type });
            e.HasIndex(x => new { x.TenantId, x.ExpiresAt });
            e.HasOne(x => x.CustomerCard).WithMany().HasForeignKey(x => x.CustomerCardId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<LoyaltyLedger>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.CustomerCardId }).IsUnique();
            // Optimistic concurrency: two scanners hitting one card cannot both write balance 5.
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasOne(x => x.CustomerCard).WithOne(c => c.Ledger).HasForeignKey<LoyaltyLedger>(x => x.CustomerCardId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<QrTokenUsage>(e =>
        {
            e.Property(x => x.Nonce).HasMaxLength(64).IsRequired();
            e.Property(x => x.CardNumber).HasMaxLength(32).IsRequired();
            // The unique nonce is the replay guard: a second scan of the same token cannot insert.
            e.HasIndex(x => new { x.TenantId, x.Nonce }).IsUnique();
        });

        builder.Entity<WalletIssuer>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.Platform }).IsUnique();
        });

        builder.Entity<WalletPass>(e =>
        {
            e.Property(x => x.ExternalId).HasMaxLength(256).IsRequired();
            e.HasIndex(x => new { x.TenantId, x.CustomerCardId, x.Platform }).IsUnique();
        });

        builder.Entity<GoogleWalletClass>(e =>
        {
            e.Property(x => x.ClassId).HasMaxLength(256).IsRequired();
            e.HasIndex(x => new { x.TenantId, x.ClassId }).IsUnique();
        });

        builder.Entity<GoogleWalletObject>(e =>
        {
            e.Property(x => x.ObjectId).HasMaxLength(256).IsRequired();
            e.HasIndex(x => new { x.TenantId, x.ObjectId }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.CustomerCardId }).IsUnique();
        });

        builder.Entity<ApplePass>(e =>
        {
            e.Property(x => x.SerialNumber).HasMaxLength(64).IsRequired();
            e.Property(x => x.PassTypeIdentifier).HasMaxLength(160).IsRequired();
            e.Property(x => x.AuthenticationTokenHash).HasMaxLength(88).IsRequired();
            e.HasIndex(x => new { x.TenantId, x.SerialNumber }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.CustomerCardId }).IsUnique();
        });

        builder.Entity<ApplePassDevice>(e =>
        {
            e.Property(x => x.DeviceLibraryIdentifier).HasMaxLength(128).IsRequired();
            e.Property(x => x.PushToken).HasMaxLength(128).IsRequired();
            e.HasIndex(x => new { x.TenantId, x.DeviceLibraryIdentifier }).IsUnique();
        });

        builder.Entity<ApplePassRegistration>(e =>
        {
            e.HasIndex(x => new { x.ApplePassId, x.ApplePassDeviceId }).IsUnique();
        });

        builder.Entity<WalletSyncJob>(e =>
        {
            e.HasIndex(x => new { x.Status, x.NextAttemptAt });
            e.HasIndex(x => new { x.TenantId, x.CustomerCardId, x.Platform, x.Status });
        });

        builder.Entity<Campaign>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.HasIndex(x => new { x.TenantId, x.Status });
        });

        builder.Entity<Notification>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(160).IsRequired();
            e.HasIndex(x => new { x.TenantId, x.CustomerId, x.Status });
        });

        builder.Entity<AuditLog>(e =>
        {
            e.Property(x => x.Action).HasMaxLength(120).IsRequired();
            e.Property(x => x.EntityType).HasMaxLength(120).IsRequired();
            e.HasIndex(x => new { x.TenantId, x.OccurredAt });
        });

        builder.Entity<WebhookEvent>(e =>
        {
            e.Property(x => x.Provider).HasMaxLength(60).IsRequired();
            e.Property(x => x.EventType).HasMaxLength(120).IsRequired();
            e.Property(x => x.ExternalId).HasMaxLength(200).IsRequired();
            e.HasIndex(x => new { x.TenantId, x.Provider, x.ExternalId }).IsUnique();
        });

        builder.Entity<IdempotencyRecord>(e =>
        {
            e.Property(x => x.Key).HasMaxLength(120).IsRequired();
            e.Property(x => x.RequestHash).HasMaxLength(64).IsRequired();
            e.Property(x => x.Endpoint).HasMaxLength(160).IsRequired();
            e.HasIndex(x => new { x.TenantId, x.Key }).IsUnique();
        });

        ApplyTenantFilters(builder);
        ApplySqliteConversions(builder);
    }

    /// <summary>
    /// SQLite has no native DateTimeOffset and cannot sort or compare it, which would break every
    /// "newest first" query. The binary converter stores it as a sortable integer. This only runs
    /// for the SQLite provider used by the test suite; PostgreSQL keeps real timestamptz columns.
    /// </summary>
    private void ApplySqliteConversions(ModelBuilder builder)
    {
        if (!Database.IsSqlite())
            return;

        var converter = new Microsoft.EntityFrameworkCore.Storage.ValueConversion.DateTimeOffsetToBinaryConverter();

        foreach (var entityType in builder.Model.GetEntityTypes())
        {
            foreach (var property in entityType.GetProperties())
            {
                if (property.ClrType == typeof(DateTimeOffset) || property.ClrType == typeof(DateTimeOffset?))
                    property.SetValueConverter(converter);
            }
        }
    }

    /// <summary>
    /// Adds <c>e.TenantId == CurrentTenantId</c> to every tenant-owned entity. The filter reads the
    /// context instance, so EF re-evaluates it per query rather than baking one tenant into the
    /// cached model.
    /// </summary>
    private void ApplyTenantFilters(ModelBuilder builder)
    {
        foreach (var entityType in builder.Model.GetEntityTypes())
        {
            if (entityType.IsOwned())
                continue;

            if (!typeof(ITenantOwned).IsAssignableFrom(entityType.ClrType))
                continue;

            if (entityType.GetQueryFilter() is not null)
                continue;

            var parameter = Expression.Parameter(entityType.ClrType, "e");
            var tenantProperty = Expression.Property(parameter, nameof(ITenantOwned.TenantId));
            var currentTenant = Expression.Property(Expression.Constant(this), nameof(CurrentTenantId));
            var body = Expression.Equal(tenantProperty, currentTenant);

            builder.Entity(entityType.ClrType).HasQueryFilter(Expression.Lambda(body, parameter));
        }
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        GuardAppendOnly();
        StampTimestamps();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        GuardAppendOnly();
        StampTimestamps();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>Ledger rows are append-only. Editing or deleting one is a bug, not a workflow.</summary>
    private void GuardAppendOnly()
    {
        foreach (var entry in ChangeTracker.Entries<LoyaltyTransaction>())
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted)
                throw new InvalidOperationException(
                    "LoyaltyTransaction is append-only. Write a reversing entry instead of editing or deleting one.");
        }
    }

    private void StampTimestamps()
    {
        var now = _clock?.UtcNow ?? DateTimeOffset.UtcNow;

        foreach (var entry in ChangeTracker.Entries<BaseEntity>())
        {
            if (entry.State == EntityState.Added)
            {
                if (entry.Entity.CreatedAt == default)
                    entry.Entity.CreatedAt = now;
                if (entry.Entity.Id == Guid.Empty)
                    entry.Entity.Id = Guid.NewGuid();
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAt = now;
            }
        }

        foreach (var entry in ChangeTracker.Entries<User>())
        {
            if (entry.State == EntityState.Added && entry.Entity.CreatedAt == default)
                entry.Entity.CreatedAt = now;
        }
    }
}
