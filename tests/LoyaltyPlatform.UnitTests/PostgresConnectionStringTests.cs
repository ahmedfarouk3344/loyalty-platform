using LoyaltyPlatform.Infrastructure.Persistence;
using Npgsql;
using Xunit;

namespace LoyaltyPlatform.UnitTests;

public sealed class PostgresConnectionStringTests
{
    // The exact shape Neon issues for a pooled endpoint, including the channel_binding parameter
    // that used to be dropped.
    private const string NeonUri =
        "postgresql://neondb_owner:npg_efl2bg4supwr@ep-bold-cherry-bo5zir09-pooler.c-11.us-east-2.aws.neon.tech/neondb?sslmode=require&channel_binding=require";

    [Fact]
    public void A_neon_pooled_uri_becomes_a_connection_string_npgsql_can_read()
    {
        var normalized = PostgresConnectionString.Normalize(NeonUri);

        var builder = new NpgsqlConnectionStringBuilder(normalized);

        Assert.Equal("ep-bold-cherry-bo5zir09-pooler.c-11.us-east-2.aws.neon.tech", builder.Host);
        Assert.Equal(5432, builder.Port);
        Assert.Equal("neondb", builder.Database);
        Assert.Equal("neondb_owner", builder.Username);
        Assert.Equal("npg_efl2bg4supwr", builder.Password);
        Assert.Equal(SslMode.Require, builder.SslMode);
        Assert.Equal(ChannelBinding.Require, builder.ChannelBinding);
    }

    [Fact]
    public void A_uri_without_sslmode_still_negotiates_tls()
    {
        var normalized = PostgresConnectionString.Normalize(
            "postgresql://user:secret@db.example.com:6543/app");

        var builder = new NpgsqlConnectionStringBuilder(normalized);

        Assert.Equal(SslMode.Require, builder.SslMode);
        Assert.Equal(6543, builder.Port);
        Assert.Equal("app", builder.Database);
    }

    [Fact]
    public void The_short_postgres_scheme_is_understood()
    {
        var normalized = PostgresConnectionString.Normalize(
            "postgres://user:secret@db.example.com/app?sslmode=verify-full");

        var builder = new NpgsqlConnectionStringBuilder(normalized);

        Assert.Equal("db.example.com", builder.Host);
        Assert.Equal(SslMode.VerifyFull, builder.SslMode);
    }

    [Fact]
    public void Url_encoded_credentials_are_decoded()
    {
        var normalized = PostgresConnectionString.Normalize(
            "postgresql://app%40user:p%40ss%3Aword@db.example.com/app");

        var builder = new NpgsqlConnectionStringBuilder(normalized);

        Assert.Equal("app@user", builder.Username);
        Assert.Equal("p@ss:word", builder.Password);
    }

    [Fact]
    public void A_keyword_connection_string_is_left_alone()
    {
        const string keywordForm =
            "Host=db.example.com;Database=app;Username=user;Password=secret;SSL Mode=Require";

        Assert.Equal(keywordForm, PostgresConnectionString.Normalize(keywordForm));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Empty_values_pass_through(string? value)
    {
        Assert.Equal(value, PostgresConnectionString.Normalize(value));
    }

    [Fact]
    public void Connect_timeout_and_application_name_carry_over()
    {
        var normalized = PostgresConnectionString.Normalize(
            "postgresql://user:secret@db.example.com/app?connect_timeout=15&application_name=loyalty");

        var builder = new NpgsqlConnectionStringBuilder(normalized);

        Assert.Equal(15, builder.Timeout);
        Assert.Equal("loyalty", builder.ApplicationName);
    }
}
