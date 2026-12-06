namespace Sms.Domain.Security;

public enum TwoFactorChannel
{
    AuthenticatorTotp = 1,
    SmsAndTotp = 2,
    EmailAndTotp = 3
}

public enum ApprovalRuleMode
{
    SingleAuthorized = 1,
    AlwaysTwoPerson = 2,
    TwoPersonAboveThreshold = 3
}

public static class PermissionCodes
{
    public const string SuperAdminTopologyManage = "superadmin.topology.manage";
    public const string SuperAdminFeaturesManage = "superadmin.features.manage";
    public const string SuperAdminIntegrationsManage = "superadmin.integrations.manage";
    public const string SecurityVaultUnlock = "security.vault.unlock";
    public const string SecurityUsersManage2Fa = "security.users.manage_2fa";
    public const string SecurityUsersDisableLocal = "security.users.disable_local";
    public const string BranchesCreateAndCode = "branches.create_and_code";
    public const string AcademicsStructureManage = "academics.structure.manage";
    public const string AdmissionManage = "admission.manage";
    public const string StudentsLifecycleManage = "students.lifecycle.manage";
    public const string AttendanceMark = "attendance.mark";
    public const string AttendanceApproveCorrection = "attendance.correction.approve";
    public const string AttendanceStaffManage = "attendance.staff.manage";
    public const string ExamsManage = "exams.manage";
    public const string ExamsVerify = "exams.verify";
    public const string ExamsApprovePublish = "exams.approve_publish";
    public const string TimetableManage = "timetable.manage";
    public const string FinanceLedgerPost = "finance.ledger.post";
    public const string FinanceCashClose = "finance.cash.close";
    public const string FinanceApproveReversal = "finance.reversal.approve";
    public const string FinanceFormsManage = "finance.forms.manage";
    public const string FinanceArchiveView = "finance.archive.view";
    public const string HrManage = "hr.manage";
    public const string PayrollManage = "payroll.manage";
    public const string PayrollApproveBulk = "payroll.bulk.approve";
    public const string HrPinReset = "hr.pin.reset";
    public const string AdminSettingsManage = "admin.settings.manage";
    public const string AdminUsersManage = "admin.users.manage";
    public const string TransportManage = "transport.manage";
    public const string SyncManage = "sync.manage";
    public const string SyncConflictsResolve = "sync.conflicts.resolve";
    public const string CommsNoticesManage = "comms.notices.manage";
    public const string CommsNotificationsSend = "comms.notifications.send";
    public const string PortalAccess = "portal.access";
    public const string ChatbotUse = "chatbot.use";
    public const string ReportsView = "reports.view";
    public const string ReportsExport = "reports.export";
    public const string OpsView = "ops.view";
    public const string OpsManage = "ops.manage";
    public const string HelpRead = "help.read";
}

public static class RoleCodes
{
    public const string SuperAdmin = "SUPER_ADMIN";
    public const string Owner = "OWNER";
    public const string Auditor = "AUDITOR";
    public const string InstitutionAdmin = "INSTITUTION_ADMIN";
    public const string BranchAdmin = "BRANCH_ADMIN";
    public const string Teacher = "TEACHER";
    public const string Accountant = "ACCOUNTANT";
    public const string HrManager = "HR_MANAGER";
    public const string Student = "STUDENT";
    public const string Guardian = "GUARDIAN";
    public const string Staff = "STAFF";
}

/// <summary>
/// Evaluates whether a sensitive action requires a second approver under the configured rule.
/// </summary>
public static class MakerCheckerEvaluator
{
    public static bool RequiresSecondApprover(
        ApprovalRuleMode mode,
        decimal? thresholdBdt,
        decimal? transactionAmountBdt)
    {
        return mode switch
        {
            ApprovalRuleMode.AlwaysTwoPerson => true,
            ApprovalRuleMode.TwoPersonAboveThreshold =>
                thresholdBdt is null || (transactionAmountBdt ?? 0m) >= thresholdBdt.Value,
            _ => false
        };
    }
}
