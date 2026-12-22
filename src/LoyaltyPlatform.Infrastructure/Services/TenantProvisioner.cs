using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using LoyaltyPlatform.Domain.Entities;
using LoyaltyPlatform.Domain.Enums;
using LoyaltyPlatform.Infrastructure.Persistence;
using LoyaltyPlatform.Infrastructure.Security;

namespace LoyaltyPlatform.Infrastructure.Services;

/// <summary>
/// Creates a new tenant with everything it needs to be usable on day one: settings, a trial
/// subscription, the three system roles with their permissions, a first branch and a default
/// loyalty program.
/// </summary>
public sealed class TenantProvisioner
{
    private readonly AppDbContext _db;
    private readonly RoleManager<Role> _roleManager;

    public TenantProvisioner(AppDbContext db, RoleManager<Role> roleManager)
    {
        _db = db;
        _roleManager = roleManager;
    }

    public async Task SeedPermissionsAsync(CancellationToken cancellationToken)
    {
        var existing = await _db.Permissions.IgnoreQueryFilters().Select(p => p.Code).ToListAsync(cancellationToken);

        foreach (var (code, module, description) in PermissionCatalog.All)
        {
            if (existing.Contains(code))
                continue;

            _db.Permissions.Add(new Permission { Code = code, Module = module, Description = description });
        }

        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<Dictionary<string, Role>> EnsureSystemRolesAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        var definitions = new (string Name, string[] Permissions)[]
        {
            (PermissionCatalog.OwnerRole, PermissionCatalog.OwnerPermissions),
            (PermissionCatalog.ManagerRole, PermissionCatalog.ManagerPermissions),
            (PermissionCatalog.StaffRole, PermissionCatalog.StaffPermissions)
        };

        var permissions = await _db.Permissions.IgnoreQueryFilters()
            .ToDictionaryAsync(p => p.Code, p => p.Id, cancellationToken);

        var result = new Dictionary<string, Role>(StringComparer.OrdinalIgnoreCase);

        foreach (var (name, codes) in definitions)
        {
            var role = await _roleManager.FindByNameAsync(name);
            if (role is null || role.TenantId != tenantId)
            {
                role = new Role
                {
                    Id = Guid.NewGuid(),
                    Name = name,
                    TenantId = tenantId,
                    IsSystemRole = true,
                    Description = $"{name} system role"
                };

                var created = await _roleManager.CreateAsync(role);
                if (!created.Succeeded)
                    throw new InvalidOperationException(
                        $"Could not create role '{name}': {string.Join("; ", created.Errors.Select(e => e.Description))}");
            }

            var current = await _db.RolePermissions.IgnoreQueryFilters()
                .Where(rp => rp.RoleId == role.Id)
                .Select(rp => rp.PermissionId)
                .ToListAsync(cancellationToken);

            foreach (var code in codes)
            {
                if (!permissions.TryGetValue(code, out var permissionId) || current.Contains(permissionId))
                    continue;

                _db.RolePermissions.Add(new RolePermission
                {
                    TenantId = tenantId,
                    RoleId = role.Id,
                    PermissionId = permissionId
                });
            }

            result[name] = role;
        }

        await _db.SaveChangesAsync(cancellationToken);
        return result;
    }

    public async Task ProvisionAsync(Tenant tenant, string brandName, string language, CancellationToken cancellationToken)
    {
        _db.TenantSettings.Add(new TenantSettings
        {
            TenantId = tenant.Id,
            BrandName = brandName,
            BrandColorHex = "#111827",
            AccentColorHex = "#F59E0B",
            SupportEmail = tenant.ContactEmail
        });

        _db.Subscriptions.Add(new Subscription
        {
            TenantId = tenant.Id,
            PlanCode = "starter",
            Status = SubscriptionStatus.Trialing,
            TrialEndsAt = DateTimeOffset.UtcNow.AddDays(14)
        });

        var branch = new Branch
        {
            TenantId = tenant.Id,
            Name = "Main branch",
            Code = "MAIN",
            City = "Al Mansurah",
            Country = "EG"
        };

        _db.Branches.Add(branch);

        var program = new LoyaltyProgram
        {
            TenantId = tenant.Id,
            Name = "Loyalty card",
            Description = "Collect stamps and get a free reward.",
            Type = LoyaltyProgramType.Stamp,
            Status = LoyaltyProgramStatus.Active,
            IsDefault = true,
            StampGoal = 10
        };

        _db.LoyaltyPrograms.Add(program);

        _db.LoyaltyRules.Add(new LoyaltyRule
        {
            TenantId = tenant.Id,
            LoyaltyProgramId = program.Id,
            Code = "default-earn",
            Name = "One stamp per visit",
            Kind = LoyaltyRuleKind.EarnPerScan,
            StampsPerScan = 1,
            VisitsPerScan = 1,
            IsActive = true
        });

        await _db.SaveChangesAsync(cancellationToken);
    }
}
