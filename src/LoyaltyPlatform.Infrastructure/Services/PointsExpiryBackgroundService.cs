using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using LoyaltyPlatform.Application.Abstractions;
using LoyaltyPlatform.Domain.Enums;
using LoyaltyPlatform.Infrastructure.Persistence;

namespace LoyaltyPlatform.Infrastructure.Services;

/// <summary>
/// Applies points expiry periodically per tenant. It is a background job rather than a lazy check
/// on read, so a customer's balance does not silently change the moment they open their card.
/// </summary>
public sealed class PointsExpiryBackgroundService : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(6);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<PointsExpiryBackgroundService> _logger;

    public PointsExpiryBackgroundService(IServiceScopeFactory scopeFactory, ILogger<PointsExpiryBackgroundService> logger)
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
                using var scope = _scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var engine = scope.ServiceProvider.GetRequiredService<ILoyaltyEngine>();
                var clock = scope.ServiceProvider.GetRequiredService<IClock>();

                var tenants = await db.Tenants
                    .IgnoreQueryFilters()
                    .Where(t => t.Status == TenantStatus.Active)
                    .Select(t => t.Id)
                    .ToListAsync(stoppingToken);

                foreach (var tenantId in tenants)
                {
                    var touched = await engine.ExpireDuePointsAsync(tenantId, clock.UtcNow, stoppingToken);
                    if (touched > 0)
                        _logger.LogInformation("Expired points on {Count} cards for tenant {TenantId}", touched, tenantId);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Points expiry cycle failed and will retry");
            }

            try
            {
                await Task.Delay(Interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
