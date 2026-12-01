using FsCheck;
using FsCheck.Xunit;
using Sms.Domain.Ops;

namespace Sms.UnitTests;

public sealed class OpsDomainTests
{
    [Property(MaxTest = 100)]
    public bool OPS_NumberCounterJump_AlwaysAdvancesAtLeast1000(NonNegativeInt currentSerial, PositiveInt extraDelta)
    {
        var delta = NumberCounterJumpPolicy.MinimumSafeJumpDelta + (extraDelta.Get % 5000);
        var after = NumberCounterJumpPolicy.ComputePostRestoreSerial(currentSerial.Get, delta);
        return NumberCounterJumpPolicy.IsJumpSafe(currentSerial.Get, after);
    }

    [Fact]
    public void OPS_NumberCounterJump_RejectsDeltaBelow1000()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            NumberCounterJumpPolicy.ComputePostRestoreSerial(500, 999));
    }

    [Fact]
    public void OPS_CentralFirstUpgrade_BlocksBranchAheadOfCentral()
    {
        var blocked = CentralFirstUpgradePolicy.EvaluateNodeUpgrade("Branch", "1.15.0", "1.16.0");
        Assert.False(blocked.Allowed);
        Assert.Equal("BlockedCentralNotUpgraded", blocked.StatusCode);

        var centralOk = CentralFirstUpgradePolicy.EvaluateNodeUpgrade("Central", "1.15.0", "1.16.0");
        Assert.True(centralOk.Allowed);
        Assert.Equal("Passed", centralOk.StatusCode);

        var branchOk = CentralFirstUpgradePolicy.EvaluateNodeUpgrade("Branch", "1.16.0", "1.16.0");
        Assert.True(branchOk.Allowed);
        Assert.Equal("Passed", branchOk.StatusCode);
    }

    [Fact]
    public void OPS_BackupIntegrityHelper_VerifiesSha256ConstantTime()
    {
        var payload = "encrypted-manifest-payload"u8;
        var hash = BackupIntegrityHelper.ComputeSha256Hex(payload);
        Assert.Equal(64, hash.Length);
        Assert.True(BackupIntegrityHelper.VerifySha256Hex(payload, hash));
        Assert.False(BackupIntegrityHelper.VerifySha256Hex("tampered"u8, hash));
    }
}
