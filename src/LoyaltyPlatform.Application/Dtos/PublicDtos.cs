using System.ComponentModel.DataAnnotations;

namespace LoyaltyPlatform.Application.Dtos;

public sealed record PublicProgramDto(
    string TenantSlug,
    string BusinessName,
    string BrandName,
    string BrandColorHex,
    string AccentColorHex,
    string? LogoUrl,
    string ProgramName,
    string? ProgramDescription,
    string ProgramType,
    int StampGoal,
    bool AllowSelfEnrollment,
    string Language);

public sealed class EnrollRequest
{
    [Required, StringLength(120, MinimumLength = 2)]
    public string FullName { get; set; } = string.Empty;

    [Required, RegularExpression(@"^\+?[0-9]{8,15}$", ErrorMessage = "Phone must be 8-15 digits, optionally prefixed with +.")]
    public string Phone { get; set; } = string.Empty;

    [EmailAddress]
    public string? Email { get; set; }

    public bool AcceptTerms { get; set; } = true;
}

public sealed record EnrollResponse(
    string CardNumber,
    string CustomerName,
    string ProgramName,
    string? QrToken,
    DateTimeOffset? QrTokenExpiresAt,
    string? GoogleWalletSaveUrl,
    string? AppleWalletPassUrl);
