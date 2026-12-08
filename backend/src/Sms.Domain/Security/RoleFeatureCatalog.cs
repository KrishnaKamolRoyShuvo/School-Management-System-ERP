namespace Sms.Domain.Security;

public sealed record RoleMetadata(
    string RoleCode,
    string LabelEn,
    string LabelBn,
    string SummaryEn,
    string SummaryBn,
    bool DefaultSelfSignup,
    bool DefaultRequire2Fa);

public sealed record RoleFeatureDefinition(
    string FeatureCode,
    string RoleCode,
    string Category,
    string LabelEn,
    string LabelBn,
    bool DefaultEnabled,
    string? ApiRoutePrefix = null);

/// <summary>
/// Authoritative catalog of all 10 platform roles and 115 granular per-role feature switches
/// controlled by the Vendor Super Admin Configurator and enforced at both UI and API layers.
/// </summary>
public static class RoleFeatureCatalog
{
    public static readonly IReadOnlyList<RoleMetadata> Roles =
    [
        new(RoleCodes.Guardian, "Parent / Guardian", "অভিভাবক / পিতামাতা",
            "View child routines, attendance, results, growth charts, and pay tuition fees.",
            "সন্তানের রুটিন, উপস্থিতি, ফলাফল, গ্রোথ চার্ট দেখুন ও ফি পরিশোধ করুন।", true, true),
        new(RoleCodes.Student, "Student", "শিক্ষার্থী",
            "Track class & exam routines, attendance, published results, and notices.",
            "ক্লাস ও পরীক্ষার রুটিন, উপস্থিতি, ফলাফল এবং নোটিশ দেখুন।", true, true),
        new(RoleCodes.Teacher, "Teacher", "শিক্ষক",
            "Manage daily attendance, enter exam marks, check class routines, and view notices.",
            "দৈনিক উপস্থিতি, পরীক্ষার নম্বর এন্ট্রি, ক্লাস রুটিন ও নোটিশ পরিচালনা করুন।", true, true),
        new(RoleCodes.Accountant, "Accounts", "হিসাব ও অর্থ",
            "Collect fees, reconcile online payments, post vouchers, and audit Trial Balance.",
            "ফি আদায়, অনলাইন পেমেন্ট সমন্বয়, ভাউচার ও ট্রায়াল ব্যালেন্স পরিচালনা করুন।", true, true),
        new(RoleCodes.HrManager, "HR & Payroll", "এইচআর ও বেতন",
            "Manage employee contracts, leave approvals, payroll runs, and payout PINs.",
            "কর্মচারী চুক্তি, ছুটি অনুমোদন, বেতন ও পিন পরিচালনা করুন।", true, true),
        new(RoleCodes.BranchAdmin, "Branch Admin", "শাখা অ্যাডমিন",
            "Run branch admissions, student lifecycle, academics, and staff operations.",
            "শাখার ভর্তি, শিক্ষার্থী লাইফসাইকেল, একাডেমিক্স ও স্টাফ পরিচালনা করুন।", true, true),
        new(RoleCodes.InstitutionAdmin, "Organization Admin", "প্রতিষ্ঠান অ্যাডমিন",
            "Oversee multi-branch academics, finance approvals, reports, and user accounts.",
            "বহু-শাখার একাডেমিক্স, আর্থিক অনুমোদন, রিপোর্ট ও ইউজার পরিচালনা করুন।", true, true),
        new(RoleCodes.Owner, "Owner / Founder", "প্রতিষ্ঠাতা / মালিক",
            "Executive KPIs, financial surplus, multi-branch oversight, Security Vault, and approvals.",
            "প্রতিষ্ঠানের মূল কেপিআই, আয়-ব্যয়, শাখা তদারকি ও সিকিউরিটি ভল্ট দেখুন।", true, true),
        new(RoleCodes.Staff, "Staff & Transport", "স্টাফ ও পরিবহন",
            "Operate bus routes, vehicle assignments, fuel vouchers, and staff notices.",
            "বাস রুট, আসন বরাদ্দ, জ্বালানি খরচ ও স্টাফ নোটিশ পরিচালনা করুন।", true, true),
        new(RoleCodes.SuperAdmin, "Super Admin (Creator)", "সুপার অ্যাডমিন (নির্মাতা)",
            "Configure 10-role feature matrix, branches, ECDSA policy locks, and system health.",
            "১০টি রোলের ফিচার সুইচ, শাখা, পলিসি লক ও সিস্টেম স্বাস্থ্য নিয়ন্ত্রণ করুন।", false, true)
    ];

