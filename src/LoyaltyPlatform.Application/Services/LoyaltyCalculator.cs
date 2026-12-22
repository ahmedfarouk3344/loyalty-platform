using LoyaltyPlatform.Application.Models;
using LoyaltyPlatform.Domain.Common;
using LoyaltyPlatform.Domain.Entities;
using LoyaltyPlatform.Domain.Enums;

namespace LoyaltyPlatform.Application.Services;

/// <summary>
/// The pure arithmetic of earning. No database, no clock, no HTTP: given a program, its rules and
/// what the scanner asked for, it says exactly how many stamps, points and visits to grant.
/// Every branch here is covered by unit tests.
/// </summary>
public static class LoyaltyCalculator
{
    /// <summary>
    /// Works out the deltas for one scan. Explicit amounts from the scanner are capped by the
    /// tenant limits; when the scanner asks for nothing, the program's rules decide.
    /// </summary>
    public static EarnResult ComputeEarn(
        LoyaltyProgram program,
        IReadOnlyCollection<LoyaltyRule> rules,
        EarnInput input,
        int maxStampsPerScan,
        int maxPointsPerScan)
    {
        Guard.NotNull(program, nameof(program));

        var active = (rules ?? Array.Empty<LoyaltyRule>())
            .Where(r => r.IsActive)
            .OrderBy(r => r.Priority)
            .ToList();

        var stamps = 0;
        var points = 0;
        var visits = 0;

        switch (program.Type)
        {
            case LoyaltyProgramType.Stamp:
                stamps = input.RequestedStamps ?? RuleStamps(active);
                break;

            case LoyaltyProgramType.Points:
                points = input.RequestedPoints ?? RulePoints(active, input.Amount);
                break;

            case LoyaltyProgramType.Visit:
                visits = input.RequestedVisits ?? RuleVisits(active);
                break;
        }

        // A scanner may combine: a points program that also counts visits, for example.
        if (input.RequestedStamps is not null && program.Type != LoyaltyProgramType.Stamp)
            stamps = input.RequestedStamps.Value;
        if (input.RequestedPoints is not null && program.Type != LoyaltyProgramType.Points)
            points = input.RequestedPoints.Value;
        if (input.RequestedVisits is not null && program.Type != LoyaltyProgramType.Visit)
            visits = input.RequestedVisits.Value;

        if (stamps < 0 || points < 0 || visits < 0)
            throw new DomainException("invalid_amount", "Stamps, points and visits cannot be negative.");

        stamps = Math.Min(stamps, Math.Max(0, maxStampsPerScan));
        points = Math.Min(points, Math.Max(0, maxPointsPerScan));

        return new EarnResult(stamps, points, visits);
    }

    private static int RuleStamps(IReadOnlyCollection<LoyaltyRule> rules)
    {
        var total = rules.Where(r => r.Kind is LoyaltyRuleKind.EarnPerScan or LoyaltyRuleKind.Bonus).Sum(r => r.StampsPerScan);
        return total > 0 ? total : 1;
    }

    private static int RulePoints(IReadOnlyCollection<LoyaltyRule> rules, decimal? amount)
    {
        var total = rules.Where(r => r.Kind == LoyaltyRuleKind.EarnPerScan).Sum(r => r.PointsPerScan);

        if (amount is > 0)
        {
            foreach (var rule in rules.Where(r => r.Kind == LoyaltyRuleKind.EarnPerAmount))
            {
                if (rule.MinSpend is not null && amount.Value < rule.MinSpend.Value)
                    continue;
                if (rule.PointsPerCurrencyUnit <= 0)
                    continue;

                total += (int)Math.Floor(amount.Value * rule.PointsPerCurrencyUnit);
            }
        }

        return total;
    }

    private static int RuleVisits(IReadOnlyCollection<LoyaltyRule> rules)
    {
        var total = rules.Where(r => r.Kind is LoyaltyRuleKind.VisitThreshold or LoyaltyRuleKind.EarnPerScan)
            .Sum(r => Math.Max(1, r.VisitsPerScan));
        return total > 0 ? 1 : 1;
    }

    /// <summary>Whether a card may spend its balance on a reward right now.</summary>
    public static RedemptionCheck CheckRedemption(
        Reward reward,
        int pointsBalance,
        int stampsBalance,
        int alreadyRedeemedByCustomer,
        int? inventoryRemaining,
        DateTimeOffset now)
    {
        Guard.NotNull(reward, nameof(reward));

        if (reward.Status != RewardStatus.Active)
            return RedemptionCheck.No("reward_inactive", "This reward is not available.");

        if (reward.ValidFrom is not null && now < reward.ValidFrom.Value)
            return RedemptionCheck.No("reward_not_started", "This reward is not available yet.");

        if (reward.ValidUntil is not null && now > reward.ValidUntil.Value)
            return RedemptionCheck.No("reward_expired", "This reward has expired.");

        if (inventoryRemaining is <= 0)
            return RedemptionCheck.No("reward_out_of_stock", "This reward is out of stock.");

        if (reward.PerCustomerLimit is not null && alreadyRedeemedByCustomer >= reward.PerCustomerLimit.Value)
            return RedemptionCheck.No("reward_limit_reached", "This customer has reached the limit for this reward.");

        if (reward.CostPoints > 0 && pointsBalance < reward.CostPoints)
            return RedemptionCheck.No("insufficient_points", "Not enough points for this reward.");

        if (reward.CostStamps > 0 && stampsBalance < reward.CostStamps)
            return RedemptionCheck.No("insufficient_stamps", "Not enough stamps for this reward.");

        if (reward.CostPoints == 0 && reward.CostStamps == 0)
            return RedemptionCheck.No("reward_mispriced", "This reward has no cost configured.");

        return RedemptionCheck.Yes();
    }

    /// <summary>
    /// Applies a balance change and returns the new balance. A balance can never go below zero:
    /// a spend larger than the balance is a bug or an attack, not an overdraft.
    /// </summary>
    public static int ApplyDelta(int balance, int delta, string what)
    {
        var next = (long)balance + delta;
        if (next < 0)
            throw new DomainException("insufficient_balance", $"The card does not have enough {what}.");
        if (next > int.MaxValue)
            throw new DomainException("balance_overflow", $"The {what} balance would overflow.");
        return (int)next;
    }
}

public sealed record RedemptionCheck(bool Allowed, string? Code, string? Message)
{
    public static RedemptionCheck Yes() => new(true, null, null);

    public static RedemptionCheck No(string code, string message) => new(false, code, message);
}
