using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using LoyaltyPlatform.Api.Security;
using LoyaltyPlatform.Application.Abstractions;
using LoyaltyPlatform.Application.Common;
using LoyaltyPlatform.Application.Models;
using LoyaltyPlatform.Domain.Common;
using LoyaltyPlatform.Domain.Entities;
using LoyaltyPlatform.Domain.Enums;
using LoyaltyPlatform.Infrastructure.Persistence;
using LoyaltyPlatform.Infrastructure.Security;

namespace LoyaltyPlatform.Api.Controllers;

[ApiController]
[Route("api/wallet")]
public sealed class WalletController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IGoogleWalletService _google;
    private readonly IAppleWalletService _apple;
    private readonly IQrTokenService _qr;
    private readonly GoogleWalletOptions _googleOptions;
    private readonly AppleWalletOptions _appleOptions;
    private readonly IClock _clock;

    public WalletController(
        AppDbContext db,
        ITenantContext tenant,
        IGoogleWalletService google,
        IAppleWalletService apple,
        IQrTokenService qr,
        IOptions<GoogleWalletOptions> googleOptions,
        IOptions<AppleWalletOptions> appleOptions,
        IClock clock)
    {
        _db = db;
        _tenant = tenant;
        _google = google;
        _apple = apple;
        _qr = qr;
        _googleOptions = googleOptions.Value;
        _appleOptions = appleOptions.Value;
        _clock = clock;
    }

    /// <summary>
    /// The "Add to Google Wallet" link for one card. Returns 501 with a precise reason when the
    /// issuer is not configured, rather than a link that would fail on Google's side.
    /// </summary>
    [HttpGet("google/save-url")]
    [Authorize(Policy = PermissionPolicyProvider.Prefix + PermissionCatalog.CustomersRead)]
    public async Task<ActionResult> GoogleSaveUrl([FromQuery] Guid customerCardId, CancellationToken cancellationToken)
    {
        var (card, customer, program, settings) = await LoadCardAsync(customerCardId, cancellationToken);

        if (!_google.IsConfigured)
            throw new WalletNotConfiguredException(
                "Google Wallet is not configured. It needs a Google Cloud project, a service account, and an issuer " +
                "account Google has approved for this business.");

        var jwt = _google.CreateSaveToWalletJwt(new GoogleWalletObjectContext
        {
            IssuerId = _googleOptions.IssuerId,
            ClassId = program.Id.ToString(),
            ObjectId = card.Id.ToString(),
            ProgramName = program.Name,
            BusinessName = settings.BrandName,
            CustomerName = customer.FullName,
            CardNumber = card.CardNumber,
            PointsBalance = card.Ledger?.PointsBalance ?? 0,
            StampsBalance = card.Ledger?.StampsBalance ?? 0,
            StampGoal = program.StampGoal,
            ProgramType = program.Type,
            HexBackgroundColor = program.BrandColorHex,
            LogoUrl = settings.WalletLogoUrl,
            TermsUrl = program.TermsUrl,
            Origin = $"{Request.Scheme}://{Request.Host}"
        });

        return Ok(new
        {
            saveUrl = $"{_googleOptions.SaveToWalletUrl}{jwt}",
            objectId = $"{_googleOptions.IssuerId}.{card.Id.ToString().Replace("-", string.Empty)}"
        });
    }

    /// <summary>The .pkpass file. 501 when no Apple certificate is configured, never an unsigned pass.</summary>
    [HttpGet("apple/pass/{customerCardId:guid}")]
    [Authorize(Policy = PermissionPolicyProvider.Prefix + PermissionCatalog.CustomersRead)]
    public async Task<IActionResult> ApplePass(Guid customerCardId, CancellationToken cancellationToken)
    {
        var (card, customer, program, settings) = await LoadCardAsync(customerCardId, cancellationToken);

        if (!_apple.IsConfigured)
            throw new WalletNotConfiguredException(
                "Apple Wallet is not configured. Signing a pass needs an Apple Developer Program membership and a " +
                "Pass Type ID certificate in the business owner's name.");

        var pass = await EnsureApplePassAsync(card, cancellationToken);
        var bytes = await BuildApplePassBytesAsync(pass, card, customer, program, settings, cancellationToken);

        return File(bytes, "application/vnd.apple.pkpass", $"{card.CardNumber}.pkpass");
    }

    [HttpGet("passes")]
    [Authorize(Policy = PermissionPolicyProvider.Prefix + PermissionCatalog.CustomersRead)]
    public async Task<ActionResult> Passes(CancellationToken cancellationToken)
    {
        var passes = await _db.WalletPasses
            .OrderByDescending(p => p.LastSyncedAt)
            .Select(p => new
            {
                p.Id,
                p.CustomerCardId,
                platform = p.Platform.ToString(),
                p.ExternalId,
                status = p.Status.ToString(),
                p.LastSyncedAt,
                p.LastError
            })
            .ToListAsync(cancellationToken);

        return Ok(passes);
    }

    // ---------------------------------------------------------------------
    // Apple PassKit web service. Called by iOS devices, so it is anonymous
    // and authenticated by the pass authentication token instead of a JWT.
    // The tenant is resolved from the pass itself, never from the caller.
    // ---------------------------------------------------------------------

    [HttpPost("apple/v1/devices/{deviceLibraryIdentifier}/registrations/{passTypeIdentifier}/{serialNumber}")]
    [AllowAnonymous]
    public async Task<IActionResult> RegisterDevice(
        string deviceLibraryIdentifier,
        string passTypeIdentifier,
        string serialNumber,
        [FromBody] AppleRegistrationRequest request,
        CancellationToken cancellationToken)
    {
        var pass = await LoadApplePassAsync(passTypeIdentifier, serialNumber, cancellationToken);
        AuthorizeApplePass(pass);

        var device = await _db.ApplePassDevices
            .FirstOrDefaultAsync(d => d.DeviceLibraryIdentifier == deviceLibraryIdentifier, cancellationToken);

        if (device is null)
        {
            device = new ApplePassDevice
            {
                TenantId = pass.TenantId,
                DeviceLibraryIdentifier = deviceLibraryIdentifier,
                PushToken = request.PushToken
            };

            _db.ApplePassDevices.Add(device);
            await _db.SaveChangesAsync(cancellationToken);
        }
        else
        {
            device.PushToken = request.PushToken;
            await _db.SaveChangesAsync(cancellationToken);
        }

        var exists = await _db.ApplePassRegistrations
            .AnyAsync(r => r.ApplePassId == pass.Id && r.ApplePassDeviceId == device.Id, cancellationToken);

        if (!exists)
        {
            _db.ApplePassRegistrations.Add(new ApplePassRegistration
            {
                TenantId = pass.TenantId,
                ApplePassId = pass.Id,
                ApplePassDeviceId = device.Id
            });

            await _db.SaveChangesAsync(cancellationToken);
        }

        return StatusCode(StatusCodes.Status201Created);
    }

    [HttpDelete("apple/v1/devices/{deviceLibraryIdentifier}/registrations/{passTypeIdentifier}/{serialNumber}")]
    [AllowAnonymous]
    public async Task<IActionResult> UnregisterDevice(
        string deviceLibraryIdentifier,
        string passTypeIdentifier,
        string serialNumber,
        CancellationToken cancellationToken)
    {
        var pass = await LoadApplePassAsync(passTypeIdentifier, serialNumber, cancellationToken);
        AuthorizeApplePass(pass);

        var device = await _db.ApplePassDevices
            .FirstOrDefaultAsync(d => d.DeviceLibraryIdentifier == deviceLibraryIdentifier, cancellationToken);

        if (device is null)
            return NotFound();

        var registration = await _db.ApplePassRegistrations
            .FirstOrDefaultAsync(r => r.ApplePassId == pass.Id && r.ApplePassDeviceId == device.Id, cancellationToken);

        if (registration is null)
            return NotFound();

        _db.ApplePassRegistrations.Remove(registration);
        await _db.SaveChangesAsync(cancellationToken);
        return Ok();
    }

    [HttpGet("apple/v1/devices/{deviceLibraryIdentifier}/registrations/{passTypeIdentifier}")]
    [AllowAnonymous]
    public async Task<IActionResult> UpdatedPasses(
        string deviceLibraryIdentifier,
        string passTypeIdentifier,
        [FromQuery] string? passesUpdatedSince,
        CancellationToken cancellationToken)
    {
        var device = await _db.ApplePassDevices
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(d => d.DeviceLibraryIdentifier == deviceLibraryIdentifier, cancellationToken);

        if (device is null)
            return NoContent();

        _tenant.ResolveForSystem(device.TenantId);

        var registered = await _db.ApplePassRegistrations
            .Where(r => r.ApplePassDeviceId == device.Id)
            .Join(_db.ApplePasses, r => r.ApplePassId, p => p.Id, (r, p) => new { p.SerialNumber, p.UpdateTag })
            .ToListAsync(cancellationToken);

        if (registered.Count == 0)
            return NoContent();

        if (!string.IsNullOrWhiteSpace(passesUpdatedSince) &&
            registered.All(p => p.UpdateTag == passesUpdatedSince))
            return NoContent();

        return Ok(new
        {
            serialNumbers = registered.Select(p => p.SerialNumber).ToList(),
            lastUpdated = registered.Select(p => p.UpdateTag).DefaultIfEmpty(string.Empty).Max()
        });
    }

    [HttpGet("apple/v1/passes/{passTypeIdentifier}/{serialNumber}")]
    [AllowAnonymous]
    public async Task<IActionResult> LatestPass(string passTypeIdentifier, string serialNumber, CancellationToken cancellationToken)
    {
        var pass = await LoadApplePassAsync(passTypeIdentifier, serialNumber, cancellationToken);
        AuthorizeApplePass(pass);

        if (!_apple.IsConfigured)
            throw new WalletNotConfiguredException("Apple Wallet signing is not configured.");

        var (card, customer, program, settings) = await LoadCardAsync(pass.CustomerCardId, cancellationToken);
        var bytes = await BuildApplePassBytesAsync(pass, card, customer, program, settings, cancellationToken);

        Response.Headers["Last-Modified"] = pass.UpdateTag;
        return File(bytes, "application/vnd.apple.pkpass");
    }

    /// <summary>Apple asks hosts to accept client logs here. Nothing is stored, per Apple's guidance.</summary>
    [HttpPost("apple/v1/log")]
    [AllowAnonymous]
    public IActionResult Log() => Ok();

    private async Task<byte[]> BuildApplePassBytesAsync(
        ApplePass pass,
        CustomerCard card,
        Customer customer,
        LoyaltyProgram program,
        TenantSettings settings,
        CancellationToken cancellationToken)
    {
        var qr = _qr.Issue(card.CardNumber, TimeSpan.FromSeconds(settings.QrTokenLifetimeSeconds));

        return await _apple.BuildSignedPassAsync(new ApplePassContext
        {
            PassTypeIdentifier = _appleOptions.PassTypeIdentifier,
            TeamIdentifier = _appleOptions.TeamIdentifier,
            SerialNumber = pass.SerialNumber,
            AuthenticationToken = ApplePassToken(pass.Id),
            WebServiceUrl = _appleOptions.WebServiceUrl,
            ProgramName = program.Name,
            BusinessName = settings.BrandName,
            CustomerName = customer.FullName,
            CardNumber = card.CardNumber,
            PointsBalance = card.Ledger?.PointsBalance ?? 0,
            StampsBalance = card.Ledger?.StampsBalance ?? 0,
            StampGoal = program.StampGoal,
            ProgramType = program.Type,
            HexBackgroundColor = program.BrandColorHex,
            LogoUrl = settings.WalletLogoUrl,
            IconUrl = settings.WalletIconUrl,
            BarcodeMessage = qr.Value
        }, cancellationToken);
    }

    private async Task<(CustomerCard Card, Customer Customer, LoyaltyProgram Program, TenantSettings Settings)> LoadCardAsync(
        Guid customerCardId,
        CancellationToken cancellationToken)
    {
        var card = await _db.CustomerCards
            .Include(c => c.Customer)
            .Include(c => c.Ledger)
            .FirstOrDefaultAsync(c => c.Id == customerCardId, cancellationToken)
            ?? throw DomainException.NotFound("Card");

        var program = await _db.LoyaltyPrograms.FirstAsync(p => p.Id == card.LoyaltyProgramId, cancellationToken);
        var settings = await _db.TenantSettings.FirstOrDefaultAsync(cancellationToken)
            ?? new TenantSettings { TenantId = card.TenantId, BrandName = "Loyalty" };

        return (card, card.Customer!, program, settings);
    }

    private async Task<ApplePass> LoadApplePassAsync(string passTypeIdentifier, string serialNumber, CancellationToken cancellationToken)
    {
        // The pass is the only credential here, so the tenant comes from the pass record itself.
        var pass = await _db.ApplePasses
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.SerialNumber == serialNumber && p.PassTypeIdentifier == passTypeIdentifier, cancellationToken)
            ?? throw DomainException.NotFound("Pass");

        _tenant.ResolveForSystem(pass.TenantId);
        return pass;
    }

    private void AuthorizeApplePass(ApplePass pass)
    {
        var header = Request.Headers.Authorization.ToString();

        if (!header.StartsWith("ApplePass ", StringComparison.Ordinal))
            throw DomainException.Forbidden("Missing pass authorisation.");

        var presented = header["ApplePass ".Length..].Trim();

        if (!string.Equals(presented, ApplePassToken(pass.Id), StringComparison.Ordinal))
            throw DomainException.Forbidden("This pass is not authorised.");
    }

    private async Task<ApplePass> EnsureApplePassAsync(CustomerCard card, CancellationToken cancellationToken)
    {
        var pass = await _db.ApplePasses.FirstOrDefaultAsync(p => p.CustomerCardId == card.Id, cancellationToken);
        if (pass is not null)
            return pass;

        pass = new ApplePass
        {
            TenantId = card.TenantId,
            CustomerCardId = card.Id,
            SerialNumber = card.CardNumber,
            PassTypeIdentifier = _appleOptions.PassTypeIdentifier,
            AuthenticationTokenHash = string.Empty,
            UpdateTag = _clock.UtcNow.ToUnixTimeSeconds().ToString(),
            Status = WalletPassStatus.Active
        };

        _db.ApplePasses.Add(pass);
        await _db.SaveChangesAsync(cancellationToken);
        return pass;
    }

    /// <summary>
    /// The Apple pass token is derived from the pass id and the team identifiers, so it is stable for
    /// the life of the pass without storing a second secret in the clear.
    /// </summary>
    private string ApplePassToken(Guid passId)
    {
        var payload = $"apple-pass:{passId:N}";
        using var hmac = new System.Security.Cryptography.HMACSHA256(
            System.Text.Encoding.UTF8.GetBytes($"{_appleOptions.TeamIdentifier}|{_appleOptions.PassTypeIdentifier}"));

        return Base64Url.Encode(hmac.ComputeHash(System.Text.Encoding.UTF8.GetBytes(payload)));
    }
}

public sealed class AppleRegistrationRequest
{
    public string PushToken { get; set; } = string.Empty;
}
