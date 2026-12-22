using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using LoyaltyPlatform.Infrastructure.Persistence;

namespace LoyaltyPlatform.IntegrationTests;

/// <summary>
/// Hosts the real API pipeline in-process against a SQLite database.
///
/// SQLite rather than PostgreSQL because no PostgreSQL server exists in this environment. The
/// pipeline itself is the real one: real middleware order, real JWT validation, real tenant
/// resolution, real rate limiter, real EF model.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public const string JwtKey = "integration-test-jwt-signing-key-0123456789abcdef";
    public const string QrKey = "integration-test-qr-signing-key-0123456789abcdef";

    private readonly SqliteConnection _connection;

    static ApiFactory()
    {
        // Read by WebApplicationBuilder before Program's service registration runs.
        Environment.SetEnvironmentVariable("Jwt__Issuer", "loyalty-platform");
        Environment.SetEnvironmentVariable("Jwt__Audience", "loyalty-platform");
        Environment.SetEnvironmentVariable("Jwt__SigningKey", JwtKey);
        Environment.SetEnvironmentVariable("Jwt__AccessTokenMinutes", "30");
        Environment.SetEnvironmentVariable("Qr__SigningKey", QrKey);
        Environment.SetEnvironmentVariable("Qr__DefaultLifetimeSeconds", "120");
        Environment.SetEnvironmentVariable("Database__Provider", "Sqlite");
        Environment.SetEnvironmentVariable("ConnectionStrings__Default", "Data Source=integration.db");
    }

    public ApiFactory()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.ConfigureServices(services =>
        {
            // Replace the PostgreSQL registration with SQLite on this factory's shared connection.
            var dbDescriptors = services
                .Where(d => d.ServiceType == typeof(DbContextOptions<AppDbContext>)
                            || d.ServiceType == typeof(AppDbContext)
                            || (d.ServiceType.FullName?.Contains("IDbContextOptionsConfiguration", StringComparison.Ordinal) ?? false))
                .ToList();

            foreach (var descriptor in dbDescriptors)
                services.Remove(descriptor);

            services.AddDbContext<AppDbContext>(options => options.UseSqlite(_connection));

            // Background workers are not part of what these tests prove, and a polling loop would
            // make them flaky. They are exercised directly by the unit tests.
            var hosted = services.Where(d => d.ServiceType == typeof(IHostedService)).ToList();
            foreach (var descriptor in hosted)
                services.Remove(descriptor);
        });
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);

        using var scope = host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.EnsureCreated();

        return host;
    }

    public HttpClient CreateApiClient() => CreateClient(new WebApplicationFactoryClientOptions
    {
        AllowAutoRedirect = false
    });

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
            _connection.Dispose();
    }
}

/// <summary>Small helpers so the tests read like the flow they are proving.</summary>
public static class ApiTestExtensions
{
    public static HttpClient WithToken(this HttpClient client, string token)
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public static async Task<JsonElement> ReadJsonAsync(this HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);
        return document.RootElement.Clone();
    }

    public static string? Str(this JsonElement element, string property)
        => element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    public static int Int(this JsonElement element, string property)
        => element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Number
            ? value.GetInt32()
            : 0;

    public static bool Bool(this JsonElement element, string property)
        => element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.True;

    public static async Task<JsonElement> PostJsonAsync(this HttpClient client, string url, object body)
    {
        var response = await client.PostAsJsonAsync(url, body);
        return await response.ReadJsonAsync();
    }
}
