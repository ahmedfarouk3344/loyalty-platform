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
[Route("api/branches")]
[Authorize]
public sealed class BranchesController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenant;

    public BranchesController(AppDbContext db, ITenantContext tenant)
    {
        _db = db;
        _tenant = tenant;
    }

    [HttpGet]
    [Authorize(Policy = PermissionPolicyProvider.Prefix + PermissionCatalog.BranchesRead)]
    public async Task<ActionResult<IReadOnlyList<BranchDto>>> List(CancellationToken cancellationToken)
    {
        var branches = await _db.Branches.OrderBy(b => b.Name).ToListAsync(cancellationToken);
        return Ok(branches.Select(ToDto).ToList());
    }

    [HttpGet("{id:guid}")]
    [Authorize(Policy = PermissionPolicyProvider.Prefix + PermissionCatalog.BranchesRead)]
    public async Task<ActionResult<BranchDto>> Get(Guid id, CancellationToken cancellationToken)
    {
        var branch = await _db.Branches.FirstOrDefaultAsync(b => b.Id == id, cancellationToken)
            ?? throw DomainException.NotFound("Branch");

        return Ok(ToDto(branch));
    }

    [HttpPost]
    [Authorize(Policy = PermissionPolicyProvider.Prefix + PermissionCatalog.BranchesWrite)]
    public async Task<ActionResult<BranchDto>> Create(BranchRequest request, CancellationToken cancellationToken)
    {
        var code = request.Code.Trim().ToUpperInvariant();

        if (await _db.Branches.AnyAsync(b => b.Code == code, cancellationToken))
            throw DomainException.Conflict("branch_code_taken", "Another branch already uses that code.");

        var branch = new Branch
        {
            TenantId = _tenant.TenantId,
            Name = request.Name.Trim(),
            Code = code,
            Address = request.Address,
            City = request.City,
            Country = request.Country,
            Phone = request.Phone,
            Latitude = request.Latitude,
            Longitude = request.Longitude,
            TimeZone = request.TimeZone,
            IsActive = request.IsActive
        };

        _db.Branches.Add(branch);
        await _db.SaveChangesAsync(cancellationToken);

        return CreatedAtAction(nameof(Get), new { id = branch.Id }, ToDto(branch));
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = PermissionPolicyProvider.Prefix + PermissionCatalog.BranchesWrite)]
    public async Task<ActionResult<BranchDto>> Update(Guid id, BranchRequest request, CancellationToken cancellationToken)
    {
        var branch = await _db.Branches.FirstOrDefaultAsync(b => b.Id == id, cancellationToken)
            ?? throw DomainException.NotFound("Branch");

        var code = request.Code.Trim().ToUpperInvariant();
        if (await _db.Branches.AnyAsync(b => b.Code == code && b.Id != id, cancellationToken))
            throw DomainException.Conflict("branch_code_taken", "Another branch already uses that code.");

        branch.Name = request.Name.Trim();
        branch.Code = code;
        branch.Address = request.Address;
        branch.City = request.City;
        branch.Country = request.Country;
        branch.Phone = request.Phone;
        branch.Latitude = request.Latitude;
        branch.Longitude = request.Longitude;
        branch.TimeZone = request.TimeZone;
        branch.IsActive = request.IsActive;

        await _db.SaveChangesAsync(cancellationToken);
        return Ok(ToDto(branch));
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = PermissionPolicyProvider.Prefix + PermissionCatalog.BranchesWrite)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var branch = await _db.Branches.FirstOrDefaultAsync(b => b.Id == id, cancellationToken)
            ?? throw DomainException.NotFound("Branch");

        branch.IsActive = false;
        await _db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    private static BranchDto ToDto(Branch b) => new(
        b.Id, b.Name, b.Code, b.Address, b.City, b.Country, b.Phone, b.Latitude, b.Longitude, b.TimeZone, b.IsActive);
}
