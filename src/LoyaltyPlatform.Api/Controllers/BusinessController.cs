using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using LoyaltyPlatform.Api.Security;
using LoyaltyPlatform.Application.Abstractions;
using LoyaltyPlatform.Application.Dtos;
using LoyaltyPlatform.Domain.Common;
using LoyaltyPlatform.Domain.Entities;
using LoyaltyPlatform.Infrastructure.Persistence;
using LoyaltyPlatform.Infrastructure.Security;

namespace LoyaltyPlatform.Api.Controllers;

[ApiController]
[Route("api/business")]
[Authorize]
public sealed class BusinessController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IAuditLogger _audit;

    public BusinessController(AppDbContext db, ITenantContext tenant, IAuditLogger audit)
    {
        _db = db;
        _tenant = tenant;
        _audit = audit;
    }

    [HttpGet]
    [Authorize(Policy = PermissionPolicyProvider.Prefix + PermissionCatalog.BusinessRead)]
    public async Task<ActionResult<BusinessDto>> Get(CancellationToken cancellationToken)
    {
        var tenant = await _db.Tenants.FirstOrDefaultAsync(t => t.Id == _tenant.TenantId, cancellationToken)
            ?? throw DomainException.NotFound("Business");

        var settings = await _db.TenantSettings.FirstOrDefaultAsync(cancellationToken);

        return Ok(ToDto(tenant, settings));
    }

    [HttpPut]
    [Authorize(Policy = PermissionPolicyProvider.Prefix + PermissionCatalog.BusinessWrite)]
    public async Task<ActionResult<BusinessDto>> Update(BusinessUpdateRequest request, CancellationToken cancellationToken)
    {
        var tenant = await _db.Tenants.FirstOrDefaultAsync(t => t.Id == _tenant.TenantId, cancellationToken)
            ?? throw DomainException.NotFound("Business");

        tenant.Name = request.Name.Trim();
        tenant.ContactEmail = request.ContactEmail.Trim().ToLowerInvariant();
        tenant.ContactPhone = request.ContactPhone;
        tenant.TimeZone = request.TimeZone;
        tenant.DefaultLanguage = request.DefaultLanguage;

        await _db.SaveChangesAsync(cancellationToken);

        var settings = await _db.TenantSettings.FirstOrDefaultAsync(cancellationToken);
        return Ok(ToDto(tenant, settings));
    }

    [HttpGet("settings")]
    [Authorize(Policy = PermissionPolicyProvider.Prefix + PermissionCatalog.BusinessRead)]
    public async Task<ActionResult<TenantSettingsDto>> GetSettings(CancellationToken cancellationToken)
    {
        var settings = await _db.TenantSettings.FirstOrDefaultAsync(cancellationToken)
            ?? throw DomainException.NotFound("Settings");

        return Ok(ToDto(settings));
    }

    [HttpPut("settings")]
    [Authorize(Policy = PermissionPolicyProvider.Prefix + PermissionCatalog.BusinessWrite)]
    public async Task<ActionResult<TenantSettingsDto>> UpdateSettings(TenantSettingsRequest request, CancellationToken cancellationToken)
    {
        var settings = await _db.TenantSettings.FirstOrDefaultAsync(cancellationToken);
        if (settings is null)
        {
            settings = new TenantSettings { TenantId = _tenant.TenantId };
            _db.TenantSettings.Add(settings);
        }

        settings.BrandName = request.BrandName.Trim();
        settings.BrandColorHex = request.BrandColorHex;
        settings.AccentColorHex = request.AccentColorHex;
        settings.LogoUrl = request.LogoUrl;
        settings.WalletLogoUrl = request.WalletLogoUrl;
        settings.WalletIconUrl = request.WalletIconUrl;
        settings.SupportEmail = request.SupportEmail;
        settings.SupportPhone = request.SupportPhone;
        settings.QrTokenLifetimeSeconds = request.QrTokenLifetimeSeconds;
        settings.AllowSelfEnrollment = request.AllowSelfEnrollment;
        settings.PointsExpiryDays = request.PointsExpiryDays;
        settings.MaxStampsPerScan = request.MaxStampsPerScan;
        settings.MaxPointsPerScan = request.MaxPointsPerScan;

        await _db.SaveChangesAsync(cancellationToken);
        await _audit.LogAsync("business.settings.updated", nameof(TenantSettings), settings.Id.ToString(), null, null, cancellationToken);

        return Ok(ToDto(settings));
    }

    private static BusinessDto ToDto(Tenant tenant, TenantSettings? settings) => new(
        tenant.Id, tenant.Name, tenant.Slug, tenant.Status.ToString(), tenant.ContactEmail,
        tenant.ContactPhone, tenant.TimeZone, tenant.DefaultLanguage,
        settings is null ? null : ToDto(settings), tenant.CreatedAt);

    private static TenantSettingsDto ToDto(TenantSettings s) => new(
        s.BrandName, s.BrandColorHex, s.AccentColorHex, s.LogoUrl, s.WalletLogoUrl, s.WalletIconUrl,
        s.SupportEmail, s.SupportPhone, s.QrTokenLifetimeSeconds, s.AllowSelfEnrollment,
        s.PointsExpiryDays, s.MaxStampsPerScan, s.MaxPointsPerScan);
}
