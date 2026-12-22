using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using LoyaltyPlatform.Application.Abstractions;
using LoyaltyPlatform.Application.Common;
using LoyaltyPlatform.Application.Models;
using LoyaltyPlatform.Domain.Enums;

namespace LoyaltyPlatform.Infrastructure.Wallet;

/// <summary>
/// Google Wallet.
///
/// Two things are genuinely implemented here and can be tested without a Google account:
/// * the loyalty class and object JSON, per Google's walletobjects schema;
/// * the "Save to Google Wallet" JWT: RS256 over the service account key, with the object embedded
///   in the payload, which is exactly what the pay.google.com/gp/v/save/{jwt} link consumes.
///
/// Publishing a class or object additionally needs an approved Google Wallet issuer account, and
/// the REST calls below do a real service-account token exchange. Without credentials they throw
/// <see cref="WalletNotConfiguredException"/>; they never report a fake success.
/// </summary>
public sealed class GoogleWalletService : IGoogleWalletService
{
    private const string Scope = "https://www.googleapis.com/auth/wallet_object.issuer";
    private const string TokenEndpoint = "https://oauth2.googleapis.com/token";

    private readonly GoogleWalletOptions _options;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<GoogleWalletService> _logger;

    public GoogleWalletService(
        IOptions<GoogleWalletOptions> options,
        IHttpClientFactory httpClientFactory,
        ILogger<GoogleWalletService> logger)
    {
        _options = options.Value;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public bool IsConfigured => _options.IsConfigured;

    public string BuildLoyaltyClassJson(GoogleWalletClassContext context)
    {
        var classId = BuildClassId(context.IssuerId, context.ClassId);

        var json = new JsonObject
        {
            ["id"] = classId,
            ["issuerName"] = context.BusinessName,
            ["programName"] = context.ProgramName,
            ["reviewStatus"] = "UNDER_REVIEW",
            ["hexBackgroundColor"] = context.HexBackgroundColor,
            ["countryCode"] = "EG",
            ["localizedIssuerName"] = Localized(context.BusinessName, context.Language),
            ["localizedProgramName"] = Localized(context.ProgramName, context.Language)
        };

        if (!string.IsNullOrWhiteSpace(context.LogoUrl))
            json["programLogo"] = new JsonObject { ["sourceUri"] = new JsonObject { ["uri"] = context.LogoUrl } };

        if (!string.IsNullOrWhiteSpace(context.TermsUrl))
            json["linksModuleData"] = new JsonObject
            {
                ["uris"] = new JsonArray(new JsonObject { ["uri"] = context.TermsUrl, ["description"] = "Terms" })
            };

        return json.ToJsonString();
    }

    public string BuildLoyaltyObjectJson(GoogleWalletObjectContext context)
    {
        var classId = BuildClassId(context.IssuerId, context.ClassId);
        var objectId = BuildObjectId(context.IssuerId, context.ObjectId);

        var balanceLabel = context.ProgramType == LoyaltyProgramType.Stamp ? "Stamps" : "Points";
        var balance = context.ProgramType == LoyaltyProgramType.Stamp ? context.StampsBalance : context.PointsBalance;

        var json = new JsonObject
        {
            ["id"] = objectId,
            ["classId"] = classId,
            ["state"] = "ACTIVE",
            ["accountName"] = context.CustomerName,
            ["accountId"] = context.CardNumber,
            ["hexBackgroundColor"] = context.HexBackgroundColor,
            ["loyaltyPoints"] = new JsonObject
            {
                ["label"] = balanceLabel,
                ["balance"] = new JsonObject { ["int"] = balance }
            },
            ["barcode"] = new JsonObject
            {
                ["type"] = "QR_CODE",
                ["value"] = context.CardNumber,
                ["alternateText"] = context.CardNumber
            },
            ["textModulesData"] = new JsonArray(new JsonObject
            {
                ["header"] = context.ProgramName,
                ["body"] = context.ProgramType == LoyaltyProgramType.Stamp
                    ? $"{context.StampsBalance}/{context.StampGoal}"
                    : $"{context.PointsBalance} points",
                ["id"] = "progress"
            })
        };

        if (!string.IsNullOrWhiteSpace(context.LogoUrl))
            json["logo"] = new JsonObject { ["sourceUri"] = new JsonObject { ["uri"] = context.LogoUrl } };

        if (!string.IsNullOrWhiteSpace(context.HeroImageUrl))
            json["heroImage"] = new JsonObject { ["sourceUri"] = new JsonObject { ["uri"] = context.HeroImageUrl } };

        return json.ToJsonString();
    }

    /// <summary>
    /// The signed Save-to-Wallet JWT. This is real RS256 signing: decode the payload in a test and
    /// you will find the loyalty object exactly as built above.
    /// </summary>
    public string CreateSaveToWalletJwt(GoogleWalletObjectContext context)
    {
        if (!IsConfigured)
            throw new WalletNotConfiguredException(
                "Google Wallet is not configured. Set Wallet:Google:IssuerId, Wallet:Google:ServiceAccountEmail " +
                "and Wallet:Google:ServiceAccountPrivateKeyPem from the secret store. An approved Google Wallet " +
                "issuer account is required before a save link will open.");

        var objectJson = BuildLoyaltyObjectJson(context);
        var now = DateTimeOffset.UtcNow;

        var header = new Dictionary<string, object> { ["alg"] = "RS256", ["typ"] = "JWT" };

        var payload = new Dictionary<string, object>
        {
            ["iss"] = _options.ServiceAccountEmail,
            ["aud"] = "google",
            ["typ"] = "savetowallet",
            ["iat"] = now.ToUnixTimeSeconds(),
            ["origins"] = string.IsNullOrWhiteSpace(context.Origin) ? Array.Empty<string>() : new[] { context.Origin },
            ["payload"] = new Dictionary<string, object>
            {
                ["loyaltyObjects"] = new[] { JsonSerializer.Deserialize<JsonElement>(objectJson) }
            }
        };

        var headerSegment = Base64Url.Encode(JsonSerializer.Serialize(header));
        var payloadSegment = Base64Url.Encode(JsonSerializer.Serialize(payload));
        var signingInput = $"{headerSegment}.{payloadSegment}";

        using var rsa = RSA.Create();
        rsa.ImportFromPem(_options.ServiceAccountPrivateKeyPem);
        var signature = rsa.SignData(Encoding.ASCII.GetBytes(signingInput), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);

        return $"{signingInput}.{Base64Url.Encode(signature)}";
    }

    public Task PublishClassAsync(GoogleWalletClassContext context, CancellationToken cancellationToken)
    {
        var classId = BuildClassId(context.IssuerId, context.ClassId);
        return SendAsync(HttpMethod.Post, "/loyaltyClass", BuildLoyaltyClassJson(context), classId, cancellationToken);
    }

    public Task PublishObjectAsync(GoogleWalletObjectContext context, CancellationToken cancellationToken)
    {
        var objectId = BuildObjectId(context.IssuerId, context.ObjectId);
        return SendAsync(HttpMethod.Post, "/loyaltyObject", BuildLoyaltyObjectJson(context), objectId, cancellationToken);
    }

    public Task DeleteObjectAsync(string objectId, CancellationToken cancellationToken)
        => SendAsync(HttpMethod.Delete, $"/loyaltyObject/{Uri.EscapeDataString(objectId)}", null, objectId, cancellationToken);

    private async Task SendAsync(HttpMethod method, string path, string? body, string objectId, CancellationToken cancellationToken)
    {
        if (!IsConfigured)
            throw new WalletNotConfiguredException(
                "Google Wallet is not configured, so nothing was published. This needs Wallet:Google:IssuerId and a " +
                "service account key, plus an issuer account Google has approved.");

        var accessToken = await GetAccessTokenAsync(cancellationToken);
        var client = _httpClientFactory.CreateClient("google-wallet");

        using var request = new HttpRequestMessage(method, $"{_options.ApiBaseUrl}{path}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        if (body is not null)
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");

        var response = await client.SendAsync(request, cancellationToken);
        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogError("Google Wallet call {Method} {Path} failed with {Status}: {Body}",
                method, path, (int)response.StatusCode, responseBody);

            throw new InvalidOperationException(
                $"Google Wallet rejected the call for object '{objectId}' with HTTP {(int)response.StatusCode}.");
        }
    }

    /// <summary>Service-account JWT bearer grant, exactly as Google documents it.</summary>
    private async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var header = new Dictionary<string, object> { ["alg"] = "RS256", ["typ"] = "JWT" };
        var payload = new Dictionary<string, object>
        {
            ["iss"] = _options.ServiceAccountEmail,
            ["scope"] = Scope,
            ["aud"] = TokenEndpoint,
            ["iat"] = now.ToUnixTimeSeconds(),
            ["exp"] = now.AddMinutes(55).ToUnixTimeSeconds()
        };

        var headerSegment = Base64Url.Encode(JsonSerializer.Serialize(header));
        var payloadSegment = Base64Url.Encode(JsonSerializer.Serialize(payload));

        using var rsa = RSA.Create();
        rsa.ImportFromPem(_options.ServiceAccountPrivateKeyPem);
        var signature = rsa.SignData(
            Encoding.ASCII.GetBytes($"{headerSegment}.{payloadSegment}"),
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);

        var assertion = $"{headerSegment}.{payloadSegment}.{Base64Url.Encode(signature)}";

        var client = _httpClientFactory.CreateClient("google-wallet");
        var response = await client.PostAsync(
            TokenEndpoint,
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer",
                ["assertion"] = assertion
            }),
            cancellationToken);

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Google rejected the service account token request: HTTP {(int)response.StatusCode}.");

        var token = JsonSerializer.Deserialize<JsonElement>(body).GetProperty("access_token").GetString();
        return token ?? throw new InvalidOperationException("Google returned no access token.");
    }

    private static string BuildClassId(string issuerId, string classSuffix)
        => $"{issuerId}.{classSuffix.Replace("-", string.Empty)}";

    private static string BuildObjectId(string issuerId, string objectSuffix)
        => $"{issuerId}.{objectSuffix.Replace("-", string.Empty)}";

    private static JsonObject Localized(string value, string language)
        => new() { ["defaultValue"] = new JsonObject { ["language"] = language, ["value"] = value } };
}
