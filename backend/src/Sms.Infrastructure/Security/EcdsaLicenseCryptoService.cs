using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Sms.Application.Admin;

namespace Sms.Infrastructure.Security;

/// <summary>
/// ECDSA P-256 asymmetric license signing and verification.
/// Production deployments provide only LICENSE_PUBLIC_KEY_PEM on school servers;
/// private key remains offline with the vendor/Super Admin.
/// </summary>
public sealed class EcdsaLicenseCryptoService : ILicenseCryptoService
{
    private readonly ECDsa _verifier;
    private readonly ECDsa? _signer;

    public string KeyId { get; }

    public EcdsaLicenseCryptoService(IConfiguration configuration)
    {
        KeyId = string.IsNullOrWhiteSpace(configuration["LICENSE_KEY_ID"])
            ? "sms-ecdsa-v1"
            : configuration["LICENSE_KEY_ID"]!.Trim();

        var publicPem = configuration["LICENSE_PUBLIC_KEY_PEM"];
        var privatePem = configuration["LICENSE_PRIVATE_KEY_PEM"];

        if (!string.IsNullOrWhiteSpace(publicPem))
        {
            _verifier = ECDsa.Create();
            _verifier.ImportFromPem(publicPem);

            if (!string.IsNullOrWhiteSpace(privatePem))
            {
                _signer = ECDsa.Create();
                _signer.ImportFromPem(privatePem);
            }
        }
        else
        {
            var generated = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            _signer = generated;
            _verifier = generated;
        }
    }

    public string SignPayload(string canonicalPayloadJson)
    {
        if (_signer is null)
            throw new InvalidOperationException("License private key is not configured on this server.");

        var bytes = Encoding.UTF8.GetBytes(canonicalPayloadJson);
        var sig = _signer.SignData(bytes, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        return Convert.ToBase64String(sig);
    }

    public bool VerifyPayload(string canonicalPayloadJson, string signatureBase64)
    {
        if (string.IsNullOrWhiteSpace(canonicalPayloadJson) || string.IsNullOrWhiteSpace(signatureBase64))
            return false;

        try
        {
            var bytes = Encoding.UTF8.GetBytes(canonicalPayloadJson);
            var sig = Convert.FromBase64String(signatureBase64.Trim());
            return _verifier.VerifyData(bytes, sig, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        }
        catch (FormatException)
        {
            return false;
        }
        catch (CryptographicException)
        {
            return false;
        }
    }
}
