using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace LoyaltyPlatform.IntegrationTests;

/// <summary>
/// The slice Ahmed asked for, proved over HTTP end to end: one business, a staff member scanning
/// from a browser, a real card, a stamp, a verified balance, a reward.
/// </summary>
public sealed class VerticalSliceTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public VerticalSliceTests(ApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Register_tenant_then_scan_and_redeem_works_end_to_end()
    {
        var (client, auth) = await Flow.SignedInTenantAsync(_factory, "slice-coffee", "owner@slice.test");

        // The token carries the tenant, so the API knows which business this is without being told.
        Assert.Equal("slice-coffee", auth.GetProperty("tenant").Str("slug"));
        Assert.Contains("scanner.scan", auth.GetProperty("user").GetProperty("permissions")
            .EnumerateArray().Select(p => p.GetString()));

        // 1. A branch.
        var branchResponse = await client.PostAsJsonAsync("/api/branches", new
        {
            name = "Main branch",
            code = "BR02",
            city = "Al Mansurah",
            country = "EG",
            timeZone = "Africa/Cairo",
            isActive = true
        });

        Assert.Equal(HttpStatusCode.Created, branchResponse.StatusCode);
        var branchId = (await branchResponse.ReadJsonAsync()).GetProperty("id").GetGuid();

        // 2. An employee who will scan from a phone browser.
        var employeeResponse = await client.PostAsJsonAsync("/api/employees", new
        {
            fullName = "Sara Barista",
            email = "sara@slice.test",
            password = Flow.OwnerPassword,
            employeeCode = "E001",
            jobTitle = "Barista",
            branchId,
            roles = new[] { "Staff" },
            language = "en"
        });

        Assert.True(employeeResponse.IsSuccessStatusCode,
            $"create employee failed: {(int)employeeResponse.StatusCode} {await employeeResponse.ReadJsonAsync()}");

        var employee = await employeeResponse.ReadJsonAsync();
        Assert.Equal("E001", employee.Str("employeeCode"));

        // 3. A stamp program and a reward it can pay out.
        var programId = await Flow.CreateActiveStampProgramAsync(client, "Slice stamp card", stampGoal: 3);
        var rewardId = await Flow.CreateRewardAsync(client, programId, "Free coffee", costStamps: 3);

        // 4. The public enrollment page resolves the business from its slug alone.
        var publicProgram = await client.GetAsync("/api/public/slice-coffee");
        Assert.Equal(HttpStatusCode.OK, publicProgram.StatusCode);

        var publicBody = await publicProgram.ReadJsonAsync();
        Assert.Equal("Slice stamp card", publicBody.Str("programName"));
        Assert.True(publicBody.Bool("allowSelfEnrollment"));

        // 5. A customer enrolls and gets a card plus a signed, short-lived QR token.
        var enrollment = await Flow.EnrollAsync(client, "slice-coffee", "Mona Hassan", "+201000000101");
        var cardNumber = enrollment.Str("cardNumber")!;
        var qrToken = enrollment.Str("qrToken")!;

        Assert.False(string.IsNullOrWhiteSpace(cardNumber));
        Assert.False(string.IsNullOrWhiteSpace(qrToken));
        Assert.DoesNotContain(cardNumber, qrToken, StringComparison.Ordinal);

        // 6. Staff validate the scanned card and see a zero balance.
        var validateResponse = await client.PostAsJsonAsync("/api/scanner/validate", new { token = qrToken });
        Assert.Equal(HttpStatusCode.OK, validateResponse.StatusCode);

        var card = await validateResponse.ReadJsonAsync();
        Assert.Equal(cardNumber, card.Str("cardNumber"));
        Assert.Equal("Mona Hassan", card.Str("customerName"));
        Assert.Equal(0, card.Int("stampsBalance"));
        Assert.Equal(3, card.Int("stampGoal"));

        // 7. Replaying the same scan is refused: the nonce is burned server-side.
        var replay = await client.PostAsJsonAsync("/api/scanner/validate", new { token = qrToken });
        Assert.Equal(HttpStatusCode.Conflict, replay.StatusCode);
        Assert.Equal("duplicate_scan", (await replay.ReadJsonAsync()).Str("title"));

        // 8. Three stamps, each its own ledger entry.
        for (var i = 1; i <= 3; i++)
        {
            var stampResponse = await client.PostAsJsonAsync("/api/scanner/stamps", new
            {
                cardNumber,
                branchId,
                reference = $"order-{i}"
            });

            Assert.Equal(HttpStatusCode.OK, stampResponse.StatusCode);

            var stamped = await stampResponse.ReadJsonAsync();
            Assert.Equal(i, stamped.Int("stampsBalance"));
            Assert.Equal(1, stamped.Int("stampsDelta"));
        }

        // 9. The balance is what the customer's card shows, read back through the customers API.
        var customers = await client.GetAsync($"/api/customers?search={Uri.EscapeDataString("+201000000101")}");
        Assert.Equal(HttpStatusCode.OK, customers.StatusCode);

        var customerList = await customers.ReadJsonAsync();
        var customer = customerList.EnumerateArray().Single();
        var cardJson = customer.GetProperty("cards")[0];

        Assert.Equal(cardNumber, cardJson.Str("cardNumber"));
        Assert.Equal(3, cardJson.Int("stampsBalance"));

        var customerId = customer.GetProperty("id").GetGuid();

        // 10. The ledger holds three append-only entries and nothing else.
        var ledger = await client.GetAsync($"/api/customers/{customerId}/ledger");
        Assert.Equal(HttpStatusCode.OK, ledger.StatusCode);

        var entries = await ledger.ReadJsonAsync();
        Assert.Equal(3, entries.GetArrayLength());
        Assert.All(entries.EnumerateArray(), e => Assert.Equal("Stamp", e.Str("type")));

        // 11. Redeeming the reward spends the stamps and issues a collection code.
        var redeemResponse = await client.PostAsJsonAsync("/api/scanner/redeem", new { cardNumber, rewardId, branchId });
        Assert.Equal(HttpStatusCode.OK, redeemResponse.StatusCode);

        var redemption = await redeemResponse.ReadJsonAsync();
        Assert.Equal(0, redemption.Int("stampsBalance"));
        Assert.Equal(-3, redemption.Int("stampsDelta"));
        Assert.False(string.IsNullOrWhiteSpace(redemption.Str("redemptionCode")));

        // 12. Redeeming the same reward again is refused: the balance is gone.
        var secondRedeem = await client.PostAsJsonAsync("/api/scanner/redeem", new { cardNumber, rewardId, branchId });
        Assert.Equal(HttpStatusCode.Conflict, secondRedeem.StatusCode);
        Assert.Equal("insufficient_stamps", (await secondRedeem.ReadJsonAsync()).Str("title"));
    }

    [Fact]
    public async Task A_retried_scan_with_the_same_idempotency_key_applies_once()
    {
        var (client, _) = await Flow.SignedInTenantAsync(_factory, "idem-coffee", "owner@idem.test");
        await Flow.CreateActiveStampProgramAsync(client, "Idempotent card", stampGoal: 10);

        var enrollment = await Flow.EnrollAsync(client, "idem-coffee", "Omar Ali", "+201000000202");
        var cardNumber = enrollment.Str("cardNumber")!;

        var request = new { cardNumber, reference = "order-9", idempotencyKey = "scan-key-0001" };

        var first = await client.PostAsJsonAsync("/api/scanner/stamps", request);
        var second = await client.PostAsJsonAsync("/api/scanner/stamps", request);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);

        var firstBody = await first.ReadJsonAsync();
        var secondBody = await second.ReadJsonAsync();

        Assert.Equal(1, firstBody.Int("stampsBalance"));
        Assert.Equal(1, secondBody.Int("stampsBalance"));
        Assert.False(firstBody.Bool("isReplay"));
        Assert.True(secondBody.Bool("isReplay"));
        Assert.Equal(firstBody.GetProperty("transactionId").GetGuid(), secondBody.GetProperty("transactionId").GetGuid());
    }

    [Fact]
    public async Task An_employee_can_scan_but_cannot_manage_staff()
    {
        var (owner, _) = await Flow.SignedInTenantAsync(_factory, "perm-coffee", "owner@perm.test");
        await Flow.CreateActiveStampProgramAsync(owner, "Perm card", stampGoal: 5);

        var employeeResponse = await owner.PostAsJsonAsync("/api/employees", new
        {
            fullName = "Hassan Cashier",
            email = "hassan@perm.test",
            password = Flow.OwnerPassword,
            employeeCode = "E100",
            jobTitle = "Cashier",
            roles = new[] { "Staff" },
            language = "en"
        });

        Assert.True(employeeResponse.IsSuccessStatusCode);

        var employeeClient = _factory.CreateApiClient();
        var login = await employeeClient.PostAsJsonAsync("/api/auth/login", new
        {
            email = "hassan@perm.test",
            password = Flow.OwnerPassword
        });

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        var employeeAuth = await login.ReadJsonAsync();
        employeeClient.WithToken(employeeAuth.Str("accessToken")!);

        // Staff carries scanner.scan, so the scanner is open to them.
        var enrollment = await Flow.EnrollAsync(owner, "perm-coffee", "Layla Nour", "+201000000303");
        var validate = await employeeClient.PostAsJsonAsync("/api/scanner/validate",
            new { token = enrollment.Str("qrToken")! });

        Assert.Equal(HttpStatusCode.OK, validate.StatusCode);

        // Staff does not carry employees.read, so staff management is closed to them.
        var forbidden = await employeeClient.GetAsync("/api/employees");
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }
}
