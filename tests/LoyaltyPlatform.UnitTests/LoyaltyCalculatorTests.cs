using LoyaltyPlatform.Application.Models;
using LoyaltyPlatform.Application.Services;
using LoyaltyPlatform.Domain.Common;
using LoyaltyPlatform.Domain.Entities;
using LoyaltyPlatform.Domain.Enums;
using Xunit;

namespace LoyaltyPlatform.UnitTests;

public sealed class LoyaltyCalculatorTests
{
    private static LoyaltyProgram Program(LoyaltyProgramType type, int stampGoal = 10) => new()
    {
        Id = Guid.NewGuid(),
        Name = "P",
        Type = type,
        StampGoal = stampGoal
    };

    [Fact]
    public void Stamp_program_grants_one_stamp_by_default()
    {
        var result = LoyaltyCalculator.ComputeEarn(
            Program(LoyaltyProgramType.Stamp),
            Array.Empty<LoyaltyRule>(),
            new EarnInput(null, null, null, null),
            maxStampsPerScan: 5,
            maxPointsPerScan: 500);

        Assert.Equal(1, result.Stamps);
        Assert.Equal(0, result.Points);
    }

    [Fact]
    public void Stamp_program_sums_active_rules_and_ignores_inactive_ones()
    {
        var rules = new List<LoyaltyRule>
        {
            new() { Kind = LoyaltyRuleKind.EarnPerScan, StampsPerScan = 2, IsActive = true },
            new() { Kind = LoyaltyRuleKind.Bonus, StampsPerScan = 1, IsActive = true },
            new() { Kind = LoyaltyRuleKind.EarnPerScan, StampsPerScan = 9, IsActive = false }
        };

        var result = LoyaltyCalculator.ComputeEarn(
            Program(LoyaltyProgramType.Stamp), rules, new EarnInput(null, null, null, null), 10, 500);

        Assert.Equal(3, result.Stamps);
    }

    [Fact]
    public void Requested_stamps_are_capped_by_the_tenant_limit()
    {
        var result = LoyaltyCalculator.ComputeEarn(
            Program(LoyaltyProgramType.Stamp),
            Array.Empty<LoyaltyRule>(),
            new EarnInput(50, null, null, null),
            maxStampsPerScan: 5,
            maxPointsPerScan: 500);

        Assert.Equal(5, result.Stamps);
    }

    [Fact]
    public void Points_program_awards_points_per_currency_unit_above_the_minimum_spend()
    {
        var rules = new List<LoyaltyRule>
        {
            new() { Kind = LoyaltyRuleKind.EarnPerAmount, PointsPerCurrencyUnit = 2m, MinSpend = 50m, IsActive = true }
        };

        var belowMinimum = LoyaltyCalculator.ComputeEarn(
            Program(LoyaltyProgramType.Points), rules, new EarnInput(null, null, null, 40m), 5, 500);

        var atMinimum = LoyaltyCalculator.ComputeEarn(
            Program(LoyaltyProgramType.Points), rules, new EarnInput(null, null, null, 120m), 5, 500);

        Assert.Equal(0, belowMinimum.Points);
        Assert.Equal(240, atMinimum.Points);
    }

    [Fact]
    public void Points_are_capped_by_the_tenant_limit()
    {
        var rules = new List<LoyaltyRule>
        {
            new() { Kind = LoyaltyRuleKind.EarnPerAmount, PointsPerCurrencyUnit = 100m, IsActive = true }
        };

        var result = LoyaltyCalculator.ComputeEarn(
            Program(LoyaltyProgramType.Points), rules, new EarnInput(null, null, null, 500m), 5, 500);

        Assert.Equal(500, result.Points);
    }

    [Fact]
    public void Negative_amounts_are_rejected()
    {
        var ex = Assert.Throws<DomainException>(() => LoyaltyCalculator.ComputeEarn(
            Program(LoyaltyProgramType.Stamp),
            Array.Empty<LoyaltyRule>(),
            new EarnInput(-1, null, null, null),
            5, 500));

        Assert.Equal("invalid_amount", ex.Code);
    }

    [Fact]
    public void Balance_can_never_go_negative()
    {
        var ex = Assert.Throws<DomainException>(() => LoyaltyCalculator.ApplyDelta(3, -5, "stamps"));
        Assert.Equal("insufficient_balance", ex.Code);

        Assert.Equal(0, LoyaltyCalculator.ApplyDelta(5, -5, "stamps"));
    }

    [Fact]
    public void Redemption_requires_enough_points()
    {
        var reward = new Reward { Status = RewardStatus.Active, CostPoints = 100, Name = "Coffee" };

        var check = LoyaltyCalculator.CheckRedemption(reward, 40, 0, 0, null, DateTimeOffset.UtcNow);

        Assert.False(check.Allowed);
        Assert.Equal("insufficient_points", check.Code);
    }

    [Fact]
    public void Redemption_is_refused_when_the_reward_is_out_of_stock()
    {
        var reward = new Reward { Status = RewardStatus.Active, CostPoints = 10, Name = "Coffee" };

        var check = LoyaltyCalculator.CheckRedemption(reward, 100, 0, 0, inventoryRemaining: 0, DateTimeOffset.UtcNow);

        Assert.False(check.Allowed);
        Assert.Equal("reward_out_of_stock", check.Code);
    }

    [Fact]
    public void Redemption_respects_the_per_customer_limit()
    {
        var reward = new Reward { Status = RewardStatus.Active, CostStamps = 5, PerCustomerLimit = 2, Name = "Free coffee" };

        var check = LoyaltyCalculator.CheckRedemption(reward, 0, 10, alreadyRedeemedByCustomer: 2, null, DateTimeOffset.UtcNow);

        Assert.False(check.Allowed);
        Assert.Equal("reward_limit_reached", check.Code);
    }

    [Fact]
    public void Redemption_succeeds_with_enough_stamps()
    {
        var reward = new Reward { Status = RewardStatus.Active, CostStamps = 5, Name = "Free coffee" };

        var check = LoyaltyCalculator.CheckRedemption(reward, 0, 10, 0, null, DateTimeOffset.UtcNow);

        Assert.True(check.Allowed);
    }
}
