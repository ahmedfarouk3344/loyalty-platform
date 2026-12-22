using LoyaltyPlatform.Domain.Common;

namespace LoyaltyPlatform.Domain.Entities;

public class Branch : TenantEntity
{
    public string Name { get; set; } = string.Empty;

    /// <summary>Short code staff type when scanning, unique inside the tenant.</summary>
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

/// <summary>
/// A staff member. The employee record is what a scan is attributed to; the login lives on User.
/// </summary>
public class Employee : TenantEntity
{
    public Guid UserId { get; set; }

    public User? User { get; set; }

    public Guid? BranchId { get; set; }

    public Branch? Branch { get; set; }

    public string JobTitle { get; set; } = string.Empty;

    public string EmployeeCode { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;

    public DateTimeOffset? HiredAt { get; set; }
}