    public static readonly IReadOnlyList<RoleFeatureDefinition> Features =
    [
        // 1. GUARDIAN (14 features)
        new("guardian.dashboard", RoleCodes.Guardian, "Portal", "Parent Dashboard", "অভিভাবক ড্যাশবোর্ড", true),
        new("guardian.child_switcher", RoleCodes.Guardian, "Portal", "Multi-Child Switcher", "একাধিক সন্তান পরিবর্তন", true),
        new("guardian.class_routine", RoleCodes.Guardian, "Academics", "Class Routine", "ক্লাস রুটিন", true),
        new("guardian.exam_routine", RoleCodes.Guardian, "Academics", "Exam Routine", "পরীক্ষার রুটিন", true),
        new("guardian.results", RoleCodes.Guardian, "Academics", "Published Exam Results", "প্রকাশিত পরীক্ষার ফলাফল", true),
        new("guardian.growth_chart", RoleCodes.Guardian, "Academics", "Academic Growth Chart", "একাডেমিক অগ্রগতি চার্ট", true),
        new("guardian.attendance", RoleCodes.Guardian, "Academics", "Attendance Summary", "উপস্থিতির বিবরণ", true),
        new("guardian.fees_view", RoleCodes.Guardian, "Finance", "View Fee Dues & History", "বকেয়া ও পরিশোধিত ফি দেখুন", true),
        new("guardian.fees_pay", RoleCodes.Guardian, "Finance", "Pay Student Fees Online", "অনলাইনে ফি পরিশোধ করুন", true, "/api/v1/portal/parent/pay-fee"),
        new("guardian.receipts", RoleCodes.Guardian, "Finance", "Download Fee Receipts", "রশিদ ডাউনলোড", true),
        new("guardian.notices", RoleCodes.Guardian, "Comms", "School Notices", "স্কুল নোটিশ", true, "/api/v1/comms/notices"),
        new("guardian.chatbot", RoleCodes.Guardian, "Comms", "Zero-Leak Help Assistant", "জিরো-লিক সহায়ক চ্যাটবট", true, "/api/v1/comms/chatbot"),
        new("guardian.self_signup", RoleCodes.Guardian, "Access", "Allow Parent Self Sign-Up", "অভিভাবক নিজে সাইন-আপ", true),
        new("guardian.require_2fa", RoleCodes.Guardian, "Security", "Require 2FA Authentication", "২-স্তর যাচাইকরণ (2FA)", true),

        // 2. STUDENT (12 features)
        new("student.dashboard", RoleCodes.Student, "Portal", "Student Dashboard", "শিক্ষার্থী ড্যাশবোর্ড", true),
        new("student.class_routine", RoleCodes.Student, "Academics", "Class Routine", "ক্লাস রুটিন", true),
        new("student.exam_routine", RoleCodes.Student, "Academics", "Exam Routine", "পরীক্ষার রুটিন", true),
        new("student.results", RoleCodes.Student, "Academics", "Published Results", "প্রকাশিত ফলাফল", true),
        new("student.growth_chart", RoleCodes.Student, "Academics", "Growth Chart", "অগ্রগতি চার্ট", true),
        new("student.attendance", RoleCodes.Student, "Academics", "My Attendance", "আমার উপস্থিতি", true),
        new("student.fees_view", RoleCodes.Student, "Finance", "View Fee Status", "ফি অবস্থা দেখুন", true),
        new("student.notices", RoleCodes.Student, "Comms", "Student Notices", "শিক্ষার্থী নোটিশ", true, "/api/v1/comms/notices"),
        new("student.chatbot", RoleCodes.Student, "Comms", "Zero-Leak Assistant", "জিরো-লিক অ্যাসিস্ট্যান্ট", true, "/api/v1/comms/chatbot"),
        new("student.help_guide", RoleCodes.Student, "Comms", "User Guide", "ব্যবহার নির্দেশিকা", true),
        new("student.self_signup", RoleCodes.Student, "Access", "Allow Student Self Sign-Up", "শিক্ষার্থী নিজে সাইন-আপ", true),
        new("student.require_2fa", RoleCodes.Student, "Security", "Require 2FA Authentication", "২-স্তর যাচাইকরণ (2FA)", true),

        // 3. TEACHER (12 features)
        new("teacher.dashboard", RoleCodes.Teacher, "Portal", "Teacher Workspace", "শিক্ষক ওয়ার্কস্পেস", true),
        new("teacher.attendance_mark", RoleCodes.Teacher, "Academics", "Mark Daily Attendance", "দৈনিক উপস্থিতি গ্রহণ", true, "/api/v1/attendance"),
        new("teacher.attendance_correction", RoleCodes.Teacher, "Academics", "Request Attendance Correction", "উপস্থিতি সংশোধনের আবেদন", true),
        new("teacher.exams_marks", RoleCodes.Teacher, "Academics", "Enter Exam Marks", "পরীক্ষার নম্বর এন্ট্রি", true, "/api/v1/exams"),
        new("teacher.exams_routine", RoleCodes.Teacher, "Academics", "View Exam Routine", "পরীক্ষার রুটিন দেখুন", true),
        new("teacher.timetable_view", RoleCodes.Teacher, "Academics", "View Class Timetable", "ক্লাস রুটিন দেখুন", true, "/api/v1/timetable"),
        new("teacher.substitutes_view", RoleCodes.Teacher, "Academics", "Substitute Alerts", "বিকল্প শিক্ষক সতর্কতা", true),
        new("teacher.sections_roster", RoleCodes.Teacher, "Academics", "Assigned Section Roster", "নির্ধারিত শাখার শিক্ষার্থী তালিকা", true),
        new("teacher.notices", RoleCodes.Teacher, "Comms", "Teacher & General Notices", "শিক্ষক ও সাধারণ নোটিশ", true, "/api/v1/comms/notices"),
        new("teacher.chatbot", RoleCodes.Teacher, "Comms", "Zero-Leak Assistant", "জিরো-লিক অ্যাসিস্ট্যান্ট", true, "/api/v1/comms/chatbot"),
        new("teacher.self_signup", RoleCodes.Teacher, "Access", "Allow Teacher Self Sign-Up", "শিক্ষক নিজে সাইন-আপ", true),
        new("teacher.require_2fa", RoleCodes.Teacher, "Security", "Require 2FA Authentication", "২-স্তর যাচাইকরণ (2FA)", true),

        // 4. ACCOUNTANT (12 features)
        new("accountant.dashboard", RoleCodes.Accountant, "Portal", "Accounts Executive View", "হিসাব সারসংক্ষেপ", true),
        new("accountant.fees_collect", RoleCodes.Accountant, "Finance", "Collect Student Fees", "শিক্ষার্থী ফি আদায়", true, "/api/v1/fees"),
        new("accountant.fees_receipts", RoleCodes.Accountant, "Finance", "Print QR Fee Receipts", "কিউআর রশিদ প্রিন্ট", true),
        new("accountant.double_payment", RoleCodes.Accountant, "Finance", "Double-Payment Cases", "দ্বৈত পেমেন্ট নিষ্পত্তি", true),
        new("accountant.coa_journals", RoleCodes.Accountant, "Accounting", "Chart of Accounts & Journals", "চার্ট অব অ্যাকাউন্টস ও জার্নাল", true, "/api/v1/accounting"),
        new("accountant.expenses", RoleCodes.Accountant, "Accounting", "Post Expense Vouchers", "ব্যয় ভাউচার এন্ট্রি", true),
        new("accountant.cash_close", RoleCodes.Accountant, "Accounting", "Daily Cash-Box Close", "দৈনিক ক্যাশ ক্লোজ", true),
        new("accountant.trial_balance", RoleCodes.Accountant, "Reports", "Trial Balance & Ledger Export", "ট্রায়াল ব্যালেন্স ও এক্সপোর্ট", true, "/api/v1/reports"),
        new("accountant.notices", RoleCodes.Accountant, "Comms", "Office Notices", "অফিস নোটিশ", true, "/api/v1/comms/notices"),
        new("accountant.chatbot", RoleCodes.Accountant, "Comms", "Zero-Leak Assistant", "জিরো-লিক অ্যাসিস্ট্যান্ট", true, "/api/v1/comms/chatbot"),
        new("accountant.self_signup", RoleCodes.Accountant, "Access", "Allow Accounts Self Sign-Up", "হিসাবরক্ষক নিজে সাইন-আপ", true),
        new("accountant.require_2fa", RoleCodes.Accountant, "Security", "Require 2FA Authentication", "২-স্তর যাচাইকরণ (2FA)", true),

        // 5. HR_MANAGER (11 features)
        new("hr.dashboard", RoleCodes.HrManager, "Portal", "HR & Payroll Workspace", "এইচআর ও বেতন ওয়ার্কস্পেস", true),
        new("hr.contracts", RoleCodes.HrManager, "HR", "Employee Contracts", "কর্মচারী চুক্তি", true, "/api/v1/hr"),
        new("hr.leave_manage", RoleCodes.HrManager, "HR", "Leave Types & Approvals", "ছুটির ধরন ও অনুমোদন", true),
        new("hr.staff_attendance", RoleCodes.HrManager, "HR", "Staff Attendance", "কর্মচারী উপস্থিতি", true, "/api/v1/attendance"),
        new("hr.payroll_run", RoleCodes.HrManager, "Payroll", "Run Monthly Payroll", "মাসিক বেতন প্রস্তুত", true),
        new("hr.incentives", RoleCodes.HrManager, "Payroll", "Manage Staff Incentives", "উৎসাহ ভাতা পরিচালনা", true),
        new("hr.payout_pins", RoleCodes.HrManager, "Payroll", "Reset Employee Payout PINs", "পে-আউট পিন রিসেট", true),
        new("hr.reports", RoleCodes.HrManager, "Reports", "HR Summary Reports", "এইচআর রিপোর্ট", true, "/api/v1/reports"),
        new("hr.notices", RoleCodes.HrManager, "Comms", "Employee Notices", "কর্মচারী নোটিশ", true, "/api/v1/comms/notices"),
        new("hr.self_signup", RoleCodes.HrManager, "Access", "Allow HR Self Sign-Up", "এইচআর নিজে সাইন-আপ", true),
        new("hr.require_2fa", RoleCodes.HrManager, "Security", "Require 2FA Authentication", "২-স্তর যাচাইকরণ (2FA)", true),

        // 6. BRANCH_ADMIN (14 features)
        new("branch_admin.dashboard", RoleCodes.BranchAdmin, "Portal", "Branch KPI Dashboard", "শাখা কেপিআই ড্যাশবোর্ড", true),
        new("branch_admin.academics", RoleCodes.BranchAdmin, "Academics", "Classes, Shifts & Sections", "শ্রেণি, শিফট ও শাখা", true, "/api/v1/academics"),
        new("branch_admin.students", RoleCodes.BranchAdmin, "People", "Students & Guardians", "শিক্ষার্থী ও অভিভাবক", true, "/api/v1/people"),
        new("branch_admin.admissions", RoleCodes.BranchAdmin, "Admissions", "Admission Cycles & Intake", "ভর্তি কার্যক্রম", true, "/api/v1/admissions"),
        new("branch_admin.lifecycle", RoleCodes.BranchAdmin, "Lifecycle", "Promotions, TC & CSV Import", "প্রমোশন, টিসি ও ইমপোর্ট", true, "/api/v1/lifecycle"),
        new("branch_admin.attendance_approve", RoleCodes.BranchAdmin, "Attendance", "Approve Attendance Corrections", "উপস্থিতি সংশোধন অনুমোদন", true, "/api/v1/attendance"),
        new("branch_admin.exams_verify", RoleCodes.BranchAdmin, "Exams", "Verify Exam Results", "ফলাফল যাচাই", true, "/api/v1/exams"),
        new("branch_admin.timetable", RoleCodes.BranchAdmin, "Timetable", "Schedule & Substitutes", "রুটিন ও বিকল্প শিক্ষক", true, "/api/v1/timetable"),
        new("branch_admin.finance", RoleCodes.BranchAdmin, "Finance", "Accounting & Fees", "হিসাব ও ফি", true, "/api/v1/fees"),
        new("branch_admin.hr", RoleCodes.BranchAdmin, "HR", "HR & Payroll Approvals", "এইচআর ও বেতন অনুমোদন", true, "/api/v1/hr"),
        new("branch_admin.transport", RoleCodes.BranchAdmin, "Operations", "Transport Management", "পরিবহন পরিচালনা", true, "/api/v1/transport"),
        new("branch_admin.users", RoleCodes.BranchAdmin, "Admin", "Branch User Accounts", "শাখা ইউজার অ্যাকাউন্ট", true, "/api/v1/admin"),
        new("branch_admin.self_signup", RoleCodes.BranchAdmin, "Access", "Allow Branch Admin Sign-Up", "শাখা অ্যাডমিন সাইন-আপ", true),
        new("branch_admin.require_2fa", RoleCodes.BranchAdmin, "Security", "Require 2FA Authentication", "২-স্তর যাচাইকরণ (2FA)", true),

        // 7. INSTITUTION_ADMIN (12 features)
        new("inst_admin.dashboard", RoleCodes.InstitutionAdmin, "Portal", "Organization Dashboard", "প্রতিষ্ঠান ড্যাশবোর্ড", true),
        new("inst_admin.academics", RoleCodes.InstitutionAdmin, "Academics", "Institution Academics", "প্রতিষ্ঠান একাডেমিক্স", true, "/api/v1/academics"),
        new("inst_admin.admissions", RoleCodes.InstitutionAdmin, "Admissions", "Multi-Branch Admissions", "বহু-শাখা ভর্তি", true, "/api/v1/admissions"),
        new("inst_admin.lifecycle", RoleCodes.InstitutionAdmin, "Lifecycle", "Transfers & Bulk Import", "বদলি ও বাল্ক ইমপোর্ট", true, "/api/v1/lifecycle"),
        new("inst_admin.exams_publish", RoleCodes.InstitutionAdmin, "Exams", "Approve & Publish Results", "ফলাফল অনুমোদন ও প্রকাশ", true, "/api/v1/exams"),
        new("inst_admin.finance", RoleCodes.InstitutionAdmin, "Finance", "Institution Accounting & Fees", "হিসাব ও ফি ব্যবস্থাপনা", true, "/api/v1/accounting"),
        new("inst_admin.hr_payroll", RoleCodes.InstitutionAdmin, "HR", "HR & Bulk Payroll", "এইচআর ও বাল্ক বেতন", true, "/api/v1/hr"),
        new("inst_admin.reports", RoleCodes.InstitutionAdmin, "Reports", "Consolidated Reports", "সমন্বিত রিপোর্ট", true, "/api/v1/reports"),
        new("inst_admin.comms", RoleCodes.InstitutionAdmin, "Comms", "Publish Targeted Notices", "নোটিশ প্রকাশ", true, "/api/v1/comms"),
        new("inst_admin.users_admin", RoleCodes.InstitutionAdmin, "Admin", "Users & Module Settings", "ইউজার ও মডিউল সেটিংস", true, "/api/v1/admin"),
        new("inst_admin.self_signup", RoleCodes.InstitutionAdmin, "Access", "Allow Org Admin Sign-Up", "প্রতিষ্ঠান অ্যাডমিন সাইন-আপ", true),
        new("inst_admin.require_2fa", RoleCodes.InstitutionAdmin, "Security", "Require 2FA Authentication", "২-স্তর যাচাইকরণ (2FA)", true),

        // 8. OWNER (10 features)
        new("owner.dashboard", RoleCodes.Owner, "Portal", "Owner Executive KPIs", "মালিকের নির্বাহী কেপিআই", true),
        new("owner.branches", RoleCodes.Owner, "Organization", "Create & Manage Branches", "নতুন শাখা তৈরি ও পরিচালনা", true, "/api/v1/branches"),
        new("owner.approvals", RoleCodes.Owner, "Governance", "Two-Person Maker-Checker", "দ্বৈত অনুমোদন ক্ষমতা", true),
        new("owner.finance_reports", RoleCodes.Owner, "Finance", "Financial Surplus & Reports", "আয়-ব্যয় ও আর্থিক রিপোর্ট", true, "/api/v1/reports"),
        new("owner.hr_payroll", RoleCodes.Owner, "HR", "Payroll Bulk Approval", "বেতন চূড়ান্ত অনুমোদন", true, "/api/v1/hr"),
        new("owner.academics", RoleCodes.Owner, "Academics", "Academic & Student Oversight", "একাডেমিক ও শিক্ষার্থী তদারকি", true, "/api/v1/academics"),
        new("owner.vault", RoleCodes.Owner, "Security", "Security Vault Unlock", "সিকিউরিটি ভল্ট আনলক", true, "/api/v1/superadmin/vault"),
        new("owner.ops", RoleCodes.Owner, "Operations", "Backups & DR Drills", "ব্যাকআপ ও ডিআর ড্রিল", true, "/api/v1/ops"),
        new("owner.self_signup", RoleCodes.Owner, "Access", "Allow Owner Demo Sign-Up", "মালিক ডেমো সাইন-আপ", true),
        new("owner.require_2fa", RoleCodes.Owner, "Security", "Require 2FA Authentication", "২-স্তর যাচাইকরণ (2FA)", true),

        // 9. STAFF (9 features)
        new("staff.dashboard", RoleCodes.Staff, "Portal", "Staff & Transport Workspace", "স্টাফ ও পরিবহন ওয়ার্কস্পেস", true),
        new("staff.transport_vehicles", RoleCodes.Staff, "Transport", "Manage Vehicles & Drivers", "গাড়ি ও চালক পরিচালনা", true, "/api/v1/transport"),
        new("staff.transport_routes", RoleCodes.Staff, "Transport", "Routes, Stops & Assignments", "রুট, স্টপেজ ও আসন বরাদ্দ", true),
        new("staff.transport_expenses", RoleCodes.Staff, "Transport", "Vehicle Fuel & Maintenance", "গাড়ির জ্বালানি ও মেরামত খরচ", true),
        new("staff.notices", RoleCodes.Staff, "Comms", "Employee & General Notices", "কর্মচারী ও সাধারণ নোটিশ", true, "/api/v1/comms/notices"),
        new("staff.chatbot", RoleCodes.Staff, "Comms", "Zero-Leak Assistant", "জিরো-লিক অ্যাসিস্ট্যান্ট", true, "/api/v1/comms/chatbot"),
        new("staff.help_guide", RoleCodes.Staff, "Comms", "User Guide", "ব্যবহার নির্দেশিকা", true),
        new("staff.self_signup", RoleCodes.Staff, "Access", "Allow Staff Self Sign-Up", "স্টাফ নিজে সাইন-আপ", true),
        new("staff.require_2fa", RoleCodes.Staff, "Security", "Require 2FA Authentication", "২-স্তর যাচাইকরণ (2FA)", true),

        // 10. SUPER_ADMIN (9 features)
        new("superadmin.control_plane", RoleCodes.SuperAdmin, "Configurator", "Role × Feature Configurator", "রোল ও ফিচার কনফিগারেটর", true),
        new("superadmin.policy_lock", RoleCodes.SuperAdmin, "Configurator", "ECDSA Policy Lock & Export", "ইসিডিএসএ পলিসি লক ও এক্সপোর্ট", true),
        new("superadmin.topology", RoleCodes.SuperAdmin, "Configurator", "Topology & Integrations", "টপোলজি ও ইন্টিগ্রেশন", true),
        new("superadmin.branches", RoleCodes.SuperAdmin, "Organization", "Multi-Branch Directory", "শাখা ডিরেক্টরি", true),
        new("superadmin.vault", RoleCodes.SuperAdmin, "Security", "Security Vault & Integrity", "সিকিউরিটি ভল্ট ও ইন্টিগ্রিটি", true),
        new("superadmin.diagnostics", RoleCodes.SuperAdmin, "Operations", "System Health Diagnostics", "সিস্টেম স্বাস্থ্য পর্যবেক্ষণ", true),
        new("superadmin.ops_sync", RoleCodes.SuperAdmin, "Operations", "Sync, Failover & DR", "সিঙ্ক, ফেইলওভার ও ডিআর", true),
        new("superadmin.self_signup", RoleCodes.SuperAdmin, "Access", "Allow Demo Super Admin Sign-Up", "ডেমো সুপার অ্যাডমিন সাইন-আপ", false),
        new("superadmin.require_2fa", RoleCodes.SuperAdmin, "Security", "Require 2FA Authentication", "২-স্তর যাচাইকরণ (2FA)", true)
    ];

    public static string? ResolveFeatureCodeForApiRoute(string? path, IReadOnlyList<string> roles)
    {
        if (string.IsNullOrWhiteSpace(path) || roles.Count == 0)
            return null;

        if (roles.Any(r => string.Equals(r, RoleCodes.SuperAdmin, StringComparison.OrdinalIgnoreCase)))
            return null;

        foreach (var role in roles)
        {
            var match = Features
                .Where(f =>
                    string.Equals(f.RoleCode, role, StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrEmpty(f.ApiRoutePrefix) &&
                    path.StartsWith(f.ApiRoutePrefix, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(f => f.ApiRoutePrefix!.Length)
                .FirstOrDefault();

            if (match is not null)
                return match.FeatureCode;
        }

        return null;
    }
}
