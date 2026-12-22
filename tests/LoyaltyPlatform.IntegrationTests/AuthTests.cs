using System.Net;
using System.Net.Http.Json;
using Xunit;

namespace LoyaltyPlatform.IntegrationTests;

public sealed class AuthTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public AuthTests(ApiFactory factory) => _factory = factory;

    [Fact]
    public async Task The_api_is_closed_without_a_token()
    {
        var client = _factory.CreateApiClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/business")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/customers")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/scanner/lookup", new { query = "CARD000001" })).StatusCode);

        // The health probe and the public enrollment page are open on purpose.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
    }

    [Fact]
    public async Task Signing_in_returns_a_working_token_and_me_matches_it()
    {
        await Flow.SignedInTenantAsync(_factory, "auth-me", "owner@authme.test");

        var client = _factory.CreateApiClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new
        {
            email = "owner@authme.test",
            password = Flow.OwnerPassword
        });

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        var auth = await login.ReadJsonAsync();
        client.WithToken(auth.Str("accessToken")!);

        var me = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);

        var meBody = await me.ReadJsonAsync();
        Assert.Equal("owner@authme.test", meBody.Str("email"));
        Assert.True(meBody.Bool("isTenantOwner"));
    }

    [Fact]
    public async Task A_signed_in_user_can_replace_their_password_and_the_old_one_stops_working()
    {
        await Flow.SignedInTenantAsync(_factory, "auth-passchange", "owner@passchange.test");

        var client = _factory.CreateApiClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new
        {
            email = "owner@passchange.test",
            password = Flow.OwnerPassword
        });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var auth = await login.ReadJsonAsync();
        client.WithToken(auth.Str("accessToken")!);

        const string NewPassword = "Rotated#Passw0rd2026";
        var change = await client.PostAsJsonAsync("/api/auth/change-password", new
        {
            currentPassword = Flow.OwnerPassword,
            newPassword = NewPassword
        });
        Assert.Equal(HttpStatusCode.NoContent, change.StatusCode);

        var oldPassword = await _factory.CreateApiClient().PostAsJsonAsync("/api/auth/login", new
        {
            email = "owner@passchange.test",
            password = Flow.OwnerPassword
        });
        Assert.Equal(HttpStatusCode.BadRequest, oldPassword.StatusCode);

        var newPassword = await _factory.CreateApiClient().PostAsJsonAsync("/api/auth/login", new
        {
            email = "owner@passchange.test",
            password = NewPassword
        });
        Assert.Equal(HttpStatusCode.OK, newPassword.StatusCode);
    }

    [Fact]
    public async Task A_wrong_password_is_rejected()
    {
        await Flow.SignedInTenantAsync(_factory, "auth-bad", "owner@authbad.test");

        var client = _factory.CreateApiClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new
        {
            email = "owner@authbad.test",
            password = "WrongPassword!1"
        });

        Assert.Equal(HttpStatusCode.BadRequest, login.StatusCode);
        Assert.Equal("invalid_credentials", (await login.ReadJsonAsync()).Str("title"));
    }

    [Fact]
    public async Task Refresh_tokens_rotate_and_the_old_one_stops_working()
    {
        var client = _factory.CreateApiClient();
        var auth = await Flow.RegisterTenantAsync(client, "auth-rotate", "owner@rotate.test");

        var firstRefresh = auth.Str("refreshToken")!;

        var refreshResponse = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = firstRefresh });
        Assert.Equal(HttpStatusCode.OK, refreshResponse.StatusCode);

        var rotated = await refreshResponse.ReadJsonAsync();
        var secondRefresh = rotated.Str("refreshToken")!;

        Assert.NotEqual(firstRefresh, secondRefresh);

        // The presented token was retired, so replaying it is refused.
        var replay = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = firstRefresh });
        Assert.Equal(HttpStatusCode.BadRequest, replay.StatusCode);

        // The new one still works.
        var next = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = secondRefresh });
        Assert.Equal(HttpStatusCode.OK, next.StatusCode);
    }

    [Fact]
    public async Task A_duplicate_business_slug_or_email_is_refused()
    {
        await Flow.SignedInTenantAsync(_factory, "auth-dup", "owner@dup.test");

        var client = _factory.CreateApiClient();

        var sameSlug = await client.PostAsJsonAsync("/api/auth/register-tenant", new
        {
            businessName = "Another",
            slug = "auth-dup",
            ownerFullName = "Someone",
            email = "other@dup.test",
            password = Flow.OwnerPassword,
            language = "en",
            timeZone = "Africa/Cairo"
        });

        Assert.Equal(HttpStatusCode.Conflict, sameSlug.StatusCode);
        Assert.Equal("slug_taken", (await sameSlug.ReadJsonAsync()).Str("title"));

        var sameEmail = await client.PostAsJsonAsync("/api/auth/register-tenant", new
        {
            businessName = "Another",
            slug = "auth-dup-two",
            ownerFullName = "Someone",
            email = "owner@dup.test",
            password = Flow.OwnerPassword,
            language = "en",
            timeZone = "Africa/Cairo"
        });

        Assert.Equal(HttpStatusCode.Conflict, sameEmail.StatusCode);
        Assert.Equal("email_taken", (await sameEmail.ReadJsonAsync()).Str("title"));
    }
}
