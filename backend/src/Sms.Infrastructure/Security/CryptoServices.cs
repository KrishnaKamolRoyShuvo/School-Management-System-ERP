using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Sms.Application.Security;

namespace Sms.Infrastructure.Security;

/// <summary>
/// PBKDF2-SHA512 secret hasher (310,000 iterations per OWASP guidelines) with per-secret 16-byte random salt
/// and constant-time verification for passwords, payout PINs, and Vault passphrases.
/// </summary>
public sealed class Pbkdf2PasswordHasher : IPasswordHasher
{
    private const int SaltBytes = 16;
    private const int HashBytes = 32;
    private const int Iterations = 310_000;

    public string HashSecret(string plaintext)
    {
        if (string.IsNullOrEmpty(plaintext))
            throw new ArgumentException("Secret cannot be empty.", nameof(plaintext));

        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var derived = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(plaintext),
            salt,
            Iterations,
            HashAlgorithmName.SHA512,
            HashBytes);

        return $"PBKDF2$SHA512${Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(derived)}";
    }

    public bool VerifySecret(string plaintext, string storedHash)
    {
        if (string.IsNullOrEmpty(plaintext) || string.IsNullOrWhiteSpace(storedHash))
            return false;

        var parts = storedHash.Split('$');
        if (parts.Length != 5 || parts[0] != "PBKDF2" || !int.TryParse(parts[2], out var iterations))
            return false;

        var salt = Convert.FromBase64String(parts[3]);
        var expected = Convert.FromBase64String(parts[4]);

        var actual = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(plaintext),
            salt,
            iterations,
            HashAlgorithmName.SHA512,
            expected.Length);

        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }
}

/// <summary>
/// Offline-capable RFC 6238 TOTP generator and verifier (6 digits, 30s period, +/- 1 window skew).
/// </summary>
public sealed class Rfc6238TotpService : ITotpService
{
    private const string Base32Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public string GenerateBase32Secret()
    {
        var bytes = RandomNumberGenerator.GetBytes(20);
        return ToBase32(bytes);
    }

    public string BuildOtpAuthUri(string issuer, string accountEmail, string base32Secret)
    {
        var encodedIssuer = Uri.EscapeDataString(issuer);
        var encodedAccount = Uri.EscapeDataString(accountEmail);
        return $"otpauth://totp/{encodedIssuer}:{encodedAccount}?secret={base32Secret}&issuer={encodedIssuer}&digits=6&period=30";
    }

