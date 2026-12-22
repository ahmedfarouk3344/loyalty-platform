using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using LoyaltyPlatform.Application.Abstractions;
using LoyaltyPlatform.Application.Models;
using LoyaltyPlatform.Domain.Enums;

namespace LoyaltyPlatform.Infrastructure.Wallet;

/// <summary>
/// Apple Wallet.
///
/// pass.json and manifest.json generation are real and tested. The .pkpass signature is a detached
/// PKCS#7 over manifest.json using the Pass Type ID certificate and Apple's WWDR intermediate.
/// That certificate only exists inside a paid Apple Developer Program membership, so when it is
/// missing this service throws <see cref="WalletNotConfiguredException"/>. It never returns an
/// unsigned or fake pass.
/// </summary>
public sealed class AppleWalletService : IAppleWalletService
{
    private readonly AppleWalletOptions _options;

    public AppleWalletService(IOptions<AppleWalletOptions> options) => _options = options.Value;

    public bool IsConfigured => _options.IsConfigured;

    public string BuildPassJson(ApplePassContext context)
    {
        var isStamp = context.ProgramType == LoyaltyProgramType.Stamp;

        var pass = new JsonObject
        {
            ["formatVersion"] = 1,
            ["passTypeIdentifier"] = context.PassTypeIdentifier,
            ["serialNumber"] = context.SerialNumber,
            ["teamIdentifier"] = context.TeamIdentifier,
            ["webServiceURL"] = context.WebServiceUrl,
            ["authenticationToken"] = context.AuthenticationToken,
            ["organizationName"] = context.BusinessName,
            ["description"] = context.ProgramName,
            ["logoText"] = context.BusinessName,
            ["backgroundColor"] = context.HexBackgroundColor,
            ["foregroundColor"] = "rgb(255,255,255)",
            ["labelColor"] = "rgb(255,255,255)",
            ["barcode"] = new JsonObject
            {
                ["format"] = "PKBarcodeFormatQR",
                ["message"] = context.BarcodeMessage,
                ["messageEncoding"] = "iso-8859-1",
                ["altText"] = context.CardNumber
            },
            ["barcodes"] = new JsonArray(new JsonObject
            {
                ["format"] = "PKBarcodeFormatQR",
                ["message"] = context.BarcodeMessage,
                ["messageEncoding"] = "iso-8859-1",
                ["altText"] = context.CardNumber
            }),
            ["storeCard"] = new JsonObject
            {
                ["primaryFields"] = new JsonArray(new JsonObject
                {
                    ["key"] = "balance",
                    ["label"] = isStamp ? "STAMPS" : "POINTS",
                    ["value"] = isStamp
                        ? $"{context.StampsBalance}/{context.StampGoal}"
                        : context.PointsBalance.ToString()
                }),
                ["secondaryFields"] = new JsonArray(
                    new JsonObject
                    {
                        ["key"] = "customer",
                        ["label"] = "MEMBER",
                        ["value"] = context.CustomerName
                    },
                    new JsonObject
                    {
                        ["key"] = "card",
                        ["label"] = "CARD",
                        ["value"] = context.CardNumber
                    })
            }
        };

        return pass.ToJsonString();
    }

    public byte[] BuildManifest(IReadOnlyDictionary<string, byte[]> files)
    {
        var manifest = new SortedDictionary<string, string>(StringComparer.Ordinal);

        foreach (var (name, content) in files)
        {
            if (string.Equals(name, "manifest.json", StringComparison.Ordinal) ||
                string.Equals(name, "signature", StringComparison.Ordinal))
                continue;

            manifest[name] = Convert.ToHexString(SHA1.HashData(content)).ToLowerInvariant();
        }

        return Encoding.UTF8.GetBytes(JsonSerializer.Serialize(manifest));
    }

    public Task<byte[]> BuildSignedPassAsync(ApplePassContext context, CancellationToken cancellationToken)
    {
        if (!IsConfigured)
            throw new WalletNotConfiguredException(
                "Apple Wallet signing is not configured. A .pkpass must be signed with a Pass Type ID certificate " +
                "from an Apple Developer Program membership ($99/year, in the business owner's name). Set " +
                "Wallet:Apple:SigningCertificateBase64, Wallet:Apple:SigningCertificatePassword and " +
                "Wallet:Apple:WwdrCertificateBase64 before this can produce a pass.");

        cancellationToken.ThrowIfCancellationRequested();

        var passJson = Encoding.UTF8.GetBytes(BuildPassJson(context));
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["pass.json"] = passJson,
            ["icon.png"] = PlaceholderPng,
            ["icon@2x.png"] = PlaceholderPng,
            ["logo.png"] = PlaceholderPng,
            ["logo@2x.png"] = PlaceholderPng
        };

        var manifest = BuildManifest(files);
        files["manifest.json"] = manifest;
        files["signature"] = SignManifest(manifest);

        return Task.FromResult(Zip(files));
    }

    /// <summary>Detached PKCS#7 over manifest.json, certificate + WWDR chain, as Apple requires.</summary>
    private byte[] SignManifest(byte[] manifest)
    {
        var signingCertificate = X509CertificateLoader.LoadPkcs12(
            Convert.FromBase64String(_options.SigningCertificateBase64),
            _options.SigningCertificatePassword,
            X509KeyStorageFlags.EphemeralKeySet | X509KeyStorageFlags.Exportable);

        var wwdr = X509CertificateLoader.LoadCertificate(Convert.FromBase64String(_options.WwdrCertificateBase64));

        var content = new ContentInfo(manifest);
        var signedCms = new SignedCms(content, detached: true);

        var signer = new CmsSigner(SubjectIdentifierType.SubjectKeyIdentifier, signingCertificate)
        {
            IncludeOption = X509IncludeOption.EndCertOnly,
            DigestAlgorithm = new Oid("1.3.14.3.2.26")
        };

        signer.Certificates.Add(wwdr);
        signedCms.ComputeSignature(signer);

        return signedCms.Encode();
    }

    private static byte[] Zip(IReadOnlyDictionary<string, byte[]> files)
    {
        using var stream = new MemoryStream();

        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in files)
            {
                var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
                using var entryStream = entry.Open();
                entryStream.Write(content, 0, content.Length);
            }
        }

        return stream.ToArray();
    }

    /// <summary>A 1x1 transparent PNG. Real pass artwork is uploaded by the tenant later.</summary>
    private static readonly byte[] PlaceholderPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");
}
