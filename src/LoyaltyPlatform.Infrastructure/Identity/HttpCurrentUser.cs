using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using LoyaltyPlatform.Application.Abstractions;

namespace LoyaltyPlatform.Infrastructure.Identity;

/// <summary>Reads the caller's identity from the validated JWT, never from the request body.</summary>
public sealed class HttpCurrentUser : ICurrentUser
{
    private readonly IHttpContextAccessor _accessor;

    public HttpCurrentUser(IHttpContextAccessor accessor) => _accessor = accessor;

    private ClaimsPrincipal? Principal => _accessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated ?? false;

    public Guid? UserId
    {
        get
        {
            var value = Find("sub") ?? Principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            return Guid.TryParse(value, out var id) ? id : null;
        }
    }

    public Guid TenantId
    {
        get
        {
            var value = Find("tenant_id");
            return Guid.TryParse(value, out var id) ? id : Guid.Empty;
        }
    }

    public string? Email => Find("email") ?? Principal?.FindFirst(ClaimTypes.Email)?.Value;

    public IReadOnlyCollection<string> Roles => Principal?.FindAll("role").Select(c => c.Value).ToArray()
        ?? Array.Empty<string>();

    public IReadOnlyCollection<string> Permissions => Principal?.FindAll("perm").Select(c => c.Value).ToArray()
        ?? Array.Empty<string>();

    public Guid? EmployeeId
    {
        get
        {
            var value = Find("employee_id");
            return Guid.TryParse(value, out var id) ? id : null;
        }
    }

    public Guid? BranchId
    {
        get
        {
            var value = Find("branch_id");
            return Guid.TryParse(value, out var id) ? id : null;
        }
    }

    public bool HasPermission(string permission) => Permissions.Contains(permission, StringComparer.Ordinal);

    private string? Find(string type) => Principal?.FindFirst(type)?.Value;
}
