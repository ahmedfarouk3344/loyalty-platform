using Microsoft.EntityFrameworkCore;
using LoyaltyPlatform.Application.Abstractions;
using LoyaltyPlatform.Domain.Entities;
using LoyaltyPlatform.Domain.Enums;
using LoyaltyPlatform.Infrastructure.Persistence;

namespace LoyaltyPlatform.Infrastructure.Services;

/// <summary>
/// Writes the wallet outbox rows. It does not send anything: it only adds tracked entities to the
/// caller's unit of work, so the rows commit or roll back with the ledger entry that caused them.
/// </summary>
public sealed class WalletSyncOutbox : IWalletSyncOutbox
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenant;

    public WalletSyncOutbox(AppDbContext db, ITenantContext tenant)
    {
        _db = db;
        _tenant = tenant;
    }

    public async Task EnqueueAsync(Guid customerCardId, CancellationToken cancellationToken)
    {
        if (!_tenant.IsResolved)
            return;

        var platforms = await _db.WalletIssuers
            .Where(w => w.Status != WalletIssuerStatus.NotConfigured)
            .Select(w => w.Platform)
            .ToListAsync(cancellationToken);

        // Nothing is configured yet: no outbox rows, no failed jobs, no noise.
        if (platforms.Count == 0)
            return;

        foreach (var platform in platforms.Distinct())
        {
            _db.WalletSyncJobs.Add(new WalletSyncJob
            {
                TenantId = _tenant.TenantId,
                CustomerCardId = customerCardId,
                Platform = platform,
                Operation = WalletSyncOperation.Update,
                Status = WalletSyncJobStatus.Pending
            });
        }
    }
}
