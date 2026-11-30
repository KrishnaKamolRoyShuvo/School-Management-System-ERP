namespace Sms.Domain.Licensing;

public static class ModuleCatalog
{
    public const string Admissions = "ADMISSIONS";
    public const string Lifecycle = "LIFECYCLE";
    public const string Attendance = "ATTENDANCE";
    public const string Exams = "EXAMS";
    public const string Timetable = "TIMETABLE";
    public const string Accounting = "ACCOUNTING";
    public const string Fees = "FEES";
    public const string Hr = "HR";
    public const string Transport = "TRANSPORT";

    public static readonly IReadOnlyList<string> AllOptionalModules =
    [
        Admissions,
        Lifecycle,
        Attendance,
        Exams,
        Timetable,
        Accounting,
        Fees,
        Hr,
        Transport
    ];
}

public static class LicenseEntitlementEvaluator
{
    public static string? ResolveModuleFromApiPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;

        var normalized = path.Trim().ToLowerInvariant();
        if (normalized.StartsWith("/api/v1/admissions", StringComparison.Ordinal)) return ModuleCatalog.Admissions;
        if (normalized.StartsWith("/api/v1/lifecycle", StringComparison.Ordinal)) return ModuleCatalog.Lifecycle;
        if (normalized.StartsWith("/api/v1/attendance", StringComparison.Ordinal)) return ModuleCatalog.Attendance;
        if (normalized.StartsWith("/api/v1/exams", StringComparison.Ordinal)) return ModuleCatalog.Exams;
        if (normalized.StartsWith("/api/v1/timetable", StringComparison.Ordinal)) return ModuleCatalog.Timetable;
        if (normalized.StartsWith("/api/v1/accounting", StringComparison.Ordinal)) return ModuleCatalog.Accounting;
        if (normalized.StartsWith("/api/v1/fees", StringComparison.Ordinal)) return ModuleCatalog.Fees;
        if (normalized.StartsWith("/api/v1/hr", StringComparison.Ordinal)) return ModuleCatalog.Hr;
        if (normalized.StartsWith("/api/v1/transport", StringComparison.Ordinal)) return ModuleCatalog.Transport;

        return null;
    }

    public static bool ValidateNonSuperAdminRoleAssignment(IEnumerable<string> roleCodes)
    {
        return !roleCodes.Any(r => string.Equals(r?.Trim(), "SUPER_ADMIN", StringComparison.OrdinalIgnoreCase));
    }

    public static IReadOnlyList<string> IntersectBasicAdminModules(
        IEnumerable<string> licensedModules,
        IEnumerable<string> superAdminDisabledModules)
    {
        var disabled = new HashSet<string>(
            superAdminDisabledModules.Select(m => m.Trim().ToUpperInvariant()),
            StringComparer.OrdinalIgnoreCase);

        return licensedModules
            .Select(m => m.Trim().ToUpperInvariant())
            .Where(m => !string.IsNullOrEmpty(m) && !disabled.Contains(m))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(m => m, StringComparer.Ordinal)
            .ToList();
    }
}
