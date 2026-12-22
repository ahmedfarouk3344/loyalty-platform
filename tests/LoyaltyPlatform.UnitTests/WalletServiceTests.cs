using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using LoyaltyPlatform.Application.Models;
using LoyaltyPlatform.Domain.Enums;
using LoyaltyPlatform.Infrastructure.Wallet;
using Xunit;

namespace LoyaltyPlatform.UnitTests;

public sealed class WalletServiceTests
{
    private static GoogleWalletObjectContext ObjectContext() => new()
    {
        IssuerId = "3388000000012345678",
        ClassId = "11111111-2222-3333-4444-555555555555",
        ObjectId = "99999999-8888-7777-6666-555555555555",
        ProgramName = "Stamp card",
        BusinessName = "Test Coffee",
        CustomerName = "Mona Hassan",
        CardNumber = "CARD000001",
        StampsBalance = 4,
        StampGoal = 10,
        ProgramType = LoyaltyProgramType.Stamp,
        HexBackgroundColor = "#111827"
    };

    private static (GoogleWalletService Service, RSA Key) CreateGoogle(bool configured = true)
    {
        var rsa = RSA.Create(2048);

        var options = Options.Create(new GoogleWalletOptions
        {
            IssuerId = configured ? "3388000000012345678" : string.Empty,
            ServiceAccountEmail = configured ? "wallet@test.iam.gserviceaccount.com" : string.Empty,
            ServiceAccountPrivateKeyPem = configured ? rsa.ExportPkcs8PrivateKeyPem() : string.Empty
        });

        var factory = new StubHttpClientFactory();
        return (new GoogleWalletService(options, factory, NullLogger<GoogleWalletService>.Instance), rsa);
    }

    [Fact]
    public void The_save_to_wallet_jwt_is_really_signed_and_carries_the_loyalty_object()
    {
        var (service, rsa) = CreateGoogle();

        var jwt = service.CreateSaveToWalletJwt(ObjectContext());
        var parts = jwt.Split('.');

        Assert.Equal(3, parts.Length);

        var signingInput = Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}");
        var signature = Application.Common.Base64Url.Decode(parts[2]);

        var valid = rsa.VerifyData(signingInput, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        Assert.True(valid, "The JWT signature must verify against the service account public key.");

        var payload = JsonDocument.Parse(Application.Common.Base64Url.Decode(parts[1]));
        Assert.Equal("savetowallet", payload.RootElement.GetProperty("typ").GetString());
        Assert.Equal("wallet@test.iam.gserviceaccount.com", payload.RootElement.GetProperty("iss").GetString());

        var loyaltyObject = payload.RootElement
            .GetProperty("payload")
            .GetProperty("loyaltyObjects")[0];

        Assert.Equal("CARD000001", loyaltyObject.GetProperty("accountId").GetString());
        Assert.Equal(4, loyaltyObject.GetProperty("loyaltyPoints").GetProperty("balance").GetProperty("int").GetInt32());
    }

    [Fact]
    public void A_tampered_save_to_wallet_jwt_fails_verification()
    {
        var (service, rsa) = CreateGoogle();

        var jwt = service.CreateSaveToWalletJwt(ObjectContext());
        var parts = jwt.Split('.');

        var tampered = $"{parts[0]}.{Application.Common.Base64Url.Encode("{\"iss\":\"attacker\"}")}.{parts[2]}";
        var tamperedParts = tampered.Split('.');

        var valid = rsa.VerifyData(
            Encoding.ASCII.GetBytes($"{tamperedParts[0]}.{tamperedParts[1]}"),
            Application.Common.Base64Url.Decode(tamperedParts[2]),
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);

