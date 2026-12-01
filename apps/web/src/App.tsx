import { useCallback, useEffect, useState } from 'react';
import {
  ApiClientError,
  erpApi,
  fetchSystemReadiness,
  formatCurrencyBdt,
  formatDocumentNumber,
  localizeDigits,
  normalizeApiBaseUrl,
  translations,
  type AdmissionCycleDto,
  type BackupSnapshotDto,
  type BasicAdminWorkspaceDto,
  type BootstrapSetupResponse,
  type BootstrapStatusResponse,
  type BranchOfflineStatusDto,
  type BulkImportResultDto,
  type ChatRetentionRunDto,
  type ChatbotResponseDto,
  type ConsolidatedLedgerReportDto,
  type ExecutiveDashboardDto,
  type HelpSearchResponse,
  type Language,
  type NoticeDto,
  type OpsHealthOverviewDto,
  type OpsJobRecordDto,
  type PortalSnapshotDto,
  type ReadinessResponse,
  type RestoreDrillDto,
  type SuperAdminControlPlaneDto,
  type StudentProfileDto,
  type SyncConflictDto,
  type ThemeMode,
  type TrialBalanceLineDto,
  type UpgradeDrillDto,
  type UserProfileDto,
  type VaultAuditEntryDto,
  type VaultIntegrityResultDto,
} from '@sms/shared';
import {
  AlertCircle,
  BarChart3,
  BookOpen,
  Building2,
  CalendarCheck2,
  CheckCircle2,
  ClipboardCheck,
  Clock,
  CreditCard,
  Globe,
  HardDrive,
  GraduationCap,
  Landmark,
  Lock,
  LogOut,
  Moon,
  RefreshCw,
  Search,
  Server,
  ShieldCheck,
  Sliders,
  Sun,
  Upload,
  Users,
} from 'lucide-react';

type ActiveTab = 'diagnostics' | 'help' | 'admissions' | 'lifecycle' | 'attendance' | 'exams' | 'timetable' | 'accounting' | 'fees' | 'hr' | 'transport' | 'sync' | 'comms' | 'reports' | 'ops' | 'admin' | 'superadmin' | 'branches' | 'vault' | 'people';

const rawEnabledModules = (import.meta.env.VITE_ENABLED_MODULES ?? '').trim();
const enabledModuleSet = rawEnabledModules
  ? new Set(rawEnabledModules.split(',').map((m: string) => m.trim().toUpperCase()).filter(Boolean))
  : null;
const isModuleEnabled = (code: string) => enabledModuleSet === null || enabledModuleSet.has(code.toUpperCase());

