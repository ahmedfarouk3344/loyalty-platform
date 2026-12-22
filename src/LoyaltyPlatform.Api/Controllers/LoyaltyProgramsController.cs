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
[Route("api/loyalty-programs")]
[Authorize]
public sealed class LoyaltyProgramsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IAuditLogger _audit;

    public LoyaltyProgramsController(AppDbContext db, ITenantContext tenant, IAuditLogger audit)
    {
        _db = db;
        _tenant = tenant;
        _audit = audit;
    }

    [HttpGet]
    [Authorize(Policy = PermissionPolicyProvider.Prefix + PermissionCatalog.ProgramsRead)]
    public async Task<ActionResult<IReadOnlyList<LoyaltyProgramDto>>> List(CancellationToken cancellationToken)
    {
        var programs = await _db.LoyaltyPrograms
            .Include(p => p.Rules)
            .Include(p => p.Rewards)
            .OrderByDescending(p => p.IsDefault)
            .ThenBy(p => p.Name)
            .ToListAsync(cancellationToken);

        return Ok(programs.Select(ToDto).ToList());
    }

    [HttpGet("{id:guid}")]
    [Authorize(Policy = PermissionPolicyProvider.Prefix + PermissionCatalog.ProgramsRead)]
    public async Task<ActionResult<LoyaltyProgramDto>> Get(Guid id, CancellationToken cancellationToken)
    {
        var program = await _db.LoyaltyPrograms
            .Include(p => p.Rules)
            .Include(p => p.Rewards)
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken)
            ?? throw DomainException.NotFound("Loyalty program");

        return Ok(ToDto(program));
    }

    [HttpPost]
    [Authorize(Policy = PermissionPolicyProvider.Prefix + PermissionCatalog.ProgramsWrite)]
    public async Task<ActionResult<LoyaltyProgramDto>> Create(LoyaltyProgramRequest request, CancellationToken cancellationToken)
    {
        var name = request.Name.Trim();

        if (await _db.LoyaltyPrograms.AnyAsync(p => p.Name == name, cancellationToken))
            throw DomainException.Conflict("program_name_taken", "A program with that name already exists.");

        if (!Enum.TryParse<LoyaltyProgramType>(request.Type, true, out var type))
            throw DomainException.Invalid("invalid_program_type", "Type must be Stamp, Points or Visit.");

        if (!Enum.TryParse<LoyaltyProgramStatus>(request.Status, true, out var status))
            status = LoyaltyProgramStatus.Draft;

        var program = new LoyaltyProgram
        {
            TenantId = _tenant.TenantId,
            Name = name,
            Description = request.Description,
            Type = type,
            Status = status,
            IsDefault = request.IsDefault,
            StampGoal = request.StampGoal,
            BrandColorHex = request.BrandColorHex,
            TermsUrl = request.TermsUrl,
            PointsExpiryDays = request.PointsExpiryDays
        };

        if (request.IsDefault)
        {
            var others = await _db.LoyaltyPrograms.Where(p => p.IsDefault).ToListAsync(cancellationToken);
            foreach (var other in others)
                other.IsDefault = false;
        }

        _db.LoyaltyPrograms.Add(program);

        // A program with no rule cannot award anything, so it gets a sane default in the same write.
        _db.LoyaltyRules.Add(new LoyaltyRule
        {
            TenantId = _tenant.TenantId,
            LoyaltyProgramId = program.Id,
            Code = "default-earn",
            Name = "Default earning rule",
            Kind = LoyaltyRuleKind.EarnPerScan,
            StampsPerScan = type == LoyaltyProgramType.Stamp ? 1 : 0,
            PointsPerScan = type == LoyaltyProgramType.Points ? 1 : 0,
            VisitsPerScan = type == LoyaltyProgramType.Visit ? 1 : 0,
            IsActive = true
        });

        await _db.SaveChangesAsync(cancellationToken);
        await _audit.LogAsync("program.created", nameof(LoyaltyProgram), program.Id.ToString(), null, null, cancellationToken);

        program.Rules = await _db.LoyaltyRules.Where(r => r.LoyaltyProgramId == program.Id).ToListAsync(cancellationToken);
        return CreatedAtAction(nameof(Get), new { id = program.Id }, ToDto(program));
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = PermissionPolicyProvider.Prefix + PermissionCatalog.ProgramsWrite)]
    public async Task<ActionResult<LoyaltyProgramDto>> Update(Guid id, LoyaltyProgramRequest request, CancellationToken cancellationToken)
    {
        var program = await _db.LoyaltyPrograms
            .Include(p => p.Rules)
            .Include(p => p.Rewards)
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken)
            ?? throw DomainException.NotFound("Loyalty program");

        if (!Enum.TryParse<LoyaltyProgramType>(request.Type, true, out var type))
            throw DomainException.Invalid("invalid_program_type", "Type must be Stamp, Points or Visit.");

        if (!Enum.TryParse<LoyaltyProgramStatus>(request.Status, true, out var status))
            status = program.Status;

        if (request.IsDefault && !program.IsDefault)
        {
            var others = await _db.LoyaltyPrograms.Where(p => p.IsDefault && p.Id != id).ToListAsync(cancellationToken);
            foreach (var other in others)
                other.IsDefault = false;
        }

        program.Name = request.Name.Trim();
        program.Description = request.Description;
        program.Type = type;
        program.Status = status;
        program.IsDefault = request.IsDefault;
        program.StampGoal = request.StampGoal;
        program.BrandColorHex = request.BrandColorHex;
        program.TermsUrl = request.TermsUrl;
        program.PointsExpiryDays = request.PointsExpiryDays;

        await _db.SaveChangesAsync(cancellationToken);
        return Ok(ToDto(program));
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = PermissionPolicyProvider.Prefix + PermissionCatalog.ProgramsWrite)]
    public async Task<IActionResult> Archive(Guid id, CancellationToken cancellationToken)
    {
        var program = await _db.LoyaltyPrograms.FirstOrDefaultAsync(p => p.Id == id, cancellationToken)
            ?? throw DomainException.NotFound("Loyalty program");

        // Archived, never deleted: cards and ledger entries point at it.
        program.Status = LoyaltyProgramStatus.Archived;
        program.IsDefault = false;
        await _db.SaveChangesAsync(cancellationToken);

        return NoContent();
    }

    [HttpPost("{id:guid}/rules")]
    [Authorize(Policy = PermissionPolicyProvider.Prefix + PermissionCatalog.ProgramsWrite)]
    public async Task<ActionResult<LoyaltyRuleDto>> AddRule(Guid id, LoyaltyRuleRequest request, CancellationToken cancellationToken)
    {
        var program = await _db.LoyaltyPrograms.FirstOrDefaultAsync(p => p.Id == id, cancellationToken)
            ?? throw DomainException.NotFound("Loyalty program");

        var code = request.Code.Trim().ToLowerInvariant();

        if (await _db.LoyaltyRules.AnyAsync(r => r.LoyaltyProgramId == id && r.Code == code, cancellationToken))
            throw DomainException.Conflict("rule_code_taken", "A rule with that code already exists on this program.");

        if (!Enum.TryParse<LoyaltyRuleKind>(request.Kind, true, out var kind))
            throw DomainException.Invalid("invalid_rule_kind", "Unknown rule kind.");

        var rule = new LoyaltyRule
        {
            TenantId = _tenant.TenantId,
            LoyaltyProgramId = program.Id,
            Code = code,
            Name = request.Name.Trim(),
            Kind = kind,
            PointsPerScan = request.PointsPerScan,
            StampsPerScan = request.StampsPerScan,
            VisitsPerScan = request.VisitsPerScan,
            PointsPerCurrencyUnit = request.PointsPerCurrencyUnit,
            MinSpend = request.MinSpend,
            MaxPerDay = request.MaxPerDay,
            Priority = request.Priority,
            IsActive = request.IsActive
        };

        _db.LoyaltyRules.Add(rule);
        await _db.SaveChangesAsync(cancellationToken);

        return Ok(ToDto(rule));
    }

    [HttpPost("{id:guid}/rewards")]
    [Authorize(Policy = PermissionPolicyProvider.Prefix + PermissionCatalog.RewardsWrite)]
    public async Task<ActionResult<RewardDto>> AddReward(Guid id, RewardRequest request, CancellationToken cancellationToken)
    {
        var program = await _db.LoyaltyPrograms.FirstOrDefaultAsync(p => p.Id == id, cancellationToken)
            ?? throw DomainException.NotFound("Loyalty program");

        if (!Enum.TryParse<RewardStatus>(request.Status, true, out var status))
            status = RewardStatus.Draft;

        if (request.CostPoints == 0 && request.CostStamps == 0)
            throw DomainException.Invalid("reward_mispriced", "A reward needs a points cost or a stamps cost.");

        var reward = new Reward
        {
            TenantId = _tenant.TenantId,
            LoyaltyProgramId = program.Id,
            Name = request.Name.Trim(),
            Description = request.Description,
            CostPoints = request.CostPoints,
            CostStamps = request.CostStamps,
            Status = status,
            InventoryCount = request.InventoryCount,
            PerCustomerLimit = request.PerCustomerLimit,
            ImageUrl = request.ImageUrl,
            ValidFrom = request.ValidFrom,
            ValidUntil = request.ValidUntil
        };

        _db.Rewards.Add(reward);
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.LogAsync("reward.created", nameof(Reward), reward.Id.ToString(), null, null, cancellationToken);

        return Ok(ToDto(reward));
    }

    [HttpGet("{id:guid}/rewards")]
    [Authorize(Policy = PermissionPolicyProvider.Prefix + PermissionCatalog.RewardsRead)]
    public async Task<ActionResult<IReadOnlyList<RewardDto>>> ListRewards(Guid id, CancellationToken cancellationToken)
    {
        if (!await _db.LoyaltyPrograms.AnyAsync(p => p.Id == id, cancellationToken))
            throw DomainException.NotFound("Loyalty program");

        var rewards = await _db.Rewards
            .Where(r => r.LoyaltyProgramId == id)
            .OrderBy(r => r.CostPoints)
            .ThenBy(r => r.CostStamps)
            .ToListAsync(cancellationToken);

        return Ok(rewards.Select(ToDto).ToList());
    }

    private static LoyaltyProgramDto ToDto(LoyaltyProgram p) => new(
        p.Id,
        p.Name,
        p.Description,
        p.Type.ToString(),
        p.Status.ToString(),
        p.IsDefault,
        p.StampGoal,
        p.BrandColorHex,
        p.TermsUrl,
        p.PointsExpiryDays,
        p.Rules.Select(ToDto).ToList(),
        p.Rewards.Select(ToDto).ToList(),
        p.CreatedAt);

    private static LoyaltyRuleDto ToDto(LoyaltyRule r) => new(
        r.Id, r.Code, r.Name, r.Kind.ToString(), r.PointsPerScan, r.StampsPerScan, r.VisitsPerScan,
        r.PointsPerCurrencyUnit, r.MinSpend, r.MaxPerDay, r.Priority, r.IsActive);

    private static RewardDto ToDto(Reward r) => new(
        r.Id, r.Name, r.Description, r.CostPoints, r.CostStamps, r.Status.ToString(),
        r.InventoryCount, r.PerCustomerLimit, r.ImageUrl, r.ValidFrom, r.ValidUntil);
}
