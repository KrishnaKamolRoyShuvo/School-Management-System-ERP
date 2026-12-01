export type Language = 'en' | 'bn';
export type ThemeMode = 'light' | 'dark';

export interface DatabaseProbeDto {
  isReachable: boolean;
  latencyMs: number;
  verifiedSchemas: string[];
  errorCode?: string | null;
}

export interface OfflineWindowDto {
  isOfflineApplicable: boolean;
  isWarningActive: boolean;
  isMoneyLocked: boolean;
  remainingDays: number;
  remainingHours: number;
  remainingMinutes: number;
}

export interface ReadinessResponse {
  status: 'Ready' | 'Degraded';
  topologyMode: 'Standalone' | 'CloudOnly' | 'LocalOnly' | 'Hybrid';
  branchCode: string;
  businessDateDhaka: string;
  simulationConsoleEnabled: boolean;
  database: DatabaseProbeDto;
  offlineWindow: OfflineWindowDto;
  timestampUtc: string;
}

export interface ApiErrorResponse {
  type: string;
  title: string;
  status: number;
  code: string;
  detail: string;
  errors: Record<string, string[]>;
  traceId: string;
}

export interface BootstrapStatusResponse {
  isBootstrapped: boolean;
  institutionNameEn?: string | null;
  institutionNameBn?: string | null;
  topologyMode?: string | null;
}

export interface UserProfileDto {
  userId: string;
  institutionId: string;
  username: string;
  fullNameEn: string;
  fullNameBn: string;
  roles: string[];
  permissions: string[];
  allowedBranchIds: string[];
  hasCompletedOnboardingTour: boolean;
}

export interface LoginResponse {
  requiresTwoFactor: boolean;
  pendingSessionId?: string | null;
  twoFactorChannel?: string | null;
  user?: UserProfileDto | null;
  accessToken?: string | null;
  refreshToken?: string | null;
}

export interface BranchDirectoryItemDto {
  id: string;
  branchCode: string;
  nameEn: string;
  nameBn: string;
  isActive: boolean;
  lastSuccessfulSyncAt?: string | null;
}

export interface FeatureFlagDto {
  featureCode: string;
  moduleCode: string;
  isEnabled: boolean;
  parametersJson: string;
}

export interface ApprovalRuleDto {
  actionCode: string;
  approvalMode: string;
  thresholdAmountBdt?: number | null;
  allowedApproverRoles: string[];
}

export interface IntegrationConfigDto {
  providerCategory: string;
  providerName: string;
  isSimulated: boolean;
  isActive: boolean;
  hasEncryptedCredentials: boolean;
  nonSecretConfigJson: string;
}

export interface SuperAdminControlPlaneDto {
  topologyMode: string;
  isLiveProduction: boolean;
  quietHoursRule: string;
  wings: Array<{ id: string; code: string; nameEn: string; nameBn: string; rollAssignmentMode: string; isActive: boolean }>;
  branches: BranchDirectoryItemDto[];
  features: FeatureFlagDto[];
  approvalRules: ApprovalRuleDto[];
  integrations: IntegrationConfigDto[];
}

export interface VaultAuditEntryDto {
  sequenceNo: number;
  id: string;
  actionCode: string;
  entityType: string;
  entityId: string;
  occurredAt: string;
  isDecrypted: boolean;
  sensitivePayloadOrMask: string;
}

export interface VaultIntegrityResultDto {
  isIntact: boolean;
  verifiedRowCount: number;
  firstBrokenSequenceNo?: number | null;
  failureReason?: string | null;
}

export interface HelpSearchItemDto {
  slug: string;
  moduleCode: string;
  titleEn: string;
  titleBn: string;
  summaryEn: string;
  summaryBn: string;
  matchTier: 'Exact' | 'Close' | 'Related';
}

export interface StudentProfileDto {
  studentId: string;
  personId: string;
  branchId: string;
  wingId: string;
  studentCode: string;
  nameEn: string;
  nameBn: string;
  dateOfBirth: string;
  gender: string;
  bloodGroup: string;
  religion: string;
  phoneE164: string;
  status: string;
}

export interface HelpSearchResponse {
  exactMatches: HelpSearchItemDto[];
  closeMatches: HelpSearchItemDto[];
  relatedTopics: HelpSearchItemDto[];
}

