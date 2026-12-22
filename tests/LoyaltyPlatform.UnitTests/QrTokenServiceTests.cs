using Microsoft.Extensions.Options;
using LoyaltyPlatform.Application.Abstractions;
using LoyaltyPlatform.Application.Models;
using LoyaltyPlatform.Application.Services;
using LoyaltyPlatform.UnitTests.Support;
using Xunit;

namespace LoyaltyPlatform.UnitTests;

public sealed class QrTokenServiceTests
{
    private const string Key = "unit-test-signing-key-that-is-long-enough";

    private static (QrTokenService Service, FakeClock Clock) Create(int lifetime = 60)
    {
        var clock = new FakeClock();
        var options = Options.Create(new QrOptions { SigningKey = Key, DefaultLifetimeSeconds = lifetime });
        return (new QrTokenService(options, clock), clock);
    }

    [Fact]
    public void A_freshly_issued_token_validates_and_carries_only_the_card_reference()
    {
        var (service, _) = Create();

        var token = service.Issue("CARD000001", TimeSpan.FromSeconds(60));
        var validation = service.Validate(token.Value);

        Assert.True(validation.IsValid);
        Assert.Equal("CARD000001", validation.CardNumber);
        Assert.False(string.IsNullOrWhiteSpace(validation.Nonce));
        Assert.DoesNotContain("CARD000001", token.Value, StringComparison.Ordinal);
    }

    [Fact]
    public void Each_token_gets_a_distinct_nonce()
    {
        var (service, _) = Create();

        var first = service.Issue("CARD000001", TimeSpan.FromSeconds(60));
        var second = service.Issue("CARD000001", TimeSpan.FromSeconds(60));

        Assert.NotEqual(first.Nonce, second.Nonce);
    }

    [Fact]
    public void A_tampered_payload_fails_the_signature_check()
    {
        var (service, _) = Create();

        var token = service.Issue("CARD000001", TimeSpan.FromSeconds(60));
        var parts = token.Value.Split('.');

        var forgedPayload = Application.Common.Base64Url.Encode(
            "{\"c\":\"CARD999999\",\"n\":\"abc\",\"e\":9999999999,\"v\":1}");

        var validation = service.Validate($"{forgedPayload}.{parts[1]}");

        Assert.False(validation.IsValid);
        Assert.Equal(QrValidationFailure.BadSignature, validation.Failure);
    }

    [Fact]
    public void An_expired_token_is_rejected()
    {
        var (service, clock) = Create();

        var token = service.Issue("CARD000001", TimeSpan.FromSeconds(30));
        clock.UtcNow = clock.UtcNow.AddSeconds(45);

        var validation = service.Validate(token.Value);

        Assert.False(validation.IsValid);
        Assert.Equal(QrValidationFailure.Expired, validation.Failure);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-token")]
    [InlineData("onlyonepart")]
    [InlineData("a.b.c")]
    public void Malformed_tokens_are_rejected(string value)
    {
        var (service, _) = Create();

        var validation = service.Validate(value);

        Assert.False(validation.IsValid);
    }

    [Fact]
    public void A_short_signing_key_is_refused_at_construction()
    {
        var options = Options.Create(new QrOptions { SigningKey = "short" });

        Assert.Throws<InvalidOperationException>(() => new QrTokenService(options, new FakeClock()));
    }
}
