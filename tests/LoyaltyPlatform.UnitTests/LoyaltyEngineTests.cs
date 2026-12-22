using Microsoft.EntityFrameworkCore;
using LoyaltyPlatform.Application.Abstractions;
using LoyaltyPlatform.Application.Models;
using LoyaltyPlatform.Domain.Common;
using LoyaltyPlatform.Domain.Entities;
using LoyaltyPlatform.Domain.Enums;
using LoyaltyPlatform.Infrastructure.Persistence;
using LoyaltyPlatform.UnitTests.Support;
using Xunit;

namespace LoyaltyPlatform.UnitTests;

public sealed class LoyaltyEngineTests
{
    [Fact]
    public async Task A_scan_adds_a_stamp_and_writes_one_ledger_entry()
    {
        await using var db = new TestDatabase(Guid.NewGuid());
        var (_, card, _) = await db.SeedCardAsync();

        var result = await db.CreateEngine().EarnAsync(
            new LoyaltyOperationRequest { CustomerCardId = card.Id, Reference = "order-1" },
            CancellationToken.None);

        Assert.Equal(1, result.StampsDelta);
        Assert.Equal(1, result.StampsBalance);

        var entries = await db.Context.LoyaltyTransactions.Where(t => t.CustomerCardId == card.Id).ToListAsync();
        Assert.Single(entries);
        Assert.Equal(LoyaltyTransactionType.Stamp, entries[0].Type);
        Assert.Equal(1, entries[0].StampsBalanceAfter);
    }

    [Fact]
    public async Task The_same_idempotency_key_applies_once()
    {
        await using var db = new TestDatabase(Guid.NewGuid());
        var (_, card, _) = await db.SeedCardAsync();

        var engine = db.CreateEngine();
        var request = new LoyaltyOperationRequest
        {
            CustomerCardId = card.Id,
            Stamps = 2,
            IdempotencyKey = "scan-abc-123"
        };

        var first = await engine.EarnAsync(request, CancellationToken.None);
        var second = await engine.EarnAsync(request, CancellationToken.None);

        Assert.False(first.IsReplay);
        Assert.True(second.IsReplay);
        Assert.Equal(first.TransactionId, second.TransactionId);
        Assert.Equal(2, second.StampsBalance);

        var count = await db.Context.LoyaltyTransactions.CountAsync(t => t.CustomerCardId == card.Id);
        Assert.Equal(1, count);
    }

    [Fact]
    public async Task A_different_key_applies_again()
    {
        await using var db = new TestDatabase(Guid.NewGuid());
        var (_, card, _) = await db.SeedCardAsync();

        var engine = db.CreateEngine();
        await engine.EarnAsync(new LoyaltyOperationRequest { CustomerCardId = card.Id, Stamps = 1, IdempotencyKey = "a" }, CancellationToken.None);
        var second = await engine.EarnAsync(new LoyaltyOperationRequest { CustomerCardId = card.Id, Stamps = 1, IdempotencyKey = "b" }, CancellationToken.None);

        Assert.Equal(2, second.StampsBalance);
    }

    [Fact]
    public async Task The_balance_accumulates_and_reports_the_stamp_goal()
    {
        await using var db = new TestDatabase(Guid.NewGuid());
        var (_, card, _) = await db.SeedCardAsync(stampGoal: 3);

        var engine = db.CreateEngine();
        await engine.EarnAsync(new LoyaltyOperationRequest { CustomerCardId = card.Id }, CancellationToken.None);
        await engine.EarnAsync(new LoyaltyOperationRequest { CustomerCardId = card.Id }, CancellationToken.None);
        var third = await engine.EarnAsync(new LoyaltyOperationRequest { CustomerCardId = card.Id }, CancellationToken.None);

        Assert.Equal(3, third.StampsBalance);
        Assert.True(third.RewardReady);
    }

    [Fact]
    public async Task Redeeming_spends_the_balance_and_records_a_redemption()
    {
        await using var db = new TestDatabase(Guid.NewGuid());
        var (customer, card, program) = await db.SeedCardAsync();

        var reward = new Reward
        {
            TenantId = db.TenantId,
            LoyaltyProgramId = program.Id,
            Name = "Free coffee",
            CostStamps = 2,
            Status = RewardStatus.Active
        };

        db.Context.Rewards.Add(reward);
        await db.Context.SaveChangesAsync();

        var engine = db.CreateEngine();
        await engine.EarnAsync(new LoyaltyOperationRequest { CustomerCardId = card.Id, Stamps = 3 }, CancellationToken.None);

        var redemption = await engine.RedeemAsync(
            new LoyaltyOperationRequest { CustomerCardId = card.Id, RewardId = reward.Id },
            CancellationToken.None);

        Assert.Equal(-2, redemption.StampsDelta);
        Assert.Equal(1, redemption.StampsBalance);
        Assert.NotNull(redemption.RedemptionCode);

        var stored = await db.Context.RewardRedemptions.FirstAsync(r => r.CustomerId == customer.Id);
        Assert.Equal(RewardRedemptionStatus.Pending, stored.Status);
    }

