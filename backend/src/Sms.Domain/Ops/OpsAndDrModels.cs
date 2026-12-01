using System.Security.Cryptography;
using System.Text;

namespace Sms.Domain.Ops;

/// <summary>
/// Enforces a minimum +1000 serial jump on finance.number_counters after any restore drill
/// so post-restore receipt/voucher numbers can never collide with previously issued numbers.
/// </summary>
public static class NumberCounterJumpPolicy
{
    public const int MinimumSafeJumpDelta = 1000;

    public static long ComputePostRestoreSerial(long currentSerial, int requestedJumpDelta)
    {
        if (requestedJumpDelta < MinimumSafeJumpDelta)
        {
            throw new ArgumentOutOfRangeException(
                nameof(requestedJumpDelta),
                $"Post-restore counter jump delta must be at least {MinimumSafeJumpDelta}.");
        }

        return Math.Max(0L, currentSerial) + requestedJumpDelta;
    }

    public static bool IsJumpSafe(long serialBefore, long serialAfter)
        => serialAfter >= Math.Max(0L, serialBefore) + MinimumSafeJumpDelta;
}

/// <summary>
/// Enforces Central-First upgrades: branch servers cannot upgrade to a schema version newer than Central.
/// </summary>
public static class CentralFirstUpgradePolicy
{
    public static (bool Allowed, string StatusCode, string Reason) EvaluateNodeUpgrade(
        string nodeRole,
        string centralVersion,
        string targetVersion)
    {
        var role = (nodeRole ?? string.Empty).Trim();
        if (role.Equals("Central", StringComparison.OrdinalIgnoreCase))
        {
            return (true, "Passed", "Central node is eligible to upgrade first.");
        }

        if (!role.Equals("Branch", StringComparison.OrdinalIgnoreCase))
        {
            return (false, "BlockedCentralNotUpgraded", "NodeRole must be Central or Branch.");
        }

        if (!TryParseSemVer(centralVersion, out var centralParsed) ||
            !TryParseSemVer(targetVersion, out var targetParsed))
        {
            return (false, "BlockedCentralNotUpgraded", "Invalid semantic version format.");
        }

        if (centralParsed >= targetParsed)
        {
            return (true, "Passed", $"Central ({centralVersion}) is already at or ahead of target ({targetVersion}).");
        }

        return (false, "BlockedCentralNotUpgraded", "Central server must be upgraded to target version before branch nodes.");
    }

    private static bool TryParseSemVer(string raw, out Version parsed)
    {
        var cleaned = (raw ?? string.Empty).Trim().TrimStart('v', 'V');
        return Version.TryParse(cleaned, out parsed!);
    }
}

public static class BackupIntegrityHelper
{
    public static string ComputeSha256Hex(ReadOnlySpan<byte> payload)
    {
        var hash = SHA256.HashData(payload);
        return Convert.ToHexStringLower(hash);
    }

    public static bool VerifySha256Hex(ReadOnlySpan<byte> payload, string expectedHex)
    {
        if (string.IsNullOrWhiteSpace(expectedHex) || expectedHex.Length != 64)
        {
            return false;
        }

        var actualBytes = Encoding.ASCII.GetBytes(ComputeSha256Hex(payload));
        var expectedBytes = Encoding.ASCII.GetBytes(expectedHex.Trim().ToLowerInvariant());
        return CryptographicOperations.FixedTimeEquals(actualBytes, expectedBytes);
    }
}
