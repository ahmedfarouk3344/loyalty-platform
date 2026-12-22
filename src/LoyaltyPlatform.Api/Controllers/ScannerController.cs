using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using LoyaltyPlatform.Application.Abstractions;
using LoyaltyPlatform.Application.Dtos;
using LoyaltyPlatform.Application.Models;
using LoyaltyPlatform.Domain.Common;
using LoyaltyPlatform.Domain.Entities;
using LoyaltyPlatform.Domain.Enums;
using LoyaltyPlatform.Infrastructure.Persistence;
using LoyaltyPlatform.Infrastructure.Security;
using LoyaltyPlatform.Api.Security;

namespace LoyaltyPlatform.Api.Controllers;

/// <summary>
/// The staff scanner API, called from a mobile browser.
///
/// The browser is never trusted. It cannot name a card, a balance or a tenant: it presents a signed
/// token, the server validates it, and the server decides what the scan is worth. The token is
/// single-use, so a screenshot of a QR code cannot be spent twice.
/// </summary>
[ApiController]
[Route("api/scanner")]
[Authorize]
[EnableRateLimiting("scanner")]
public sealed class ScannerController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IQrTokenService _qr;
    private readonly ILoyaltyEngine _engine;
    private readonly ITenantContext _tenant;
    private readonly ICurrentUser _user;
    private readonly IClock _clock;

    public ScannerController(
        AppDbContext db,
        IQrTokenService qr,
        ILoyaltyEngine engine,
        ITenantContext tenant,
        ICurrentUser user,
        IClock clock)
    {
        _db = db;
        _qr = qr;
        _engine = engine;
        _tenant = tenant;
        _user = user;
        _clock = clock;
    }

    /// <summary>Validates a scanned token and returns the card so staff can see the balance first.</summary>
    [HttpPost("validate")]
    [Authorize(Policy = PermissionPolicyProvider.Prefix + PermissionCatalog.ScannerScan)]
    public async Task<ActionResult<ScannerCardResponse>> Validate(ValidateQrRequest request, CancellationToken cancellationToken)
    {
        var cardNumber = await ResolveAndConsumeTokenAsync(request.Token, cancellationToken);
        var card = await _engine.GetCardAsync(cardNumber, cancellationToken);
        return Ok(ScannerCardResponse.From(card));
    }

    [HttpPost("stamps")]
    [Authorize(Policy = PermissionPolicyProvider.Prefix + PermissionCatalog.ScannerScan)]
    public async Task<ActionResult<OperationResponse>> Stamps(StampRequest request, CancellationToken cancellationToken)
    {
        var cardNumber = await ResolveCardAsync(request.Token, request.CardNumber, cancellationToken);

        var result = await _engine.EarnAsync(new LoyaltyOperationRequest
        {
            CustomerCardId = (await _engine.GetCardAsync(cardNumber, cancellationToken)).CustomerCardId,
            Stamps = request.Stamps,
            Points = request.Points,
            Visits = request.Visits,
            Amount = request.Amount,
            BranchId = request.BranchId,
            EmployeeId = _user.EmployeeId,
            Reference = request.Reference,
            IdempotencyKey = request.IdempotencyKey
        }, cancellationToken);

        return Ok(OperationResponse.From(result));
    }

    [HttpPost("points")]
    [Authorize(Policy = PermissionPolicyProvider.Prefix + PermissionCatalog.ScannerScan)]
    public async Task<ActionResult<OperationResponse>> Points(StampRequest request, CancellationToken cancellationToken)
        => await Stamps(request, cancellationToken);

    [HttpPost("redeem")]
    [Authorize(Policy = PermissionPolicyProvider.Prefix + PermissionCatalog.ScannerRedeem)]
    public async Task<ActionResult<OperationResponse>> Redeem(RedeemRequest request, CancellationToken cancellationToken)
    {
        var cardNumber = await ResolveCardAsync(request.Token, request.CardNumber, cancellationToken);

        var result = await _engine.RedeemAsync(new LoyaltyOperationRequest
        {
            CustomerCardId = (await _engine.GetCardAsync(cardNumber, cancellationToken)).CustomerCardId,
            RewardId = request.RewardId,
            BranchId = request.BranchId,
            EmployeeId = _user.EmployeeId,
            IdempotencyKey = request.IdempotencyKey
        }, cancellationToken);

        return Ok(OperationResponse.From(result));
    }

    /// <summary>Manual fallback when a customer's phone screen is cracked or the camera is refused.</summary>
    [HttpPost("lookup")]
    [Authorize(Policy = PermissionPolicyProvider.Prefix + PermissionCatalog.ScannerScan)]
    public async Task<ActionResult<ScannerCardResponse>> Lookup(ScannerLookupRequest request, CancellationToken cancellationToken)
    {
        if (!_tenant.IsResolved)
            throw DomainException.Forbidden("No tenant is resolved for this request.");

        var query = request.Query.Trim();

        var card = await _db.CustomerCards
            .Include(c => c.Customer)
            .FirstOrDefaultAsync(c => c.CardNumber == query.ToUpperInvariant(), cancellationToken);

        card ??= await _db.CustomerCards
            .Include(c => c.Customer)
            .Where(c => c.Customer!.Phone == query)
            .OrderByDescending(c => c.IssuedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (card is null)
            throw DomainException.NotFound("Card");

        var view = await _engine.GetCardAsync(card.CardNumber, cancellationToken);
        return Ok(ScannerCardResponse.From(view));
    }

    private async Task<string> ResolveCardAsync(string? token, string? cardNumber, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(token))
            return await ResolveAndConsumeTokenAsync(token, cancellationToken);

        if (!string.IsNullOrWhiteSpace(cardNumber))
        {
            // A card number typed by staff still only resolves inside the caller's own tenant.
            var exists = await _db.CustomerCards.AnyAsync(c => c.CardNumber == cardNumber.Trim().ToUpperInvariant(), cancellationToken);
            if (!exists)
                throw DomainException.NotFound("Card");

            return cardNumber.Trim().ToUpperInvariant();
        }

        throw DomainException.Invalid("card_required", "Scan a QR code or enter a card number.");
    }

    /// <summary>
    /// Validates the signed token and burns its nonce. The unique (TenantId, Nonce) index is what
    /// makes a replay fail: the second insert cannot commit.
    /// </summary>
    private async Task<string> ResolveAndConsumeTokenAsync(string token, CancellationToken cancellationToken)
    {
        if (!_tenant.IsResolved)
            throw DomainException.Forbidden("No tenant is resolved for this request.");

        var validation = _qr.Validate(token);

        if (!validation.IsValid)
        {
            var message = validation.Failure switch
            {
                QrValidationFailure.Expired => "This code has expired. Ask the customer to refresh their card.",
                QrValidationFailure.BadSignature => "This code was not issued by the platform.",
                QrValidationFailure.MissingClaim => "This code is incomplete.",
                _ => "This code could not be read."
            };

            throw DomainException.Invalid("invalid_qr", message);
        }

        var cardNumber = validation.CardNumber!;

        var alreadyUsed = await _db.QrTokenUsages.AnyAsync(u => u.Nonce == validation.Nonce, cancellationToken);
        if (alreadyUsed)
            throw DomainException.Conflict("duplicate_scan", "This code has already been used. Ask the customer to refresh it.");

        _db.QrTokenUsages.Add(new QrTokenUsage
        {
            TenantId = _tenant.TenantId,
            Nonce = validation.Nonce!,
            CardNumber = cardNumber,
            ExpiresAt = validation.ExpiresAt ?? _clock.UtcNow,
            ConsumedAt = _clock.UtcNow,
            ConsumedByEmployeeId = _user.EmployeeId
        });

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            throw DomainException.Conflict("duplicate_scan", "This code has already been used. Ask the customer to refresh it.");
        }

        return cardNumber;
    }
}
