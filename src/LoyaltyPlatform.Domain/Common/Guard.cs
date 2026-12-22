namespace LoyaltyPlatform.Domain.Common;

public static class Guard
{
    public static T NotNull<T>(T? value, string parameterName) where T : class
        => value ?? throw new ArgumentNullException(parameterName);

    public static string NotBlank(string? value, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException("Value cannot be empty.", parameterName);
        return value.Trim();
    }

    public static int NotNegative(int value, string parameterName)
        => value < 0 ? throw new ArgumentOutOfRangeException(parameterName, "Value cannot be negative.") : value;

    public static int Positive(int value, string parameterName)
        => value <= 0 ? throw new ArgumentOutOfRangeException(parameterName, "Value must be greater than zero.") : value;
}
