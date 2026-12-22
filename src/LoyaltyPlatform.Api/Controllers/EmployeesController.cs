using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc;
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
[Route("api/employees")]
[Authorize]
public sealed class EmployeesController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly UserManager<User> _users;
    private readonly ITenantContext _tenant;
    private readonly IClock _clock;

    public EmployeesController(AppDbContext db, UserManager<User> users, ITenantContext tenant, IClock clock)
    {
        _db = db;
        _users = users;
        _tenant = tenant;
        _clock = clock;
    }

    [HttpGet]
    [Authorize(Policy = PermissionPolicyProvider.Prefix + PermissionCatalog.EmployeesRead)]
    public async Task<ActionResult<IReadOnlyList<EmployeeDto>>> List(CancellationToken cancellationToken)
    {
        var employees = await _db.Employees
            .Include(e => e.User)
            .Include(e => e.Branch)
            .OrderBy(e => e.User!.FullName)
            .ToListAsync(cancellationToken);

        var result = new List<EmployeeDto>();
        foreach (var employee in employees)
            result.Add(await ToDtoAsync(employee, cancellationToken));

        return Ok(result);
    }

    [HttpPost]
    [Authorize(Policy = PermissionPolicyProvider.Prefix + PermissionCatalog.EmployeesWrite)]
    public async Task<ActionResult<EmployeeDto>> Create(CreateEmployeeRequest request, CancellationToken cancellationToken)
    {
        var email = request.Email.Trim().ToLowerInvariant();

        if (await _db.Users.IgnoreQueryFilters().AnyAsync(u => u.NormalizedEmail == email.ToUpperInvariant(), cancellationToken))
            throw DomainException.Conflict("email_taken", "An account with that email already exists.");

        var code = request.EmployeeCode.Trim().ToUpperInvariant();
        if (await _db.Employees.AnyAsync(e => e.EmployeeCode == code, cancellationToken))
            throw DomainException.Conflict("employee_code_taken", "Another employee already uses that code.");

        if (request.BranchId is not null &&
            !await _db.Branches.AnyAsync(b => b.Id == request.BranchId, cancellationToken))
            throw DomainException.NotFound("Branch");

        var password = request.Password ?? $"Tmp-{Guid.NewGuid():N}1Aa";

        var user = new User
        {
            Id = Guid.NewGuid(),
            TenantId = _tenant.TenantId,
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = request.FullName.Trim(),
            Status = UserStatus.Invited,
            PreferredLanguage = request.Language,
            CreatedAt = _clock.UtcNow
        };

        var created = await _users.CreateAsync(user, password);
        if (!created.Succeeded)
            throw DomainException.Invalid("weak_password", string.Join(" ", created.Errors.Select(e => e.Description)));

        var roles = request.Roles.Length == 0 ? new[] { PermissionCatalog.StaffRole } : request.Roles;
        foreach (var role in roles)
        {
            if (await _db.Roles.AnyAsync(r => r.Name == role, cancellationToken))
                await _users.AddToRoleAsync(user, role);
        }

        var employee = new Employee
        {
            TenantId = _tenant.TenantId,
            UserId = user.Id,
            BranchId = request.BranchId,
            JobTitle = request.JobTitle,
            EmployeeCode = code,
            IsActive = true,
            HiredAt = _clock.UtcNow
        };

        _db.Employees.Add(employee);
        await _db.SaveChangesAsync(cancellationToken);

        employee.User = user;
        return CreatedAtAction(nameof(List), null, await ToDtoAsync(employee, cancellationToken));
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = PermissionPolicyProvider.Prefix + PermissionCatalog.EmployeesWrite)]
    public async Task<ActionResult<EmployeeDto>> Update(Guid id, UpdateEmployeeRequest request, CancellationToken cancellationToken)
    {
        var employee = await _db.Employees.Include(e => e.User).Include(e => e.Branch)
            .FirstOrDefaultAsync(e => e.Id == id, cancellationToken)
            ?? throw DomainException.NotFound("Employee");

        employee.JobTitle = request.JobTitle;
        employee.BranchId = request.BranchId;
        employee.IsActive = request.IsActive;

        if (employee.User is not null)
            employee.User.FullName = request.FullName.Trim();

        await _db.SaveChangesAsync(cancellationToken);
        return Ok(await ToDtoAsync(employee, cancellationToken));
    }

    private async Task<EmployeeDto> ToDtoAsync(Employee employee, CancellationToken cancellationToken)
    {
        var roles = employee.User is null
            ? Array.Empty<string>()
            : (await _users.GetRolesAsync(employee.User)).ToArray();

        return new EmployeeDto(
            employee.Id,
            employee.UserId,
            employee.User?.FullName ?? string.Empty,
            employee.User?.Email ?? string.Empty,
            employee.EmployeeCode,
            employee.JobTitle,
            employee.BranchId,
            employee.Branch?.Name,
            employee.IsActive,
            roles);
    }
}
