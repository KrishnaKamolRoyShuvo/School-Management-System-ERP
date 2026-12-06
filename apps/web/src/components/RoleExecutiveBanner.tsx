import { Link } from 'react-router-dom';
import {
  BarChart3,
  Building2,
  Bus,
  ClipboardCheck,
  CreditCard,
  Landmark,
  ShieldCheck,
  Sliders,
  Users,
} from 'lucide-react';
import { useApp } from '../context/AppContext';

interface QuickLink {
  to: string;
  labelEn: string;
  labelBn: string;
  permission?: string;
  featureCode?: string;
  icon: typeof Landmark;
}

interface RoleBannerConfig {
  titleEn: string;
  titleBn: string;
  subtitleEn: string;
  subtitleBn: string;
  accentClass: string;
  links: QuickLink[];
}

const ROLE_CONFIGS: Record<string, RoleBannerConfig> = {
  ACCOUNTANT: {
    titleEn: 'Accounts & Finance Ledger Workspace',
    titleBn: 'হিসাব ও অর্থ লেজার ওয়ার্কস্পেস',
    subtitleEn:
      'Collect fees, reconcile online Parent portal payments in real time, post expense vouchers, and run Daily Cash Close & Trial Balance.',
    subtitleBn:
      'ফি আদায়, অভিভাবক পোর্টালের অনলাইন পেমেন্টের লাইভ সমন্বয়, ব্যয় ভাউচার এবং দৈনিক ক্যাশ ক্লোজ ও ট্রায়াল ব্যালেন্স পরিচালনা করুন।',
    accentClass: 'border-emerald-300 dark:border-emerald-800 bg-emerald-50/70 dark:bg-emerald-950/30',
    links: [
      { to: '/fees', labelEn: 'Collect Fees & Invoices', labelBn: 'ফি ও ইনভয়েস আদায়', permission: 'finance.ledger.post', featureCode: 'accountant.fees_collect', icon: CreditCard },
      { to: '/accounting', labelEn: 'Ledger & Live Parent Payments', labelBn: 'লেজার ও লাইভ পেমেন্ট', permission: 'finance.ledger.post', featureCode: 'accountant.coa_journals', icon: Landmark },
      { to: '/reports', labelEn: 'Trial Balance & Exports', labelBn: 'ট্রায়াল ব্যালেন্স ও এক্সপোর্ট', permission: 'reports.view', featureCode: 'accountant.trial_balance', icon: BarChart3 },
    ],
  },
  HR_MANAGER: {
    titleEn: 'HR & Payroll Management Workspace',
    titleBn: 'এইচআর ও বেতন ব্যবস্থাপনা ওয়ার্কস্পেস',
    subtitleEn:
      'Manage employee contracts, approve leave requests, run monthly payroll, and administer employee payout PINs.',
    subtitleBn:
      'কর্মচারীর চুক্তি, ছুটির আবেদন অনুমোদন, মাসিক বেতন প্রস্তুত ও পে-আউট পিন পরিচালনা করুন।',
    accentClass: 'border-violet-300 dark:border-violet-800 bg-violet-50/70 dark:bg-violet-950/30',
    links: [
      { to: '/hr', labelEn: 'Contracts, Leave & Payroll', labelBn: 'চুক্তি, ছুটি ও বেতন', permission: 'hr.manage', featureCode: 'hr.contracts', icon: ClipboardCheck },
      { to: '/attendance', labelEn: 'Staff Attendance', labelBn: 'কর্মচারী উপস্থিতি', permission: 'attendance.mark', featureCode: 'hr.staff_attendance', icon: Users },
      { to: '/reports', labelEn: 'HR Summary Reports', labelBn: 'এইচআর রিপোর্ট', permission: 'reports.view', featureCode: 'hr.reports', icon: BarChart3 },
    ],
  },
  BRANCH_ADMIN: {
    titleEn: 'Branch Operations & Admissions Console',
    titleBn: 'শাখা পরিচালনা ও ভর্তি কনসোল',
    subtitleEn:
      'Oversee branch admissions, student lifecycle, attendance corrections, timetables, and branch staff accounts.',
    subtitleBn:
      'শাখার ভর্তি কার্যক্রম, শিক্ষার্থী প্রমোশন, উপস্থিতি সংশোধন, ক্লাস রুটিন ও স্টাফ পরিচালনা করুন।',
    accentClass: 'border-sky-300 dark:border-sky-800 bg-sky-50/70 dark:bg-sky-950/30',
    links: [
      { to: '/admissions', labelEn: 'Admissions & Seat Holds', labelBn: 'ভর্তি ও আসন ব্যবস্থাপনা', permission: 'admission.manage', featureCode: 'branch_admin.admissions', icon: Users },
      { to: '/academics', labelEn: 'Classes, Shifts & Sections', labelBn: 'শ্রেণি ও শাখা কাঠামো', permission: 'academics.structure.manage', featureCode: 'branch_admin.academics', icon: Building2 },
      { to: '/admin', labelEn: 'Branch Users & Settings', labelBn: 'শাখা ইউজার ও সেটিংস', permission: 'admin.settings.manage', featureCode: 'branch_admin.users', icon: Sliders },
    ],
  },
  INSTITUTION_ADMIN: {
    titleEn: 'Organization Admin Control Center',
    titleBn: 'প্রতিষ্ঠান অ্যাডমিন কন্ট্রোল সেন্টার',
    subtitleEn:
      'Coordinate multi-branch academics, publish exam results, oversee financial approvals, and manage institutional users.',
    subtitleBn:
      'বহু-শাখার একাডেমিক্স, পরীক্ষার ফলাফল প্রকাশ, আর্থিক অনুমোদন ও প্রতিষ্ঠান ইউজার পরিচালনা করুন।',
    accentClass: 'border-indigo-300 dark:border-indigo-800 bg-indigo-50/70 dark:bg-indigo-950/30',
    links: [
      { to: '/exams', labelEn: 'Verify & Publish Results', labelBn: 'ফলাফল যাচাই ও প্রকাশ', permission: 'exams.manage', featureCode: 'inst_admin.exams_publish', icon: ClipboardCheck },
      { to: '/reports', labelEn: 'Consolidated Reports', labelBn: 'সমন্বিত রিপোর্ট', permission: 'reports.view', featureCode: 'inst_admin.reports', icon: BarChart3 },
      { to: '/admin', labelEn: 'Users & Module Settings', labelBn: 'ইউজার ও সেটিংস', permission: 'admin.settings.manage', featureCode: 'inst_admin.users_admin', icon: Sliders },
    ],
  },
  OWNER: {
    titleEn: 'Owner / Founder Executive Oversight',
    titleBn: 'প্রতিষ্ঠাতা ও মালিক নির্বাহী তদারকি',
    subtitleEn:
      'Review multi-branch KPIs, financial surplus, Security Vault integrity, and Maker-Checker approvals.',
    subtitleBn:
      'সব শাখার মূল কেপিআই, আর্থিক উদ্বৃত্ত, সিকিউরিটি ভল্ট এবং মেকার-চেকার অনুমোদন পর্যবেক্ষণ করুন।',
    accentClass: 'border-amber-300 dark:border-amber-800 bg-amber-50/70 dark:bg-amber-950/30',
    links: [
      { to: '/branches', labelEn: 'Multi-Branch Directory', labelBn: 'শাখা ডিরেক্টরি', permission: 'branches.create_and_code', featureCode: 'owner.branches', icon: Building2 },
      { to: '/vault', labelEn: 'Security Vault', labelBn: 'সিকিউরিটি ভল্ট', permission: 'security.vault.unlock', featureCode: 'owner.vault', icon: ShieldCheck },
      { to: '/reports', labelEn: 'Executive Reports', labelBn: 'নির্বাহী রিপোর্ট', permission: 'reports.view', featureCode: 'owner.finance_reports', icon: BarChart3 },
    ],
  },
  STAFF: {
    titleEn: 'Staff & Transport Operations Workspace',
    titleBn: 'স্টাফ ও পরিবহন পরিচালনা ওয়ার্কস্পেস',
    subtitleEn:
      'Manage school buses, drivers, route stops, student seat assignments, and fuel/maintenance expenses.',
    subtitleBn:
      'স্কুল বাস, চালক, রুট স্টপেজ, শিক্ষার্থীর আসন বরাদ্দ এবং জ্বালানি ও মেরামত খরচ পরিচালনা করুন।',
    accentClass: 'border-teal-300 dark:border-teal-800 bg-teal-50/70 dark:bg-teal-950/30',
    links: [
      { to: '/transport', labelEn: 'Vehicles, Routes & Expenses', labelBn: 'গাড়ি, রুট ও খরচ', permission: 'transport.manage', featureCode: 'staff.transport_vehicles', icon: Bus },
    ],
  },
  SUPER_ADMIN: {
    titleEn: 'Product Creator & Super Admin Control Plane',
    titleBn: 'প্রোডাক্ট নির্মাতা ও সুপার অ্যাডমিন কন্ট্রোল প্লেন',
    subtitleEn:
      'Configure 115 features across all 10 roles with zero code, apply ECDSA Policy Locks, and inspect branches & system health.',
    subtitleBn:
      'কোড ছাড়াই ১০টি রোলের ১১৫টি ফিচার সুইচ নিয়ন্ত্রণ করুন, ইসিডিএসএ পলিসি লক দিন এবং সিস্টেম স্বাস্থ্য দেখুন।',
    accentClass: 'border-blue-300 dark:border-blue-800 bg-blue-50/70 dark:bg-blue-950/30',
    links: [
      { to: '/superadmin', labelEn: '10-Role × 115-Feature Configurator', labelBn: '১০-রোল ১১৫-ফিচার কনফিগারেটর', permission: 'superadmin.features.manage', icon: Sliders },
      { to: '/branches', labelEn: 'Branches', labelBn: 'শাখা ডিরেক্টরি', permission: 'branches.create_and_code', icon: Building2 },
      { to: '/vault', labelEn: 'Security Vault', labelBn: 'সিকিউরিটি ভল্ট', permission: 'security.vault.unlock', icon: ShieldCheck },
      { to: '/diagnostics', labelEn: 'System Diagnostics', labelBn: 'সার্ভার স্ট্যাটাস', permission: 'superadmin.features.manage', icon: BarChart3 },
    ],
  },
};

