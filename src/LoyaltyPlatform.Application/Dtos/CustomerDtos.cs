using System.ComponentModel.DataAnnotations;

namespace LoyaltyPlatform.Application.Dtos;

public sealed class CreateCustomerRequest
{
    [Required, StringLength(120, MinimumLength = 2)]
    public string FullName { get; set; } = string.Empty;

    [Required, RegularExpression(@"^\+?[0-9]{8,15}$", ErrorMessage = "Phone must be 8-15 digits, optionally prefixed with +.")]
    public string Phone { get; set; } = string.Empty;

    [EmailAddress]
    public string? Email { get; set; }

    public DateOnly? DateOfBirth { get; set; }

    public string? Gender { get; set; }

    public string? Notes { get; set; }

    public Guid? LoyaltyProgramId { get; set; }
}

public sealed class UpdateCustomerRequest
{
    [Required, StringLength(120, MinimumLength = 2)]
    public string FullName { get; set; } = string.Empty;

    [EmailAddress]
    public string? Email { get; set; }

    public DateOnly? DateOfBirth { get; set; }

    public string? Gender { get; set; }

    public string? Notes { get; set; }

    public bool IsActive { get; set; } = true;
}

public sealed record CustomerCardDto(
    Guid Id,
    string CardNumber,
    Guid LoyaltyProgramId,
    string LoyaltyProgramName,
    string Status,
    int PointsBalance,
    int StampsBalance,
    int VisitsCount,
    DateTimeOffset IssuedAt,
    DateTimeOffset? LastScanAt);

public sealed record CustomerDto(
    Guid Id,
    string FullName,
    string Phone,
    string? Email,
    DateOnly? DateOfBirth,
    string? Gender,
    string? Notes,
    bool IsActive,
    bool SelfEnrolled,
    DateTimeOffset? LastVisitAt,
    DateTimeOffset CreatedAt,
    IReadOnlyList<CustomerCardDto> Cards);
