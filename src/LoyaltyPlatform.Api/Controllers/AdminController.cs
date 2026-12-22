using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using LoyaltyPlatform.Application.Abstractions;
using LoyaltyPlatform.Domain.Common;
using LoyaltyPlatform.Domain.Enums;
using LoyaltyPlatform.Infrastructure.Persistence;

namespace LoyaltyPlatform.Api.Controllers;

/// <summary>
/// Platform operator endpoints. There is no cross-tenant role in the domain on purpose: being a
/// tenant Owner must never imply seeing other tenants. Access here is granted by configuration
/// (Platform:AdminEmails), which is the operator's own list, checked against the authenticated
/// user's email from the token.
/// </summary>
[ApiController]
[Route("api/admin")]
[Authorize]
public sealed class AdminController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ICurrentUser _user;
    private readonly IConfiguration _configuration;

    public AdminController(AppDbContext db, ICurrentUser user, IConfiguration configuration)
    {
        _db = db;
        _user = user;
        _configuration = configuration;
    }

    [HttpGet("tenants")]
    public async Task<ActionResult> Tenants(CancellationToken cancellationToken)
    {
        var allowed = _configuration.GetSection("Platform:AdminEmails").Get<string[]>() ?? Array.Empty<string>();
        var email = _user.Email;

        if (string.IsNullOrWhiteSpace(email) ||
            !allowed.Any(entry => string.Equals(entry, email, StringComparison.OrdinalIgnoreCase)))
        {
            throw DomainException.Forbidden("This area is limited to platform operators.");
        }

        // Deliberately unfiltered: this is the one query that crosses tenants, and it is gated above.
        var tenants = await _db.Tenants
            .IgnoreQueryFilters()
            .OrderByDescending(t => t.CreatedAt)
            .Select(t => new
            {
                t.Id,
                t.Name,
                t.Slug,
                status = t.Status.ToString(),
                planCode = _db.Subscriptions.IgnoreQueryFilters()
                    .Where(s => s.TenantId == t.Id)
                    .Select(s => s.PlanCode)
                    .FirstOrDefault() ?? "none",
                customers = _db.Customers.IgnoreQueryFilters().Count(c => c.TenantId == t.Id),
                createdAt = t.CreatedAt
            })
            .ToListAsync(cancellationToken);

        return Ok(tenants);
    }
}
