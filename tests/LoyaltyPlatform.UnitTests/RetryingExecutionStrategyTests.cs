using Microsoft.EntityFrameworkCore;
using LoyaltyPlatform.Application.Models;
using LoyaltyPlatform.UnitTests.Support;
using Xunit;

namespace LoyaltyPlatform.UnitTests;

/// <summary>
/// Production runs on PostgreSQL, where the provider registers a retrying execution strategy.
/// Such a strategy refuses a user-initiated transaction unless the work runs inside it, which broke
/// every stamp and redeem call in the deployed API while the SQLite tests stayed green.
/// </summary>
public sealed class RetryingExecutionStrategyTests
{
    [Fact]
    public async Task A_scan_commits_its_transaction_inside_the_provider_execution_strategy()
    {
        var strategy = new SpyRetryingExecutionStrategy();
        await using var db = new TestDatabase(Guid.NewGuid(), strategy);
        var (_, card, _) = await db.SeedCardAsync();

        var result = await db.CreateEngine().EarnAsync(
            new LoyaltyOperationRequest { CustomerCardId = card.Id, Reference = "order-retry-1" },
            CancellationToken.None);

        Assert.Equal(1, result.StampsDelta);
        Assert.Equal(1, result.StampsBalance);
        Assert.Equal(1, await db.Context.LoyaltyTransactions.CountAsync(t => t.CustomerCardId == card.Id));

        // The commit has to go through the strategy the provider hands out; bypassing it is what
        // throws against Npgsql.
        Assert.True(strategy.Executions > 0, "the scan must run its transaction inside the execution strategy");
    }
}
