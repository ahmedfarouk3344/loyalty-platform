using System.ComponentModel.DataAnnotations;

namespace LoyaltyPlatform.Application.Dtos;

public sealed class LoyaltyProgramRequest
{
    [Required, StringLength(120, MinimumLength = 2)]
    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    /// <summary>"Stamp", "Points" or "Visit".</summary>
    [Required]
    public string Type { get; set; } = "Stamp";

    public string Status { get; set; } = "Draft";

    public bool IsDefault { get; set; }

    [Range(0, 100)]
    public int StampGoal { get; set; } = 10;

    [RegularExpression("^#[0-9A-Fa-f]{6}$")]
    public string BrandColorHex { get; set; } = "#111827";

    public string? TermsUrl { get; set; }

    [Range(1, 3650)]
    public int? PointsExpiryDays { get; set; }
}

public sealed class LoyaltyRuleRequest
{
    [Required, StringLength(60, MinimumLength = 2)]
    public string Code { get; set; } = string.Empty;

    [Required, StringLength(120, MinimumLength = 2)]
    public string Name { get; set; } = string.Empty;

    public string Kind { get; set; } = "EarnPerScan";

    [Range(0, 100000)]
    public int PointsPerScan { get; set; }

    [Range(0, 1000)]
    public int StampsPerScan { get; set; } = 1;

    [Range(0, 100)]
    public int VisitsPerScan { get; set; } = 1;

    [Range(0, 1000000)]
    public decimal PointsPerCurrencyUnit { get; set; }

    public decimal? MinSpend { get; set; }

    [Range(0, 1000)]
    public int? MaxPerDay { get; set; }

    public int Priority { get; set; }

    public bool IsActive { get; set; } = true;
}

public sealed class RewardRequest
{
    [Required, StringLength(120, MinimumLength = 2)]
    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    [Range(0, 1000000)]
    public int CostPoints { get; set; }

    [Range(0, 10000)]
    public int CostStamps { get; set; }

    public string Status { get; set; } = "Draft";

    [Range(0, 1000000)]
    public int? InventoryCount { get; set; }

    [Range(0, 1000)]
    public int? PerCustomerLimit { get; set; }

    public string? ImageUrl { get; set; }

    public DateTimeOffset? ValidFrom { get; set; }

    public DateTimeOffset? ValidUntil { get; set; }
}

public sealed record LoyaltyRuleDto(
    Guid Id,
    string Code,
    string Name,
    string Kind,
    int PointsPerScan,
    int StampsPerScan,
    int VisitsPerScan,
    decimal PointsPerCurrencyUnit,
    decimal? MinSpend,
    int? MaxPerDay,
    int Priority,
    bool IsActive);

public sealed record RewardDto(
    Guid Id,
    string Name,
    string? Description,
    int CostPoints,
    int CostStamps,
    string Status,
    int? InventoryCount,
    int? PerCustomerLimit,
    string? ImageUrl,
    DateTimeOffset? ValidFrom,
    DateTimeOffset? ValidUntil);

public sealed record LoyaltyProgramDto(
    Guid Id,
    string Name,
    string? Description,
    string Type,
    string Status,
    bool IsDefault,
    int StampGoal,
    string BrandColorHex,
    string? TermsUrl,
    int? PointsExpiryDays,
    IReadOnlyList<LoyaltyRuleDto> Rules,
    IReadOnlyList<RewardDto> Rewards,
    DateTimeOffset CreatedAt);
