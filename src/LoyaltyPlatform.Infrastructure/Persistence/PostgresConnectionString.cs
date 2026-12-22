using Npgsql;

namespace LoyaltyPlatform.Infrastructure.Persistence;

/// <summary>
/// Turns a PostgreSQL URI (the form hosted providers such as Neon hand out, for example
/// <c>postgresql://user:pass@host/db?sslmode=require</c>) into the keyword form Npgsql expects.
///
/// Npgsql reads a connection string as <c>key=value</c> pairs and rejects a URI outright, which makes
/// "paste the provider's connection string into the environment" fail at the first database call.
/// Anything that is not a URI is passed through untouched, so the keyword form keeps working.
/// </summary>
public static class PostgresConnectionString
{
    private const int DefaultPort = 5432;

    public static string? Normalize(string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return connectionString;
        }

        var candidate = connectionString.Trim();

        if (!candidate.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) &&
            !candidate.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
        {
            return candidate;
        }

        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri))
        {
            return candidate;
        }

        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : DefaultPort,
            Database = Uri.UnescapeDataString(uri.AbsolutePath.Trim('/')),
            SslMode = SslMode.Require
        };

        var userInfo = uri.UserInfo.Split(':', 2);
        if (userInfo.Length > 0 && userInfo[0].Length > 0)
        {
            builder.Username = Uri.UnescapeDataString(userInfo[0]);
        }

        if (userInfo.Length > 1)
        {
            builder.Password = Uri.UnescapeDataString(userInfo[1]);
        }

        ApplyQueryOptions(builder, uri.Query);

        return builder.ConnectionString;
    }

    private static void ApplyQueryOptions(NpgsqlConnectionStringBuilder builder, string query)
    {
        if (string.IsNullOrEmpty(query))
        {
            return;
        }

        foreach (var pair in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split('=', 2);
            var key = Uri.UnescapeDataString(parts[0]);
            var value = parts.Length > 1 ? Uri.UnescapeDataString(parts[1]) : string.Empty;

            switch (key.ToLowerInvariant())
            {
                case "sslmode":
                    // The URI spelling is hyphenated ("verify-full"); the enum is not.
                    var sslMode = ParseSslMode(value);
                    if (sslMode.HasValue)
                    {
                        builder.SslMode = sslMode.Value;
                    }
                    break;

                case "channel_binding":
                    if (Enum.TryParse<ChannelBinding>(value, ignoreCase: true, out var channelBinding))
                    {
                        builder.ChannelBinding = channelBinding;
                    }
                    break;

                case "connect_timeout":
                    if (int.TryParse(value, out var timeoutSeconds))
                    {
                        builder.Timeout = timeoutSeconds;
                    }
                    break;

                case "application_name":
                    builder.ApplicationName = value;
                    break;

                case "search_path":
                    builder.SearchPath = value;
                    break;

                case "options":
                    builder.Options = value;
                    break;

                // Host, port, database and credentials come from the URI itself; sslmode above is
                // defaulted to Require so a URI without it still negotiates TLS.
                default:
                    break;
            }
        }
    }

    private static SslMode? ParseSslMode(string value) => value.ToLowerInvariant().Replace("-", string.Empty).Replace("_", string.Empty) switch
    {
        "disable" => SslMode.Disable,
        "allow" => SslMode.Allow,
        "prefer" => SslMode.Prefer,
        "require" => SslMode.Require,
        "verifyca" => SslMode.VerifyCA,
        "verifyfull" => SslMode.VerifyFull,
        _ => null
    };
}
