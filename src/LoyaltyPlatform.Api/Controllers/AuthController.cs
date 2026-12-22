using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using LoyaltyPlatform.Application.Abstractions;
using LoyaltyPlatform.Application.Dtos;
using LoyaltyPlatform.Domain.Common;
using LoyaltyPlatform.Domain.Entities;
using LoyaltyPlatform.Domain.Enums;
using LoyaltyPlatform.Infrastructure.Persistence;
using LoyaltyPlatform.Infrastructure.Security;
using LoyaltyPlatform.Infrastructure.Services;

namespace LoyaltyPlatform.Api.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly UserManager<User> _users;
    private readonly ITokenService _tokens;
    private readonly ITenantContext _tenant;
    private readonly IClock _clock;
    private readonly TenantProvisioner _provisioner;
    private readonly ICurrentUser _currentUser;

    public AuthController(
        AppDbContext db,
        UserManager<User> users,
        ITokenService tokens,
        ITenantContext tenant,
        IClock clock,
        TenantProvisioner provisioner,
        ICurrentUser currentUser)
    {
        _db = db;
        _users = users;
        _tokens = tokens;
        _tenant = tenant;
        _clock = clock;
        _provisioner = provisioner;
        _currentUser = currentUser;
    }

    /// <summary>Creates a business, its owner and a working default loyalty program in one call.</summary>
    [HttpPost("register-tenant")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthResponse>> RegisterTenant(RegisterTenantRequest request, CancellationToken cancellationToken)
    {
        var slug = request.Slug.Trim().ToLowerInvariant();

        if (await _db.Tenants.AnyAsync(t => t.Slug == slug, cancellationToken))
            throw DomainException.Conflict("slug_taken", "That business URL is already taken.");

        var email = request.Email.Trim().ToLowerInvariant();
        if (await _db.Users.IgnoreQueryFilters().AnyAsync(u => u.NormalizedEmail == email.ToUpperInvariant(), cancellationToken))
            throw DomainException.Conflict("email_taken", "An account with that email already exists.");

        var now = _clock.UtcNow;

        var tenant = new Tenant
        {
            Name = request.BusinessName.Trim(),
            Slug = slug,
            ContactEmail = email,
            ContactPhone = request.Phone,
            TimeZone = request.TimeZone,
            DefaultLanguage = request.Language,
            Status = TenantStatus.Active
        };

        _db.Tenants.Add(tenant);
        await _db.SaveChangesAsync(cancellationToken);

        // Resolve the tenant before provisioning: role and settings queries are tenant filtered.
        _tenant.Resolve(tenant.Id, tenant.Slug);

        await _provisioner.SeedPermissionsAsync(cancellationToken);
        var roles = await _provisioner.EnsureSystemRolesAsync(tenant.Id, cancellationToken);
        await _provisioner.ProvisionAsync(tenant, request.BusinessName.Trim(), request.Language, cancellationToken);

        var owner = new User
        {
            Id = Guid.NewGuid(),
            TenantId = tenant.Id,
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = request.OwnerFullName.Trim(),
            IsTenantOwner = true,
            Status = UserStatus.Active,
            PreferredLanguage = request.Language,
            CreatedAt = now,
            LastLoginAt = now
        };

        var created = await _users.CreateAsync(owner, request.Password);
        if (!created.Succeeded)
            throw DomainException.Invalid("weak_password", string.Join(" ", created.Errors.Select(e => e.Description)));

        await _users.AddToRoleAsync(owner, PermissionCatalog.OwnerRole);

        return Ok(await BuildAuthResponseAsync(owner, roles.Keys, PermissionCatalog.OwnerPermissions, null, null, cancellationToken));
    }

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        var email = request.Email.Trim().ToLowerInvariant();

        var user = await _db.Users
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.NormalizedEmail == email.ToUpperInvariant(), cancellationToken);

        if (user is null || !await _users.CheckPasswordAsync(user, request.Password))
            throw new DomainException("invalid_credentials", "Email or password is incorrect.");

        if (user.Status is UserStatus.Disabled or UserStatus.Suspended)
            throw DomainException.Forbidden("This account is not active.");

        _tenant.Resolve(user.TenantId, null);

        user.LastLoginAt = _clock.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);

        var roleIds = await _db.UserRoles.Where(ur => ur.UserId == user.Id).Select(ur => ur.RoleId).ToListAsync(cancellationToken);
        var roleNames = await _db.Roles.Where(r => roleIds.Contains(r.Id)).Select(r => r.Name!).ToListAsync(cancellationToken);
        var permissions = await (
            from rp in _db.RolePermissions
            join p in _db.Permissions on rp.PermissionId equals p.Id
            where roleIds.Contains(rp.RoleId)
            select p.Code).Distinct().ToListAsync(cancellationToken);

        var employee = await _db.Employees.FirstOrDefaultAsync(e => e.UserId == user.Id, cancellationToken);

        return Ok(await BuildAuthResponseAsync(user, roleNames, permissions, employee?.Id, employee?.BranchId, cancellationToken));
    }

    /// <summary>
    /// Lets a signed-in user replace their own password. The old password must be presented, so a
    /// stolen access token alone cannot lock the owner out, and every refresh token issued under the
    /// old password is revoked.
    /// </summary>
    [HttpPost("change-password")]
    [Authorize]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId;
        var user = userId is null ? null : await _users.FindByIdAsync(userId.Value.ToString());
        if (user is null)
            throw DomainException.Forbidden("You are not signed in.");

        var changed = await _users.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!changed.Succeeded)
            throw DomainException.Invalid("weak_password", string.Join(" ", changed.Errors.Select(e => e.Description)));

        var live = await _db.RefreshTokens
            .Where(t => t.UserId == user.Id && t.RevokedAt == null)
            .ToListAsync(cancellationToken);

        foreach (var token in live)
        {
            token.RevokedAt = _clock.UtcNow;
            token.RevokedReason = "password_changed";
        }

        await _db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthResponse>> Refresh(RefreshRequest request, CancellationToken cancellationToken)
    {
        var hash = _tokens.HashRefreshToken(request.RefreshToken);

        var stored = await _db.RefreshTokens
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(t => t.TokenHash == hash, cancellationToken);

        if (stored is null || !stored.IsActive(_clock.UtcNow))
            throw new DomainException("invalid_refresh_token", "This session has expired. Sign in again.");

        _tenant.Resolve(stored.TenantId, null);

        var user = await _db.Users.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.Id == stored.UserId, cancellationToken)
            ?? throw new DomainException("invalid_refresh_token", "This session has expired. Sign in again.");

        // Rotation: the presented token is retired and replaced, so a stolen token is usable once
        // at most and the reuse is visible in the record.
        var (newToken, newHash) = _tokens.CreateRefreshToken();
        stored.RevokedAt = _clock.UtcNow;
        stored.ReplacedByTokenHash = newHash;
        stored.RevokedReason = "rotated";

        _db.RefreshTokens.Add(new RefreshToken
        {
            TenantId = stored.TenantId,
            UserId = user.Id,
            TokenHash = newHash,
            ExpiresAt = _clock.UtcNow.AddDays(30),
            CreatedByIp = HttpContext.Connection.RemoteIpAddress?.ToString()
        });

        await _db.SaveChangesAsync(cancellationToken);

        var roleIds = await _db.UserRoles.Where(ur => ur.UserId == user.Id).Select(ur => ur.RoleId).ToListAsync(cancellationToken);
        var roleNames = await _db.Roles.Where(r => roleIds.Contains(r.Id)).Select(r => r.Name!).ToListAsync(cancellationToken);
        var permissions = await (
            from rp in _db.RolePermissions
            join p in _db.Permissions on rp.PermissionId equals p.Id
            where roleIds.Contains(rp.RoleId)
            select p.Code).Distinct().ToListAsync(cancellationToken);

        var employee = await _db.Employees.FirstOrDefaultAsync(e => e.UserId == user.Id, cancellationToken);

        var response = await BuildAuthResponseAsync(user, roleNames, permissions, employee?.Id, employee?.BranchId, cancellationToken);
        return Ok(response with { RefreshToken = newToken });
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout(LogoutRequest request, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            var hash = _tokens.HashRefreshToken(request.RefreshToken);
            var stored = await _db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, cancellationToken);
            if (stored is not null && stored.RevokedAt is null)
            {
                stored.RevokedAt = _clock.UtcNow;
                stored.RevokedReason = "logout";
                await _db.SaveChangesAsync(cancellationToken);
            }
        }

        return NoContent();
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<AuthUserDto>> Me(CancellationToken cancellationToken)
    {
        var userId = User.FindFirst("sub")?.Value;
        if (!Guid.TryParse(userId, out var id))
            throw DomainException.Forbidden("Not authenticated.");

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == id, cancellationToken)
            ?? throw DomainException.NotFound("User");

        var roleIds = await _db.UserRoles.Where(ur => ur.UserId == user.Id).Select(ur => ur.RoleId).ToListAsync(cancellationToken);
        var roleNames = await _db.Roles.Where(r => roleIds.Contains(r.Id)).Select(r => r.Name!).ToArrayAsync(cancellationToken);
        var permissions = await (
            from rp in _db.RolePermissions
            join p in _db.Permissions on rp.PermissionId equals p.Id
            where roleIds.Contains(rp.RoleId)
            select p.Code).Distinct().ToArrayAsync(cancellationToken);

        var employee = await _db.Employees.FirstOrDefaultAsync(e => e.UserId == user.Id, cancellationToken);

        return Ok(new AuthUserDto(user.Id, user.Email ?? string.Empty, user.FullName, user.IsTenantOwner,
            roleNames, permissions, employee?.Id, employee?.BranchId));
    }

    private async Task<AuthResponse> BuildAuthResponseAsync(
        User user,
        IEnumerable<string> roles,
        IEnumerable<string> permissions,
        Guid? employeeId,
        Guid? branchId,
        CancellationToken cancellationToken)
    {
        var roleList = roles.Where(r => !string.IsNullOrWhiteSpace(r)).Distinct().ToArray();
        var permissionList = permissions.Distinct().ToArray();

        var access = _tokens.CreateAccessToken(user, roleList, permissionList, employeeId, branchId);
        var (refreshToken, refreshHash) = _tokens.CreateRefreshToken();

        _db.RefreshTokens.Add(new RefreshToken
        {
            TenantId = user.TenantId,
            UserId = user.Id,
            TokenHash = refreshHash,
            ExpiresAt = _clock.UtcNow.AddDays(30),
            CreatedByIp = HttpContext.Connection.RemoteIpAddress?.ToString(),
            CreatedByUserAgent = Request.Headers.UserAgent.ToString()
        });

        await _db.SaveChangesAsync(cancellationToken);

        var tenant = await _db.Tenants.FirstAsync(t => t.Id == user.TenantId, cancellationToken);

        return new AuthResponse(
            access.Value,
            (int)Math.Max(0, (access.ExpiresAt - _clock.UtcNow).TotalSeconds),
            refreshToken,
            new AuthUserDto(user.Id, user.Email ?? string.Empty, user.FullName, user.IsTenantOwner, roleList, permissionList, employeeId, branchId),
            new AuthTenantDto(tenant.Id, tenant.Name, tenant.Slug, tenant.DefaultLanguage, tenant.TimeZone));
    }
}
