import { useEffect, useMemo, useState, type ReactNode } from 'react';
import { NavLink, useNavigate } from 'react-router-dom';
import {
  Award,
  BarChart3,
  BookOpen,
  BookOpenCheck,
  Building2,
  Bus,
  CalendarCheck2,
  ClipboardCheck,
  Clock,
  CreditCard,
  Globe,
  GraduationCap,
  HardDrive,
  Landmark,
  LayoutDashboard,
  LogOut,
  Menu,
  Moon,
  PanelLeftClose,
  PanelLeftOpen,
  RefreshCw,
  Search,
  Server,
  ShieldCheck,
  Sliders,
  Sun,
  Upload,
  Users,
  X,
} from 'lucide-react';
import { isModuleCompiled, useApp } from '../context/AppContext';
import { GuidedTourOverlay } from '../components/GuidedTourOverlay';
import { CommandPalette, type CommandPaletteItem } from '../components/CommandPalette';

interface NavItem {
  to: string;
  labelEn: string;
  labelBn: string;
  icon: typeof LayoutDashboard;
  permission?: string | string[];
  moduleCode?: string;
  featureCodes?: Partial<Record<string, string | string[]>>;
  testId: string;
}

interface NavGroup {
  groupEn: string;
  groupBn: string;
  items: NavItem[];
}

