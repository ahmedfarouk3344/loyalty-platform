using LoyaltyPlatform.Domain.Enums;

namespace LoyaltyPlatform.Application.Models;

/// <summary>Everything one scanner action asks the engine to do.</summary>
public sealed record LoyaltyOperationRequest
{
    public Guid CustomerCardId { get; init; }

    public Guid? BranchId { get; init; }

    public Guid? EmployeeId { get; init; }

    public int? Stamps { get; init; }

    public int? Points { get; init; }

    public int? Visits { get; init; }

    public decimal? Amount { get; init; }

    public Guid? RewardId { get; init; }

    public string? Reference { get; init; }

    public string? Note { get; init; }

    /// <summary>Client-supplied retry key. Two requests with the same key apply once.</summary>
    public string? IdempotencyKey { get; init; }
}

public sealed record LoyaltyOperationResult
{
    public Guid TransactionId { get; init; }

    public Guid CustomerCardId { get; init; }

    public string CardNumber { get; init; } = string.Empty;

    public int PointsDelta { get; init; }

    public int StampsDelta { get; init; }

    public int VisitsDelta { get; init; }

    public int PointsBalance { get; init; }

    public int StampsBalance { get; init; }

    public int VisitsCount { get; init; }

    public int StampGoal { get; init; }

    public bool RewardReady { get; init; }

    public Guid? RewardRedemptionId { get; init; }

    public string? RedemptionCode { get; init; }

    public DateTimeOffset OccurredAt { get; init; }

    /// <summary>True when the same idempotency key had already been applied.</summary>
    public bool IsReplay { get; init; }
}

public sealed record EarnInput(int? RequestedStamps, int? RequestedPoints, int? RequestedVisits, decimal? Amount);

public sealed record EarnResult(int Stamps, int Points, int Visits);

public sealed record ScannerCardView
{
    public Guid CustomerCardId { get; init; }

    public string CardNumber { get; init; } = string.Empty;

    public string CustomerName { get; init; } = string.Empty;

    public string? CustomerPhone { get; init; }

    public Guid ProgramId { get; init; }

    public string ProgramName { get; init; } = string.Empty;

    public LoyaltyProgramType ProgramType { get; init; }

    public int StampGoal { get; init; }

    public int PointsBalance { get; init; }

    public int StampsBalance { get; init; }

    public int VisitsCount { get; init; }

    public DateTimeOffset? LastScanAt { get; init; }

    public bool IsActive { get; init; }

    public IReadOnlyList<RewardView> RedeemableRewards { get; init; } = Array.Empty<RewardView>();
}

public sealed record RewardView
{
    public Guid Id { get; init; }

    public string Name { get; init; } = string.Empty;

    public int CostPoints { get; init; }

    public int CostStamps { get; init; }

    public bool IsAffordable { get; init; }
}
