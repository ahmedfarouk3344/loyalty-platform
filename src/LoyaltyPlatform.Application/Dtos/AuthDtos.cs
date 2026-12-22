using System.ComponentModel.DataAnnotations;

namespace LoyaltyPlatform.Application.Dtos;

public sealed class RegisterTenantRequest
{
    [Required, StringLength(120, MinimumLength = 2)]
    public string BusinessName { get; set; } = string.Empty;

    [Required, RegularExpression("^[a-z0-9][a-z0-9-]{1,48}[a-z0-9]$",
        ErrorMessage = "Slug must be lowercase letters, digits and hyphens, 3-50 characters.")]
    public string Slug { get; set; } = string.Empty;

    [Required, StringLength(120, MinimumLength = 2)]
    public string OwnerFullName { get; set; } = string.Empty;

    [Required, EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required, MinLength(10)]
    public string Password { get; set; } = string.Empty;

    public string? Phone { get; set; }

    public string Language { get; set; } = "ar";

    public string TimeZone { get; set; } = "Africa/Cairo";
}

public sealed class ChangePasswordRequest
{
    [Required]
    public string CurrentPassword { get; set; } = string.Empty;

    [Required, StringLength(128, MinimumLength = 10)]
    public string NewPassword { get; set; } = string.Empty;
}

public sealed class LoginRequest
{
    [Required, EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required]
    public string Password { get; set; } = string.Empty;
}

public sealed class RefreshRequest
{
    [Required]
    public string RefreshToken { get; set; } = string.Empty;
}

public sealed class LogoutRequest
{
    public string? RefreshToken { get; set; }
}

public sealed record AuthUserDto(
    Guid Id,
    string Email,
    string FullName,
    bool IsTenantOwner,
    string[] Roles,
    string[] Permissions,
    Guid? EmployeeId,
    Guid? BranchId);

public sealed record AuthTenantDto(Guid Id, string Name, string Slug, string DefaultLanguage, string TimeZone);

public sealed record AuthResponse(
    string AccessToken,
    int ExpiresInSeconds,
    string RefreshToken,
    AuthUserDto User,
    AuthTenantDto Tenant);
