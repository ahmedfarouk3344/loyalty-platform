using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using LoyaltyPlatform.Application.Abstractions;
using LoyaltyPlatform.Application.Dtos;
using LoyaltyPlatform.Application.Models;
using LoyaltyPlatform.Domain.Common;
using LoyaltyPlatform.Domain.Entities;
using LoyaltyPlatform.Domain.Enums;
using LoyaltyPlatform.Infrastructure.Persistence;

namespace LoyaltyPlatform.Api.Controllers;

/// <summary>
/// The customer-facing enrollment page's API. Anonymous by design, tenant resolved from the public
/// slug in the URL, and rate limited per IP.
/// </summary>
[ApiController]
[Route("api/public")]
[AllowAnonymous]
[EnableRateLimiting("public-enroll")]
public sealed class PublicEnrollmentController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IQrTokenService _qr;
    private readonly IGoogleWalletService _google;
    private readonly IClock _clock;
    private readonly QrOptions _qrOptions;

    public PublicEnrollmentController(
        AppDbContext db,
        ITenantContext tenant,
        IQrTokenService qr,
        IGoogleWalletService google,
        IClock clock,
        IOptions<QrOptions> qrOptions)
    {
        _db = db;
        _tenant = tenant;
        _qr = qr;
        _google = google;
        _clock = clock;
        _qrOptions = qrOptions.Value;
    }

    [HttpGet("{slug}")]
    public async Task<ActionResult<PublicProgramDto>> Get(string slug, CancellationToken cancellationToken)
    {
        var (tenant, settings, program) = await ResolveAsync(slug, cancellationToken);

        return Ok(new PublicProgramDto(
            tenant.Slug,
            tenant.Name,
            settings.BrandName,
            settings.BrandColorHex,
            settings.AccentColorHex,
            settings.LogoUrl,
            program.Name,
            program.Description,
            program.Type.ToString(),
            program.StampGoal,
            settings.AllowSelfEnrollment,
            tenant.DefaultLanguage));
    }

    [HttpPost("{slug}/enroll")]
    public async Task<ActionResult<EnrollResponse>> Enroll(string slug, EnrollRequest request, CancellationToken cancellationToken)
    {
        var (tenant, settings, program) = await ResolveAsync(slug, cancellationToken);

        if (!settings.AllowSelfEnrollment)
            throw DomainException.Forbidden("Enrollment is closed for this business.");

        if (!request.AcceptTerms)
            throw DomainException.Invalid("terms_required", "The terms must be accepted to enroll.");

        var phone = request.Phone.Trim();

        var customer = await _db.Customers.FirstOrDefaultAsync(c => c.Phone == phone, cancellationToken);

        if (customer is null)
        {
            customer = new Customer
            {
                TenantId = tenant.Id,
                FullName = request.FullName.Trim(),
                Phone = phone,
                Email = request.Email,
                SelfEnrolled = true
            };

            _db.Customers.Add(customer);
        }

        var card = await _db.CustomerCards
            .FirstOrDefaultAsync(c => c.CustomerId == customer.Id && c.LoyaltyProgramId == program.Id, cancellationToken);

        if (card is null)
        {
            card = new CustomerCard
            {
                TenantId = tenant.Id,
                CustomerId = customer.Id,
                LoyaltyProgramId = program.Id,
                CardNumber = GenerateCardNumber(),
                Status = CustomerCardStatus.Active,
                IssuedAt = _clock.UtcNow
            };

            _db.CustomerCards.Add(card);

            _db.LoyaltyLedgers.Add(new LoyaltyLedger
            {
                TenantId = tenant.Id,
                CustomerCardId = card.Id
            });
        }

        await _db.SaveChangesAsync(cancellationToken);

        var token = _qr.Issue(card.CardNumber, TimeSpan.FromSeconds(_qrOptions.DefaultLifetimeSeconds));

        string? googleSaveUrl = null;
        if (_google.IsConfigured)
        {
            var jwt = _google.CreateSaveToWalletJwt(new GoogleWalletObjectContext
            {
                IssuerId = "issuer",
                ClassId = program.Id.ToString(),
                ObjectId = card.Id.ToString(),
                ProgramName = program.Name,
                BusinessName = settings.BrandName,
                CustomerName = customer.FullName,
                CardNumber = card.CardNumber,
                StampGoal = program.StampGoal,
                ProgramType = program.Type,
                HexBackgroundColor = program.BrandColorHex,
                LogoUrl = settings.WalletLogoUrl,
                Origin = $"{Request.Scheme}://{Request.Host}"
            });

            googleSaveUrl = $"https://pay.google.com/gp/v/save/{jwt}";
        }

        return Ok(new EnrollResponse(
            card.CardNumber,
            customer.FullName,
            program.Name,
            token.Value,
            token.ExpiresAt,
            googleSaveUrl,
            null));
    }

    private async Task<(Tenant Tenant, TenantSettings Settings, LoyaltyProgram Program)> ResolveAsync(
        string slug,
        CancellationToken cancellationToken)
    {
        var normalised = slug.Trim().ToLowerInvariant();

        var tenant = await _db.Tenants.FirstOrDefaultAsync(t => t.Slug == normalised, cancellationToken)
            ?? throw DomainException.NotFound("Business");

        if (tenant.Status != TenantStatus.Active)
            throw DomainException.Forbidden("This business is not active.");

        // The slug is public, so the tenant is resolved from it and from nothing else.
        _tenant.Resolve(tenant.Id, tenant.Slug);

        var settings = await _db.TenantSettings.FirstOrDefaultAsync(cancellationToken)
            ?? new TenantSettings { TenantId = tenant.Id, BrandName = tenant.Name };

        var program = await _db.LoyaltyPrograms
            .Where(p => p.Status == LoyaltyProgramStatus.Active)
            .OrderByDescending(p => p.IsDefault)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw DomainException.NotFound("Loyalty program");

        return (tenant, settings, program);
    }

    private static string GenerateCardNumber()
    {
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        var chars = new char[10];
        for (var i = 0; i < chars.Length; i++)
            chars[i] = alphabet[System.Security.Cryptography.RandomNumberGenerator.GetInt32(alphabet.Length)];
        return new string(chars);
    }
}
