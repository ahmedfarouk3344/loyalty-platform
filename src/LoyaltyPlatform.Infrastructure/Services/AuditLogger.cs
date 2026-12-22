using LoyaltyPlatform.Application.Abstractions;
using LoyaltyPlatform.Domain.Entities;
using LoyaltyPlatform.Infrastructure.Persistence;

namespace LoyaltyPlatform.Infrastructure.Services;

public sealed class AuditLogger : IAuditLogger
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly ICurrentUser _user;
    private readonly IClock _clock;

    public AuditLogger(AppDbContext db, ITenantContext tenant, ICurrentUser user, IClock clock)
    {
        _db = db;
        _tenant = tenant;
        _user = user;
        _clock = clock;
    }

    public async Task LogAsync(string action, string entityType, string? entityId, string? beforeJson, string? afterJson, CancellationToken cancellationToken)
    {
        if (!_tenant.IsResolved)
            return;

        _db.AuditLogs.Add(new AuditLog
        {
            TenantId = _tenant.TenantId,
            ActorUserId = _user.UserId,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            BeforeJson = beforeJson,
            AfterJson = afterJson,
            OccurredAt = _clock.UtcNow
        });

        await _db.SaveChangesAsync(cancellationToken);
    }
}
