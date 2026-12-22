using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using LoyaltyPlatform.Api.Security;
using LoyaltyPlatform.Application.Abstractions;
using LoyaltyPlatform.Application.Dtos;
using LoyaltyPlatform.Domain.Common;
using LoyaltyPlatform.Domain.Entities;
using LoyaltyPlatform.Domain.Enums;
using LoyaltyPlatform.Infrastructure.Persistence;
using LoyaltyPlatform.Infrastructure.Security;

namespace LoyaltyPlatform.Api.Controllers;

[ApiController]
[Route("api/customers")]
[Authorize]
public sealed class CustomersController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IClock _clock;
    private readonly IAuditLogger _audit;

    public CustomersController(AppDbContext db, ITenantContext tenant, IClock clock, IAuditLogger audit)
    {
        _db = db;
        _tenant = tenant;
        _clock = clock;
        _audit = audit;
    }

    [HttpGet]
    [Authorize(Policy = PermissionPolicyProvider.Prefix + PermissionCatalog.CustomersRead)]
    public async Task<ActionResult<IReadOnlyList<CustomerDto>>> List(
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);

        var query = _db.Customers.Include(c => c.Cards).ThenInclude(c => c.LoyaltyProgram).AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(c => c.FullName.Contains(term) || c.Phone.Contains(term));
        }

        var customers = await query
            .OrderByDescending(c => c.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var cardIds = customers.SelectMany(c => c.Cards).Select(c => c.Id).ToList();
        var ledgers = await _db.LoyaltyLedgers
            .Where(l => cardIds.Contains(l.CustomerCardId))
            .ToDictionaryAsync(l => l.CustomerCardId, cancellationToken);

        return Ok(customers.Select(c => ToDto(c, ledgers)).ToList());
    }

    [HttpGet("{id:guid}")]
    [Authorize(Policy = PermissionPolicyProvider.Prefix + PermissionCatalog.CustomersRead)]
    public async Task<ActionResult<CustomerDto>> Get(Guid id, CancellationToken cancellationToken)
    {
        var customer = await _db.Customers
            .Include(c => c.Cards)
            .ThenInclude(c => c.LoyaltyProgram)
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken)
            ?? throw DomainException.NotFound("Customer");

        var ledgers = await _db.LoyaltyLedgers.ToDictionaryAsync(l => l.CustomerCardId, cancellationToken);
        return Ok(ToDto(customer, ledgers));
    }

    [HttpPost]
    [Authorize(Policy = PermissionPolicyProvider.Prefix + PermissionCatalog.CustomersWrite)]
    public async Task<ActionResult<CustomerDto>> Create(CreateCustomerRequest request, CancellationToken cancellationToken)
    {
        var phone = request.Phone.Trim();

        if (await _db.Customers.AnyAsync(c => c.Phone == phone, cancellationToken))
            throw DomainException.Conflict("phone_taken", "A customer with that phone number already exists.");

        var program = request.LoyaltyProgramId is not null
            ? await _db.LoyaltyPrograms.FirstOrDefaultAsync(p => p.Id == request.LoyaltyProgramId, cancellationToken)
              ?? throw DomainException.NotFound("Loyalty program")
            : await _db.LoyaltyPrograms
                .Where(p => p.Status == LoyaltyProgramStatus.Active)
                .OrderByDescending(p => p.IsDefault)
                .FirstOrDefaultAsync(cancellationToken)
              ?? throw DomainException.NotFound("Loyalty program");

        var customer = new Customer
        {
            TenantId = _tenant.TenantId,
            FullName = request.FullName.Trim(),
            Phone = phone,
            Email = request.Email,
            DateOfBirth = request.DateOfBirth,
            Gender = request.Gender,
            Notes = request.Notes
        };

        _db.Customers.Add(customer);

        var card = new CustomerCard
        {
            TenantId = _tenant.TenantId,
            CustomerId = customer.Id,
            LoyaltyProgramId = program.Id,
            CardNumber = GenerateCardNumber(),
            Status = CustomerCardStatus.Active,
            IssuedAt = _clock.UtcNow
        };

        _db.CustomerCards.Add(card);
        _db.LoyaltyLedgers.Add(new LoyaltyLedger { TenantId = _tenant.TenantId, CustomerCardId = card.Id });

        await _db.SaveChangesAsync(cancellationToken);
        await _audit.LogAsync("customer.created", nameof(Customer), customer.Id.ToString(), null, null, cancellationToken);

        card.LoyaltyProgram = program;
        customer.Cards = new List<CustomerCard> { card };

        return CreatedAtAction(nameof(Get), new { id = customer.Id },
            ToDto(customer, new Dictionary<Guid, LoyaltyLedger> { [card.Id] = new() }));
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = PermissionPolicyProvider.Prefix + PermissionCatalog.CustomersWrite)]
    public async Task<ActionResult<CustomerDto>> Update(Guid id, UpdateCustomerRequest request, CancellationToken cancellationToken)
    {
        var customer = await _db.Customers
            .Include(c => c.Cards)
            .ThenInclude(c => c.LoyaltyProgram)
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken)
            ?? throw DomainException.NotFound("Customer");

        customer.FullName = request.FullName.Trim();
        customer.Email = request.Email;
        customer.DateOfBirth = request.DateOfBirth;
        customer.Gender = request.Gender;
        customer.Notes = request.Notes;
        customer.IsActive = request.IsActive;

        await _db.SaveChangesAsync(cancellationToken);

        var ledgers = await _db.LoyaltyLedgers.ToDictionaryAsync(l => l.CustomerCardId, cancellationToken);
        return Ok(ToDto(customer, ledgers));
    }

    /// <summary>The customer's ledger history, newest first. Read-only: entries are never edited.</summary>
    [HttpGet("{id:guid}/ledger")]
    [Authorize(Policy = PermissionPolicyProvider.Prefix + PermissionCatalog.LedgerRead)]
    public async Task<ActionResult> Ledger(Guid id, CancellationToken cancellationToken)
    {
        var cardIds = await _db.CustomerCards
            .Where(c => c.CustomerId == id)
            .Select(c => c.Id)
            .ToListAsync(cancellationToken);

        if (cardIds.Count == 0)
            throw DomainException.NotFound("Customer card");

        var entries = await _db.LoyaltyTransactions
            .Where(t => cardIds.Contains(t.CustomerCardId))
            .OrderByDescending(t => t.OccurredAt)
            .Take(200)
            .Select(t => new
            {
                t.Id,
                t.CustomerCardId,
                type = t.Type.ToString(),
                t.PointsDelta,
                t.StampsDelta,
                t.VisitsDelta,
                t.PointsBalanceAfter,
                t.StampsBalanceAfter,
                t.Reference,
                t.Note,
                t.OccurredAt,
                t.ReversalOfTransactionId
            })
            .ToListAsync(cancellationToken);

        return Ok(entries);
    }

    private static CustomerDto ToDto(Customer customer, IReadOnlyDictionary<Guid, LoyaltyLedger> ledgers) => new(
        customer.Id,
        customer.FullName,
        customer.Phone,
        customer.Email,
        customer.DateOfBirth,
        customer.Gender,
        customer.Notes,
        customer.IsActive,
        customer.SelfEnrolled,
        customer.LastVisitAt,
        customer.CreatedAt,
        customer.Cards.Select(card =>
        {
            ledgers.TryGetValue(card.Id, out var ledger);
            return new CustomerCardDto(
                card.Id,
                card.CardNumber,
                card.LoyaltyProgramId,
                card.LoyaltyProgram?.Name ?? string.Empty,
                card.Status.ToString(),
                ledger?.PointsBalance ?? 0,
                ledger?.StampsBalance ?? 0,
                ledger?.VisitsCount ?? 0,
                card.IssuedAt,
                card.LastScanAt);
        }).ToList());

    internal static string GenerateCardNumber()
    {
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        var chars = new char[10];
        for (var i = 0; i < chars.Length; i++)
            chars[i] = alphabet[System.Security.Cryptography.RandomNumberGenerator.GetInt32(alphabet.Length)];
        return new string(chars);
    }
}