const NAV_GROUPS: NavGroup[] = [
  {
    groupEn: 'Overview',
    groupBn: 'সারসংক্ষেপ',
    items: [
      { to: '/dashboard', labelEn: 'Dashboard', labelBn: 'ড্যাশবোর্ড', icon: LayoutDashboard, testId: 'nav-dashboard' },
      {
        to: '/comms',
        labelEn: 'Notices & Portal',
        labelBn: 'নোটিশ ও পোর্টাল',
        icon: BookOpen,
        featureCodes: {
          GUARDIAN: ['guardian.notices', 'guardian.chatbot'],
          STUDENT: ['student.notices', 'student.chatbot'],
          TEACHER: ['teacher.notices', 'teacher.chatbot'],
          ACCOUNTANT: ['accountant.notices', 'accountant.chatbot'],
          HR_MANAGER: 'hr.notices',
          INSTITUTION_ADMIN: 'inst_admin.comms',
          STAFF: ['staff.notices', 'staff.chatbot'],
        },
        testId: 'nav-comms',
      },
      {
        to: '/help',
        labelEn: 'User Guide',
        labelBn: 'সহায়িকা',
        icon: BookOpen,
        featureCodes: {
          STUDENT: 'student.help_guide',
          STAFF: 'staff.help_guide',
        },
        testId: 'nav-help',
      },
    ],
  },
  {
    groupEn: 'Academics',
    groupBn: 'একাডেমিক্স',
    items: [
      { to: '/academics', labelEn: 'Academics & Structure', labelBn: 'একাডেমিক কাঠামো', icon: BookOpen, permission: 'academics.structure.manage', featureCodes: { BRANCH_ADMIN: 'branch_admin.academics', INSTITUTION_ADMIN: 'inst_admin.academics', OWNER: 'owner.academics' }, testId: 'nav-academics' },
      { to: '/students', labelEn: 'Students & People', labelBn: 'শিক্ষার্থী ও অভিভাবক', icon: Users, permission: 'academics.structure.manage', featureCodes: { BRANCH_ADMIN: 'branch_admin.students' }, testId: 'nav-students' },
      { to: '/admissions', labelEn: 'Admissions', labelBn: 'ভর্তি পোর্টাল', icon: GraduationCap, permission: 'admission.manage', moduleCode: 'ADMISSIONS', featureCodes: { BRANCH_ADMIN: 'branch_admin.admissions', INSTITUTION_ADMIN: 'inst_admin.admissions' }, testId: 'nav-admissions' },
      { to: '/lifecycle', labelEn: 'Lifecycle & Import', labelBn: 'প্রমোশন ও ইমপোর্ট', icon: Upload, permission: 'students.lifecycle.manage', moduleCode: 'LIFECYCLE', featureCodes: { BRANCH_ADMIN: 'branch_admin.lifecycle', INSTITUTION_ADMIN: 'inst_admin.lifecycle' }, testId: 'nav-lifecycle' },
      { to: '/attendance', labelEn: 'Attendance', labelBn: 'উপস্থিতি', icon: CalendarCheck2, permission: ['attendance.mark', 'attendance.staff.manage'], moduleCode: 'ATTENDANCE', featureCodes: { TEACHER: 'teacher.attendance_mark', HR_MANAGER: 'hr.staff_attendance', BRANCH_ADMIN: 'branch_admin.attendance_approve' }, testId: 'nav-attendance' },
      { to: '/classroom', labelEn: 'Classroom & Homework', labelBn: 'শ্রেণিকক্ষ ও বাড়ির কাজ', icon: BookOpenCheck, permission: ['attendance.mark', 'exams.manage', 'timetable.manage', 'academics.structure.manage'], featureCodes: { TEACHER: ['teacher.attendance_mark', 'teacher.exams_marks', 'teacher.timetable_view'], BRANCH_ADMIN: 'branch_admin.academics', INSTITUTION_ADMIN: 'inst_admin.academics', OWNER: 'owner.academics' }, testId: 'nav-classroom' },
      { to: '/exams', labelEn: 'Exams & Results', labelBn: 'পরীক্ষা ও ফলাফল', icon: Award, permission: 'exams.manage', moduleCode: 'EXAMS', featureCodes: { TEACHER: 'teacher.exams_marks', BRANCH_ADMIN: 'branch_admin.exams_verify', INSTITUTION_ADMIN: 'inst_admin.exams_publish' }, testId: 'nav-exams' },
      { to: '/timetable', labelEn: 'Timetable', labelBn: 'ক্লাস রুটিন', icon: Clock, permission: 'timetable.manage', moduleCode: 'TIMETABLE', featureCodes: { TEACHER: 'teacher.timetable_view', BRANCH_ADMIN: 'branch_admin.timetable' }, testId: 'nav-timetable' },
    ],
  },
  {
    groupEn: 'Finance & HR',
    groupBn: 'অর্থ ও এইচআর',
    items: [
      { to: '/accounting', labelEn: 'Accounting', labelBn: 'হিসাব ও লেজার', icon: Landmark, permission: 'finance.ledger.post', moduleCode: 'ACCOUNTING', featureCodes: { ACCOUNTANT: ['accountant.coa_journals', 'accountant.expenses', 'accountant.cash_close'], INSTITUTION_ADMIN: 'inst_admin.finance', BRANCH_ADMIN: 'branch_admin.finance' }, testId: 'nav-accounting' },
      { to: '/fees', labelEn: 'Fees & Billing', labelBn: 'ফি ও বিলিং', icon: CreditCard, permission: 'finance.ledger.post', moduleCode: 'FEES', featureCodes: { ACCOUNTANT: ['accountant.fees_collect', 'accountant.fees_receipts', 'accountant.double_payment'], BRANCH_ADMIN: 'branch_admin.finance', INSTITUTION_ADMIN: 'inst_admin.finance' }, testId: 'nav-fees' },
      { to: '/hr', labelEn: 'HR & Payroll', labelBn: 'এইচআর ও বেতন', icon: ClipboardCheck, permission: 'hr.manage', moduleCode: 'HR_PAYROLL', featureCodes: { HR_MANAGER: ['hr.contracts', 'hr.leave_manage', 'hr.payroll_run', 'hr.incentives', 'hr.payout_pins'], BRANCH_ADMIN: 'branch_admin.hr', INSTITUTION_ADMIN: 'inst_admin.hr_payroll', OWNER: 'owner.hr_payroll' }, testId: 'nav-hr' },
      { to: '/reports', labelEn: 'Reports & Charts', labelBn: 'রিপোর্ট ও চার্ট', icon: BarChart3, permission: 'reports.view', featureCodes: { ACCOUNTANT: 'accountant.trial_balance', HR_MANAGER: 'hr.reports', INSTITUTION_ADMIN: 'inst_admin.reports', OWNER: 'owner.finance_reports' }, testId: 'nav-reports' },
    ],
  },
  {
    groupEn: 'Operations',
    groupBn: 'অপারেশনস',
    items: [
      { to: '/transport', labelEn: 'Transport', labelBn: 'পরিবহন', icon: Bus, permission: 'transport.manage', moduleCode: 'TRANSPORT', featureCodes: { STAFF: ['staff.transport_vehicles', 'staff.transport_routes', 'staff.transport_expenses'], BRANCH_ADMIN: 'branch_admin.transport' }, testId: 'nav-transport' },
      { to: '/sync', labelEn: 'Sync & Failover', labelBn: 'সিঙ্ক ও ফেইলওভার', icon: RefreshCw, permission: 'sync.manage', featureCodes: { SUPER_ADMIN: 'superadmin.ops_sync' }, testId: 'nav-sync' },
      { to: '/ops', labelEn: 'Ops & DR', labelBn: 'ব্যাকআপ ও অপস', icon: HardDrive, permission: 'ops.view', featureCodes: { OWNER: 'owner.ops', SUPER_ADMIN: 'superadmin.ops_sync' }, testId: 'nav-ops' },
    ],
  },
  {
    groupEn: 'Administration',
    groupBn: 'প্রশাসন',
    items: [
      { to: '/admin', labelEn: 'Admin Settings', labelBn: 'অ্যাডমিন সেটিংস', icon: Sliders, permission: 'admin.settings.manage', featureCodes: { BRANCH_ADMIN: 'branch_admin.users', INSTITUTION_ADMIN: 'inst_admin.users_admin' }, testId: 'nav-admin' },
      { to: '/superadmin', labelEn: 'Super Admin', labelBn: 'সুপার অ্যাডমিন', icon: Sliders, permission: 'superadmin.features.manage', featureCodes: { SUPER_ADMIN: 'superadmin.control_plane' }, testId: 'nav-superadmin' },
      { to: '/branches', labelEn: 'Branches', labelBn: 'শাখা ডিরেক্টরি', icon: Building2, permission: 'branches.create_and_code', featureCodes: { OWNER: 'owner.branches', SUPER_ADMIN: 'superadmin.branches' }, testId: 'nav-branches' },
      { to: '/vault', labelEn: 'Security Vault', labelBn: 'সিকিউরিটি ভল্ট', icon: ShieldCheck, permission: 'security.vault.unlock', featureCodes: { OWNER: 'owner.vault', SUPER_ADMIN: 'superadmin.vault' }, testId: 'nav-vault' },
      { to: '/diagnostics', labelEn: 'System Diagnostics', labelBn: 'সার্ভার স্ট্যাটাস', icon: Server, permission: 'superadmin.features.manage', featureCodes: { SUPER_ADMIN: 'superadmin.diagnostics' }, testId: 'nav-diagnostics' },
    ],
  },
];