const BANGLA_DIGITS = ['০', '১', '২', '৩', '৪', '৫', '৬', '৭', '৮', '৯'] as const;

export function toBanglaDigits(input: string | number): string {
  return String(input).replace(/[0-9]/g, (digit) => BANGLA_DIGITS[Number(digit)]);
}

export function localizeDigits(input: string | number, language: Language): string {
  return language === 'bn' ? toBanglaDigits(input) : String(input);
}

export function formatCurrencyBdt(amount: number, language: Language): string {
  const formatted = amount.toLocaleString('en-IN', {
    minimumFractionDigits: 2,
    maximumFractionDigits: 2,
  });
  return `৳ ${localizeDigits(formatted, language)}`;
}

/**
 * Document numbers always use Latin characters (D-004 / D-013), even when Bangla UI is active.
 */
export function formatDocumentNumber(branchCode: string, serial: number): string {
  const cleanCode = branchCode.trim().toUpperCase();
  return `${cleanCode}-${String(serial).padStart(6, '0')}`;
}

export const translations = {
  en: {
    appName: 'School Management ERP',
    subtitle: 'Multi-Branch Academic, Financial & Operations Platform',
    themeDay: 'Day Mode',
    themeNight: 'Night Mode',
    langSwitchLabel: 'বাংলা',
    systemStatusTitle: 'Platform Readiness & Node Diagnostics',
    statusReady: 'System Ready',
    statusChecking: 'Checking server readiness…',
    statusUnreachableTitle: 'Unable to Reach the School Server Right Now',
    statusUnreachableBody:
      'The server may be restarting or your network connection is temporarily interrupted. Your saved records remain safe.',
    retryButton: 'Retry Connection',
    topologyLabel: 'Server Mode',
    branchDirectoryLabel: 'Active Branch Code',
    businessDateLabel: 'Business Date (Asia/Dhaka)',
    dbSchemasLabel: 'Verified PostgreSQL Schemas',
    dbLatencyLabel: 'Database Latency',
    simulationBadge: 'SIMULATED SANDBOX ENABLED',
    sampleDocLabel: 'Sample Receipt Format',
    sampleFeeLabel: 'Sample Fee Display',
    navDiagnostics: 'Diagnostics',
    navControlPlane: 'Super Admin',
    navBranches: 'Branches',
    navVault: 'Security Vault',
    navHelp: 'User Guide',
    navAdmissions: 'Admissions',
    navLifecycle: 'Lifecycle & Import',
    navAttendance: 'Attendance',
    navExams: 'Exams & Results',
    navTimetable: 'Timetable',
    navAccounting: 'Accounting',
    navFees: 'Fees & Billing',
    navHr: 'HR & Payroll',
    navTransport: 'Transport',
    navSync: 'Sync & Failover',
    navComms: 'Notices & Portal',
    navReports: 'Reports & Charts',
    navAdmin: 'Admin Settings',
    navPeople: 'Students & People',
    signInTitle: 'Sign In to Your Institution',
    signOut: 'Sign Out',
    helpSearchPlaceholder: 'Search guides (e.g. fee, beton, cashback, 2FA)...',
  },
  bn: {
    appName: 'স্কুল ম্যানেজমেন্ট ইআরপি',
    subtitle: 'মাল্টি-ব্রাঞ্চ একাডেমিক, হিসাব ও পরিচালনা প্ল্যাটফর্ম',
    themeDay: 'ডে মোড',
    themeNight: 'নাইট মোড',
    langSwitchLabel: 'English',
    systemStatusTitle: 'সিস্টেম প্রস্তুতি ও সার্ভার স্ট্যাটাস',
    statusReady: 'সিস্টেম সচল',
    statusChecking: 'সার্ভারের সংযোগ যাচাই করা হচ্ছে…',
    statusUnreachableTitle: 'এই মুহূর্তে স্কুল সার্ভারে সংযোগ পাওয়া যাচ্ছে না',
    statusUnreachableBody:
      'সার্ভারটি পুনরায় চালু হচ্ছে অথবা আপনার ইন্টারনেট সংযোগ সাময়িকভাবে বিচ্ছিন্ন রয়েছে। আপনার সংরক্ষিত সকল তথ্য নিরাপদ আছে।',
    retryButton: 'পুনরায় চেষ্টা করুন',
    topologyLabel: 'সার্ভার মোড',
    branchDirectoryLabel: 'সক্রিয় শাখা কোড',
    businessDateLabel: 'কার্যদিবসের তারিখ (ঢাকা সময়)',
    dbSchemasLabel: 'যাচাইকৃত ডাটাবেজ স্কিমা',
    dbLatencyLabel: 'ডাটাবেজ রেসপন্স সময়',
    simulationBadge: 'সিমুলেটেড স্যান্ডবক্স সক্রিয়',
    sampleDocLabel: 'রসিদ নম্বরের নমুনা',
    sampleFeeLabel: 'ফি প্রদর্শনের নমুনা',
    navDiagnostics: 'সার্ভার স্ট্যাটাস',
    navControlPlane: 'সুপার অ্যাডমিন',
    navBranches: 'শাখা ডিরেক্টরি',
    navVault: 'সিকিউরিটি ভল্ট',
    navHelp: 'ব্যবহার নির্দেশিকা',
    navAdmissions: 'ভর্তি পোর্টাল',
    navLifecycle: 'প্রমোশন ও ইমপোর্ট',
    navAttendance: 'উপস্থিতি',
    navExams: 'পরীক্ষা ও ফলাফল',
    navTimetable: 'ক্লাস রুটিন',
    navAccounting: 'হিসাব ও লেজার',
    navFees: 'ফি ও বিলিং',
    navHr: 'এইচআর ও বেতন',
    navTransport: 'পরিবহন',
    navSync: 'সিঙ্ক ও ফেইলওভার',
    navComms: 'নোটিশ ও পোর্টাল',
    navReports: 'রিপোর্ট ও চার্ট',
    navAdmin: 'অ্যাডমিন সেটিংস',
    navPeople: 'শিক্ষার্থী ও অভিভাবক',
    signInTitle: 'প্রতিষ্ঠানে লগইন করুন',
    signOut: 'লগআউট',
    helpSearchPlaceholder: 'সহায়তা খুঁজুন (যেমন: বেতন, ক্যাশব্যাক, 2FA)...',
  },
} as const;