    [Fact]
    public async Task Redeeming_without_enough_stamps_is_refused_and_nothing_is_written()
    {
        await using var db = new TestDatabase(Guid.NewGuid());
        var (_, card, program) = await db.SeedCardAsync();

        var reward = new Reward
        {
            TenantId = db.TenantId,
            LoyaltyProgramId = program.Id,
            Name = "Free coffee",
            CostStamps = 5,
            Status = RewardStatus.Active
        };

        db.Context.Rewards.Add(reward);
        await db.Context.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<DomainException>(() => db.CreateEngine().RedeemAsync(
            new LoyaltyOperationRequest { CustomerCardId = card.Id, RewardId = reward.Id },
            CancellationToken.None));

        Assert.Equal("insufficient_stamps", ex.Code);
        Assert.Equal(0, await db.Context.LoyaltyTransactions.CountAsync());
        Assert.Equal(0, await db.Context.RewardRedemptions.CountAsync());
    }

    [Fact]
    public async Task A_reversal_writes_a_compensating_entry_and_cannot_run_twice()
    {
        await using var db = new TestDatabase(Guid.NewGuid());
        var (_, card, _) = await db.SeedCardAsync();

        var engine = db.CreateEngine();
        var earned = await engine.EarnAsync(new LoyaltyOperationRequest { CustomerCardId = card.Id, Stamps = 2 }, CancellationToken.None);

        var reversal = await engine.ReverseAsync(earned.TransactionId, "Scanned the wrong customer", null, CancellationToken.None);

        Assert.Equal(-2, reversal.StampsDelta);
        Assert.Equal(0, reversal.StampsBalance);

        var entries = await db.Context.LoyaltyTransactions.Where(t => t.CustomerCardId == card.Id).ToListAsync();
        Assert.Equal(2, entries.Count);
        Assert.Contains(entries, t => t.Type == LoyaltyTransactionType.Reversal && t.ReversalOfTransactionId == earned.TransactionId);

        await Assert.ThrowsAsync<DomainException>(() =>
            engine.ReverseAsync(earned.TransactionId, "again", null, CancellationToken.None));
    }

    [Fact]
    public async Task The_ledger_is_append_only()
    {
        await using var db = new TestDatabase(Guid.NewGuid());
        var (_, card, _) = await db.SeedCardAsync();

        await db.CreateEngine().EarnAsync(new LoyaltyOperationRequest { CustomerCardId = card.Id }, CancellationToken.None);

        var entry = await db.Context.LoyaltyTransactions.FirstAsync(t => t.CustomerCardId == card.Id);
        entry.Note = "edited";

        await Assert.ThrowsAsync<InvalidOperationException>(() => db.Context.SaveChangesAsync());
    }

    [Fact]
    public async Task Another_tenant_sees_none_of_this_tenants_rows()
    {
        await using var db = new TestDatabase(Guid.NewGuid());
        var (_, card, _) = await db.SeedCardAsync();

        await db.CreateEngine().EarnAsync(new LoyaltyOperationRequest { CustomerCardId = card.Id }, CancellationToken.None);

        var otherTenant = new TenantContext();
        otherTenant.Resolve(Guid.NewGuid(), "other");

        await using var otherDb = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(db.Context.Database.GetDbConnection()).Options,
            otherTenant,
            db.Clock);

        Assert.Equal(0, await otherDb.CustomerCards.CountAsync());
        Assert.Equal(0, await otherDb.LoyaltyTransactions.CountAsync());
        Assert.Equal(0, await otherDb.Customers.CountAsync());

        // Without a resolved tenant the filter matches nothing at all: failing closed, not open.
        var noTenant = new TenantContext();
        await using var noTenantDb = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(db.Context.Database.GetDbConnection()).Options,
            noTenant,
            db.Clock);

        Assert.Equal(0, await noTenantDb.CustomerCards.CountAsync());
    }

    [Fact]
    public async Task The_ledger_row_carries_an_optimistic_concurrency_token()
    {
        await using var db = new TestDatabase(Guid.NewGuid());
        var (_, card, _) = await db.SeedCardAsync();

        await db.CreateEngine().EarnAsync(new LoyaltyOperationRequest { CustomerCardId = card.Id }, CancellationToken.None);

        var ledger = await db.Context.LoyaltyLedgers.FirstAsync(l => l.CustomerCardId == card.Id);
        Assert.True(ledger.Version >= 1);
    }

    [Fact]
    public async Task A_scan_queues_wallet_work_only_when_a_wallet_is_configured()
    {
        await using var db = new TestDatabase(Guid.NewGuid());
        var (_, card, _) = await db.SeedCardAsync();

        var engine = db.CreateEngine();
        await engine.EarnAsync(new LoyaltyOperationRequest { CustomerCardId = card.Id }, CancellationToken.None);

        Assert.Equal(0, await db.Context.WalletSyncJobs.CountAsync());

        db.Context.WalletIssuers.Add(new WalletIssuer
        {
            TenantId = db.TenantId,
            Platform = WalletPlatform.Google,
            Status = WalletIssuerStatus.Active
        });
        await db.Context.SaveChangesAsync();

        await engine.EarnAsync(new LoyaltyOperationRequest { CustomerCardId = card.Id }, CancellationToken.None);

        var job = await db.Context.WalletSyncJobs.FirstAsync();
        Assert.Equal(WalletPlatform.Google, job.Platform);
        Assert.Equal(WalletSyncJobStatus.Pending, job.Status);
    }
}
