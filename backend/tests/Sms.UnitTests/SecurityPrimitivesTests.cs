using Microsoft.Extensions.Configuration;
using Sms.Domain.Security;
using Sms.Infrastructure.Security;

namespace Sms.UnitTests;

public sealed class SecurityPrimitivesTests
{
    [Fact]
    public void SEC002_Pbkdf2Hasher_GeneratesDistinctSaltsAndVerifiesCorrectly()
    {
        var hasher = new Pbkdf2PasswordHasher();
        var hash1 = hasher.HashSecret("StrongPass#2026!");
        var hash2 = hasher.HashSecret("StrongPass#2026!");

        Assert.NotEqual(hash1, hash2);
        Assert.True(hasher.VerifySecret("StrongPass#2026!", hash1));
        Assert.False(hasher.VerifySecret("WrongPass#2026!", hash1));
    }

    [Fact]
    public void SEC003_Rfc6238Totp_GeneratesAndVerifiesSixDigitCode()
    {
        var totp = new Rfc6238TotpService();
        var secret = totp.GenerateBase32Secret();
        var now = DateTimeOffset.UtcNow;

        var code = totp.ComputeCurrentCode(secret, now);
        Assert.Equal(6, code.Length);
        Assert.True(totp.VerifyCode(secret, code, now));
        Assert.True(totp.VerifyCode(secret, code, now.AddSeconds(25)));
        Assert.False(totp.VerifyCode(secret, "000000", now.AddMinutes(5)));
    }

    [Fact]
    public void SEC009_AesGcmFieldEncryption_ProtectsPlaintextAndProducesDeterministicBlindHash()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();
        var crypto = new AesGcmFieldEncryptionService(config);

        var cipher1 = crypto.Encrypt("103.112.44.55");
        var cipher2 = crypto.Encrypt("103.112.44.55");

        Assert.NotEqual(cipher1, cipher2); // Random nonce per encryption
        Assert.Equal("103.112.44.55", crypto.Decrypt(cipher1));
        Assert.Equal(crypto.ComputeBlindHash("103.112.44.55"), crypto.ComputeBlindHash(" 103.112.44.55 "));
    }

    [Fact]
    public void FND_MakerCheckerEvaluator_AppliesThresholdRulesAccurately()
    {
        Assert.False(MakerCheckerEvaluator.RequiresSecondApprover(ApprovalRuleMode.SingleAuthorized, 0m, 50000m));
        Assert.True(MakerCheckerEvaluator.RequiresSecondApprover(ApprovalRuleMode.AlwaysTwoPerson, null, 1m));
        Assert.False(MakerCheckerEvaluator.RequiresSecondApprover(ApprovalRuleMode.TwoPersonAboveThreshold, 1000m, 999.99m));
        Assert.True(MakerCheckerEvaluator.RequiresSecondApprover(ApprovalRuleMode.TwoPersonAboveThreshold, 1000m, 1000.00m));
    }
}