export function normalizeApiBaseUrl(rawUrl?: string): string {
  const base = (rawUrl ?? 'http://localhost:8080').trim();
  return base.replace(/\/+$/, '');
}

async function apiJson<T>(path: string, init?: RequestInit, apiBaseUrl?: string): Promise<T> {
  const base = normalizeApiBaseUrl(apiBaseUrl);
  const res = await fetch(`${base}${path}`, {
    credentials: 'include',
    headers: {
      'Content-Type': 'application/json',
      Accept: 'application/json',
      ...(init?.headers ?? {}),
    },
    ...init,
  });

  if (res.status === 204) {
    return undefined as T;
  }

  const data = await res.json();
  if (!res.ok) {
    const err = data as Partial<ApiErrorResponse>;
    throw new Error(err.detail || err.code || 'REQUEST_FAILED');
  }
  return data as T;
}

export async function fetchSystemReadiness(apiBaseUrl?: string): Promise<ReadinessResponse> {
  const base = normalizeApiBaseUrl(apiBaseUrl);
  const response = await fetch(`${base}/api/v1/health/ready`, {
    method: 'GET',
    headers: { Accept: 'application/json' },
  });
  const data = (await response.json()) as ReadinessResponse;
  if (!response.ok && !data?.database) {
    throw new Error('READINESS_CHECK_FAILED');
  }
  return data;
}

export interface AdmissionCycleDto {
  cycleId: string;
  branchId: string;
  code: string;
  nameEn: string;
  nameBn: string;
  seatCapacity: number;
  occupiedSeats: number;
  availableSeats: number;
  seatHoldTtlMinutes: number;
  genderPolicy: string;
  status: string;
}

export interface ImportRowOutcomeDto {
  rowNumber: number;
  studentNameEn: string;
  status: string;
  message?: string | null;
  createdStudentId?: string | null;
}

export interface BulkImportResultDto {
  batchId: string;
  mode: string;
  isIdempotentReplay: boolean;
  totalRows: number;
  validRows: number;
  duplicateRows: number;
  invalidRows: number;
  importedCount: number;
  rows: ImportRowOutcomeDto[];
}

