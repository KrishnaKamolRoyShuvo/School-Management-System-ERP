using System.Text;
using Microsoft.Extensions.Configuration;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;

namespace Sms.UnitTests;

public sealed class DeploymentHardeningTests
{
    [Fact]
    public void SmsInfrastructureAssembly_EmbedsAllSchemaScriptsMatchingDisk()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "database", "schema")))
        {
            dir = dir.Parent;
        }
        Assert.NotNull(dir);

        var diskFiles = Directory.GetFiles(Path.Combine(dir!.FullName, "database", "schema"), "*.sql")
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(16, diskFiles.Length);

        var assembly = typeof(SmsDbContext).Assembly;
        var embeddedNames = assembly.GetManifestResourceNames()
            .Where(name => name.Contains(".Persistence.SchemaScripts.", StringComparison.Ordinal) &&
                           name.EndsWith(".sql", StringComparison.OrdinalIgnoreCase))
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(16, embeddedNames.Length);

        for (var i = 0; i < diskFiles.Length; i++)
        {
            var diskContent = File.ReadAllText(diskFiles[i], Encoding.UTF8);
            using var stream = assembly.GetManifestResourceStream(embeddedNames[i])!;
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var embeddedContent = reader.ReadToEnd();
            Assert.Equal(diskContent, embeddedContent);
        }
    }

    [Fact]
    public void AesGcmFieldEncryptionService_NormalizesUnpaddedUrlSafeAndQuotedBase64Keys()
    {
        var padded = "sC4OkXmjK2nWtk6xpKlFxp/bHUULC6nWx58iOsm/b9I=";
        var unpadded = "sC4OkXmjK2nWtk6xpKlFxp/bHUULC6nWx58iOsm/b9I";
        var quotedUrlSafe = "\"sC4OkXmjK2nWtk6xpKlFxp_bHUULC6nWx58iOsm_b9I\"";

        var svcPadded = new AesGcmFieldEncryptionService(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["FIELD_ENCRYPTION_KEY_BASE64"] = padded,
                ["BLIND_INDEX_HMAC_KEY_BASE64"] = padded,
            })
            .Build());

        var svcUnpadded = new AesGcmFieldEncryptionService(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["FIELD_ENCRYPTION_KEY_BASE64"] = unpadded,
                ["BLIND_INDEX_HMAC_KEY_BASE64"] = unpadded,
            })
            .Build());

        var svcQuotedUrlSafe = new AesGcmFieldEncryptionService(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["FIELD_ENCRYPTION_KEY_BASE64"] = quotedUrlSafe,
                ["BLIND_INDEX_HMAC_KEY_BASE64"] = quotedUrlSafe,
            })
            .Build());

        Assert.Equal(svcPadded.EncryptionKey, svcUnpadded.EncryptionKey);
        Assert.Equal(svcPadded.EncryptionKey, svcQuotedUrlSafe.EncryptionKey);
        Assert.Equal(svcPadded.BlindIndexKey, svcUnpadded.BlindIndexKey);
        Assert.Equal(svcPadded.BlindIndexKey, svcQuotedUrlSafe.BlindIndexKey);

        var cipher = svcPadded.Encrypt("hello-render-neon");
        Assert.Equal("hello-render-neon", svcUnpadded.Decrypt(cipher));
        Assert.Equal("hello-render-neon", svcQuotedUrlSafe.Decrypt(cipher));
    }
}
