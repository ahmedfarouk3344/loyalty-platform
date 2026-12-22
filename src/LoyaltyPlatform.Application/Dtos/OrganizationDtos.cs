using System.ComponentModel.DataAnnotations;

namespace LoyaltyPlatform.Application.Dtos;

public sealed class BusinessUpdateRequest
{
    [Required, StringLength(120, MinimumLength = 2)]
    public string Name { get; set; } = string.Empty;

    [Required, EmailAddress]
    public string ContactEmail { get; set; } = string.Empty;

    public string? ContactPhone { get; set; }

    public string TimeZone { get; set; } = "Africa/Cairo";

    public string DefaultLanguage { get; set; } = "ar";
}

public sealed class TenantSettingsRequest
{
    [Required, StringLength(120, MinimumLength = 2)]
    public string BrandName { get; set; } = string.Empty;

    [RegularExpression("^#[0-9A-Fa-f]{6}$")]
    public string BrandColorHex { get; set; } = "#111827";

    [RegularExpression("^#[0-9A-Fa-f]{6}$")]
    public string AccentColorHex { get; set; } = "#F59E0B";

    public string? LogoUrl { get; set; }

    public string? WalletLogoUrl { get; set; }

    public string? WalletIconUrl { get; set; }

    public string? SupportEmail { get; set; }

    public string? SupportPhone { get; set; }

    [Range(15, 600)]
    public int QrTokenLifetimeSeconds { get; set; } = 60;

    public bool AllowSelfEnrollment { get; set; } = true;

    [Range(1, 3650)]
    public int? PointsExpiryDays { get; set; }

    [Range(1, 100)]
    public int MaxStampsPerScan { get; set; } = 5;

    [Range(1, 100000)]
    public int MaxPointsPerScan { get; set; } = 500;
}

public sealed record TenantSettingsDto(
    string BrandName,
    string BrandColorHex,
    string AccentColorHex,
    string? LogoUrl,
    string? WalletLogoUrl,
    string? WalletIconUrl,
    string? SupportEmail,
    string? SupportPhone,
    int QrTokenLifetimeSeconds,
    bool AllowSelfEnrollment,
    int? PointsExpiryDays,
    int MaxStampsPerScan,
    int MaxPointsPerScan);

public sealed record BusinessDto(
    Guid Id,
    string Name,
    string Slug,
    string Status,
    string ContactEmail,
    string? ContactPhone,
    string TimeZone,
    string DefaultLanguage,
    TenantSettingsDto? Settings,
    DateTimeOffset CreatedAt);

public sealed class BranchRequest
{
    [Required, StringLength(120, MinimumLength = 2)]
    public string Name { get; set; } = string.Empty;

    [Required, StringLength(20, MinimumLength = 1)]
    public string Code { get; set; } = string.Empty;

    public string? Address { get; set; }

    public string? City { get; set; }

    public string? Country { get; set; }

    public string? Phone { get; set; }

    public double? Latitude { get; set; }

    public double? Longitude { get; set; }

    public string TimeZone { get; set; } = "Africa/Cairo";

    public bool IsActive { get; set; } = true;
}

public sealed record BranchDto(
    Guid Id,
    string Name,
    string Code,
    string? Address,
    string? City,
    string? Country,
    string? Phone,
    double? Latitude,
    double? Longitude,
    string TimeZone,
    bool IsActive);

public sealed class CreateEmployeeRequest
{
    [Required, StringLength(120, MinimumLength = 2)]
    public string FullName { get; set; } = string.Empty;

    [Required, EmailAddress]
    public string Email { get; set; } = string.Empty;

    [MinLength(10)]
    public string? Password { get; set; }

    [Required, StringLength(20, MinimumLength = 1)]
    public string EmployeeCode { get; set; } = string.Empty;

    public string JobTitle { get; set; } = "Staff";

    public Guid? BranchId { get; set; }

    public string[] Roles { get; set; } = Array.Empty<string>();

    public string Language { get; set; } = "ar";
}

public sealed class UpdateEmployeeRequest
{
    [Required, StringLength(120, MinimumLength = 2)]
    public string FullName { get; set; } = string.Empty;

    public string JobTitle { get; set; } = "Staff";

    public Guid? BranchId { get; set; }

    public bool IsActive { get; set; } = true;

    public string[] Roles { get; set; } = Array.Empty<string>();
}

public sealed record EmployeeDto(
    Guid Id,
    Guid UserId,
    string FullName,
    string Email,
    string EmployeeCode,
    string JobTitle,
    Guid? BranchId,
    string? BranchName,
    bool IsActive,
    string[] Roles);
