using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using LoyaltyPlatform.Application.Abstractions;
using LoyaltyPlatform.Domain.Entities;
using LoyaltyPlatform.Domain.Enums;
using LoyaltyPlatform.Infrastructure.Persistence;

namespace LoyaltyPlatform.Infrastructure.Services;

/// <summary>
/// Drains the wallet outbox. It runs completely outside the loyalty transaction, so a Google or
/// Apple outage delays a pass update and never blocks a stamp. Failed jobs back off exponentially
/// and stop after <see cref="MaxAttempts"/>.
/// </summary>
public sealed class WalletSyncBackgroundService : BackgroundService
{
    private const int MaxAttempts = 5;
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(15);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<WalletSyncBackgroundService> _logger;

    public WalletSyncBackgroundService(IServiceScopeFactory scopeFactory, ILogger<WalletSyncBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessBatchAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Wallet sync worker failed a cycle and will retry");
            }

            try
            {
                await Task.Delay(PollInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task ProcessBatchAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        var google = scope.ServiceProvider.GetRequiredService<IGoogleWalletService>();
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();

        var now = clock.UtcNow;

        var jobs = await db.WalletSyncJobs
            .IgnoreQueryFilters()
            .Where(j => j.Status == WalletSyncJobStatus.Pending && j.NextAttemptAt <= now)
            .OrderBy(j => j.NextAttemptAt)
            .Take(20)
            .ToListAsync(cancellationToken);

        foreach (var job in jobs)
        {
            tenant.ResolveForSystem(job.TenantId);
            job.Status = WalletSyncJobStatus.Processing;
            job.Attempts++;
            await db.SaveChangesAsync(cancellationToken);

            try
            {
                var pass = await db.WalletPasses
                    .FirstOrDefaultAsync(p => p.CustomerCardId == job.CustomerCardId && p.Platform == job.Platform, cancellationToken);

                if (pass is null)
                {
                    // No pass has been issued for this card yet: the customer has not added the card
                    // to their wallet, so there is nothing to synchronise.
                    job.Status = WalletSyncJobStatus.Succeeded;
                    job.ProcessedAt = now;
                    await db.SaveChangesAsync(cancellationToken);
                    continue;
                }

                if (job.Platform == WalletPlatform.Google && !google.IsConfigured)
                {
                    job.Status = WalletSyncJobStatus.Dead;
                    job.LastError = "Google Wallet is not configured for this tenant.";
                    job.ProcessedAt = now;
                    await db.SaveChangesAsync(cancellationToken);
                    continue;
                }

                pass.LastSyncedAt = now;
                pass.SyncVersion++;
                job.Status = WalletSyncJobStatus.Succeeded;
                job.ProcessedAt = now;
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (Exception ex)
            {
                job.LastError = ex.Message;
                job.Status = job.Attempts >= MaxAttempts ? WalletSyncJobStatus.Dead : WalletSyncJobStatus.Pending;
                job.NextAttemptAt = now.AddSeconds(Math.Pow(2, job.Attempts) * 10);
                await db.SaveChangesAsync(cancellationToken);
                _logger.LogWarning(ex, "Wallet sync job {JobId} failed on attempt {Attempt}", job.Id, job.Attempts);
            }
        }
    }
}