export interface DuplicatePersonMatchDto {
  personId: string;
  studentId?: string | null;
  nameEn: string;
  dateOfBirth: string;
  confidencePercent: number;
  matchReason: string;
}

export interface StudentAttendanceSummaryDto {
  studentId: string;
  totalDays: number;
  presentCount: number;
  lateCount: number;
  excusedCount: number;
  absentCount: number;
  attendancePercentage: number;
}

export const erpApi = {
  getBootstrapStatus: (base?: string) => apiJson<BootstrapStatusResponse>('/api/v1/bootstrap/status', undefined, base),
  getMe: (base?: string) => apiJson<UserProfileDto>('/api/v1/auth/me', undefined, base),
  login: (usernameOrEmail: string, password: string, base?: string) =>
    apiJson<LoginResponse>('/api/v1/auth/login', {
      method: 'POST',
      body: JSON.stringify({ usernameOrEmail, password, clientType: 'WebCookie' }),
    }, base),
  verify2fa: (pendingSessionId: string, totpCode: string, base?: string) =>
    apiJson<LoginResponse>('/api/v1/auth/2fa/verify', {
      method: 'POST',
      body: JSON.stringify({ pendingSessionId, totpCode }),
    }, base),
  logout: (base?: string) => apiJson<void>('/api/v1/auth/logout', { method: 'POST' }, base),
  getControlPlane: (base?: string) => apiJson<SuperAdminControlPlaneDto>('/api/v1/superadmin/control-plane', undefined, base),
  toggleFeature: (featureCode: string, moduleCode: string, isEnabled: boolean, parametersJson: string, base?: string) =>
    apiJson<void>('/api/v1/superadmin/features', {
      method: 'PUT',
      body: JSON.stringify({ featureCode, moduleCode, isEnabled, parametersJson }),
    }, base),
  createBranch: (branchCode: string, nameEn: string, nameBn: string, base?: string) =>
    apiJson<BranchDirectoryItemDto>('/api/v1/branches', {
      method: 'POST',
      body: JSON.stringify({ branchCode, nameEn, nameBn }),
    }, base),
  getVaultLogs: (base?: string) => apiJson<VaultAuditEntryDto[]>('/api/v1/superadmin/vault/logs', undefined, base),
  unlockVault: (vaultPassphrase: string, totpCode: string, inspectionReason: string, base?: string) =>
    apiJson<{ unlockedUntilUtc: string }>('/api/v1/superadmin/vault/unlock', {
      method: 'POST',
      body: JSON.stringify({ vaultPassphrase, totpCode, inspectionReason }),
    }, base),
  verifyVaultIntegrity: (base?: string) =>
    apiJson<VaultIntegrityResultDto>('/api/v1/superadmin/integrity/verify', { method: 'POST' }, base),
  searchHelp: (q: string, base?: string) =>
    apiJson<HelpSearchResponse>(`/api/v1/help/search?q=${encodeURIComponent(q)}`, undefined, base),
  listStudents: (base?: string) =>
    apiJson<StudentProfileDto[]>('/api/v1/people/students', undefined, base),
  listOpenAdmissionCycles: (base?: string) =>
    apiJson<AdmissionCycleDto[]>('/api/v1/admissions/cycles', undefined, base),
  dryRunStudentImport: (branchId: string, wingId: string, idempotencyKey: string, csvContent: string, base?: string) =>
    apiJson<BulkImportResultDto>('/api/v1/lifecycle/import/dry-run', {
      method: 'POST',
      body: JSON.stringify({ branchId, wingId, idempotencyKey, csvContent }),
    }, base),
  commitStudentImport: (branchId: string, wingId: string, idempotencyKey: string, csvContent: string, base?: string) =>
    apiJson<BulkImportResultDto>('/api/v1/lifecycle/import/commit', {
      method: 'POST',
      body: JSON.stringify({ branchId, wingId, idempotencyKey, csvContent }),
    }, base),
  scanDuplicates: (nameEn: string, dateOfBirth: string, phoneE164: string, birthRegistrationNumber?: string, base?: string) =>
    apiJson<DuplicatePersonMatchDto[]>('/api/v1/lifecycle/duplicates/scan', {
      method: 'POST',
      body: JSON.stringify({ nameEn, dateOfBirth, phoneE164, birthRegistrationNumber }),
    }, base),
};
