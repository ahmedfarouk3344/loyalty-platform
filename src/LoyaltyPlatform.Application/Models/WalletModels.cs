using LoyaltyPlatform.Domain.Enums;

namespace LoyaltyPlatform.Application.Models;

/// <summary>Everything Google needs to build a loyalty object for one card.</summary>
public sealed record GoogleWalletObjectContext
{
    public string IssuerId { get; init; } = string.Empty;

    public string ClassId { get; init; } = string.Empty;

    public string ObjectId { get; init; } = string.Empty;

    public string ProgramName { get; init; } = string.Empty;

    public string BusinessName { get; init; } = string.Empty;

    public string CustomerName { get; init; } = string.Empty;

    public string CardNumber { get; init; } = string.Empty;

    public int PointsBalance { get; init; }

    public int StampsBalance { get; init; }

    public int StampGoal { get; init; }

    public LoyaltyProgramType ProgramType { get; init; }

    public string HexBackgroundColor { get; init; } = "#111827";

    public string? LogoUrl { get; init; }

    public string? HeroImageUrl { get; init; }

    public string? TermsUrl { get; init; }

    public string Language { get; init; } = "ar";

    public string Origin { get; init; } = string.Empty;
}

public sealed record GoogleWalletClassContext
{
    public string IssuerId { get; init; } = string.Empty;

    public string ClassId { get; init; } = string.Empty;

    public string ProgramName { get; init; } = string.Empty;

    public string BusinessName { get; init; } = string.Empty;

    public string HexBackgroundColor { get; init; } = "#111827";

    public string? LogoUrl { get; init; }

    public string? TermsUrl { get; init; }

    public string Language { get; init; } = "ar";
}

/// <summary>Everything Apple needs to build pass.json for one card.</summary>
public sealed record ApplePassContext
{
    public string PassTypeIdentifier { get; init; } = string.Empty;

    public string TeamIdentifier { get; init; } = string.Empty;

    public string SerialNumber { get; init; } = string.Empty;

    public string AuthenticationToken { get; init; } = string.Empty;

    public string WebServiceUrl { get; init; } = string.Empty;

    public string ProgramName { get; init; } = string.Empty;

    public string BusinessName { get; init; } = string.Empty;

    public string CustomerName { get; init; } = string.Empty;

    public string CardNumber { get; init; } = string.Empty;

    public int PointsBalance { get; init; }

    public int StampsBalance { get; init; }

    public int StampGoal { get; init; }

    public LoyaltyProgramType ProgramType { get; init; }

    public string HexBackgroundColor { get; init; } = "#111827";

    public string? LogoUrl { get; init; }

    public string? IconUrl { get; init; }

    public string BarcodeMessage { get; init; } = string.Empty;

    public string Language { get; init; } = "ar";
}

/// <summary>Raised when a wallet provider is called without its credentials. Never a fake success.</summary>
public sealed class WalletNotConfiguredException : Exception
{
    public WalletNotConfiguredException(string message) : base(message) { }
}
