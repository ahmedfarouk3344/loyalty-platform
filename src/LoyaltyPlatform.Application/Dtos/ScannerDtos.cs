using System.ComponentModel.DataAnnotations;
using LoyaltyPlatform.Application.Models;

namespace LoyaltyPlatform.Application.Dtos;

public sealed class ValidateQrRequest
{
    /// <summary>The token scanned off the customer's wallet pass. Signed, short-lived, single-use.</summary>
    [Required]
    public string Token { get; set; } = string.Empty;

    public Guid? BranchId { get; set; }
}

public sealed class ScannerLookupRequest
{
    /// <summary>Manual fallback: the customer's phone number or the card number printed under the QR.</summary>
    [Required]
    public string Query { get; set; } = string.Empty;
}

public sealed class StampRequest
{
    public string? Token { get; set; }

    public string? CardNumber { get; set; }

    [Range(0, 100)]
    public int? Stamps { get; set; }

    [Range(0, 100000)]
    public int? Points { get; set; }

    [Range(0, 100)]
    public int? Visits { get; set; }

    [Range(0, 1000000)]
    public decimal? Amount { get; set; }

    public Guid? BranchId { get; set; }

    [StringLength(120)]
    public string? Reference { get; set; }

    /// <summary>Retry key. The same key applies the operation once.</summary>
    [StringLength(120)]
    public string? IdempotencyKey { get; set; }
}

public sealed class RedeemRequest
{
    public string? Token { get; set; }

    /// <summary>Manual fallback when the customer's screen cannot be scanned.</summary>
    public string? CardNumber { get; set; }

    [Required]
    public Guid RewardId { get; set; }

    public Guid? BranchId { get; set; }

    [StringLength(120)]
    public string? IdempotencyKey { get; set; }
}

public sealed record ScannerCardResponse(
    Guid CustomerCardId,
    string CardNumber,
    string CustomerName,
    string? CustomerPhone,
    Guid ProgramId,
    string ProgramName,
    string ProgramType,
    int StampGoal,
    int PointsBalance,
    int StampsBalance,
    int VisitsCount,
    DateTimeOffset? LastScanAt,
    bool IsActive,
    IReadOnlyList<RewardView> RedeemableRewards)
{
    public static ScannerCardResponse From(ScannerCardView view) => new(
        view.CustomerCardId,
        view.CardNumber,
        view.CustomerName,
        view.CustomerPhone,
        view.ProgramId,
        view.ProgramName,
        view.ProgramType.ToString(),
        view.StampGoal,
        view.PointsBalance,
        view.StampsBalance,
        view.VisitsCount,
        view.LastScanAt,
        view.IsActive,
        view.RedeemableRewards);
}

public sealed record OperationResponse(
    Guid TransactionId,
    string CardNumber,
    int PointsDelta,
    int StampsDelta,
    int VisitsDelta,
    int PointsBalance,
    int StampsBalance,
    int VisitsCount,
    int StampGoal,
    bool RewardReady,
    Guid? RewardRedemptionId,
    string? RedemptionCode,
    DateTimeOffset OccurredAt,
    bool IsReplay)
{
    public static OperationResponse From(LoyaltyOperationResult result) => new(
        result.TransactionId,
        result.CardNumber,
        result.PointsDelta,
        result.StampsDelta,
        result.VisitsDelta,
        result.PointsBalance,
        result.StampsBalance,
        result.VisitsCount,
        result.StampGoal,
        result.RewardReady,
        result.RewardRedemptionId,
        result.RedemptionCode,
        result.OccurredAt,
        result.IsReplay);
}