    public string ComputeCurrentCode(string base32Secret, DateTimeOffset? utcNow = null)
    {
        var step = (utcNow ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds() / 30;
        return ComputeCodeAtStep(FromBase32(base32Secret), step);
    }

    public bool VerifyCode(string base32Secret, string sixDigitCode, DateTimeOffset? utcNow = null)
    {
        if (string.IsNullOrWhiteSpace(sixDigitCode) || sixDigitCode.Trim().Length != 6)
            return false;

        var secretBytes = FromBase32(base32Secret);
        var currentStep = (utcNow ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds() / 30;
        var cleanCodeBytes = Encoding.ASCII.GetBytes(sixDigitCode.Trim());

        for (var offset = -1; offset <= 1; offset++)
        {
            var candidate = ComputeCodeAtStep(secretBytes, currentStep + offset);
            if (CryptographicOperations.FixedTimeEquals(cleanCodeBytes, Encoding.ASCII.GetBytes(candidate)))
                return true;
        }

        return false;
    }

    private static string ComputeCodeAtStep(byte[] key, long timestep)
    {
        Span<byte> counter = stackalloc byte[8];
        for (var i = 7; i >= 0; i--)
        {
            counter[i] = (byte)(timestep & 0xFF);
            timestep >>= 8;
        }

        var hash = HMACSHA1.HashData(key, counter);
        var offset = hash[^1] & 0x0F;
        var binary = ((hash[offset] & 0x7F) << 24)
                   | ((hash[offset + 1] & 0xFF) << 16)
                   | ((hash[offset + 2] & 0xFF) << 8)
                   | (hash[offset + 3] & 0xFF);

        var otp = binary % 1_000_000;
        return otp.ToString("D6");
    }

    private static string ToBase32(ReadOnlySpan<byte> data)
    {
        var sb = new StringBuilder((data.Length * 8 + 4) / 5);
        int buffer = data[0];
        var next = 1;
        var bitsLeft = 8;

        while (bitsLeft > 0 || next < data.Length)
        {
            if (bitsLeft < 5)
            {
                if (next < data.Length)
                {
                    buffer = (buffer << 8) | data[next++];
                    bitsLeft += 8;
                }
                else
                {
                    var pad = 5 - bitsLeft;
                    buffer <<= pad;
                    bitsLeft += pad;
                }
            }

            var index = (buffer >> (bitsLeft - 5)) & 0x1F;
            bitsLeft -= 5;
            sb.Append(Base32Alphabet[index]);
        }

        return sb.ToString();
    }

    private static byte[] FromBase32(string base32)
    {
        var clean = base32.Trim().TrimEnd('=').ToUpperInvariant();
        var output = new List<byte>(clean.Length * 5 / 8);
        var buffer = 0;
        var bitsLeft = 0;

        foreach (var ch in clean)
        {
            var val = Base32Alphabet.IndexOf(ch);
            if (val < 0)
                throw new ArgumentException("Invalid Base32 TOTP secret.", nameof(base32));

            buffer = (buffer << 5) | val;
            bitsLeft += 5;

            if (bitsLeft >= 8)
            {
                output.Add((byte)((buffer >> (bitsLeft - 8)) & 0xFF));
                bitsLeft -= 8;
            }
        }

        return output.ToArray();
    }
}

/// <summary>
/// AES-256-GCM field encryption and keyed HMAC-SHA256 blind indexing (keys kept outside PostgreSQL).
/// </summary>
public sealed class AesGcmFieldEncryptionService : IFieldEncryptionService
{
    public byte[] EncryptionKey { get; }
    public byte[] BlindIndexKey { get; }

    public AesGcmFieldEncryptionService(IConfiguration configuration)
    {
        EncryptionKey = Resolve32ByteKey(
            configuration["FIELD_ENCRYPTION_KEY_BASE64"],
            "MDEyMzQ1Njc4OWFiY2RlZjAxMjM0NTY3ODlhYmNkZWY=");
        BlindIndexKey = Resolve32ByteKey(
            configuration["BLIND_INDEX_HMAC_KEY_BASE64"],
            "ZmVkY2JhOTg3NjU0MzIxMGZlZGNiYTk4NzY1NDMyMTA=");
    }

    public byte[] Encrypt(string plaintext)
    {
        var plainBytes = Encoding.UTF8.GetBytes(plaintext);
        var output = new byte[12 + 16 + plainBytes.Length];
        var nonce = output.AsSpan(0, 12);
        var tag = output.AsSpan(12, 16);
        var cipher = output.AsSpan(28);

        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(EncryptionKey, 16);
        aes.Encrypt(nonce, plainBytes, cipher, tag);
        return output;
    }

    public string Decrypt(byte[] ciphertextBlob)
    {
        var nonce = ciphertextBlob.AsSpan(0, 12);
        var tag = ciphertextBlob.AsSpan(12, 16);
        var cipher = ciphertextBlob.AsSpan(28);
        var plain = new byte[cipher.Length];

        using var aes = new AesGcm(EncryptionKey, 16);
        aes.Decrypt(nonce, cipher, tag, plain);
        return Encoding.UTF8.GetString(plain);
    }

    public string ComputeBlindHash(string normalizedValue)
    {
        var digest = HMACSHA256.HashData(BlindIndexKey, Encoding.UTF8.GetBytes(normalizedValue.Trim()));
        return Convert.ToHexStringLower(digest);
    }

    private static byte[] Resolve32ByteKey(string? base64OrNull, string devFallbackBase64)
    {
        var raw = string.IsNullOrWhiteSpace(base64OrNull)
            ? devFallbackBase64
            : base64OrNull.Trim().Trim('"', '\'').Replace('-', '+').Replace('_', '/');
        var mod = raw.Length % 4;
        if (mod != 0)
        {
            raw = raw.PadRight(raw.Length + (4 - mod), '=');
        }
        var bytes = Convert.FromBase64String(raw);
        if (bytes.Length == 32)
            return bytes;

        return SHA256.HashData(bytes);
    }
}
