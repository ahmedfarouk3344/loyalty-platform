namespace LoyaltyPlatform.Application.Models;

public sealed record QrToken(string Value, string Nonce, DateTimeOffset ExpiresAt);

public enum QrValidationFailure
{
    None = 0,
    Malformed = 1,
    BadSignature = 2,
    Expired = 3,
    MissingClaim = 4
}

public sealed record QrTokenValidation(
    bool IsValid,
    QrValidationFailure Failure,
    string? CardNumber,
    string? Nonce,
    DateTimeOffset? ExpiresAt)
{
    public static QrTokenValidation Fail(QrValidationFailure failure) => new(false, failure, null, null, null);

    public static QrTokenValidation Ok(string cardNumber, string nonce, DateTimeOffset expiresAt)
        => new(true, QrValidationFailure.None, cardNumber, nonce, expiresAt);
}
