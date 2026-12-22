using System.Net;
using System.Net.Http.Json;
using Xunit;

namespace LoyaltyPlatform.IntegrationTests;

/// <summary>
/// The rule the whole product rests on: one business can never see or act on another's data.
/// Every check here is made over HTTP, through the real tenant resolution middleware.
/// </summary>
public sealed class TenantIsolationTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public TenantIsolationTests(ApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Tenant_B_cannot_read_or_act_on_tenant_A_data()
    {
        var (tenantA, _) = await Flow.SignedInTenantAsync(_factory, "iso-alpha", "owner@alpha.test");
        var (tenantB, authB) = await Flow.SignedInTenantAsync(_factory, "iso-beta", "owner@beta.test");

        await Flow.CreateActiveStampProgramAsync(tenantA, "Alpha card", stampGoal: 5);
        await Flow.CreateActiveStampProgramAsync(tenantB, "Beta card", stampGoal: 5);

        var enrollment = await Flow.EnrollAsync(tenantA, "iso-alpha", "Alpha Customer", "+201000000401");
        var cardNumberA = enrollment.Str("cardNumber")!;

        // A can see its own customer.
        var alphaCustomers = await (await tenantA.GetAsync("/api/customers")).ReadJsonAsync();
        Assert.Equal(1, alphaCustomers.GetArrayLength());
        var customerIdA = alphaCustomers[0].GetProperty("id").GetGuid();

        // B sees none of A's customers.
        var betaCustomers = await (await tenantB.GetAsync("/api/customers")).ReadJsonAsync();
        Assert.Equal(0, betaCustomers.GetArrayLength());

        // B cannot read A's customer by id, even though the id is a valid GUID it could have guessed.
        var betaReadsA = await tenantB.GetAsync($"/api/customers/{customerIdA}");
        Assert.Equal(HttpStatusCode.NotFound, betaReadsA.StatusCode);

        // B cannot scan A's card: the lookup runs inside B's tenant only.
        var betaLookup = await tenantB.PostAsJsonAsync("/api/scanner/lookup", new { query = cardNumberA });
        Assert.Equal(HttpStatusCode.NotFound, betaLookup.StatusCode);

        // B cannot stamp A's card by naming it directly.
        var betaStamp = await tenantB.PostAsJsonAsync("/api/scanner/stamps", new { cardNumber = cardNumberA });
        Assert.Equal(HttpStatusCode.NotFound, betaStamp.StatusCode);

        // A's balance is untouched by B's attempts.
        var alphaCard = await (await tenantA.PostAsJsonAsync("/api/scanner/lookup", new { query = cardNumberA }))
            .ReadJsonAsync();
        Assert.Equal(0, alphaCard.Int("stampsBalance"));

        // And A cannot read B's customer either: isolation is symmetric.
        var betaEnrollment = await Flow.EnrollAsync(tenantB, "iso-beta", "Beta Customer", "+201000000402");
        Assert.NotNull(betaEnrollment.Str("cardNumber"));

        var betaList = await (await tenantB.GetAsync("/api/customers")).ReadJsonAsync();
        Assert.Equal(1, betaList.GetArrayLength());

        var alphaReadsBeta = await tenantA.GetAsync($"/api/customers/{betaList[0].GetProperty("id").GetGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, alphaReadsBeta.StatusCode);
    }

    [Fact]
    public async Task A_tenant_id_sent_by_the_client_is_ignored()
    {
        var (tenantA, _) = await Flow.SignedInTenantAsync(_factory, "hdr-alpha", "owner@hdralpha.test");
        var (tenantB, authB) = await Flow.SignedInTenantAsync(_factory, "hdr-beta", "owner@hdrbeta.test");

        await Flow.CreateActiveStampProgramAsync(tenantA, "Header card A", stampGoal: 5);
        await Flow.EnrollAsync(tenantA, "hdr-alpha", "Header Customer", "+201000000501");

        var tenantBId = authB.GetProperty("tenant").GetProperty("id").GetGuid().ToString();

        // A tries to read B's data by asserting B's tenant in a header and a query string.
        var request = new HttpRequestMessage(HttpMethod.Get, $"/api/customers?tenantId={tenantBId}");
        request.Headers.Add("X-Tenant-Id", tenantBId);

        var response = await tenantA.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.ReadJsonAsync();

        // A still sees exactly its own single customer, not B's.
        Assert.Equal(1, body.GetArrayLength());
        Assert.Equal("Header Customer", body[0].Str("fullName"));
    }

    [Fact]
    public async Task A_card_number_from_another_tenant_cannot_be_redeemed()
    {
        var (tenantA, _) = await Flow.SignedInTenantAsync(_factory, "red-alpha", "owner@redalpha.test");
        var (tenantB, _) = await Flow.SignedInTenantAsync(_factory, "red-beta", "owner@redbeta.test");

        await Flow.CreateActiveStampProgramAsync(tenantA, "Redeem card A", stampGoal: 2);
        var programB = await Flow.CreateActiveStampProgramAsync(tenantB, "Redeem card B", stampGoal: 2);
        var rewardB = await Flow.CreateRewardAsync(tenantB, programB, "Beta reward", costStamps: 2);

        var enrollment = await Flow.EnrollAsync(tenantA, "red-alpha", "Redeem Customer", "+201000000601");
        var cardNumberA = enrollment.Str("cardNumber")!;

        // B tries to redeem its own reward against A's card.
        var attempt = await tenantB.PostAsJsonAsync("/api/scanner/redeem", new { cardNumber = cardNumberA, rewardId = rewardB });
        Assert.Equal(HttpStatusCode.NotFound, attempt.StatusCode);
    }
}
