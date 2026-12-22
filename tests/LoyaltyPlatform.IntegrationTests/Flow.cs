using System.Net.Http.Json;
using System.Text.Json;

namespace LoyaltyPlatform.IntegrationTests;

/// <summary>Reusable HTTP steps so each test reads as the business flow it proves.</summary>
internal static class Flow
{
    public const string OwnerPassword = "Passw0rd!2026";

    public static async Task<JsonElement> RegisterTenantAsync(HttpClient client, string slug, string email)
    {
        var response = await client.PostAsJsonAsync("/api/auth/register-tenant", new
        {
            businessName = $"Business {slug}",
            slug,
            ownerFullName = $"Owner {slug}",
            email,
            password = OwnerPassword,
            language = "en",
            timeZone = "Africa/Cairo"
        });

        var body = await response.ReadJsonAsync();

        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"register-tenant failed: {(int)response.StatusCode} {body}");

        return body;
    }

    public static async Task<(HttpClient Client, JsonElement Auth)> SignedInTenantAsync(
        ApiFactory factory,
        string slug,
        string email)
    {
        var client = factory.CreateApiClient();
        var auth = await RegisterTenantAsync(client, slug, email);
        client.WithToken(auth.Str("accessToken")!);
        return (client, auth);
    }

    public static async Task<Guid> CreateActiveStampProgramAsync(
        HttpClient client,
        string name,
        int stampGoal,
        string color = "#111827")
    {
        var response = await client.PostAsJsonAsync("/api/loyalty-programs", new
        {
            name,
            description = "Collect stamps, get a reward.",
            type = "Stamp",
            status = "Active",
            isDefault = true,
            stampGoal,
            brandColorHex = color
        });

        var body = await response.ReadJsonAsync();

        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"create program failed: {(int)response.StatusCode} {body}");

        return body.GetProperty("id").GetGuid();
    }

    public static async Task<Guid> CreateRewardAsync(HttpClient client, Guid programId, string name, int costStamps)
    {
        var response = await client.PostAsJsonAsync($"/api/loyalty-programs/{programId}/rewards", new
        {
            name,
            description = "A free coffee.",
            costPoints = 0,
            costStamps,
            status = "Active"
        });

        var body = await response.ReadJsonAsync();

        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"create reward failed: {(int)response.StatusCode} {body}");

        return body.GetProperty("id").GetGuid();
    }

    public static async Task<JsonElement> EnrollAsync(HttpClient client, string slug, string fullName, string phone)
    {
        var response = await client.PostAsJsonAsync($"/api/public/{slug}/enroll", new
        {
            fullName,
            phone,
            acceptTerms = true
        });

        var body = await response.ReadJsonAsync();

        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"enroll failed: {(int)response.StatusCode} {body}");

        return body;
    }
}
