namespace LoyaltyPlatform.Application.Abstractions;

public interface ICurrentUser
{
    Guid? UserId { get; }

    Guid TenantId { get; }

    string? Email { get; }

    bool IsAuthenticated { get; }

    IReadOnlyCollection<string> Roles { get; }

    IReadOnlyCollection<string> Permissions { get; }

    Guid? EmployeeId { get; }

    Guid? BranchId { get; }

    bool HasPermission(string permission);
}

public interface IClock
{
    DateTimeOffset UtcNow { get; }
}

public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