        Assert.False(valid);
    }

    [Fact]
    public async Task Publishing_without_credentials_throws_instead_of_pretending_to_work()
    {
        var (service, _) = CreateGoogle(configured: false);

        Assert.False(service.IsConfigured);

        await Assert.ThrowsAsync<WalletNotConfiguredException>(() =>
            service.PublishObjectAsync(ObjectContext(), CancellationToken.None));

        Assert.Throws<WalletNotConfiguredException>(() => service.CreateSaveToWalletJwt(ObjectContext()));
    }

    [Fact]
    public void The_loyalty_class_json_matches_googles_schema_shape()
    {
        var (service, _) = CreateGoogle();

        var json = JsonDocument.Parse(service.BuildLoyaltyClassJson(new GoogleWalletClassContext
        {
            IssuerId = "3388000000012345678",
            ClassId = "class-1",
            ProgramName = "Stamp card",
            BusinessName = "Test Coffee"
        }));

        Assert.Equal("3388000000012345678.class1", json.RootElement.GetProperty("id").GetString());
        Assert.Equal("Test Coffee", json.RootElement.GetProperty("issuerName").GetString());
        Assert.Equal("UNDER_REVIEW", json.RootElement.GetProperty("reviewStatus").GetString());
    }

    [Fact]
    public void Apple_pass_json_contains_the_fields_passkit_requires()
    {
        var service = new AppleWalletService(Options.Create(new AppleWalletOptions
        {
            PassTypeIdentifier = "pass.com.test.loyalty",
            TeamIdentifier = "TEAM123456",
            WebServiceUrl = "https://api.test.example/wallet/apple",
            SigningCertificateBase64 = string.Empty,
            WwdrCertificateBase64 = string.Empty
        }));

        var json = JsonDocument.Parse(service.BuildPassJson(new ApplePassContext
        {
            PassTypeIdentifier = "pass.com.test.loyalty",
            TeamIdentifier = "TEAM123456",
            SerialNumber = "SERIAL1",
            AuthenticationToken = "token",
            WebServiceUrl = "https://api.test.example/wallet/apple",
            ProgramName = "Stamp card",
            BusinessName = "Test Coffee",
            CustomerName = "Mona Hassan",
            CardNumber = "CARD000001",
            StampsBalance = 4,
            StampGoal = 10,
            ProgramType = LoyaltyProgramType.Stamp,
            BarcodeMessage = "CARD000001"
        }));

        Assert.Equal(1, json.RootElement.GetProperty("formatVersion").GetInt32());
        Assert.Equal("SERIAL1", json.RootElement.GetProperty("serialNumber").GetString());
        Assert.Equal("PKBarcodeFormatQR", json.RootElement.GetProperty("barcode").GetProperty("format").GetString());
        Assert.Equal("4/10", json.RootElement.GetProperty("storeCard")
            .GetProperty("primaryFields")[0].GetProperty("value").GetString());
    }

    [Fact]
    public void The_manifest_is_a_sha1_map_of_every_file_but_itself()
    {
        var service = new AppleWalletService(Options.Create(new AppleWalletOptions()));

        var manifest = JsonDocument.Parse(service.BuildManifest(new Dictionary<string, byte[]>
        {
            ["pass.json"] = Encoding.UTF8.GetBytes("{}"),
            ["icon.png"] = new byte[] { 1, 2, 3 },
            ["manifest.json"] = Encoding.UTF8.GetBytes("ignored")
        }));

        Assert.Equal(2, manifest.RootElement.EnumerateObject().Count());
        Assert.Equal(
            Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes("{}"))).ToLowerInvariant(),
            manifest.RootElement.GetProperty("pass.json").GetString());
    }

    [Fact]
    public async Task Signing_an_apple_pass_without_a_certificate_fails_loudly()
    {
        var service = new AppleWalletService(Options.Create(new AppleWalletOptions
        {
            PassTypeIdentifier = "pass.com.test.loyalty",
            TeamIdentifier = "TEAM123456"
        }));

        Assert.False(service.IsConfigured);

        var ex = await Assert.ThrowsAsync<WalletNotConfiguredException>(() =>
            service.BuildSignedPassAsync(new ApplePassContext(), CancellationToken.None));

        Assert.Contains("Apple Developer Program", ex.Message);
    }

    private sealed class StubHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new();
    }
}