export function isRouteFeatureEnabled(
  path: string,
  primaryRole: string,
  hasFeature: (code?: string) => boolean,
): boolean {
  const item = NAV_GROUPS.flatMap((g) => g.items).find((i) => i.to === path);
  const roleFeature = item?.featureCodes?.[primaryRole.toUpperCase()];
  if (!roleFeature) return true;
  return Array.isArray(roleFeature)
    ? roleFeature.some((code) => hasFeature(code))
    : hasFeature(roleFeature);
}

export function AppShell({ children }: { children: ReactNode }) {
  const [mobileNavOpen, setMobileNavOpen] = useState(false);
  const [sidebarCollapsed, setSidebarCollapsed] = useState<boolean>(() => {
    try {
      return localStorage.getItem('sms_sidebar_collapsed') === 'true';
    } catch {
      return false;
    }
  });
  const [paletteOpen, setPaletteOpen] = useState(false);
  const navigate = useNavigate();
  const {
    language,
    toggleLanguage,
    theme,
    toggleTheme,
    t,
    currentUser,
    controlPlane,
    activeBranchId,
    setActiveBranchId,
    signOut,
    hasPermission,
    hasFeature,
    demoModeEnabled,
    openGuide,
  } = useApp();

  const toggleSidebarCollapsed = () => {
    setSidebarCollapsed((prev) => {
      const next = !prev;
      try {
        localStorage.setItem('sms_sidebar_collapsed', String(next));
      } catch {
        // Ignore storage errors in restricted contexts
      }
      return next;
    });
  };

  useEffect(() => {
    const onKeyDown = (e: KeyboardEvent) => {
      if ((e.metaKey || e.ctrlKey) && e.key.toLowerCase() === 'k') {
        e.preventDefault();
        setPaletteOpen((prev) => !prev);
      } else if ((e.metaKey || e.ctrlKey) && e.key.toLowerCase() === 'b') {
        e.preventDefault();
        toggleSidebarCollapsed();
      }
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, []);

  const primaryRole = (currentUser?.roles?.[0] ?? '').toUpperCase();
  const visibleGroups = useMemo(
    () =>
      NAV_GROUPS.map((g) => ({
        ...g,
        items: g.items.filter((item) => {
          const permOk = !item.permission
            ? true
            : Array.isArray(item.permission)
              ? item.permission.some((p) => hasPermission(p))
              : hasPermission(item.permission);
          return (
            permOk &&
            (!item.moduleCode || isModuleCompiled(item.moduleCode)) &&
            isRouteFeatureEnabled(item.to, primaryRole, hasFeature)
          );
        }),
      })).filter((g) => g.items.length > 0),
    [hasFeature, hasPermission, primaryRole],
  );

  const paletteItems = useMemo<CommandPaletteItem[]>(
    () =>
      visibleGroups.flatMap((g) =>
        g.items.map((item) => ({
          to: item.to,
          labelEn: item.labelEn,
          labelBn: item.labelBn,
          groupEn: g.groupEn,
          groupBn: g.groupBn,
          icon: item.icon,
        })),
      ),
    [visibleGroups],
  );

  const renderSidebarContent = (collapsed: boolean) => (
    <div className="flex flex-col h-full py-3.5 px-2.5 space-y-4 overflow-y-auto">
      <div className={`flex items-center ${collapsed ? 'justify-center' : 'justify-between px-1.5'} gap-2`}>
        <div className="flex items-center gap-2.5 min-w-0">
          <div className="flex h-8 w-8 shrink-0 items-center justify-center rounded-md bg-teal-700 text-white font-bold">
            <GraduationCap className="h-4 w-4" aria-hidden="true" />
          </div>
          {!collapsed && (
            <div className="min-w-0">
              <div className="text-sm font-bold tracking-tight truncate">{t.appName}</div>
              <div className="text-[11px] text-slate-500 dark:text-slate-400 truncate">
                {controlPlane?.topologyMode ?? 'Multi-Branch ERP'}
              </div>
            </div>
          )}
        </div>
        {!collapsed && (
          <button
            type="button"
            data-testid="sidebar-collapse-toggle"
            title={language === 'bn' ? 'সাইডবার ছোট করুন (Ctrl+B)' : 'Collapse sidebar (Ctrl+B)'}
            aria-label={language === 'bn' ? 'সাইডবার ছোট করুন' : 'Collapse sidebar'}
            onClick={toggleSidebarCollapsed}
            className="hidden lg:inline-flex items-center justify-center rounded-md p-1.5 text-slate-500 hover:text-slate-900 hover:bg-slate-100 dark:text-slate-400 dark:hover:text-slate-100 dark:hover:bg-slate-800"
          >
            <PanelLeftClose className="h-4 w-4" aria-hidden="true" />
          </button>
        )}
      </div>

      {collapsed && (
        <div className="hidden lg:flex justify-center">
          <button
            type="button"
            data-testid="sidebar-collapse-toggle"
            title={language === 'bn' ? 'সাইডবার বড় করুন (Ctrl+B)' : 'Expand sidebar (Ctrl+B)'}
            aria-label={language === 'bn' ? 'সাইডবার বড় করুন' : 'Expand sidebar'}
            onClick={toggleSidebarCollapsed}
            className="inline-flex items-center justify-center rounded-md p-1.5 text-slate-500 hover:text-slate-900 hover:bg-slate-100 dark:text-slate-400 dark:hover:text-slate-100 dark:hover:bg-slate-800"
          >
            <PanelLeftOpen className="h-4 w-4" aria-hidden="true" />
          </button>
        </div>
      )}

      <nav aria-label="Primary Sidebar" data-testid="app-sidebar" className="space-y-4 flex-1">
        {visibleGroups.map((group) => (
          <div key={group.groupEn} className="space-y-1">
            {!collapsed && (
              <div className="px-2 text-[10px] font-semibold uppercase tracking-wider text-slate-500 dark:text-slate-400">
                {language === 'bn' ? group.groupBn : group.groupEn}
              </div>
            )}
            {group.items.map((item) => {
              const Icon = item.icon;
              const label = language === 'bn' ? item.labelBn : item.labelEn;
              return (
                <NavLink
                  key={item.to}
                  to={item.to}
                  title={collapsed ? label : undefined}
                  aria-label={label}
                  data-testid={item.testId}
                  onClick={() => setMobileNavOpen(false)}
                  className={({ isActive }) =>
                    `flex items-center ${collapsed ? 'justify-center px-2' : 'gap-2.5 px-2.5'} min-h-[38px] rounded-md py-1.5 text-sm font-medium transition-colors ${
                      isActive
                        ? 'bg-teal-700 text-white'
                        : 'text-slate-700 dark:text-slate-300 hover:bg-slate-100 dark:hover:bg-slate-800/80'
                    }`
                  }
                >
                  <Icon className="h-4 w-4 shrink-0" aria-hidden="true" />
                  {!collapsed && <span className="truncate">{label}</span>}
                </NavLink>
              );
            })}
          </div>
        ))}
      </nav>
    </div>
  );

  return (
    <div className="min-h-screen flex bg-[#f8f9fa] text-slate-900 dark:bg-[#0b0d11] dark:text-slate-100">
      {/* Desktop Collapsible Sidebar */}
      <aside
        data-collapsed={sidebarCollapsed ? 'true' : 'false'}
        className={`hidden lg:flex lg:flex-col shrink-0 border-r border-slate-200 dark:border-slate-800 bg-white dark:bg-[#12151c] transition-[width] duration-150 ${
          sidebarCollapsed ? 'w-16' : 'w-60'
        }`}
      >
        {renderSidebarContent(sidebarCollapsed)}
      </aside>

      {/* Mobile Drawer */}
      {mobileNavOpen && (
        <div className="fixed inset-0 z-50 flex lg:hidden">
          <div
            className="fixed inset-0 bg-slate-950/60"
            aria-hidden="true"
            onClick={() => setMobileNavOpen(false)}
          />
          <aside className="relative w-64 max-w-[80vw] bg-white dark:bg-[#12151c] border-r border-slate-200 dark:border-slate-800 z-10 flex flex-col">
            <div className="flex justify-end p-2 border-b border-slate-200 dark:border-slate-800">
              <button
                type="button"
                aria-label="Close navigation"
                onClick={() => setMobileNavOpen(false)}
                className="rounded-md p-1.5 text-slate-700 dark:text-slate-200 hover:bg-slate-100 dark:hover:bg-slate-800"
              >
                <X className="h-5 w-5" aria-hidden="true" />
              </button>
            </div>
            {renderSidebarContent(false)}
          </aside>
        </div>
      )}

      {/* Main Content Column */}
      <div className="flex-1 flex flex-col min-w-0">
        <header className="border-b border-slate-200 dark:border-slate-800 bg-white dark:bg-[#12151c]">
          <div className="px-4 sm:px-6 py-2.5 flex flex-wrap items-center justify-between gap-2">
            <div className="flex items-center gap-2 min-w-0">
              <button
                type="button"
                data-testid="mobile-menu-toggle"
                aria-label="Open navigation"
                onClick={() => setMobileNavOpen(true)}
                className="lg:hidden inline-flex items-center justify-center rounded-md border border-slate-300 dark:border-slate-700 p-2 text-slate-800 dark:text-slate-100"
              >
                <Menu className="h-4 w-4" aria-hidden="true" />
              </button>
              <span className="font-semibold text-sm sm:text-base tracking-tight truncate">
                {t.appName}
              </span>
              <button
                type="button"
                data-testid="command-palette-trigger"
                onClick={() => setPaletteOpen(true)}
                className="hidden sm:inline-flex items-center gap-2 rounded-md border border-slate-300 dark:border-slate-700 bg-slate-50 dark:bg-[#0b0d11] px-2.5 py-1 text-xs text-slate-600 dark:text-slate-300 hover:border-teal-600 dark:hover:border-teal-500"
              >
                <Search className="h-3.5 w-3.5" aria-hidden="true" />
                <span>{language === 'bn' ? 'দ্রুত খুঁজুন' : 'Quick Jump'}</span>
                <kbd className="rounded border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-900 px-1 py-0.5 text-[10px] font-mono">
                  Ctrl K
                </kbd>
              </button>
            </div>

            <div className="flex flex-wrap items-center gap-2">
              {controlPlane && controlPlane.branches.length > 0 && (
                <select
                  aria-label="Active Branch"
                  value={activeBranchId ?? controlPlane.branches[0].id}
                  onChange={(e) => setActiveBranchId(e.target.value)}
                  className="rounded-md border border-slate-300 dark:border-slate-700 bg-white dark:bg-[#0b0d11] px-2.5 py-1.5 text-xs font-medium"
                >
                  {controlPlane.branches.map((b) => (
                    <option key={b.id} value={b.id}>
                      {b.branchCode} · {language === 'bn' ? b.nameBn : b.nameEn}
                    </option>
                  ))}
                </select>
              )}

              {currentUser && (
                <span
                  data-testid="header-user-badge"
                  className="inline-flex items-center gap-1.5 rounded-md border border-teal-300 dark:border-teal-800 bg-teal-50 dark:bg-teal-950/40 px-2.5 py-1.5 text-xs font-semibold text-teal-900 dark:text-teal-200"
                >
                  <Users className="h-3.5 w-3.5" aria-hidden="true" />
                  <span>{currentUser.username} ({currentUser.roles[0] ?? 'User'})</span>
                </span>
              )}

              <button
                type="button"
                data-testid="two-minute-guide-btn"
                onClick={() => openGuide(currentUser?.roles[0])}
                className="inline-flex items-center gap-1.5 rounded-md bg-teal-700 px-3 py-1.5 text-xs sm:text-sm font-semibold text-white hover:bg-teal-800"
              >
                <BookOpen className="h-4 w-4" aria-hidden="true" />
                <span>{language === 'bn' ? '২ মিনিটের গাইড' : '2-Minute Guide'}</span>
              </button>

              <button
                type="button"
                data-testid="lang-toggle"
                onClick={toggleLanguage}
                className="inline-flex items-center gap-1.5 rounded-md border border-slate-300 dark:border-slate-700 bg-slate-100 dark:bg-slate-800 px-3 py-1.5 text-xs sm:text-sm font-medium text-slate-900 dark:text-slate-100"
              >
                <Globe className="h-4 w-4" aria-hidden="true" />
                <span>{t.langSwitchLabel}</span>
              </button>

              <button
                type="button"
                data-testid="theme-toggle"
                onClick={toggleTheme}
                className="inline-flex items-center gap-1.5 rounded-md border border-slate-300 dark:border-slate-700 bg-slate-100 dark:bg-slate-800 px-3 py-1.5 text-xs sm:text-sm font-medium text-slate-900 dark:text-slate-100"
              >
                {theme === 'light' ? (
                  <>
                    <Moon className="h-4 w-4" aria-hidden="true" />
                    <span>{t.themeNight}</span>
                  </>
                ) : (
                  <>
                    <Sun className="h-4 w-4" aria-hidden="true" />
                    <span>{t.themeDay}</span>
                  </>
                )}
              </button>

              <button
                type="button"
                data-testid="sign-out-btn"
                onClick={() => void signOut().then(() => navigate(demoModeEnabled ? '/' : '/login'))}
                className="inline-flex items-center gap-1.5 rounded-md border border-slate-300 dark:border-slate-700 px-3 py-1.5 text-xs sm:text-sm font-medium text-slate-900 dark:text-slate-100 hover:bg-slate-100 dark:hover:bg-slate-800"
              >
                <LogOut className="h-4 w-4" aria-hidden="true" />
                <span>{t.signOut}</span>
              </button>
            </div>
          </div>
        </header>

        <main className="flex-1 p-4 sm:p-6 max-w-6xl w-full mx-auto space-y-6">
          <GuidedTourOverlay />
          {children}
        </main>
      </div>
      <CommandPalette
        open={paletteOpen}
        onClose={() => setPaletteOpen(false)}
        items={paletteItems}
        language={language}
      />
    </div>
  );
}
