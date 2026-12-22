namespace LoyaltyPlatform.Domain.Common;

/// <summary>
/// A rule of the business was broken. The API maps <see cref="Code"/> to an HTTP status:
/// conflict codes become 409, validation codes 400, missing 404, forbidden 403.
/// </summary>
public class DomainException : Exception
{
    public DomainException(string code, string message) : base(message) => Code = code;

    public string Code { get; }

    public static DomainException NotFound(string what) => new("not_found", $"{what} was not found.");

    public static DomainException Forbidden(string message) => new("forbidden", message);

    public static DomainException Conflict(string code, string message) => new(code, message);

    public static DomainException Invalid(string code, string message) => new(code, message);
}