export function RoleExecutiveBanner({ primaryRole }: { primaryRole: string }) {
  const { language, hasPermission, hasFeature } = useApp();
  const isBn = language === 'bn';
  const cfg = ROLE_CONFIGS[primaryRole.toUpperCase()];

  if (!cfg) return null;

  const visibleLinks = cfg.links.filter(
    (link) => hasPermission(link.permission) && hasFeature(link.featureCode),
  );

  return (
    <section
      data-testid="role-executive-banner"
      className={`rounded-2xl border p-5 space-y-3 ${cfg.accentClass}`}
    >
      <div className="flex flex-wrap items-start justify-between gap-2">
        <div className="space-y-1">
          <h2 className="text-base sm:text-lg font-bold text-slate-900 dark:text-slate-100">
            {isBn ? cfg.titleBn : cfg.titleEn}
          </h2>
          <p className="text-xs sm:text-sm text-slate-700 dark:text-slate-200 max-w-3xl">
            {isBn ? cfg.subtitleBn : cfg.subtitleEn}
          </p>
        </div>
        <span className="rounded-md bg-white/80 dark:bg-slate-900/80 border border-slate-300 dark:border-slate-700 px-2.5 py-1 text-xs font-mono font-semibold text-slate-800 dark:text-slate-200">
          {primaryRole}
        </span>
      </div>

      {visibleLinks.length > 0 && (
        <div className="flex flex-wrap gap-2 pt-1">
          {visibleLinks.map((link) => {
            const Icon = link.icon;
            return (
              <Link
                key={link.to}
                to={link.to}
                className="inline-flex items-center gap-1.5 rounded-lg bg-white dark:bg-slate-900 border border-slate-300 dark:border-slate-700 px-3 py-1.5 text-xs sm:text-sm font-semibold text-slate-900 dark:text-slate-100 hover:bg-slate-100 dark:hover:bg-slate-800"
              >
                <Icon className="h-4 w-4 text-blue-700 dark:text-blue-300" aria-hidden="true" />
                <span>{isBn ? link.labelBn : link.labelEn}</span>
              </Link>
            );
          })}
        </div>
      )}
    </section>
  );
}