export function App() {
  const [language, setLanguage] = useState<Language>(() =>
    localStorage.getItem('sms_lang') === 'bn' ? 'bn' : 'en',
  );
  const [theme, setTheme] = useState<ThemeMode>(() =>
    localStorage.getItem('sms_theme') === 'dark' ? 'dark' : 'light',
  );
  const [activeTab, setActiveTab] = useState<ActiveTab>('diagnostics');
  const [readiness, setReadiness] = useState<ReadinessResponse | null>(null);
  const [loading, setLoading] = useState<boolean>(true);
  const [networkError, setNetworkError] = useState<boolean>(false);

  // Auth & Super Admin state
  const [currentUser, setCurrentUser] = useState<UserProfileDto | null>(null);
  const [username, setUsername] = useState('');
  const [password, setPassword] = useState('');
  const [pending2FaSession, setPending2FaSession] = useState<string | null>(null);
  const [totpCode, setTotpCode] = useState('');
  const [authError, setAuthError] = useState<string | null>(null);

  const [controlPlane, setControlPlane] = useState<SuperAdminControlPlaneDto | null>(null);
  const [newBranchCode, setNewBranchCode] = useState('');
  const [newBranchEn, setNewBranchEn] = useState('');
  const [newBranchBn, setNewBranchBn] = useState('');

  // Vault state
  const [vaultLogs, setVaultLogs] = useState<VaultAuditEntryDto[]>([]);
  const [vaultPassphrase, setVaultPassphrase] = useState('');
  const [vaultTotp, setVaultTotp] = useState('');
  const [vaultReason, setVaultReason] = useState('');
  const [integrityReport, setIntegrityReport] = useState<VaultIntegrityResultDto | null>(null);

  // Help search state
  const [helpQuery, setHelpQuery] = useState('');
  const [helpResults, setHelpResults] = useState<HelpSearchResponse | null>(null);
  const [students, setStudents] = useState<StudentProfileDto[]>([]);
  const [admissionCycles, setAdmissionCycles] = useState<AdmissionCycleDto[]>([]);
  const [admissionsLoadError, setAdmissionsLoadError] = useState<boolean>(false);
  const [importCsv, setImportCsv] = useState<string>(
    'name_en,name_bn,date_of_birth,gender,blood_group,religion,address_en,address_bn,phone_e164,birth_reg_no\nArif Hasan,আরিফ হাসান,2014-02-10,Male,O+,Islam,Uttara,উত্তরা,+8801711112233,20141234567899001',
  );
  const [importIdemKey, setImportIdemKey] = useState<string>('ui-import-2026-01');
  const [importPreview, setImportPreview] = useState<BulkImportResultDto | null>(null);
  const [importError, setImportError] = useState<string | null>(null);

  // Bootstrap & live module states
  const [bootstrapStatus, setBootstrapStatus] = useState<BootstrapStatusResponse | null>(null);
  const [bootstrapResult, setBootstrapResult] = useState<BootstrapSetupResponse | null>(null);
  const [bootstrapError, setBootstrapError] = useState<string | null>(null);
  const [bootInstEn, setBootInstEn] = useState('Dhaka Model School');
  const [bootInstBn, setBootInstBn] = useState('ঢাকা মডেল স্কুল');
  const [bootBranchCode, setBootBranchCode] = useState('DHKA');
  const [bootSaUser, setBootSaUser] = useState('superadmin');
  const [bootSaPass, setBootSaPass] = useState('SuperPass#2026!');
  const [bootVaultPass, setBootVaultPass] = useState('VaultPass#2026!');

  const [adminWorkspace, setAdminWorkspace] = useState<BasicAdminWorkspaceDto | null>(null);
  const [adminJobs, setAdminJobs] = useState<OpsJobRecordDto[]>([]);
  const [adminError, setAdminError] = useState<ApiClientError | null>(null);

  const [trialBalance, setTrialBalance] = useState<TrialBalanceLineDto[] | null>(null);
  const [accountingError, setAccountingError] = useState<ApiClientError | null>(null);

  const [syncConflicts, setSyncConflicts] = useState<SyncConflictDto[]>([]);
  const [offlineStatus, setOfflineStatus] = useState<BranchOfflineStatusDto | null>(null);
  const [syncError, setSyncError] = useState<ApiClientError | null>(null);

  const [notices, setNotices] = useState<NoticeDto[]>([]);
  const [portalMe, setPortalMe] = useState<PortalSnapshotDto | null>(null);
  const [commsError, setCommsError] = useState<ApiClientError | null>(null);
  const [chatPrompt, setChatPrompt] = useState('');
  const [chatResponse, setChatResponse] = useState<ChatbotResponseDto | null>(null);

  const [dashboardData, setDashboardData] = useState<ExecutiveDashboardDto | null>(null);
  const [ledgerReport, setLedgerReport] = useState<ConsolidatedLedgerReportDto | null>(null);
  const [reportsError, setReportsError] = useState<ApiClientError | null>(null);

  const [opsHealth, setOpsHealth] = useState<OpsHealthOverviewDto | null>(null);
  const [opsBackups, setOpsBackups] = useState<BackupSnapshotDto[]>([]);
  const [lastRestoreDrill, setLastRestoreDrill] = useState<RestoreDrillDto | null>(null);
  const [lastUpgradeDrill, setLastUpgradeDrill] = useState<UpgradeDrillDto | null>(null);
  const [lastRetentionRun, setLastRetentionRun] = useState<ChatRetentionRunDto | null>(null);
  const [opsError, setOpsError] = useState<ApiClientError | null>(null);

  const toApiError = (err: unknown): ApiClientError =>
    err instanceof ApiClientError
      ? err
      : new ApiClientError(0, 'REQUEST_FAILED', err instanceof Error ? err.message : 'Request failed');

  const renderApiNotice = (err: ApiClientError | null, onRetry: () => void) => {
    if (!err) return null;
    if (err.status === 401) {
      return (
        <div
          role="status"
          className="rounded-lg border border-blue-300 dark:border-blue-800 bg-blue-50 dark:bg-blue-950/40 p-4 text-sm text-blue-900 dark:text-blue-200 flex flex-wrap items-center justify-between gap-2"
        >
          <span>
            {language === 'bn'
              ? 'এই বিভাগের তথ্য দেখতে অনুগ্রহ করে লগইন করুন।'
              : 'Sign in on the Diagnostics tab to load live institution records.'}
          </span>
          <button
            type="button"
            onClick={() => setActiveTab('diagnostics')}
            className="rounded-md bg-blue-700 px-3 py-1.5 text-xs font-semibold text-white"
          >
            {language === 'bn' ? 'লগইন করুন' : 'Go to Sign In'}
          </button>
        </div>
      );
    }
    if (err.status === 403) {
      return (
        <div
          role="alert"
          className="rounded-lg border border-amber-300 dark:border-amber-700 bg-amber-50 dark:bg-amber-950/40 p-4 text-sm text-amber-900 dark:text-amber-200"
        >
          {err.message}
        </div>
      );
    }
    return (
      <div
        role="alert"
        className="rounded-lg border border-amber-300 dark:border-amber-700 bg-amber-50 dark:bg-amber-950/40 p-4 text-sm text-amber-900 dark:text-amber-200 flex flex-wrap items-center justify-between gap-2"
      >
        <span>
          {err.status === 0
            ? `${t.statusUnreachableTitle} — ${t.statusUnreachableBody}`
            : `${t.statusUnreachableTitle}: ${err.message}`}
        </span>
        <button
          type="button"
          onClick={onRetry}
          className="rounded-md border border-amber-700 px-3 py-1 text-xs font-semibold"
        >
          {language === 'bn' ? 'আবার চেষ্টা করুন' : 'Retry'}
        </button>
      </div>
    );
  };

  const t = translations[language];
  const apiBase = import.meta.env.VITE_API_BASE_URL as string | undefined;

  useEffect(() => {
    localStorage.setItem('sms_lang', language);
    document.documentElement.lang = language;
  }, [language]);

  useEffect(() => {
    localStorage.setItem('sms_theme', theme);
    document.documentElement.classList.toggle('dark', theme === 'dark');
  }, [theme]);

  const loadReadiness = useCallback(async () => {
    setLoading(true);
    setNetworkError(false);
    try {
      const data = await fetchSystemReadiness(apiBase);
      setReadiness(data);
    } catch {
      setNetworkError(true);
      setReadiness(null);
    } finally {
      setLoading(false);
    }
  }, [apiBase]);

  useEffect(() => {
    void loadReadiness();
    void erpApi
      .getBootstrapStatus(apiBase)
      .then(setBootstrapStatus)
      .catch(() => setBootstrapStatus(null));
    void erpApi
      .getMe(apiBase)
      .then((profile) => setCurrentUser(profile))
      .catch(() => setCurrentUser(null));
  }, [loadReadiness, apiBase]);

  const refreshControlPlane = useCallback(async () => {
    if (!currentUser) return;
    try {
      const cp = await erpApi.getControlPlane(apiBase);
      setControlPlane(cp);
    } catch {
      setControlPlane(null);
    }
  }, [apiBase, currentUser]);

  useEffect(() => {
    if (currentUser) {
      void refreshControlPlane();
    } else {
      setControlPlane(null);
    }
  }, [currentUser, refreshControlPlane]);

  const loadAdminTab = useCallback(async () => {
    setAdminError(null);
    try {
      const [ws, jobs] = await Promise.all([
        erpApi.getBasicAdminWorkspace(apiBase),
        erpApi.getBasicAdminJobs(apiBase),
      ]);
      setAdminWorkspace(ws);
      setAdminJobs(jobs);
    } catch (err) {
      setAdminError(toApiError(err));
    }
  }, [apiBase]);

  const loadAccountingTab = useCallback(async () => {
    setAccountingError(null);
    if (!currentUser) {
      setAccountingError(new ApiClientError(401, 'AUTH_REQUIRED', 'Sign in required.'));
      return;
    }
    try {
      let branchId = controlPlane?.branches?.[0]?.id;
      if (!branchId) {
        const cp = await erpApi.getControlPlane(apiBase);
        setControlPlane(cp);
        branchId = cp.branches[0]?.id;
      }
      if (!branchId) {
        setTrialBalance([]);
        return;
      }
      const tb = await erpApi.getTrialBalance(branchId, apiBase);
      setTrialBalance(tb);
    } catch (err) {
      setAccountingError(toApiError(err));
    }
  }, [apiBase, controlPlane, currentUser]);

  const loadSyncTab = useCallback(async () => {
    setSyncError(null);
    try {
      const conflicts = await erpApi.getSyncConflicts(apiBase);
      setSyncConflicts(conflicts);
      const firstBranchId = controlPlane?.branches?.[0]?.id;
      if (firstBranchId) {
        const status = await erpApi.getOfflineStatus(firstBranchId, apiBase);
        setOfflineStatus(status);
      }
    } catch (err) {
      setSyncError(toApiError(err));
    }
  }, [apiBase, controlPlane]);

  const loadCommsTab = useCallback(async () => {
    setCommsError(null);
    try {
      const [noticeList, portal] = await Promise.all([
        erpApi.listNotices(apiBase),
        erpApi.getPortalMe(apiBase),
      ]);
      setNotices(noticeList);
      setPortalMe(portal);
    } catch (err) {
      setCommsError(toApiError(err));
    }
  }, [apiBase]);

  const loadReportsTab = useCallback(async () => {
    setReportsError(null);
    try {
      const [dash, ledger] = await Promise.all([
        erpApi.getExecutiveDashboard(undefined, apiBase),
        erpApi.getConsolidatedLedger(undefined, apiBase),
      ]);
      setDashboardData(dash);
      setLedgerReport(ledger);
    } catch (err) {
      setReportsError(toApiError(err));
    }
  }, [apiBase]);

  const loadOpsTab = useCallback(async () => {
    setOpsError(null);
    try {
      const [health, backups] = await Promise.all([
        erpApi.getOpsHealthOverview(apiBase),
        erpApi.listBackups(apiBase),
      ]);
      setOpsHealth(health);
      setOpsBackups(backups);
    } catch (err) {
      setOpsError(toApiError(err));
    }
  }, [apiBase]);

  const handleBootstrap = async (e: React.FormEvent) => {
    e.preventDefault();
    setBootstrapError(null);
    try {
      const res = await erpApi.bootstrap(
        {
          institutionNameEn: bootInstEn,
          institutionNameBn: bootInstBn,
          eiin: '108916',
          topologyMode: 'Hybrid',
          initialWingCode: 'MAIN',
          initialWingNameEn: 'Main Wing',
          initialWingNameBn: 'মূল শাখা',
          initialBranchCode: bootBranchCode.trim().toUpperCase(),
          initialBranchNameEn: 'Main Branch',
          initialBranchNameBn: 'প্রধান শাখা',
          superAdminUsername: bootSaUser,
          superAdminEmail: `${bootSaUser}@school.edu.bd`,
          superAdminPhoneE164: '+8801711000001',
          superAdminPassword: bootSaPass,
          superAdminVaultPassphrase: bootVaultPass,
          ownerUsername: 'owner',
          ownerEmail: 'owner@school.edu.bd',
          ownerPhoneE164: '+8801711000002',
          ownerPassword: bootSaPass,
        },
        apiBase,
      );
      setBootstrapResult(res);
      setBootstrapStatus({
        isBootstrapped: true,
        institutionNameEn: bootInstEn,
        institutionNameBn: bootInstBn,
        topologyMode: res.topologyMode,
      });
      setUsername(bootSaUser);
      setPassword(bootSaPass);
    } catch (err) {
      setBootstrapError(err instanceof Error ? err.message : 'Bootstrap failed');
    }
  };

  const handleLogin = async (e: React.FormEvent) => {
    e.preventDefault();
    setAuthError(null);
    try {
      const res = await erpApi.login(username, password, apiBase);
      if (res.requiresTwoFactor && res.pendingSessionId) {
        setPending2FaSession(res.pendingSessionId);
      } else if (res.user) {
        setCurrentUser(res.user);
      }
    } catch (err) {
      setAuthError(err instanceof Error ? err.message : 'Login failed');
    }
  };

  const handleVerify2fa = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!pending2FaSession) return;
    setAuthError(null);
    try {
      const res = await erpApi.verify2fa(pending2FaSession, totpCode, apiBase);
      if (res.user) {
        setCurrentUser(res.user);
        setPending2FaSession(null);
        setTotpCode('');
      }
    } catch (err) {
      setAuthError(err instanceof Error ? err.message : '2FA verification failed');
    }
  };

  const handleHelpSearch = async (q: string) => {
    setHelpQuery(q);
    try {
      const res = await erpApi.searchHelp(q, apiBase);
      setHelpResults(res);
    } catch {
      setHelpResults(null);
    }
  };

  return (
    <div className="min-h-screen bg-slate-50 text-slate-900 dark:bg-slate-950 dark:text-slate-100">
      <header className="border-b border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900">
        <div className="mx-auto max-w-6xl px-4 py-4 flex flex-wrap items-center justify-between gap-3">
          <div className="flex items-center gap-3 min-w-0">
            <div className="flex h-10 w-10 shrink-0 items-center justify-center rounded-lg bg-blue-700 text-white font-bold">
              <Server className="h-5 w-5" aria-hidden="true" />
            </div>
            <div className="min-w-0">
              <h1 className="text-lg sm:text-xl font-bold tracking-tight truncate">{t.appName}</h1>
              <p className="text-xs sm:text-sm text-slate-600 dark:text-slate-300 truncate">
                {t.subtitle}
              </p>
            </div>
          </div>

          <div className="flex flex-wrap items-center gap-2">
            {!currentUser ? (
              <button
                type="button"
                data-testid="header-signin-btn"
                onClick={() => {
                  setActiveTab('diagnostics');
                  setTimeout(() => {
                    const target = document.getElementById('login-user') ?? document.getElementById('boot-inst-en');
                    target?.focus();
                  }, 0);
                }}
                className="inline-flex items-center gap-1.5 rounded-lg bg-blue-700 px-3 py-2 text-sm font-semibold text-white hover:bg-blue-800 focus:outline-none focus:ring-2 focus:ring-blue-600"
              >
                <Lock className="h-4 w-4" aria-hidden="true" />
                <span>{language === 'bn' ? 'লগইন' : 'Sign In'}</span>
              </button>
            ) : (
              <span
                data-testid="header-user-badge"
                className="inline-flex items-center gap-1.5 rounded-lg border border-emerald-300 dark:border-emerald-700 bg-emerald-50 dark:bg-emerald-950/40 px-3 py-1.5 text-xs font-semibold text-emerald-900 dark:text-emerald-200"
              >
                <Users className="h-3.5 w-3.5" aria-hidden="true" />
                <span>{currentUser.username} ({currentUser.roles[0] ?? 'User'})</span>
              </span>
            )}

            <button
              type="button"
              data-testid="lang-toggle"
              onClick={() => setLanguage((prev) => (prev === 'en' ? 'bn' : 'en'))}
              className="inline-flex items-center gap-1.5 rounded-lg border border-slate-300 dark:border-slate-700 bg-slate-100 dark:bg-slate-800 px-3 py-2 text-sm font-medium text-slate-900 dark:text-slate-100 hover:bg-slate-200 dark:hover:bg-slate-700 focus:outline-none focus:ring-2 focus:ring-blue-600"
            >
              <Globe className="h-4 w-4" aria-hidden="true" />
              <span>{t.langSwitchLabel}</span>
            </button>

            <button
              type="button"
              data-testid="theme-toggle"
              onClick={() => setTheme((prev) => (prev === 'light' ? 'dark' : 'light'))}
              className="inline-flex items-center gap-1.5 rounded-lg border border-slate-300 dark:border-slate-700 bg-slate-100 dark:bg-slate-800 px-3 py-2 text-sm font-medium text-slate-900 dark:text-slate-100 hover:bg-slate-200 dark:hover:bg-slate-700 focus:outline-none focus:ring-2 focus:ring-blue-600"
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
          </div>
        </div>

        <nav
          aria-label="Primary"
          className="mx-auto max-w-6xl px-4 pb-3 flex flex-wrap items-center gap-2"
        >
          <button
            type="button"
            onClick={() => setActiveTab('diagnostics')}
            className={`inline-flex items-center gap-1.5 rounded-md px-3 py-1.5 text-sm font-medium ${
              activeTab === 'diagnostics'
                ? 'bg-blue-700 text-white'
                : 'bg-slate-100 dark:bg-slate-800 text-slate-800 dark:text-slate-200'
            }`}
          >
            <Server className="h-4 w-4" aria-hidden="true" />
            <span>{t.navDiagnostics}</span>
          </button>

          <button
            type="button"
            data-testid="nav-help"
            onClick={() => {
              setActiveTab('help');
              void handleHelpSearch(helpQuery);
            }}
            className={`inline-flex items-center gap-1.5 rounded-md px-3 py-1.5 text-sm font-medium ${
              activeTab === 'help'
                ? 'bg-blue-700 text-white'
                : 'bg-slate-100 dark:bg-slate-800 text-slate-800 dark:text-slate-200'
            }`}
          >
            <BookOpen className="h-4 w-4" aria-hidden="true" />
            <span>{t.navHelp}</span>
          </button>

          <button
            type="button"
            data-testid="nav-admissions"
            onClick={() => {
              setActiveTab('admissions');
              setAdmissionsLoadError(false);
              void erpApi
                .listOpenAdmissionCycles(apiBase)
                .then(setAdmissionCycles)
                .catch(() => setAdmissionsLoadError(true));
            }}
            className={`inline-flex items-center gap-1.5 rounded-md px-3 py-1.5 text-sm font-medium ${
              activeTab === 'admissions'
                ? 'bg-blue-700 text-white'
                : 'bg-slate-100 dark:bg-slate-800 text-slate-800 dark:text-slate-200'
            }`}
          >
            <ClipboardCheck className="h-4 w-4" aria-hidden="true" />
            <span>{t.navAdmissions}</span>
          </button>

          <button
            type="button"
            data-testid="nav-lifecycle"
            onClick={() => setActiveTab('lifecycle')}
            className={`inline-flex items-center gap-1.5 rounded-md px-3 py-1.5 text-sm font-medium ${
              activeTab === 'lifecycle'
                ? 'bg-blue-700 text-white'
                : 'bg-slate-100 dark:bg-slate-800 text-slate-800 dark:text-slate-200'
            }`}
          >
            <Upload className="h-4 w-4" aria-hidden="true" />
            <span>{t.navLifecycle}</span>
          </button>

          <button
            type="button"
            data-testid="nav-attendance"
            onClick={() => setActiveTab('attendance')}
            className={`inline-flex items-center gap-1.5 rounded-md px-3 py-1.5 text-sm font-medium ${
              activeTab === 'attendance'
                ? 'bg-blue-700 text-white'
                : 'bg-slate-100 dark:bg-slate-800 text-slate-800 dark:text-slate-200'
            }`}
          >
            <CalendarCheck2 className="h-4 w-4" aria-hidden="true" />
            <span>{t.navAttendance}</span>
          </button>

          <button
            type="button"
            data-testid="nav-exams"
            onClick={() => setActiveTab('exams')}
            className={`inline-flex items-center gap-1.5 rounded-md px-3 py-1.5 text-sm font-medium ${
              activeTab === 'exams'
                ? 'bg-blue-700 text-white'
                : 'bg-slate-100 dark:bg-slate-800 text-slate-800 dark:text-slate-200'
            }`}
          >
            <GraduationCap className="h-4 w-4" aria-hidden="true" />
            <span>{t.navExams}</span>
          </button>

          <button
            type="button"
            data-testid="nav-timetable"
            onClick={() => setActiveTab('timetable')}
            className={`inline-flex items-center gap-1.5 rounded-md px-3 py-1.5 text-sm font-medium ${
              activeTab === 'timetable'
                ? 'bg-blue-700 text-white'
                : 'bg-slate-100 dark:bg-slate-800 text-slate-800 dark:text-slate-200'
            }`}
          >
            <Clock className="h-4 w-4" aria-hidden="true" />
            <span>{t.navTimetable}</span>
          </button>

          <button
            type="button"
            data-testid="nav-accounting"
            onClick={() => {
              setActiveTab('accounting');
              void loadAccountingTab();
            }}
            className={`inline-flex items-center gap-1.5 rounded-md px-3 py-1.5 text-sm font-medium ${
              activeTab === 'accounting'
                ? 'bg-blue-700 text-white'
                : 'bg-slate-100 dark:bg-slate-800 text-slate-800 dark:text-slate-200'
            }`}
          >
            <Landmark className="h-4 w-4" aria-hidden="true" />
            <span>{t.navAccounting}</span>
          </button>

          <button
            type="button"
            data-testid="nav-fees"
            onClick={() => setActiveTab('fees')}
            className={`inline-flex items-center gap-1.5 rounded-md px-3 py-1.5 text-sm font-medium ${
              activeTab === 'fees'
                ? 'bg-blue-700 text-white'
                : 'bg-slate-100 dark:bg-slate-800 text-slate-800 dark:text-slate-200'
            }`}
          >
            <CreditCard className="h-4 w-4" aria-hidden="true" />
            <span>{t.navFees}</span>
          </button>

          {isModuleEnabled('HR') && (
            <button
              type="button"
              data-testid="nav-hr"
              onClick={() => setActiveTab('hr')}
              className={`inline-flex items-center gap-1.5 rounded-md px-3 py-1.5 text-sm font-medium ${
                activeTab === 'hr'
                  ? 'bg-blue-700 text-white'
                  : 'bg-slate-100 dark:bg-slate-800 text-slate-800 dark:text-slate-200'
              }`}
            >
              <Users className="h-4 w-4" aria-hidden="true" />
              <span>{t.navHr}</span>
            </button>
          )}

          {isModuleEnabled('TRANSPORT') && (
            <button
              type="button"
              data-testid="nav-transport"
              onClick={() => setActiveTab('transport')}
              className={`inline-flex items-center gap-1.5 rounded-md px-3 py-1.5 text-sm font-medium ${
                activeTab === 'transport'
                  ? 'bg-blue-700 text-white'
                  : 'bg-slate-100 dark:bg-slate-800 text-slate-800 dark:text-slate-200'
              }`}
            >
              <Building2 className="h-4 w-4" aria-hidden="true" />
              <span>{t.navTransport}</span>
            </button>
          )}

          <button
            type="button"
            data-testid="nav-sync"
            onClick={() => {
              setActiveTab('sync');
              void loadSyncTab();
            }}
            className={`inline-flex items-center gap-1.5 rounded-md px-3 py-1.5 text-sm font-medium ${
              activeTab === 'sync'
                ? 'bg-blue-700 text-white'
                : 'bg-slate-100 dark:bg-slate-800 text-slate-800 dark:text-slate-200'
            }`}
          >
            <RefreshCw className="h-4 w-4" aria-hidden="true" />
            <span>{t.navSync}</span>
          </button>

          <button
            type="button"
            data-testid="nav-comms"
            onClick={() => {
              setActiveTab('comms');
              void loadCommsTab();
            }}
            className={`inline-flex items-center gap-1.5 rounded-md px-3 py-1.5 text-sm font-medium ${
              activeTab === 'comms'
                ? 'bg-blue-700 text-white'
                : 'bg-slate-100 dark:bg-slate-800 text-slate-800 dark:text-slate-200'
            }`}
          >
            <BookOpen className="h-4 w-4" aria-hidden="true" />
            <span>{t.navComms}</span>
          </button>

          <button
            type="button"
            data-testid="nav-reports"
            onClick={() => {
              setActiveTab('reports');
              void loadReportsTab();
            }}
            className={`inline-flex items-center gap-1.5 rounded-md px-3 py-1.5 text-sm font-medium ${
              activeTab === 'reports'
                ? 'bg-blue-700 text-white'
                : 'bg-slate-100 dark:bg-slate-800 text-slate-800 dark:text-slate-200'
            }`}
          >
            <BarChart3 className="h-4 w-4" aria-hidden="true" />
            <span>{t.navReports}</span>
          </button>

          <button
            type="button"
            data-testid="nav-ops"
            onClick={() => {
              setActiveTab('ops');
              void loadOpsTab();
            }}
            className={`inline-flex items-center gap-1.5 rounded-md px-3 py-1.5 text-sm font-medium ${
              activeTab === 'ops'
                ? 'bg-blue-700 text-white'
                : 'bg-slate-100 dark:bg-slate-800 text-slate-800 dark:text-slate-200'
            }`}
          >
            <HardDrive className="h-4 w-4" aria-hidden="true" />
            <span>{t.navOps}</span>
          </button>

          <button
            type="button"
            data-testid="nav-admin"
            onClick={() => {
              setActiveTab('admin');
              void loadAdminTab();
            }}
            className={`inline-flex items-center gap-1.5 rounded-md px-3 py-1.5 text-sm font-medium ${
              activeTab === 'admin'
                ? 'bg-blue-700 text-white'
                : 'bg-slate-100 dark:bg-slate-800 text-slate-800 dark:text-slate-200'
            }`}
          >
            <Sliders className="h-4 w-4" aria-hidden="true" />
            <span>{t.navAdmin}</span>
          </button>

          {currentUser && (
            <>
              <button
                type="button"
                onClick={() => {
                  setActiveTab('superadmin');
                  void refreshControlPlane();
                }}
                className={`inline-flex items-center gap-1.5 rounded-md px-3 py-1.5 text-sm font-medium ${
                  activeTab === 'superadmin'
                    ? 'bg-blue-700 text-white'
                    : 'bg-slate-100 dark:bg-slate-800 text-slate-800 dark:text-slate-200'
                }`}
              >
                <Sliders className="h-4 w-4" aria-hidden="true" />
                <span>{t.navControlPlane}</span>
              </button>

              <button
                type="button"
                onClick={() => {
                  setActiveTab('branches');
                  void refreshControlPlane();
                }}
                className={`inline-flex items-center gap-1.5 rounded-md px-3 py-1.5 text-sm font-medium ${
                  activeTab === 'branches'
                    ? 'bg-blue-700 text-white'
                    : 'bg-slate-100 dark:bg-slate-800 text-slate-800 dark:text-slate-200'
                }`}
              >
                <Building2 className="h-4 w-4" aria-hidden="true" />
                <span>{t.navBranches}</span>
              </button>

              <button
                type="button"
                onClick={() => {
                  setActiveTab('people');
                  void erpApi.listStudents(apiBase).then(setStudents).catch(() => {});
                }}
                className={`inline-flex items-center gap-1.5 rounded-md px-3 py-1.5 text-sm font-medium ${
                  activeTab === 'people'
                    ? 'bg-blue-700 text-white'
                    : 'bg-slate-100 dark:bg-slate-800 text-slate-800 dark:text-slate-200'
                }`}
              >
                <Users className="h-4 w-4" aria-hidden="true" />
                <span>{t.navPeople}</span>
              </button>

              <button
                type="button"
                onClick={() => {
                  setActiveTab('vault');
                  void erpApi.getVaultLogs(apiBase).then(setVaultLogs).catch(() => {});
                }}
                className={`inline-flex items-center gap-1.5 rounded-md px-3 py-1.5 text-sm font-medium ${
                  activeTab === 'vault'
                    ? 'bg-blue-700 text-white'
                    : 'bg-slate-100 dark:bg-slate-800 text-slate-800 dark:text-slate-200'
                }`}
              >
                <ShieldCheck className="h-4 w-4" aria-hidden="true" />
                <span>{t.navVault}</span>
              </button>

              <button
                type="button"
                onClick={() =>
                  void erpApi.logout(apiBase).then(() => {
                    setCurrentUser(null);
                    setActiveTab('diagnostics');
                  })
                }
                className="ml-auto inline-flex items-center gap-1.5 rounded-md border border-slate-300 dark:border-slate-700 px-3 py-1.5 text-sm font-medium"
              >
                <LogOut className="h-4 w-4" aria-hidden="true" />
                <span>{t.signOut}</span>
              </button>
            </>
          )}
        </nav>
      </header>

      <main className="mx-auto max-w-6xl px-4 py-8 space-y-6">
        {activeTab === 'diagnostics' && (
          <>
            <section
              aria-labelledby="status-heading"
              className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-5 sm:p-6 shadow-sm"
            >
              <div className="flex flex-wrap items-center justify-between gap-3 mb-5">
                <h2 id="status-heading" className="text-base sm:text-lg font-semibold">
                  {t.systemStatusTitle}
                </h2>
                {readiness?.simulationConsoleEnabled && (
                  <span className="inline-flex items-center rounded-md bg-amber-100 dark:bg-amber-900/50 px-2.5 py-1 text-xs font-semibold text-amber-900 dark:text-amber-200 border border-amber-300 dark:border-amber-700">
                    {t.simulationBadge}
                  </span>
                )}
              </div>

              {loading && (
                <p className="text-sm text-slate-700 dark:text-slate-300" role="status">
                  {t.statusChecking}
                </p>
              )}

              {!loading && networkError && (
                <div
                  role="alert"
                  data-testid="offline-notice"
                  className="rounded-lg border border-amber-300 dark:border-amber-700 bg-amber-50 dark:bg-amber-950/40 p-4 space-y-3"
                >
                  <div className="flex items-start gap-3">
                    <AlertCircle
                      className="h-5 w-5 shrink-0 text-amber-800 dark:text-amber-300 mt-0.5"
                      aria-hidden="true"
                    />
                    <div className="space-y-1">
                      <h3 className="font-semibold text-amber-950 dark:text-amber-100">
                        {t.statusUnreachableTitle}
                      </h3>
                      <p className="text-sm text-amber-900 dark:text-amber-200">
                        {t.statusUnreachableBody}
                      </p>
                    </div>
                  </div>
                  <button
                    type="button"
                    onClick={() => void loadReadiness()}
                    className="inline-flex items-center gap-2 rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white hover:bg-blue-800 focus:outline-none focus:ring-2 focus:ring-blue-600"
                  >
                    <RefreshCw className="h-4 w-4" aria-hidden="true" />
                    <span>{t.retryButton}</span>
                  </button>
                </div>
              )}

              {!loading && readiness && (
                <div className="space-y-4" data-testid="readiness-panel">
                  <div className="inline-flex items-center gap-2 rounded-full bg-emerald-100 dark:bg-emerald-900/50 px-3 py-1 text-sm font-semibold text-emerald-900 dark:text-emerald-200 border border-emerald-300 dark:border-emerald-700">
                    <CheckCircle2 className="h-4 w-4" aria-hidden="true" />
                    <span>{t.statusReady}</span>
                  </div>

                  <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4">
                    <div className="rounded-lg border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950 p-4">
                      <div className="text-xs font-medium text-slate-600 dark:text-slate-300">
                        {t.topologyLabel}
                      </div>
                      <div className="mt-1 text-base font-bold">{readiness.topologyMode}</div>
                    </div>

                    <div className="rounded-lg border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950 p-4">
                      <div className="text-xs font-medium text-slate-600 dark:text-slate-300">
                        {t.branchDirectoryLabel}
                      </div>
                      <div className="mt-1 text-base font-bold font-mono">{readiness.branchCode}</div>
                    </div>

                    <div className="rounded-lg border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950 p-4">
                      <div className="text-xs font-medium text-slate-600 dark:text-slate-300">
                        {t.businessDateLabel}
                      </div>
                      <div className="mt-1 text-base font-bold">
                        {localizeDigits(readiness.businessDateDhaka, language)}
                      </div>
                    </div>

                    <div className="rounded-lg border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950 p-4">
                      <div className="text-xs font-medium text-slate-600 dark:text-slate-300">
                        {t.dbSchemasLabel}
                      </div>
                      <div className="mt-1 text-base font-bold">
                        {localizeDigits(readiness.database.verifiedSchemas.length, language)} (
                        {localizeDigits(readiness.database.latencyMs, language)} ms)
                      </div>
                    </div>
                  </div>
                </div>
              )}
            </section>

            <section aria-label="Formatting Preview" className="grid grid-cols-1 sm:grid-cols-2 gap-4">
              <div className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-5">
                <div className="text-xs font-medium text-slate-600 dark:text-slate-300">
                  {t.sampleDocLabel}
                </div>
                <div className="mt-1 text-lg font-bold font-mono" data-testid="sample-doc-number">
                  {formatDocumentNumber(readiness?.branchCode ?? 'DHKU', 123)}
                </div>
              </div>

              <div className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-5">
                <div className="text-xs font-medium text-slate-600 dark:text-slate-300">
                  {t.sampleFeeLabel}
                </div>
                <div className="mt-1 text-lg font-bold" data-testid="sample-fee-amount">
                  {formatCurrencyBdt(5000, language)}
                </div>
              </div>
            </section>

            {!currentUser && bootstrapStatus && !bootstrapStatus.isBootstrapped && (
              <section
                aria-labelledby="bootstrap-heading"
                data-testid="bootstrap-panel"
                className="rounded-xl border border-blue-300 dark:border-blue-800 bg-white dark:bg-slate-900 p-6 max-w-2xl space-y-4"
              >
                <div>
                  <h2 id="bootstrap-heading" className="text-base font-semibold">
                    {language === 'bn' ? 'প্রাথমিক প্রতিষ্ঠান সেটআপ (Bootstrap)' : 'Initial School Setup (First-Time Bootstrap)'}
                  </h2>
                  <p className="text-xs text-slate-600 dark:text-slate-300">
                    {language === 'bn'
                      ? 'ডাটাবেজে কোনো প্রতিষ্ঠান পাওয়া যায়নি। প্রথম সুপার অ্যাডমিন ও প্রধান শাখা তৈরি করুন।'
                      : 'No institution is configured yet. Create your initial institution, branch code, and Super Admin.'}
                  </p>
                </div>
                {bootstrapError && (
                  <p role="alert" className="text-sm text-red-700 dark:text-red-300">
                    {bootstrapError}
                  </p>
                )}
                <form data-testid="bootstrap-form" onSubmit={(e) => void handleBootstrap(e)} className="grid grid-cols-1 sm:grid-cols-2 gap-3 text-sm">
                  <div>
                    <label htmlFor="boot-inst-en" className="block text-xs font-medium mb-1">Institution Name (EN)</label>
                    <input id="boot-inst-en" value={bootInstEn} onChange={(e) => setBootInstEn(e.target.value)} required className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2" />
                  </div>
                  <div>
                    <label htmlFor="boot-inst-bn" className="block text-xs font-medium mb-1">Institution Name (BN)</label>
                    <input id="boot-inst-bn" value={bootInstBn} onChange={(e) => setBootInstBn(e.target.value)} required className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2" />
                  </div>
                  <div>
                    <label htmlFor="boot-branch-code" className="block text-xs font-medium mb-1">Branch Code (4 Letters)</label>
                    <input id="boot-branch-code" value={bootBranchCode} onChange={(e) => setBootBranchCode(e.target.value)} maxLength={4} required className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 font-mono uppercase" />
                  </div>
                  <div>
                    <label htmlFor="boot-sa-user" className="block text-xs font-medium mb-1">Super Admin Username</label>
                    <input id="boot-sa-user" value={bootSaUser} onChange={(e) => setBootSaUser(e.target.value)} required className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2" />
                  </div>
                  <div>
                    <label htmlFor="boot-sa-pass" className="block text-xs font-medium mb-1">Super Admin Password (10+ chars)</label>
                    <input id="boot-sa-pass" type="password" value={bootSaPass} onChange={(e) => setBootSaPass(e.target.value)} required className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2" />
                  </div>
                  <div>
                    <label htmlFor="boot-vault-pass" className="block text-xs font-medium mb-1">Vault Passphrase (10+ chars)</label>
                    <input id="boot-vault-pass" type="password" value={bootVaultPass} onChange={(e) => setBootVaultPass(e.target.value)} required className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2" />
                  </div>
                  <div className="sm:col-span-2">
                    <button type="submit" data-testid="bootstrap-submit" className="rounded-lg bg-emerald-700 px-4 py-2 text-sm font-semibold text-white hover:bg-emerald-800">
                      {language === 'bn' ? 'প্রতিষ্ঠান চালু করুন' : 'Initialize Institution'}
                    </button>
                  </div>
                </form>
              </section>
            )}

            {bootstrapResult && (
              <div data-testid="bootstrap-success" className="rounded-xl border border-emerald-400 bg-emerald-50 dark:bg-emerald-950/40 p-4 text-sm space-y-1">
                <div className="font-semibold text-emerald-900 dark:text-emerald-200">
                  Institution Initialized! Save your Super Admin 2FA TOTP secret:
                </div>
                <div className="font-mono text-xs break-all" data-testid="bootstrap-totp-secret">
                  {bootstrapResult.superAdminTotpSecretBase32}
                </div>
              </div>
            )}

            {!currentUser && (
              <section
                aria-labelledby="login-heading"
                className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 max-w-md"
              >
                <h2 id="login-heading" className="text-base font-semibold mb-4 flex items-center gap-2">
                  <Lock className="h-4 w-4" aria-hidden="true" />
                  <span>{t.signInTitle}</span>
                </h2>
                {authError && (
                  <p role="alert" className="mb-3 text-sm text-red-700 dark:text-red-300">
                    {authError}
                  </p>
                )}
                {!pending2FaSession ? (
                  <form onSubmit={(e) => void handleLogin(e)} className="space-y-3">
                    <div>
                      <label htmlFor="login-user" className="block text-sm font-medium mb-1">
                        Username or Email
                      </label>
                      <input
                        id="login-user"
                        type="text"
                        value={username}
                        onChange={(e) => setUsername(e.target.value)}
                        required
                        className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm"
                      />
                    </div>
                    <div>
                      <label htmlFor="login-pass" className="block text-sm font-medium mb-1">
                        Password
                      </label>
                      <input
                        id="login-pass"
                        type="password"
                        value={password}
                        onChange={(e) => setPassword(e.target.value)}
                        required
                        className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm"
                      />
                    </div>
                    <button
                      type="submit"
                      className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white hover:bg-blue-800"
                    >
                      Continue
                    </button>
                  </form>
                ) : (
                  <form onSubmit={(e) => void handleVerify2fa(e)} className="space-y-3">
                    <div>
                      <label htmlFor="totp-input" className="block text-sm font-medium mb-1">
                        6-Digit Authenticator Code
                      </label>
                      <input
                        id="totp-input"
                        type="text"
                        value={totpCode}
                        onChange={(e) => setTotpCode(e.target.value)}
                        required
                        maxLength={6}
                        className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm font-mono"
                      />
                    </div>
                    <button
                      type="submit"
                      className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white hover:bg-blue-800"
                    >
                      Verify 2FA
                    </button>
                  </form>
                )}
              </section>
            )}
          </>
        )}

        {activeTab === 'help' && (
          <section className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4">
            <h2 className="text-lg font-semibold">{t.navHelp}</h2>
            <div className="relative">
              <Search className="h-4 w-4 absolute left-3 top-3 text-slate-500" aria-hidden="true" />
              <input
                type="search"
                aria-label={t.navHelp}
                placeholder={t.helpSearchPlaceholder}
                value={helpQuery}
                onChange={(e) => void handleHelpSearch(e.target.value)}
                className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 pl-9 pr-4 py-2 text-sm"
              />
            </div>

            {helpResults && (
              <div className="space-y-4">
                {(['exactMatches', 'closeMatches', 'relatedTopics'] as const).map((tierKey) => {
                  const items = helpResults[tierKey];
                  if (!items.length) return null;
                  const heading =
                    tierKey === 'exactMatches'
                      ? 'Matched Guides'
                      : tierKey === 'closeMatches'
                        ? 'Close / Semi-Matched'
                        : 'Related Topics';
                  return (
                    <div key={tierKey} className="space-y-2">
                      <h3 className="text-sm font-semibold text-slate-700 dark:text-slate-200">{heading}</h3>
                      <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
                        {items.map((item) => (
                          <div
                            key={item.slug}
                            className="rounded-lg border border-slate-200 dark:border-slate-800 p-4"
                          >
                            <div className="font-semibold">
                              {language === 'bn' ? item.titleBn : item.titleEn}
                            </div>
                            <p className="mt-1 text-sm text-slate-600 dark:text-slate-300">
                              {language === 'bn' ? item.summaryBn : item.summaryEn}
                            </p>
                          </div>
                        ))}
                      </div>
                    </div>
                  );
                })}
              </div>
            )}
          </section>
        )}

        {activeTab === 'superadmin' && controlPlane && (
          <section className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4">
            <h2 className="text-lg font-semibold">Super Admin Control Plane ({controlPlane.topologyMode})</h2>
            <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
              {controlPlane.features.map((f) => (
                <div
                  key={f.featureCode}
                  className="flex items-center justify-between rounded-lg border border-slate-200 dark:border-slate-800 p-3"
                >
                  <div>
                    <div className="font-mono text-sm font-semibold">{f.featureCode}</div>
                    <div className="text-xs text-slate-600 dark:text-slate-300">{f.moduleCode}</div>
                  </div>
                  <button
                    type="button"
                    onClick={() =>
                      void erpApi
                        .toggleFeature(f.featureCode, f.moduleCode, !f.isEnabled, f.parametersJson, apiBase)
                        .then(refreshControlPlane)
                    }
                    className={`rounded-md px-3 py-1 text-xs font-semibold ${
                      f.isEnabled ? 'bg-emerald-700 text-white' : 'bg-slate-200 dark:bg-slate-800'
                    }`}
                  >
                    {f.isEnabled ? 'Enabled' : 'Disabled'}
                  </button>
                </div>
              ))}
            </div>
          </section>
        )}

        {activeTab === 'branches' && controlPlane && (
          <section className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4">
            <h2 className="text-lg font-semibold">Branch Code Directory</h2>
            <div className="grid grid-cols-1 sm:grid-cols-3 gap-3">
              {controlPlane.branches.map((b) => (
                <div key={b.id} className="rounded-lg border border-slate-200 dark:border-slate-800 p-3">
                  <span className="font-mono font-bold text-blue-700 dark:text-blue-300">{b.branchCode}</span>
                  <div className="text-sm font-medium">{language === 'bn' ? b.nameBn : b.nameEn}</div>
                </div>
              ))}
            </div>

            <form
              onSubmit={(e) => {
                e.preventDefault();
                void erpApi
                  .createBranch(newBranchCode, newBranchEn, newBranchBn, apiBase)
                  .then(() => {
                    setNewBranchCode('');
                    setNewBranchEn('');
                    setNewBranchBn('');
                    void refreshControlPlane();
                  });
              }}
              className="grid grid-cols-1 sm:grid-cols-4 gap-2 pt-2"
            >
              <input
                placeholder="Code (e.g. DHKD)"
                value={newBranchCode}
                onChange={(e) => setNewBranchCode(e.target.value)}
                required
                maxLength={4}
                className="rounded-lg border border-slate-300 dark:border-slate-700 px-3 py-2 text-sm font-mono uppercase"
              />
              <input
                placeholder="Branch Name (EN)"
                value={newBranchEn}
                onChange={(e) => setNewBranchEn(e.target.value)}
                required
                className="rounded-lg border border-slate-300 dark:border-slate-700 px-3 py-2 text-sm"
              />
              <input
                placeholder="Branch Name (BN)"
                value={newBranchBn}
                onChange={(e) => setNewBranchBn(e.target.value)}
                required
                className="rounded-lg border border-slate-300 dark:border-slate-700 px-3 py-2 text-sm"
              />
              <button
                type="submit"
                className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white"
              >
                Add Branch
              </button>
            </form>
          </section>
        )}

        {activeTab === 'people' && (
          <section className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4">
            <h2 className="text-lg font-semibold">{t.navPeople}</h2>
            {students.length === 0 ? (
              <p className="text-sm text-slate-600 dark:text-slate-300">
                No students registered in your branch scope yet.
              </p>
            ) : (
              <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
                {students.map((st) => (
                  <div key={st.studentId} className="rounded-lg border border-slate-200 dark:border-slate-800 p-4">
                    <div className="font-mono text-xs text-blue-700 dark:text-blue-300">{st.studentCode}</div>
                    <div className="font-semibold">{language === 'bn' ? st.nameBn : st.nameEn}</div>
                    <div className="text-xs text-slate-600 dark:text-slate-300 mt-1">
                      {st.gender} · {st.bloodGroup} · {st.status}
                    </div>
                  </div>
                ))}
              </div>
            )}
          </section>
        )}

        {activeTab === 'admissions' && (
          <section
            data-testid="admissions-panel"
            className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4"
          >
            <div className="flex flex-wrap items-center justify-between gap-3">
              <div>
                <h2 className="text-lg font-semibold">
                  {language === 'bn'
                    ? 'ভর্তি পোর্টাল ও আসন সংরক্ষণ (Concurrency-Safe)'
                    : 'Admission Portal & Live Seat Availability'}
                </h2>
                <p className="text-xs text-slate-600 dark:text-slate-300">
                  {language === 'bn'
                    ? 'প্রতিটি আসন ডাটাবেজ-স্তরের লক দিয়ে সুরক্ষিত — কখনোই নির্ধারিত আসনের বেশি ভর্তি হবে না।'
                    : 'Every seat hold is protected by PostgreSQL advisory locks and triggers to guarantee zero overbooking.'}
                </p>
              </div>
              <button
                type="button"
                onClick={() => {
                  setAdmissionsLoadError(false);
                  void erpApi
                    .listOpenAdmissionCycles(apiBase)
                    .then(setAdmissionCycles)
                    .catch(() => setAdmissionsLoadError(true));
                }}
                className="inline-flex items-center gap-1.5 rounded-lg border border-slate-300 dark:border-slate-700 px-3 py-1.5 text-sm font-medium"
              >
                <RefreshCw className="h-4 w-4" aria-hidden="true" />
                <span>{language === 'bn' ? 'রিফ্রেশ করুন' : 'Refresh'}</span>
              </button>
            </div>

            {admissionsLoadError ? (
              <div
                role="alert"
                className="rounded-lg border border-amber-300 dark:border-amber-700 bg-amber-50 dark:bg-amber-950/40 p-4 text-sm text-amber-900 dark:text-amber-200"
              >
                {t.statusUnreachableTitle} — {t.statusUnreachableBody}
              </div>
            ) : admissionCycles.length === 0 ? (
              <p className="text-sm text-slate-600 dark:text-slate-300">
                {language === 'bn'
                  ? 'বর্তমানে কোনো উন্মুক্ত ভর্তি চক্র নেই। অ্যাডমিন প্যানেল থেকে নতুন ভর্তি চক্র চালু করুন।'
                  : 'No open admission cycles right now. Administrators can open a cycle via /api/v1/admissions/cycles.'}
              </p>
            ) : (
              <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                {admissionCycles.map((cycle) => (
                  <div
                    key={cycle.cycleId}
                    className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-2"
                  >
                    <div className="flex items-center justify-between gap-2">
                      <span className="font-mono text-xs font-semibold text-blue-700 dark:text-blue-300">
                        {cycle.code}
                      </span>
                      <span className="rounded-full bg-emerald-100 dark:bg-emerald-950/60 px-2.5 py-0.5 text-xs font-medium text-emerald-800 dark:text-emerald-200">
                        {cycle.genderPolicy}
                      </span>
                    </div>
                    <h3 className="text-base font-semibold">
                      {language === 'bn' ? cycle.nameBn : cycle.nameEn}
                    </h3>
                    <div className="text-sm text-slate-700 dark:text-slate-300">
                      {language === 'bn' ? 'ফাঁকা আসন:' : 'Available Seats:'}{' '}
                      <strong>
                        {localizeDigits(String(cycle.availableSeats), language)} /{' '}
                        {localizeDigits(String(cycle.seatCapacity), language)}
                      </strong>
                    </div>
                  </div>
                ))}
              </div>
            )}
          </section>
        )}

        {activeTab === 'lifecycle' && (
          <section
            data-testid="lifecycle-panel"
            className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4"
          >
            <div>
              <h2 className="text-lg font-semibold">
                {language === 'bn'
                  ? 'শিক্ষার্থী প্রমোশন ও ইম্পোর্ট প্রিভিউ (Dry-Run & Commit)'
                  : 'Student Lifecycle & Idempotent Bulk CSV Importer'}
              </h2>
              <p className="text-xs text-slate-600 dark:text-slate-300">
                {language === 'bn'
                  ? 'প্রথমে ড্রাই-রান যাচাই করে ডুপ্লিকেট বা ভুল তথ্য দেখে নিন; এরপর নিরাপদে চূড়ান্ত ইমপোর্ট করুন।'
                  : 'Validate rows in Dry-Run mode first to spot existing duplicates or invalid birthdates before committing.'}
              </p>
            </div>

            <div className="space-y-2">
              <label htmlFor="import-idem-key" className="block text-xs font-medium text-slate-700 dark:text-slate-300">
                {language === 'bn' ? 'আইডেমপোটেন্সি কী (Idempotency Key)' : 'Idempotency Key'}
              </label>
              <input
                id="import-idem-key"
                value={importIdemKey}
                onChange={(e) => setImportIdemKey(e.target.value)}
                className="w-full sm:w-80 rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm font-mono"
              />
            </div>

            <div className="space-y-2">
              <label htmlFor="import-csv-input" className="block text-xs font-medium text-slate-700 dark:text-slate-300">
                {language === 'bn' ? 'CSV / Excel ডাটা (UTF-8 বাংলা সমর্থিত)' : 'CSV Data (UTF-8 English + বাংলা)'}
              </label>
              <textarea
                id="import-csv-input"
                rows={4}
                value={importCsv}
                onChange={(e) => setImportCsv(e.target.value)}
                className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-xs font-mono"
              />
            </div>

            <div className="flex flex-wrap items-center gap-3">
              <button
                type="button"
                disabled={!currentUser || !controlPlane?.branches?.[0] || !controlPlane?.wings?.[0]}
                onClick={() => {
                  const branchId = controlPlane?.branches?.[0]?.id;
                  const wingId = controlPlane?.wings?.[0]?.id;
                  if (!branchId || !wingId) return;
                  setImportError(null);
                  void erpApi
                    .dryRunStudentImport(branchId, wingId, importIdemKey, importCsv, apiBase)
                    .then(setImportPreview)
                    .catch((err: Error) => setImportError(err.message));
                }}
                className="rounded-lg border border-blue-700 px-4 py-2 text-sm font-semibold text-blue-700 dark:text-blue-300 dark:border-blue-400 disabled:opacity-50"
              >
                {language === 'bn' ? 'ড্রাই-রান যাচাই' : 'Run Dry-Run Check'}
              </button>

              <button
                type="button"
                disabled={
                  !currentUser ||
                  !controlPlane?.branches?.[0] ||
                  !controlPlane?.wings?.[0] ||
                  !importPreview ||
                  importPreview.validRows === 0
                }
                onClick={() => {
                  const branchId = controlPlane?.branches?.[0]?.id;
                  const wingId = controlPlane?.wings?.[0]?.id;
                  if (!branchId || !wingId) return;
                  setImportError(null);
                  void erpApi
                    .commitStudentImport(branchId, wingId, importIdemKey, importCsv, apiBase)
                    .then(setImportPreview)
                    .catch((err: Error) => setImportError(err.message));
                }}
                className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white disabled:opacity-50"
              >
                {language === 'bn' ? 'চূড়ান্ত ইমপোর্ট সম্পন্ন করুন' : 'Commit Valid Rows'}
              </button>

              <span className="text-xs text-slate-600 dark:text-slate-300">
                {!currentUser
                  ? language === 'bn'
                    ? 'ইমপোর্ট চালু করতে অনুমোদিত স্টাফ হিসেবে লগইন করুন।'
                    : 'Sign in as an authorized administrator to execute dry-run & commit imports.'
                  : !importPreview
                    ? language === 'bn'
                      ? 'চূড়ান্ত ইমপোর্ট বাটন চালু করতে আগে ড্রাই-রান যাচাই করুন।'
                      : 'Complete a Dry-Run preview first to unlock Commit.'
                    : `${importPreview.validRows} valid · ${importPreview.duplicateRows} duplicate · ${importPreview.invalidRows} invalid`}
              </span>
            </div>

            {importError && (
              <div role="alert" className="rounded-lg border border-rose-400 p-3 text-sm text-rose-700 dark:text-rose-300">
                {importError}
              </div>
            )}
          </section>
        )}

        {activeTab === 'attendance' && (
          <section
            data-testid="attendance-panel"
            className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4"
          >
            <div className="flex flex-wrap items-center justify-between gap-3">
              <div>
                <h2 className="text-lg font-semibold">
                  {language === 'bn'
                    ? 'দৈনিক ও বিষয়ভিত্তিক উপস্থিতি ব্যবস্থাপনা'
                    : 'Daily & Subject-Wise Attendance Control'}
                </h2>
                <p className="text-xs text-slate-600 dark:text-slate-300">
                  {language === 'bn'
                    ? 'শিক্ষকের রুটিন যাচাই, অনুপস্থিতির স্বয়ংক্রিয় SMS জব, এবং মূল তথ্য সংরক্ষণসহ সংশোধন অনুমোদন।'
                    : 'Enforces teacher assignment rules, queues durable absence SMS/push jobs, and preserves original marks during Maker-Checker corrections.'}
                </p>
              </div>
              <span className="rounded-full bg-blue-100 dark:bg-blue-950/60 px-3 py-1 text-xs font-semibold text-blue-800 dark:text-blue-200">
                {language === 'bn' ? 'অফলাইন LAN প্রস্তুত' : 'Offline LAN Ready'}
              </span>
            </div>

            <div className="grid grid-cols-1 md:grid-cols-3 gap-4 text-sm">
              <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-1">
                <h3 className="font-semibold">
                  {language === 'bn' ? 'দৈনিক রোল কল (Daily)' : 'Daily Roll Call'}
                </h3>
                <p className="text-xs text-slate-600 dark:text-slate-300">
                  {language === 'bn'
                    ? 'শ্রেণিশিক্ষক বা অ্যাডমিন প্রতিটি সেকশনে দিনে একবার হাজিরা নিতে পারবেন।'
                    : 'Class teachers or admins record one canonical sheet per section per day.'}
                </p>
              </div>

              <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-1">
                <h3 className="font-semibold">
                  {language === 'bn' ? 'বিষয়ভিত্তিক হাজিরা (SubjectWise)' : 'Subject-Wise Periods'}
                </h3>
                <p className="text-xs text-slate-600 dark:text-slate-300">
                  {language === 'bn'
                    ? 'শুধুমাত্র নির্ধারিত বিষয়ের শিক্ষকই নিজ ক্লাসের হাজিরা দাখিল করতে পারবেন।'
                    : 'Only teachers assigned to that specific section and subject can submit marks.'}
                </p>
              </div>

              <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-1">
                <h3 className="font-semibold">
                  {language === 'bn' ? 'সংশোধন ও অডিট (Maker-Checker)' : 'Audited Corrections'}
                </h3>
                <p className="text-xs text-slate-600 dark:text-slate-300">
                  {language === 'bn'
                    ? 'আবেদনকারী নিজে অনুমোদন করতে পারবেন না; মূল হাজিরা সর্বদা অপরিবর্তিত থাকে।'
                    : 'Self-approval is blocked; approved changes preserve original_status and write to the Vault.'}
                </p>
              </div>
            </div>
          </section>
        )}

        {activeTab === 'exams' && (
          <section
            data-testid="exams-panel"
            className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4"
          >
            <div>
              <h2 className="text-lg font-semibold">
                {language === 'bn'
                  ? 'পরীক্ষা রুটিন, গ্রেডিং স্কেল ও ফলাফল প্রকাশনা'
                  : 'Exams, Study-Gap Routine Suggester & Results Pipeline'}
              </h2>
              <p className="text-xs text-slate-600 dark:text-slate-300">
                {language === 'bn'
                  ? 'ছুটি-সচেতন রুটিন, CQ/MCQ/Practical পাশের নিয়ম, পেয়ার্ড পেপার ও ৪র্থ বিষয়ের GPA বোনাস।'
                  : 'School-configured grading scales, holiday-aware study-gap routine auto-suggester, and Verify -> Approve -> Publish.'}
              </p>
            </div>

            <div className="grid grid-cols-1 md:grid-cols-3 gap-4 text-sm">
              <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-1">
                <h3 className="font-semibold">
                  {language === 'bn' ? 'স্মার্ট রুটিন সাজেশন' : 'Holiday-Aware Routine'}
                </h3>
                <p className="text-xs text-slate-600 dark:text-slate-300">
                  {language === 'bn'
                    ? 'সাপ্তাহিক ছুটি ও সরকারি ছুটি বাদ দিয়ে প্রতিটি বিষয়ের স্টাডি-গ্যাপ অনুযায়ী রুটিন তৈরি হয়।'
                    : 'Automatically skips weekly offs & custom holidays while honoring each subject study gap.'}
                </p>
              </div>

              <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-1">
                <h3 className="font-semibold">
                  {language === 'bn' ? 'বোর্ড-মানদণ্ড ফলাফল' : 'NCTB Component & 4th-Subject GPA'}
                </h3>
                <p className="text-xs text-slate-600 dark:text-slate-300">
                  {language === 'bn'
                    ? 'গ্রেডিং স্কেল না থাকলে প্রকাশনা বন্ধ থাকে; পেয়ার্ড পেপার ও ৪র্থ বিষয়ের বোনাস সঠিকভাবে হিসাব হয়।'
                    : 'Blocks publish if no grading scale exists; evaluates CQ/MCQ/Practical, paired papers & 4th-subject bonus.'}
                </p>
              </div>

              <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-1">
                <h3 className="font-semibold">
                  {language === 'bn' ? 'বাংলা QR রিপোর্ট ও প্রবেশপত্র' : 'QR Bangla Report & Admit PDFs'}
                </h3>
                <p className="text-xs text-slate-600 dark:text-slate-300">
                  {language === 'bn'
                    ? 'HMAC স্বাক্ষরিত QR কোডযুক্ত অফলাইন যাচাইযোগ্য বাংলা ট্রান্সক্রিপ্ট ও প্রবেশপত্র।'
                    : 'Generates embedded-font Bangla transcripts and admit cards with HMAC-signed offline verification QRs.'}
                </p>
              </div>
            </div>
          </section>
        )}

        {activeTab === 'timetable' && (
          <section
            data-testid="timetable-panel"
            className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4"
          >
            <div>
              <h2 className="text-lg font-semibold">
                {language === 'bn'
                  ? 'স্মার্ট ক্লাস রুটিন ও বদলি শিক্ষক ব্যবস্থাপনা'
                  : 'Smart Class Timetable & Substitute Assignment'}
              </h2>
              <p className="text-xs text-slate-600 dark:text-slate-300">
                {language === 'bn'
                  ? 'একই সময়ে শিক্ষক, শ্রেণিকক্ষ বা সেকশনের কোনো সংঘর্ষ ছাড়াই স্বয়ংক্রিয় রুটিন ও ছুটি-সচেতন বদলি শিক্ষক।'
                  : 'Generates conflict-free weekly grids enforced by 3 PostgreSQL unique indexes, with holiday-aware substitute checks.'}
              </p>
            </div>

            <div className="grid grid-cols-1 md:grid-cols-3 gap-4 text-sm">
              <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-1">
                <h3 className="font-semibold">
                  {language === 'bn' ? '৩-স্তরের সংঘর্ষ প্রতিরোধ' : 'Zero-Clash DB Guarantees'}
                </h3>
                <p className="text-xs text-slate-600 dark:text-slate-300">
                  {language === 'bn'
                    ? 'একই পিরিয়ডে একজন শিক্ষক বা একটি কক্ষ কখনোই দুটি ক্লাসে বরাদ্দ হবে না।'
                    : 'Partial unique indexes enforce zero section, teacher, and classroom double-booking.'}
                </p>
              </div>

              <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-1">
                <h3 className="font-semibold">
                  {language === 'bn' ? 'বিরতি ও ছুটি বাদে রুটিন' : 'Break & Holiday Awareness'}
                </h3>
                <p className="text-xs text-slate-600 dark:text-slate-300">
                  {language === 'bn'
                    ? 'টিফিন বিরতিতে ক্লাস বসে না এবং ছুটির দিনে বদলি শিক্ষক নিয়োগ ব্লক থাকে।'
                    : 'Break periods are excluded automatically and substitute assignment is blocked on school holidays.'}
                </p>
              </div>

              <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-1">
                <h3 className="font-semibold">
                  {language === 'bn' ? 'ভল্ট অডিটেড সংস্করণ' : 'Audited Revisions'}
                </h3>
                <p className="text-xs text-slate-600 dark:text-slate-300">
                  {language === 'bn'
                    ? 'প্রতিটি রুটিন পরিবর্তন ও বদলি শিক্ষক নিয়োগ সিকিউরিটি ভল্টে সংরক্ষিত থাকে।'
                    : 'Every published timetable revision and substitute assignment is recorded in the Security Vault.'}
                </p>
              </div>
            </div>
          </section>
        )}

        {activeTab === 'accounting' && (
          <section
            data-testid="accounting-panel"
            className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4"
          >
            <div>
              <h2 className="text-lg font-semibold">
                {language === 'bn'
                  ? 'ডাবল-এন্ট্রি ক্যাশ-বেসিস অ্যাকাউন্টিং ও ক্যাশ ক্লোজ'
                  : 'Double-Entry Cash-Basis Ledger & Strict Cash Close'}
              </h2>
              <p className="text-xs text-slate-600 dark:text-slate-300">
                {language === 'bn'
                  ? 'অপরিবর্তনীয় জার্নাল লেজার, ২-অনুমোদনকারী রিভার্সাল আর্কাইভ এবং গতকালের ক্যাশ ক্লোজ ছাড়া নতুন লেনদেন ব্লক।'
                  : 'Immutable PostgreSQL-balanced journals, strict yesterday-closed cash gate, and 2-approver reversal archive.'}
              </p>
            </div>

            <div className="grid grid-cols-1 md:grid-cols-3 gap-4 text-sm">
              <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-1">
                <h3 className="font-semibold">
                  {language === 'bn' ? 'অপরিবর্তনীয় ডাবল-এন্ট্রি' : 'Deferrable Balance & Immutability'}
                </h3>
                <p className="text-xs text-slate-600 dark:text-slate-300">
                  {language === 'bn'
                    ? 'ডেবিট ও ক্রেডিট সমান না হলে ডাটাবেজ ট্রিগার লেনদেন বাতিল করে; কোনো এন্ট্রি মুছা যায় না।'
                    : 'PostgreSQL DEFERRABLE triggers enforce Debit = Credit on commit; posted rows can never be mutated.'}
                </p>
              </div>

              <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-1">
                <h3 className="font-semibold">
                  {language === 'bn' ? 'কঠোর ক্যাশ-ক্লোজ গেট' : 'Strict Yesterday-Closed Gate'}
                </h3>
                <p className="text-xs text-slate-600 dark:text-slate-300">
                  {language === 'bn'
                    ? 'আগের দিনের ক্যাশ হিসাব বন্ধ না হলে নতুন নগদ লেনদেন ব্লক থাকে এবং গরমিল হলে অ্যালার্ট যায়।'
                    : 'Blocks new cash entries until prior days are closed; variances alert Branch Admin immediately & Owner in 6h.'}
                </p>
              </div>

              <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-1">
                <h3 className="font-semibold">
                  {language === 'bn' ? '২-অনুমোদনকারী রিভার্সাল' : '2-Approver Deletion Archive'}
                </h3>
                <p className="text-xs text-slate-600 dark:text-slate-300">
                  {language === 'bn'
                    ? 'পেমেন্ট বাতিলের জন্য দুইজন আলাদা অনুমোদনকারী প্রয়োজন এবং মূল এন্ট্রি আর্কাইভে সংরক্ষিত থাকে।'
                    : 'Reversals require two distinct approvers and write an immutable snapshot to deletion_archive.'}
                </p>
              </div>
            </div>

            {renderApiNotice(accountingError, () => void loadAccountingTab())}

            {trialBalance && (() => {
              const totalDebit = trialBalance.reduce((acc, l) => acc + l.totalDebit, 0);
              const totalCredit = trialBalance.reduce((acc, l) => acc + l.totalCredit, 0);
              const isBalanced = Math.abs(totalDebit - totalCredit) < 0.005;
              return (
                <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-2 text-sm">
                  <div className="flex flex-wrap items-center justify-between gap-2 font-semibold">
                    <span>Live Trial Balance</span>
                    <span className={isBalanced ? 'text-emerald-700 dark:text-emerald-300' : 'text-rose-700 dark:text-rose-300'}>
                      Debit {formatCurrencyBdt(totalDebit, language)} · Credit {formatCurrencyBdt(totalCredit, language)} ({isBalanced ? 'Balanced' : 'Unbalanced'})
                    </span>
                  </div>
                  {trialBalance.length === 0 ? (
                    <p className="text-xs text-slate-600 dark:text-slate-300">No posted journal lines yet.</p>
                  ) : (
                    <div className="grid grid-cols-1 sm:grid-cols-2 gap-2 text-xs">
                      {trialBalance.slice(0, 8).map((l) => (
                        <div key={l.accountCode} className="rounded border border-slate-200 dark:border-slate-800 p-2 flex justify-between">
                          <span>{l.accountCode} · {l.accountNameEn}</span>
                          <span className="font-mono">D {l.totalDebit.toFixed(2)} / C {l.totalCredit.toFixed(2)}</span>
                        </div>
                      ))}
                    </div>
                  )}
                </div>
              );
            })()}
          </section>
        )}

        {activeTab === 'fees' && (
          <section
            data-testid="fees-panel"
            className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4"
          >
            <div>
              <h2 className="text-lg font-semibold">
                {language === 'bn'
                  ? 'ডায়নামিক ফি ফর্ম, পূর্ণ-বর্ষ চেকআউট ও ৪-ডিজিট ক্যাশব্যাক'
                  : 'Dynamic Fee Builder, Whole-Year Checkout & Anti-Fraud Cashback'}
              </h2>
              <p className="text-xs text-slate-600 dark:text-slate-300">
                {language === 'bn'
                  ? '১-বার ভর্তি ফি সুরক্ষা (INV-13), মধ্য-বর্ষ বিলিং এবং ডাবল পেমেন্টের ৩-পথ সমাধান।'
                  : 'Blank-canvas fee forms, one-time Admission Fee guard (INV-13), and 3-way double-payment resolution.'}
              </p>
            </div>

            <div className="grid grid-cols-1 md:grid-cols-3 gap-4 text-sm">
              <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-1">
                <h3 className="font-semibold">
                  {language === 'bn' ? 'ব্ল্যাংক-ক্যানভাস ফর্ম বিল্ডার' : 'XSS-Safe Form Builder'}
                </h3>
                <p className="text-xs text-slate-600 dark:text-slate-300">
                  {language === 'bn'
                    ? 'পূর্ণ বাংলা ও ইংরেজি লেবেল, সীমা যাচাই ও ড্রপডাউন ছাড়া কোনো ফর্ম প্রকাশ হয় না।'
                    : 'Enforces bilingual labels, min/max bounds, dropdown options, and XSS rejection before publishing.'}
                </p>
              </div>

              <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-1">
                <h3 className="font-semibold">
                  {language === 'bn' ? 'একবার ভর্তি ফি সুরক্ষা' : 'One-Time Admission Guard'}
                </h3>
                <p className="text-xs text-slate-600 dark:text-slate-300">
                  {language === 'bn'
                    ? 'একই এনরোলমেন্টে ভর্তি ফি একবারের বেশি পরিশোধ করা যায় না (DB ইউনিক ইনডেক্স)।'
                    : 'PostgreSQL partial unique index (INV-13) blocks duplicate Admission Fee payments under any race.'}
                </p>
              </div>

              <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-1">
                <h3 className="font-semibold">
                  {language === 'bn' ? '৩-পথ ক্যাশব্যাক ও ৪-ডিজিট কোড' : '3-Way Cashback & 4-Digit PIN'}
                </h3>
                <p className="text-xs text-slate-600 dark:text-slate-300">
                  {language === 'bn'
                    ? 'পরবর্তী মাসের ক্রেডিট, অনলাইন রিফান্ড অথবা ক্যাশ কাউন্টারে ৪-ডিজিট কোড যাচাই।'
                    : 'Next-month credit, offline-resilient online refund, or SHA-256 hashed 4-digit counter cashback.'}
                </p>
              </div>
            </div>
          </section>
        )}

        {activeTab === 'hr' && (
          <section
            data-testid="hr-panel"
            className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4"
          >
            <div>
              <h2 className="text-lg font-semibold">
                {language === 'bn'
                  ? 'এইচআর, ছুটি ব্যবস্থাপনা ও পিন-সুরক্ষিত বেতন'
                  : 'HR Contracts, Leave Balances & PIN-Protected Payroll'}
              </h2>
              <p className="text-xs text-slate-600 dark:text-slate-300">
                {language === 'bn'
                  ? 'এনক্রিপ্টেড পেমেন্ট অ্যাকাউন্ট, কাউন্টার পিন কীপ্যাড (৫-বার ভুল পিন লকআউট) এবং ২-অনুমোদনকারী বাল্ক বেতন।'
                  : 'AES-GCM encrypted payout accounts, counter Payout PIN keypad (5-try lockout), bundled incentives, and 2-approver Bulk Pay.'}
              </p>
            </div>

            <div className="grid grid-cols-1 md:grid-cols-3 gap-4 text-sm">
              <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-1">
                <h3 className="font-semibold">
                  {language === 'bn' ? 'চুক্তি ও ছুটি ব্যালেন্স' : 'Contracts & Leave Quotas'}
                </h3>
                <p className="text-xs text-slate-600 dark:text-slate-300">
                  {language === 'bn'
                    ? 'MPO + প্রাতিষ্ঠানিক অংশ, প্রো-রেটা হিসাব ও ফোর-আপডেট লকসহ ছুটি অনুমোদন।'
                    : 'MPO + Institutional split salary, pro-rata calculation, and row-locked leave quota approvals.'}
                </p>
              </div>

              <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-1">
                <h3 className="font-semibold">
                  {language === 'bn' ? 'কাউন্টার পিন ও ইনসেনটিভ' : 'Counter Payout PIN & Incentives'}
                </h3>
                <p className="text-xs text-slate-600 dark:text-slate-300">
                  {language === 'bn'
                    ? 'কর্মকর্তার নিজস্ব পিনে নগদ বেতন ও পেন্ডিং ইনসেনটিভ একসাথে পরিশোধ (INV-09/10)।'
                    : 'Employee types own PBKDF2-hashed PIN on counter keypad; pending incentives bundle once (INV-09/10).'}
                </p>
              </div>

              <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-1">
                <h3 className="font-semibold">
                  {language === 'bn' ? '২-অনুমোদনকারী বাল্ক বেতন' : '2-Approver Digital Bulk Pay'}
                </h3>
                <p className="text-xs text-slate-600 dark:text-slate-300">
                  {language === 'bn'
                    ? 'ডিজিটাল (BEFTN/bKash/Nagad) বাল্ক পেমেন্ট ২য় অনুমোদনকারী ছাড়া হয় না; নগদ বেতন পেন্ডিং থাকে।'
                    : 'Requires a different second approver to disburse SIM_BEFTN/bKash/Nagad while keeping CASH items pending.'}
                </p>
              </div>
            </div>
          </section>
        )}

        {activeTab === 'admin' && (
          <section
            data-testid="admin-panel"
            className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4"
          >
            <div>
              <h2 className="text-lg font-semibold">
                {language === 'bn'
                  ? 'বেসিক অ্যাডমিন কন্ট্রোল প্যানেল (অনুমোদিত মডিউল)'
                  : 'Basic Admin Control Panel (Licensed Modules Only)'}
              </h2>
              <p className="text-xs text-slate-600 dark:text-slate-300">
                {language === 'bn'
                  ? 'সুপার অ্যাডমিন প্রদত্ত স্বাক্ষরিত লাইসেন্সের ভেতরেই কেবল মডিউল সেটিংস, ব্যবহারকারী ও ট্রাবলশুটিং পরিচালনা।'
                  : 'Scoped strictly to ECDSA-signed licensed modules enabled by Super Admin; zero vendor escalation possible.'}
              </p>
            </div>

            <div className="grid grid-cols-1 md:grid-cols-3 gap-4 text-sm">
              <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-1">
                <h3 className="font-semibold">
                  {language === 'bn' ? 'লাইসেন্সকৃত মডিউল সেটিংস' : 'Licensed Module Settings'}
                </h3>
                <p className="text-xs text-slate-600 dark:text-slate-300">
                  {language === 'bn'
                    ? 'শুধুমাত্র অনুমোদিত মডিউলগুলো চালু/সমন্বয় করা যায়; আনলাইসেন্সড মডিউল ৪-০-৩ ব্লক থাকে।'
                    : 'Adjust settings only for signed-license modules; unlicensed APIs fail closed with 403.'}
                </p>
              </div>

              <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-1">
                <h3 className="font-semibold">
                  {language === 'bn' ? 'নিরাপদ ইউজার ও রোল সীমা' : 'Zero Privilege Escalation'}
                </h3>
                <p className="text-xs text-slate-600 dark:text-slate-300">
                  {language === 'bn'
                    ? 'বেসিক অ্যাডমিন কখনোই SUPER_ADMIN রোল বা superadmin.* অনুমতি দিতে পারেন না (DB ট্রিগার)।'
                    : 'PostgreSQL trigger + service guard block any attempt to grant SUPER_ADMIN or superadmin.* permissions.'}
                </p>
              </div>

              <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-1">
                <h3 className="font-semibold">
                  {language === 'bn' ? 'শাখা ট্রাবলশুটিং ও জব রিট্রাই' : 'Branch Diagnostics & Job Retry'}
                </h3>
                <p className="text-xs text-slate-600 dark:text-slate-300">
                  {language === 'bn'
                    ? 'নিজ শাখার ব্যর্থ ব্যাকগ্রাউন্ড জব ও সিঙ্ক স্ট্যাটাস নিরাপদে রিট্রাই করুন।'
                    : 'Inspect and retry pending or failed background jobs strictly within your branch scope.'}
                </p>
              </div>
            </div>

            {renderApiNotice(adminError, () => void loadAdminTab())}

            {adminWorkspace && (
              <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-2 text-xs">
                <div className="font-semibold text-sm">
                  Active License Modules: {adminWorkspace.license.enabledModules.length > 0 ? adminWorkspace.license.enabledModules.join(', ') : 'All Core Modules (Unrestricted)'}
                </div>
                <div>
                  Background Jobs in Scope: <strong>{adminJobs.length}</strong>
                </div>
                {adminJobs.slice(0, 5).map((j) => (
                  <div key={j.jobId} className="flex items-center justify-between rounded border border-slate-200 dark:border-slate-800 p-2">
                    <span className="font-mono">{j.jobType} · {j.status}</span>
                    {j.status === 'Failed' && (
                      <button
                        type="button"
                        onClick={() => void erpApi.retryBasicAdminJob(j.jobId, apiBase).then(loadAdminTab)}
                        className="rounded bg-blue-700 px-2 py-1 text-white font-semibold"
                      >
                        Retry
                      </button>
                    )}
                  </div>
                ))}
              </div>
            )}
          </section>
        )}

        {activeTab === 'transport' && (
          <section
            data-testid="transport-panel"
            className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4"
          >
            <div>
              <h2 className="text-lg font-semibold">
                {language === 'bn'
                  ? 'পরিবহন ব্যবস্থাপনা, রুট, মাসিক বিলিং ও জ্বালানি খরচ'
                  : 'Transport Fleet, Routes, Monthly Invoicing & Vehicle Expenses'}
              </h2>
              <p className="text-xs text-slate-600 dark:text-slate-300">
                {language === 'bn'
                  ? 'আসন-ক্ষমতা সুরক্ষা (DB ট্রিগার), স্টপ-ভিত্তিক ভাড়া এবং জ্বালানি/মেরামত ভাউচার।'
                  : 'Seat-capacity DB trigger, stop-level fare overrides, idempotent monthly billing, and linked expense vouchers.'}
              </p>
            </div>

            <div className="grid grid-cols-1 md:grid-cols-3 gap-4 text-sm">
              <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-1">
                <h3 className="font-semibold">
                  {language === 'bn' ? 'গাড়ি, চালক ও আসন সুরক্ষা' : 'Fleet & Seat Capacity Guard'}
                </h3>
                <p className="text-xs text-slate-600 dark:text-slate-300">
                  {language === 'bn'
                    ? 'একটি গাড়ির আসন পূর্ণ হলে অতিরিক্ত শিক্ষার্থী নিবন্ধন স্বয়ংক্রিয়ভাবে ব্লক হয়।'
                    : 'Advisory lock + PostgreSQL trigger guarantee vehicle seat capacity is never exceeded.'}
                </p>
              </div>

              <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-1">
                <h3 className="font-semibold">
                  {language === 'bn' ? 'আইডেমপোটেন্ট মাসিক পরিবহন বিল' : 'Idempotent Monthly Billing'}
                </h3>
                <p className="text-xs text-slate-600 dark:text-slate-300">
                  {language === 'bn'
                    ? 'একই মাসে একাধিকবার চালালেও শিক্ষার্থীর পরিবহন ফি ডাবল বিল হয় না।'
                    : 'Partial unique index ensures re-running monthly transport invoicing never double-bills.'}
                </p>
              </div>

              <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-1">
                <h3 className="font-semibold">
                  {language === 'bn' ? 'জ্বালানি ও মেরামত ভাউচার' : 'Fuel & Maintenance Vouchers'}
                </h3>
                <p className="text-xs text-slate-600 dark:text-slate-300">
                  {language === 'bn'
                    ? 'প্রতিটি ওডোমিটারসহ খরচ সরাসরি অ্যাকাউন্টিং খরচ ভাউচারে যুক্ত হয়।'
                    : 'Every odometer-tracked fuel or repair entry creates a linked finance expense voucher.'}
                </p>
              </div>
            </div>
          </section>
        )}

        {activeTab === 'sync' && (
          <section
            data-testid="sync-panel"
            className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4"
          >
            <div>
              <h2 className="text-lg font-semibold">
                {language === 'bn'
                  ? 'মাল্টি-নোড সিঙ্ক, পাত্রোনি ফেইলওভার ও ৭-দিনের অফলাইন লক'
                  : 'Multi-Node Sync, Patroni Failover & 7-Day Offline Lock'}
              </h2>
              <p className="text-xs text-slate-600 dark:text-slate-300">
                {language === 'bn'
                  ? 'এনক্রিপ্টেড শাখা-কেন্দ্রীয় সিঙ্ক, কনফ্লিক্ট কিউ, ৫ম দিনের সতর্কতা ও ৭ম দিনে MONEY_LOCK।'
                  : 'AES-GCM + HMAC signed sync, One-Owner conflict queue, Day-5 warning, Day-7 MONEY_LOCK, and Patroni HA drill.'}
              </p>
            </div>

            <div className="grid grid-cols-1 md:grid-cols-3 gap-4 text-sm">
              <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-1">
                <h3 className="font-semibold">
                  {language === 'bn' ? 'এনক্রিপ্টেড সিঙ্ক ও কী বাতিল' : 'Signed Sync & Key Revocation'}
                </h3>
                <p className="text-xs text-slate-600 dark:text-slate-300">
                  {language === 'bn'
                    ? 'চুরি হওয়া শাখা সার্ভারের নোড কী তাৎক্ষণিক বাতিল ও >৫ মিনিট ঘড়ি বিচ্যুতি অ্যালার্ট।'
                    : 'Instant stolen node key revocation, AES-GCM packet decryption, and >5 min clock drift alerts.'}
                </p>
              </div>

              <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-1">
                <h3 className="font-semibold">
                  {language === 'bn' ? '৭-দিনের অফলাইন MONEY_LOCK' : '7-Day Offline MONEY_LOCK'}
                </h3>
                <p className="text-xs text-slate-600 dark:text-slate-300">
                  {language === 'bn'
                    ? 'সিঙ্ক ছাড়া ৭ দিন পার হলে আর্থিক লেনদেন বন্ধ হয়; উপস্থিতি ও দেখা সচল থাকে।'
                    : 'Blocks financial/role writes after 7 days offline while keeping attendance & read views active.'}
                </p>
              </div>

              <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-1">
                <h3 className="font-semibold">
                  {language === 'bn' ? 'পাত্রোনি ফেইলওভার ও কনফ্লিক্ট কিউ' : 'Conflict Queue & HA Failover'}
                </h3>
                <p className="text-xs text-slate-600 dark:text-slate-300">
                  {language === 'bn'
                    ? 'এক-মালিক কনফ্লিক্ট পর্যালোচনা, ক্রস-ব্রাঞ্চ ট্রান্সফার সম্পন্ন ও সিরিয়াল জাম্প যাচাই।'
                    : 'One-Owner conflict resolution, cross-branch transfer completion, and Patroni + Witness drill.'}
                </p>
              </div>
            </div>

            {renderApiNotice(syncError, () => void loadSyncTab())}

            {!syncError && currentUser && (
              <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-2 text-xs">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <span className="font-semibold text-sm">
                    Open Sync Conflicts: {syncConflicts.length}
                  </span>
                  {offlineStatus && (
                    <span className="font-mono">
                      Branch {offlineStatus.branchCode}: {offlineStatus.remainingDays}d remaining · MONEY_LOCK {String(offlineStatus.isMoneyLocked)}
                    </span>
                  )}
                </div>
              </div>
            )}
          </section>
        )}

        {activeTab === 'comms' && (
          <section
            data-testid="comms-panel"
            className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4"
          >
            <div>
              <h2 className="text-lg font-semibold">
                {language === 'bn'
                  ? 'টার্গেটেড নোটিশ বোর্ড, পোর্টাল, জিরো-লিক চ্যাটবট ও মোবাইল অ্যাপ'
                  : 'Targeted Notice Board, Role Portals, Zero-Leak v1 Chatbot & Mobile App'}
              </h2>
              <p className="text-xs text-slate-600 dark:text-slate-300">
                {language === 'bn'
                  ? 'রোল-ভিত্তিক নোটিশ (D-036), ঘণ্টাপ্রতি রেট সীমা, ১২০-দিন চ্যাট রিটেনশন ও এনক্রিপ্টেড মোবাইল অফলাইন ক্যাশ।'
                  : 'Audience-filtered notices (D-036), hourly rate ceilings, 120-day chat retention, and encrypted mobile cache.'}
              </p>
            </div>

            <div className="grid grid-cols-1 md:grid-cols-3 gap-4 text-sm">
              <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-1">
                <h3 className="font-semibold">
                  {language === 'bn' ? 'রোল-ভিত্তিক নোটিশ ও রেট সীমা' : 'Targeted Notices & Rate Ceilings'}
                </h3>
                <p className="text-xs text-slate-600 dark:text-slate-300">
                  {language === 'bn'
                    ? 'শিক্ষার্থী, অভিভাবক ও শিক্ষকদের জন্য আলাদা নোটিশ ফিল্টার ও SMS/Push রেট সীমা।'
                    : 'Backend-enforced role/branch audience filtering and simulated SMS/Push/Email rate ceilings.'}
                </p>
              </div>

              <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-1">
                <h3 className="font-semibold">
                  {language === 'bn' ? 'জিরো-লিক v1 চ্যাটবট (১২০ দিন)' : 'Zero-Leak v1 Chatbot (120d)'}
                </h3>
                <p className="text-xs text-slate-600 dark:text-slate-300">
                  {language === 'bn'
                    ? 'প্রম্পট-ইনজেকশন সুরক্ষা, নিজস্ব অ্যাকাউন্ট স্কোপ ও ১২০ দিনের নিষ্ক্রিয় চ্যাট অটো-মুছে ফেলা।'
                    : 'Deterministic caller-scoped assistant blocking prompt injection, with 120-day inactive thread purge.'}
                </p>
              </div>

              <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-1">
                <h3 className="font-semibold">
                  {language === 'bn' ? 'রোল পোর্টাল ও মোবাইল অফলাইন ক্যাশ' : 'Role Portals & Mobile Cache'}
                </h3>
                <p className="text-xs text-slate-600 dark:text-slate-300">
                  {language === 'bn'
                    ? 'অভিভাবক, শিক্ষার্থী, শিক্ষক ও স্টাফ পোর্টাল এবং HTTPS + AES-GCM অফলাইন স্ন্যাপশট।'
                    : 'Parent/Student/Teacher/Staff portals plus Android/iOS HTTPS client with AES-GCM read-only cache.'}
                </p>
              </div>
            </div>

            {renderApiNotice(commsError, () => void loadCommsTab())}

            {portalMe && (
              <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-3 text-xs">
                <div className="font-semibold text-sm">
                  Portal: {portalMe.username} ({portalMe.primaryRole}) · Visible Notices: {notices.length}
                </div>
                <form
                  onSubmit={(e) => {
                    e.preventDefault();
                    if (!chatPrompt.trim()) return;
                    void erpApi
                      .askChatbot(chatPrompt, language, chatResponse?.threadId, apiBase)
                      .then(setChatResponse)
                      .catch((err) => setCommsError(toApiError(err)));
                  }}
                  className="flex flex-wrap gap-2"
                >
                  <input
                    data-testid="chatbot-input"
                    value={chatPrompt}
                    onChange={(e) => setChatPrompt(e.target.value)}
                    placeholder="Ask Zero-Leak Assistant (e.g. notices, attendance, fees)..."
                    className="flex-1 min-w-[220px] rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm"
                  />
                  <button
                    type="submit"
                    data-testid="chatbot-send"
                    className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white"
                  >
                    Ask
                  </button>
                </form>
                {chatResponse && (
                  <div data-testid="chatbot-reply" className="rounded border border-slate-200 dark:border-slate-800 p-3">
                    {chatResponse.answer}
                  </div>
                )}
              </div>
            )}
          </section>
        )}

        {activeTab === 'reports' && (
          <section
            data-testid="reports-panel"
            className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-5"
          >
            <div>
              <h2 className="text-lg font-semibold">
                {language === 'bn'
                  ? 'ইন্টারেক্টিভ ভিজ্যুয়াল ড্যাশবোর্ড ও সমন্বয় প্রতিবেদন'
                  : 'Interactive Visual Dashboards & Reconciliation Reports'}
              </h2>
              <p className="text-xs text-slate-600 dark:text-slate-300">
                {language === 'bn'
                  ? 'আসন ব্যবহার, উপস্থিতি, ফি আদায় বনাম বকেয়া, আয় বনাম ব্যয়, ফলাফল বিন্যাস, সিঙ্ক বিলম্ব এবং CSV/PDF এক্সপোর্ট।'
                  : 'Occupancy, attendance rate, collection vs dues, income vs expense, grade distribution, sync lag, and CSV/PDF exports.'}
              </p>
            </div>

            {renderApiNotice(reportsError, () => void loadReportsTab())}

            <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-4 text-sm">
              {[
                {
                  title: language === 'bn' ? 'আসন ব্যবহার (Occupancy)' : 'Seat Occupancy',
                  value: `${(dashboardData?.occupancy.occupancyPercent ?? 0).toFixed(1)}%`,
                  barClass: 'bg-blue-700 dark:bg-blue-400',
                  width: `${Math.min(100, dashboardData?.occupancy.occupancyPercent ?? 0)}%`,
                },
                {
                  title: language === 'bn' ? 'উপস্থিতির হার (Attendance)' : 'Attendance Rate',
                  value: `${(dashboardData?.attendance.attendanceRatePercent ?? 0).toFixed(1)}%`,
                  barClass: 'bg-emerald-700 dark:bg-emerald-400',
                  width: `${Math.min(100, dashboardData?.attendance.attendanceRatePercent ?? 0)}%`,
                },
                {
                  title: language === 'bn' ? 'ফি আদায় বনাম বকেয়া' : 'Collection vs Dues',
                  value: `${(dashboardData?.collection.collectionRatePercent ?? 0).toFixed(1)}%`,
                  barClass: 'bg-indigo-700 dark:bg-indigo-400',
                  width: `${Math.min(100, dashboardData?.collection.collectionRatePercent ?? 0)}%`,
                },
                {
                  title: language === 'bn' ? 'আয় বনাম ব্যয় (Surplus)' : 'Net Surplus (BDT)',
                  value: formatCurrencyBdt(dashboardData?.incomeExpense.netSurplus ?? 0, language),
                  barClass: 'bg-teal-700 dark:bg-teal-400',
                  width: dashboardData && dashboardData.incomeExpense.totalIncome > 0 ? '100%' : '0%',
                },
                {
                  title: language === 'bn' ? 'গ্রেড বিন্যাস (Published)' : 'Published Grade Groups',
                  value: String(dashboardData?.gradeDistribution.length ?? 0),
                  barClass: 'bg-amber-700 dark:bg-amber-400',
                  width: dashboardData && dashboardData.gradeDistribution.length > 0 ? '100%' : '0%',
                },
                {
                  title: language === 'bn' ? 'শাখা সিঙ্ক (Active Branches)' : 'Monitored Branches',
                  value: String(dashboardData?.branchSyncStatus.length ?? 0),
                  barClass: 'bg-cyan-700 dark:bg-cyan-400',
                  width: dashboardData && dashboardData.branchSyncStatus.length > 0 ? '100%' : '0%',
                },
              ].map((chart) => (
                <div
                  key={chart.title}
                  className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-2"
                >
                  <div className="flex items-center justify-between font-semibold">
                    <span>{chart.title}</span>
                    <span>{chart.value}</span>
                  </div>
                  <div
                    role="progressbar"
                    aria-label={chart.title}
                    aria-valuemin={0}
                    aria-valuemax={100}
                    aria-valuenow={Number.isFinite(Number.parseFloat(chart.width)) ? Number.parseFloat(chart.width) : 0}
                    className="h-2.5 w-full rounded-full bg-slate-200 dark:bg-slate-800 overflow-hidden"
                  >
                    <div className={`h-full rounded-full ${chart.barClass}`} style={{ width: chart.width }} />
                  </div>
                </div>
              ))}
            </div>

            <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 text-xs text-slate-700 dark:text-slate-200 flex flex-wrap items-center justify-between gap-3">
              <div className="space-y-1">
                <p className="font-semibold text-sm">
                  {language === 'bn'
                    ? 'সমন্বিত খতিয়ান ও নিরাপদ এক্সপোর্ট (CSV Injection Safe)'
                    : 'Consolidated Ledger & Formula-Safe Exports (CSV / Bilingual PDF)'}
                </p>
                <p>
                  {ledgerReport
                    ? `Debit ${formatCurrencyBdt(ledgerReport.totalDebit, language)} · Credit ${formatCurrencyBdt(ledgerReport.totalCredit, language)} (${ledgerReport.isBalanced ? 'Balanced' : 'Unbalanced'})`
                    : 'GET /api/v1/reports/dashboard, /ledger, /ledger.csv (OWASP formula-sanitized), and /executive.pdf (Bangla + English).'}
                </p>
              </div>
              {currentUser && (
                <div className="flex flex-wrap gap-2">
                  <a
                    href={`${normalizeApiBaseUrl(apiBase)}/api/v1/reports/ledger.csv`}
                    className="rounded-md border border-slate-300 dark:border-slate-700 px-3 py-1.5 font-semibold"
                  >
                    Download Ledger CSV
                  </a>
                  <a
                    href={`${normalizeApiBaseUrl(apiBase)}/api/v1/reports/executive.pdf`}
                    className="rounded-md bg-blue-700 px-3 py-1.5 font-semibold text-white"
                  >
                    Download Executive PDF
                  </a>
                </div>
              )}
            </div>
          </section>
        )}

        {activeTab === 'ops' && (
          <section
            data-testid="ops-panel"
            className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-5"
          >
            <div className="flex flex-wrap items-center justify-between gap-3">
              <div>
                <h2 className="text-lg font-semibold">
                  {language === 'bn'
                    ? 'ব্যাকআপ, ডিজাস্টার রিকভারি, রিটেনশন ও অপস'
                    : 'Backup, Disaster Recovery, Retention & Ops'}
                </h2>
                <p className="text-xs text-slate-600 dark:text-slate-300">
                  {language === 'bn'
                    ? 'AES-256-GCM এনক্রিপ্টেড ব্যাকআপ, রিস্টোর ড্রিল (+১০০০ সিরিয়াল জাম্প), ১২০-দিন চ্যাট রিটেনশন ও সেন্ট্রাল-ফার্স্ট আপগ্রেড।'
                    : 'AES-256-GCM encrypted backups, NumberCounter +1000 restore drill verification, 120-day chat purge, and central-first upgrades.'}
                </p>
              </div>
              <button
                type="button"
                onClick={() => void loadOpsTab()}
                className="inline-flex items-center gap-1.5 rounded-lg border border-slate-300 dark:border-slate-700 px-3 py-1.5 text-sm font-medium"
              >
                <RefreshCw className="h-4 w-4" aria-hidden="true" />
                <span>{language === 'bn' ? 'রিফ্রেশ' : 'Refresh'}</span>
              </button>
            </div>

            {renderApiNotice(opsError, () => void loadOpsTab())}

            {opsHealth && (
              <div className="grid grid-cols-2 md:grid-cols-4 gap-3 text-xs">
                <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-3">
                  <div className="text-slate-600 dark:text-slate-300">Database Status</div>
                  <div className="font-semibold text-sm">{opsHealth.databaseStatus}</div>
                </div>
                <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-3">
                  <div className="text-slate-600 dark:text-slate-300">Encrypted Backups</div>
                  <div className="font-semibold text-sm" data-testid="ops-backup-count">{opsHealth.backupCount}</div>
                </div>
                <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-3">
                  <div className="text-slate-600 dark:text-slate-300">Failed / DeadLetter Jobs</div>
                  <div className="font-semibold text-sm">{opsHealth.failedJobs} / {opsHealth.deadLetterJobs}</div>
                </div>
                <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-3">
                  <div className="text-slate-600 dark:text-slate-300">120d Purge Eligible Chats</div>
                  <div className="font-semibold text-sm">{opsHealth.staleChatThreadsEligibleForPurge}</div>
                </div>
              </div>
            )}

            {currentUser && (
              <div className="flex flex-wrap gap-2 text-sm">
                <button
                  type="button"
                  data-testid="ops-create-backup"
                  onClick={() =>
                    void erpApi
                      .createBackup({ backupScope: 'CentralFull', syncToCloud: true }, apiBase)
                      .then(() => loadOpsTab())
                      .catch((err) => setOpsError(toApiError(err)))
                  }
                  className="rounded-lg bg-blue-700 px-3 py-2 font-semibold text-white"
                >
                  Create Encrypted Cloud Backup
                </button>

                <button
                  type="button"
                  data-testid="ops-restore-drill"
                  disabled={opsBackups.length === 0}
                  onClick={() => {
                    const snap = opsBackups[0];
                    const branchCode = controlPlane?.branches?.[0]?.branchCode ?? 'DHKA';
                    if (!snap) return;
                    void erpApi
                      .runRestoreDrill({ backupSnapshotId: snap.id, targetBranchCode: branchCode, counterJumpDelta: 1000 }, apiBase)
                      .then((drill) => {
                        setLastRestoreDrill(drill);
                        return loadOpsTab();
                      })
                      .catch((err) => setOpsError(toApiError(err)));
                  }}
                  className="rounded-lg bg-emerald-700 px-3 py-2 font-semibold text-white disabled:opacity-50"
                >
                  Run Restore +1000 Drill
                </button>

                <button
                  type="button"
                  data-testid="ops-chat-purge"
                  onClick={() =>
                    void erpApi
                      .runChatRetentionPurge(apiBase)
                      .then((run) => {
                        setLastRetentionRun(run);
                        return loadOpsTab();
                      })
                      .catch((err) => setOpsError(toApiError(err)))
                  }
                  className="rounded-lg border border-slate-300 dark:border-slate-700 px-3 py-2 font-semibold"
                >
                  Run 120d Chat Purge
                </button>

                <button
                  type="button"
                  data-testid="ops-upgrade-drill"
                  onClick={() =>
                    void erpApi
                      .runUpgradeDrill({ nodeRole: 'Central', centralVersion: '1.16.0', targetVersion: '1.16.0' }, apiBase)
                      .then(setLastUpgradeDrill)
                      .catch((err) => setOpsError(toApiError(err)))
                  }
                  className="rounded-lg border border-slate-300 dark:border-slate-700 px-3 py-2 font-semibold"
                >
                  Run Central-First Upgrade Drill
                </button>
              </div>
            )}

            {lastRestoreDrill && (
              <div data-testid="ops-restore-result" className="rounded-lg border border-emerald-400 p-3 text-xs">
                Restore Drill <strong>{lastRestoreDrill.status}</strong> · {lastRestoreDrill.targetBranchCode} Serial jumped from {lastRestoreDrill.serialBefore} to {lastRestoreDrill.serialAfterJump} (+{lastRestoreDrill.counterJumpDelta})
              </div>
            )}

            {lastRetentionRun && (
              <div data-testid="ops-retention-result" className="rounded-lg border border-slate-300 dark:border-slate-700 p-3 text-xs">
                120-Day Chat Retention Purge: <strong>{lastRetentionRun.purgedThreadCount}</strong> inactive threads purged.
              </div>
            )}

            {lastUpgradeDrill && (
              <div data-testid="ops-upgrade-result" className="rounded-lg border border-slate-300 dark:border-slate-700 p-3 text-xs">
                Upgrade Drill: <strong>{lastUpgradeDrill.status}</strong> ({lastUpgradeDrill.schemaMigrationsApplied} migrations verified) — {lastUpgradeDrill.reason}
              </div>
            )}
          </section>
        )}

        {activeTab === 'vault' && (
          <section className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4">
            <div className="flex flex-wrap items-center justify-between gap-3">
              <h2 className="text-lg font-semibold">Hash-Chained Security Vault</h2>
              <button
                type="button"
                onClick={() =>
                  void erpApi.verifyVaultIntegrity(apiBase).then(setIntegrityReport)
                }
                className="rounded-lg bg-emerald-700 px-3 py-2 text-sm font-semibold text-white"
              >
                Run Integrity Check
              </button>
            </div>

            {integrityReport && (
              <div className="rounded-lg border border-emerald-400 p-3 text-sm">
                Chain Intact: <strong>{String(integrityReport.isIntact)}</strong> · Verified Rows:{' '}
                {integrityReport.verifiedRowCount}
              </div>
            )}

            <form
              onSubmit={(e) => {
                e.preventDefault();
                void erpApi
                  .unlockVault(vaultPassphrase, vaultTotp, vaultReason, apiBase)
                  .then(() => erpApi.getVaultLogs(apiBase).then(setVaultLogs));
              }}
              className="grid grid-cols-1 sm:grid-cols-4 gap-2"
            >
              <input
                type="password"
                placeholder="Vault Passphrase"
                value={vaultPassphrase}
                onChange={(e) => setVaultPassphrase(e.target.value)}
                required
                className="rounded-lg border border-slate-300 dark:border-slate-700 px-3 py-2 text-sm"
              />
              <input
                placeholder="2FA Code"
                value={vaultTotp}
                onChange={(e) => setVaultTotp(e.target.value)}
                required
                className="rounded-lg border border-slate-300 dark:border-slate-700 px-3 py-2 text-sm font-mono"
              />
              <input
                placeholder="Inspection Reason"
                value={vaultReason}
                onChange={(e) => setVaultReason(e.target.value)}
                required
                className="rounded-lg border border-slate-300 dark:border-slate-700 px-3 py-2 text-sm"
              />
              <button
                type="submit"
                className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white"
              >
                Unlock 10m
              </button>
            </form>

            <div className="space-y-2">
              {vaultLogs.map((log) => (
                <div key={log.id} className="rounded-lg border border-slate-200 dark:border-slate-800 p-3 text-xs">
                  <div className="font-semibold">
                    #{log.sequenceNo} · {log.actionCode} ({log.entityType})
                  </div>
                  <div className="font-mono mt-1 text-slate-600 dark:text-slate-300">
                    {log.sensitivePayloadOrMask}
                  </div>
                </div>
              ))}
            </div>
          </section>
        )}
      </main>
    </div>
  );
}
