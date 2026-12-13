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
  demoModeEnabled?: boolean;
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
  enabledFeatures?: string[];
  workspaceCode?: string | null;
  isDemoWorkspace?: boolean;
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

export interface GuardianLinkDto {
  linkId: string;
  guardianId: string;
  nameEn: string;
  nameBn: string;
  phoneE164: string;
  relationship: string;
  isLegalGuardian: boolean;
  seeResults: boolean;
  seeAttendance: boolean;
  seeFeesAndPay: boolean;
  getSms: boolean;
  pickUpChild: boolean;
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
  guardians?: GuardianLinkDto[];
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
    navOps: 'Ops & DR',
    navAdmin: 'Admin Settings',
    navPeople: 'Students & People',
    signInTitle: 'Sign In to Your Institution',
    signOut: 'Sign Out',
    helpSearchPlaceholder: 'Search guides (fee, cashback, 2FA)...',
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
    navOps: 'ব্যাকআপ ও অপস',
    navAdmin: 'অ্যাডমিন সেটিংস',
    navPeople: 'শিক্ষার্থী ও অভিভাবক',
    signInTitle: 'প্রতিষ্ঠানে লগইন করুন',
    signOut: 'লগআউট',
    helpSearchPlaceholder: 'সহায়তা খুঁজুন (বেতন, ক্যাশব্যাক, 2FA)...',
  },
} as const;

export class ApiClientError extends Error {
  readonly status: number;
  readonly code: string;

  constructor(status: number, code: string, message: string) {
    super(message);
    this.name = 'ApiClientError';
    this.status = status;
    this.code = code;
  }
}

export function normalizeApiBaseUrl(rawUrl?: string): string {
  const trimmed = (rawUrl ?? '').trim();
  if (trimmed) {
    return trimmed.replace(/\/+$/, '');
  }

  if (typeof window !== 'undefined') {
    return '';
  }

  return 'http://localhost:8080';
}

async function apiJson<T>(path: string, init?: RequestInit, apiBaseUrl?: string): Promise<T> {
  const base = normalizeApiBaseUrl(apiBaseUrl);
  let res: Response;
  try {
    res = await fetch(`${base}${path}`, {
      credentials: 'include',
      headers: {
        'Content-Type': 'application/json',
        Accept: 'application/json',
        ...(init?.headers ?? {}),
      },
      ...init,
    });
  } catch {
    throw new ApiClientError(0, 'NETWORK_UNREACHABLE', 'Unable to reach the school server right now.');
  }

  if (res.status === 204) {
    return undefined as T;
  }

  const rawText = await res.text();
  let data: unknown = null;
  if (rawText.trim().length > 0) {
    try {
      data = JSON.parse(rawText);
    } catch {
      data = null;
    }
  }

  if (!res.ok) {
    const err = (data && typeof data === 'object' ? data : {}) as Partial<ApiErrorResponse>;
    throw new ApiClientError(
      res.status,
      err.code || `HTTP_${res.status}`,
      err.detail || res.statusText || 'Request failed',
    );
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
  minPassingScore?: number;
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

export interface BootstrapSetupRequest {
  institutionNameEn: string;
  institutionNameBn: string;
  eiin?: string;
  topologyMode: string;
  initialWingCode: string;
  initialWingNameEn: string;
  initialWingNameBn: string;
  initialBranchCode: string;
  initialBranchNameEn: string;
  initialBranchNameBn: string;
  superAdminUsername: string;
  superAdminEmail: string;
  superAdminPhoneE164: string;
  superAdminPassword: string;
  superAdminVaultPassphrase: string;
  ownerUsername: string;
  ownerEmail: string;
  ownerPhoneE164: string;
  ownerPassword: string;
}

export interface BootstrapSetupResponse {
  institutionId: string;
  initialBranchId: string;
  branchCode?: string;
  superAdminTotpSecretBase32: string;
  superAdminTotpUri?: string;
  superAdminTotpQrDataUri?: string | null;
  ownerTotpSecretBase32: string;
  ownerTotpUri?: string;
  ownerTotpQrDataUri?: string | null;
  topologyMode?: string;
}

export interface DevSeedResultDto {
  alreadySeeded: boolean;
  studentsSeeded: number;
  sectionsSeeded: number;
  feeSchedulesSeeded: number;
  noticesSeeded: number;
}

export interface AdminBranchOptionDto {
  id: string;
  branchCode: string;
  nameEn: string;
  nameBn: string;
}

export interface BasicAdminUserDto {
  userId: string;
  username: string;
  roleCode: string;
  branchId: string;
  isActive: boolean;
  fullNameEn?: string | null;
  fullNameBn?: string | null;
  email?: string | null;
  branchCode?: string | null;
  totpSecretBase32?: string | null;
  totpQrDataUri?: string | null;
}

export interface CreateBasicAdminUserRequest {
  branchId: string;
  username: string;
  email: string;
  phoneE164: string;
  fullNameEn: string;
  fullNameBn: string;
  password: string;
  roleCode: string;
}

export interface BasicAdminWorkspaceDto {
  institutionNameEn: string;
  institutionNameBn: string;
  quietHoursRule: string;
  license: {
    hasInstalledLicense: boolean;
    isSignatureValid: boolean;
    isExpired: boolean;
    enabledModules: string[];
  };
  entitledModules: Array<{
    moduleCode: string;
    isEnabledByAdmin: boolean;
    settingsJson: string;
  }>;
  pendingOrFailedJobsCount: number;
  accessibleBranches?: AdminBranchOptionDto[];
}

export interface OpsJobRecordDto {
  jobId: string;
  branchId?: string | null;
  jobType: string;
  status: string;
  attemptCount: number;
  maxAttempts: number;
  nextRunAt: string;
}

export interface TrialBalanceLineDto {
  accountCode: string;
  accountNameEn: string;
  accountType: string;
  totalDebit: number;
  totalCredit: number;
}

export interface SyncConflictDto {
  conflictId: string;
  expectedOwnerBranch: string;
  senderBranch: string;
  entityType: string;
  conflictReason: string;
  status: string;
  detectedAt: string;
}

export interface BranchOfflineStatusDto {
  branchId: string;
  branchCode: string;
  isOfflineApplicable: boolean;
  isWarningActive: boolean;
  isMoneyLocked: boolean;
  remainingDays: number;
  remainingHours: number;
  remainingMinutes: number;
  lastSuccessfulSyncAt?: string | null;
}

export interface NoticeDto {
  id: string;
  branchId?: string | null;
  titleEn: string;
  titleBn: string;
  bodyEn: string;
  bodyBn: string;
  audienceScope: string;
  isPinned: boolean;
  publishedAt: string;
}

export interface PortalNotificationDto {
  id: string;
  channel: string;
  recipientAddress: string;
  status: string;
  providerReference: string;
  isSimulated: boolean;
  createdAt: string;
}

export interface PortalSnapshotDto {
  userId: string;
  username: string;
  primaryRole: string;
  visibleNotices: NoticeDto[];
  recentNotifications: PortalNotificationDto[];
}

export interface ChatbotResponseDto {
  threadId: string;
  intentCode: string;
  blockedByGuard: boolean;
  answer: string;
  timestampUtc: string;
}

export interface ExecutiveDashboardDto {
  branchId?: string | null;
  generatedAtUtc: string;
  occupancy: { totalCapacity: number; activeEnrolled: number; occupancyPercent: number };
  attendance: { totalRecords: number; presentCount: number; lateCount: number; absentCount: number; excusedCount: number; attendanceRatePercent: number };
  collection: { totalBilled: number; totalCollected: number; totalDue: number; collectionRatePercent: number };
  incomeExpense: { totalIncome: number; totalExpense: number; netSurplus: number };
  gradeDistribution: Array<{ letterGrade: string; studentCount: number; sharePercent: number }>;
  branchSyncStatus: Array<{ branchId: string; branchCode: string; branchNameEn: string; syncLagMinutes?: number | null; openConflicts: number }>;
}

export interface ConsolidatedLedgerReportDto {
  branchId?: string | null;
  generatedAtUtc: string;
  totalDebit: number;
  totalCredit: number;
  isBalanced: boolean;
  lines: Array<{
    branchId: string;
    branchCode: string;
    accountCode: string;
    accountNameEn: string;
    accountNameBn: string;
    accountType: string;
    totalDebit: number;
    totalCredit: number;
    netBalance: number;
  }>;
}

export interface BackupSnapshotDto {
  id: string;
  branchId?: string | null;
  backupScope: string;
  storageLocation: string;
  cloudSyncStatus: string;
  encryptionAlgorithm: string;
  payloadSha256Hex: string;
  byteSize: number;
  maxReceiptSerialBefore: number;
  createdAtUtc: string;
}

export interface RestoreDrillDto {
  id: string;
  backupSnapshotId: string;
  targetBranchCode: string;
  serialBefore: number;
  serialAfterJump: number;
  counterJumpDelta: number;
  checksumVerified: boolean;
  status: string;
  notes?: string | null;
  executedAtUtc: string;
}

export interface UpgradeDrillDto {
  id: string;
  targetVersion: string;
  centralUpgradedFirst: boolean;
  schemaMigrationsApplied: number;
  status: string;
  reason: string;
  executedAtUtc: string;
}

export interface ChatRetentionRunDto {
  purgedThreadCount: number;
  cutoffUtc: string;
  executedAtUtc: string;
}

export interface OpsHealthOverviewDto {
  checkedAtUtc: string;
  databaseStatus: string;
  databaseSizeBytes: number;
  pendingJobs: number;
  failedJobs: number;
  deadLetterJobs: number;
  openSyncConflicts: number;
  backupCount: number;
  lastBackupAtUtc?: string | null;
  lastPassedRestoreDrillAtUtc?: string | null;
  staleChatThreadsEligibleForPurge: number;
}

export interface EmployeeProfileDto {
  employeeId: string;
  personId: string;
  branchId: string;
  employeeCode: string;
  nameEn: string;
  nameBn: string;
  employmentCategory: string;
  departmentName: string;
  designationName: string;
  status: string;
}

export interface AcademicSessionItemDto {
  id: string;
  wingId: string;
  code: string;
  nameEn: string;
  nameBn: string;
  startDate: string;
  endDate: string;
  isActive: boolean;
}

export interface AcademicClassItemDto {
  id: string;
  code: string;
  nameEn: string;
  nameBn: string;
  sortOrder: number;
}

export interface AcademicShiftItemDto {
  id: string;
  branchId: string;
  code: string;
  nameEn: string;
  nameBn: string;
}

export interface AcademicSectionItemDto {
  id: string;
  branchId: string;
  wingId: string;
  academicSessionId: string;
  classId: string;
  shiftId: string;
  name: string;
  capacity: number;
  genderPolicy: string;
  classNameEn: string;
  sessionCode: string;
  shiftNameEn: string;
  activeEnrolled: number;
}

export interface SubjectDto {
  id: string;
  code: string;
  nameEn: string;
  nameBn: string;
  paperType: string;
  evaluationMode: string;
}

export interface SubjectGroupItemDto {
  id: string;
  code: string;
  nameEn: string;
  nameBn: string;
}

export interface EnrollmentSummaryDto {
  enrollmentId: string;
  studentId: string;
  studentCode: string;
  studentNameEn: string;
  studentNameBn: string;
  sectionId: string;
  sectionName: string;
  classNameEn: string;
  sessionCode: string;
  rollNumber: number;
  status: string;
  subjectGroupNameEn?: string | null;
}

export interface AcademicOverviewDto {
  sessions: AcademicSessionItemDto[];
  classes: AcademicClassItemDto[];
  shifts: AcademicShiftItemDto[];
  sections: AcademicSectionItemDto[];
  subjects: SubjectDto[];
  subjectGroups: SubjectGroupItemDto[];
  enrollments: EnrollmentSummaryDto[];
}

export interface AcademicSetupResultDto {
  sessionId: string;
  classId: string;
  shiftId: string;
  sectionId: string;
}

export interface EnrollmentDto {
  enrollmentId: string;
  studentId: string;
  branchId: string;
  academicSessionId: string;
  classId: string;
  sectionId: string;
  subjectGroupId?: string | null;
  rollNumber: number;
  status: string;
}

export interface AdmissionApplicationDto {
  applicationId: string;
  cycleId: string;
  branchId: string;
  trackingCode: string;
  applicantNameEn: string;
  applicantNameBn: string;
  dateOfBirth: string;
  gender: string;
  guardianNameEn: string;
  guardianPhoneE164: string;
  examScore?: number | null;
  meritRank?: number | null;
  waitlistPosition?: number | null;
  status: string;
  convertedStudentId?: string | null;
  convertedEnrollmentId?: string | null;
  isIdempotentReplay: boolean;
}

export interface MeritListPublishResultDto {
  cycleId: string;
  meritListedCount: number;
  waitlistedCount: number;
  rejectedCount: number;
  applications: AdmissionApplicationDto[];
}

export interface SeatHoldDto {
  holdId: string;
  cycleId: string;
  applicationId: string;
  status: string;
  heldAtUtc: string;
  expiresAtUtc: string;
  remainingAvailableSeats: number;
}

export interface ExpireAndPromoteResultDto {
  cycleId: string;
  expiredHoldCount: number;
  promotedWaitlistCount: number;
  promotedApplicationIds: string[];
}

export interface AdmissionConfirmationDto {
  applicationId: string;
  studentId: string;
  enrollmentId: string;
  guardianId: string;
  studentCode: string;
  rollNumber: number;
  isSiblingGuardianMatched: boolean;
  isIdempotentReplay: boolean;
  firstTimeGuardianCode?: string | null;
  guardianCodeHint: string;
  guardianCodeExpiresAtUtc: string;
}

export interface AttendanceSessionSummaryDto {
  sessionId: string;
  branchId: string;
  sectionId: string;
  sectionName: string;
  classNameEn: string;
  sessionCode: string;
  subjectId?: string | null;
  subjectCode?: string | null;
  attendanceDate: string;
  mode: string;
  presentCount: number;
  lateCount: number;
  absentCount: number;
  excusedCount: number;
}

export interface AttendanceRecordListItemDto {
  recordId: string;
  sessionId: string;
  attendanceDate: string;
  studentId: string;
  studentCode: string;
  studentNameEn: string;
  studentNameBn: string;
  status: string;
  originalStatus: string;
  remarks?: string | null;
}

export interface AttendanceCorrectionListItemDto {
  correctionId: string;
  attendanceRecordId: string;
  studentId: string;
  studentCode: string;
  studentNameEn: string;
  originalStatus: string;
  requestedStatus: string;
  status: string;
  reason: string;
  requestedByUserId: string;
  reviewNote?: string | null;
}

export interface StaffAttendanceListItemDto {
  recordId: string;
  employeeId: string;
  employeeCode: string;
  employeeNameEn: string;
  attendanceDate: string;
  status: string;
  remarks?: string | null;
}

export interface AttendanceOverviewDto {
  recentSessions: AttendanceSessionSummaryDto[];
  recentRecords: AttendanceRecordListItemDto[];
  corrections: AttendanceCorrectionListItemDto[];
  staffRecords: StaffAttendanceListItemDto[];
}

export interface GradingBandDto {
  letterGrade: string;
  gradePoint: number;
  minPercentage: number;
  maxPercentage: number;
  isFailing: boolean;
}

export interface GradingScaleDto {
  scaleId: string;
  wingId: string;
  nameEn: string;
  nameBn: string;
  maxGpa: number;
  fourthSubjectBonusThreshold: number;
  bands: GradingBandDto[];
}

export interface ExamTermListItemDto {
  examTermId: string;
  branchId: string;
  wingId: string;
  academicSessionId: string;
  classId: string;
  sessionCode: string;
  classNameEn: string;
  code: string;
  nameEn: string;
  nameBn: string;
  status: string;
  verifiedByUserId?: string | null;
  configuredSubjectsCount: number;
  marksEnteredCount: number;
  publishedResultsCount: number;
}

export interface ExamSubjectConfigItemDto {
  examTermId: string;
  subjectId: string;
  subjectCode: string;
  subjectNameEn: string;
  pairGroupCode?: string | null;
  isFourthOptional: boolean;
  cqMax: number;
  cqPass: number;
  mcqMax: number;
  mcqPass: number;
  practicalMax: number;
  practicalPass: number;
  requiredStudyGapDays: number;
}

export interface ExamRoutineListItemDto {
  examTermId: string;
  subjectId: string;
  subjectCode: string;
  subjectNameEn: string;
  examDate: string;
  startTime: string;
  endTime: string;
}

export interface PublishedResultListItemDto {
  examTermId: string;
  studentId: string;
  studentCode: string;
  studentNameEn: string;
  studentNameBn: string;
  totalObtained: number;
  totalMax: number;
  gpa: number;
  letterGrade: string;
  passed: boolean;
  meritPosition?: number | null;
}

export interface ExamsOverviewDto {
  gradingScales: GradingScaleDto[];
  terms: ExamTermListItemDto[];
  subjectConfigs: ExamSubjectConfigItemDto[];
  routineEntries: ExamRoutineListItemDto[];
  publishedResults: PublishedResultListItemDto[];
}

export interface SchoolHolidayDto {
  holidayId: string;
  branchId: string;
  holidayDate: string;
  titleEn: string;
  titleBn: string;
}

export interface ShiftPeriodDto {
  periodId: string;
  shiftId: string;
  periodNumber: number;
  labelEn: string;
  startTime: string;
  endTime: string;
  isBreak: boolean;
}

export interface ClassroomDto {
  roomId: string;
  branchId: string;
  buildingName: string;
  roomCode: string;
  roomType: string;
  capacity: number;
}

export interface TimetableSlotDetailDto {
  slotId: string;
  branchId: string;
  academicSessionId: string;
  dayOfWeek: number;
  periodId: string;
  periodNumber: number;
  periodLabel: string;
  startTime: string;
  endTime: string;
  sectionId: string;
  sectionName: string;
  classNameEn: string;
  subjectId: string;
  subjectCode: string;
  teacherEmployeeId: string;
  teacherNameEn: string;
  roomId: string;
  roomCode: string;
  revisionNo: number;
}

export interface SubstituteListItemDto {
  substituteAssignmentId: string;
  timetableSlotId: string;
  substituteDate: string;
  substituteEmployeeId: string;
  substituteNameEn: string;
  reason: string;
}

export interface TimetableOverviewDto {
  holidays: SchoolHolidayDto[];
  shiftPeriods: ShiftPeriodDto[];
  classrooms: ClassroomDto[];
  slots: TimetableSlotDetailDto[];
  substitutes: SubstituteListItemDto[];
}

export interface FinancialYearDto {
  financialYearId: string;
  code: string;
  startDate: string;
  endDate: string;
  status: string;
}

export interface AccountDto {
  accountId: string;
  code: string;
  nameEn: string;
  nameBn: string;
  accountType: string;
}

export interface JournalEntryListItemDto {
  entryId: string;
  branchId: string;
  referenceNumber: string;
  businessDate: string;
  sourceType: string;
  totalAmount: number;
  reversalOfEntryId?: string | null;
  postedAtUtc: string;
}

export interface ExpenseVoucherListItemDto {
  voucherId: string;
  branchId: string;
  expenseAccountId: string;
  expenseAccountCode: string;
  paymentAccountId: string;
  paymentAccountCode: string;
  amountBdt: number;
  description: string;
  businessDate: string;
  status: string;
  requestedByUserId: string;
  postedJournalEntryId?: string | null;
}

export interface CashCloseDto {
  cashCloseId: string;
  branchId: string;
  businessDate: string;
  expectedCashBdt: number;
  countedCashBdt: number;
  varianceBdt: number;
  status: string;
  alertJobsEnqueued: number;
}

export interface AccountingOverviewDto {
  financialYears: FinancialYearDto[];
  accounts: AccountDto[];
  recentJournals: JournalEntryListItemDto[];
  expenseVouchers: ExpenseVoucherListItemDto[];
  cashCloses: CashCloseDto[];
  trialBalance: TrialBalanceLineDto[];
}

export interface FeeFormTemplateDto {
  formId: string;
  code: string;
  titleEn: string;
  titleBn: string;
  feeType: string;
  status: string;
}

export interface FeeScheduleListItemDto {
  scheduleId: string;
  branchId: string;
  enrollmentId: string;
  studentId: string;
  studentCode: string;
  studentNameEn: string;
  cohortCode: string;
  feeType: string;
  billingYearMonth?: string | null;
  netAmountBdt: number;
  paidAmountBdt: number;
  status: string;
  paidReceiptNumber?: string | null;
}

export interface FeePaymentListItemDto {
  paymentId: string;
  branchId: string;
  studentId: string;
  studentCode: string;
  studentNameEn: string;
  receiptNumber: string;
  paymentChannel: string;
  totalPaidBdt: number;
  advanceCreditBdt: number;
  paidAtUtc: string;
}

export interface DoublePaymentCaseDto {
  caseId: string;
  studentId: string;
  originalReceiptNumber: string;
  overpaymentAmountBdt: number;
  resolutionMode: string;
  status: string;
}

export interface FeesOverviewDto {
  formTemplates: FeeFormTemplateDto[];
  schedules: FeeScheduleListItemDto[];
  payments: FeePaymentListItemDto[];
  doublePaymentCases: DoublePaymentCaseDto[];
}

export interface FeeCheckoutResultDto {
  paymentId: string;
  receiptNumber: string;
  totalPaidBdt: number;
  advanceCreditBdt: number;
  journalEntryId: string;
  isIdempotentReplay: boolean;
}

export interface DoublePaymentResolutionDto {
  caseId: string;
  resolutionMode: string;
  status: string;
  oneTimeFourDigitCode?: string | null;
  noticeMessage?: string | null;
}

export interface ContractListItemDto {
  contractId: string;
  branchId: string;
  employeeId: string;
  employeeCode: string;
  employeeNameEn: string;
  effectiveFrom: string;
  basicSalaryBdt: number;
  houseRentBdt: number;
  medicalAllowanceBdt: number;
  providentFundBdt: number;
  defaultPayoutMethod: string;
  payoutChannel: string;
  payoutAccountMasked: string;
  status: string;
}

export interface LeaveTypeDto {
  id: string;
  code: string;
  nameEn: string;
  nameBn: string;
  annualQuotaDays: number;
  isPaid: boolean;
}

export interface LeaveRequestListItemDto {
  id: string;
  branchId: string;
  employeeId: string;
  employeeCode: string;
  employeeNameEn: string;
  leaveTypeId: string;
  leaveTypeNameEn: string;
  fromDate: string;
  toDate: string;
  totalDays: number;
  reason: string;
  status: string;
}

export interface IncentiveListItemDto {
  id: string;
  branchId: string;
  employeeId: string;
  employeeCode: string;
  employeeNameEn: string;
  incentiveType: string;
  description: string;
  amountBdt: number;
  status: string;
}

export interface PayrollItemDto {
  id: string;
  employeeId: string;
  workedDays: number;
  totalMonthDays: number;
  fixedSalaryBdt: number;
  allowancesBdt: number;
  deductionsBdt: number;
  incentivesTotalBdt: number;
  netPayableBdt: number;
  payoutMethod: string;
  status: string;
}

export interface PayrollRunSummaryDto {
  id: string;
  branchId: string;
  payrollYear: number;
  payrollMonth: number;
  status: string;
  bulkRequestedByUserId?: string | null;
  items: PayrollItemDto[];
}

export interface SalaryPaymentListItemDto {
  paymentId: string;
  payrollItemId: string;
  employeeId: string;
  employeeCode: string;
  employeeNameEn: string;
  paymentMethod: string;
  providerCode: string;
  netDisbursedBdt: number;
  paidAtUtc: string;
}

export interface SalaryRevisionDto {
  id: string;
  branchId: string;
  employeeId: string;
  employeeCode: string;
  employeeNameEn: string;
  previousBasicBdt: number;
  newBasicBdt: number;
  reason: string;
  revisedAt: string;
}

export interface StaffLoanDto {
  id: string;
  branchId: string;
  employeeId: string;
  employeeCode: string;
  employeeNameEn: string;
  principalBdt: number;
  monthlyInstallmentBdt: number;
  remainingBalanceBdt: number;
  reason: string;
  status: string;
  createdAt: string;
}

export interface AttendancePayrollPreviewItemDto {
  employeeId: string;
  employeeCode: string;
  employeeNameEn: string;
  basicSalaryBdt: number;
  staffPresentDays: number;
  staffAbsentDays: number;
  unpaidLeaveDays: number;
  activeLoanInstallmentBdt: number;
  estimatedDeductionBdt: number;
  estimatedNetPayableBdt: number;
}

export interface AttendancePayrollPreviewDto {
  branchId: string;
  year: number;
  month: number;
  items: AttendancePayrollPreviewItemDto[];
}

export interface HrOverviewDto {
  contracts: ContractListItemDto[];
  leaveTypes: LeaveTypeDto[];
  leaveRequests: LeaveRequestListItemDto[];
  incentives: IncentiveListItemDto[];
  payrollRuns: PayrollRunSummaryDto[];
  salaryPayments: SalaryPaymentListItemDto[];
  salaryRevisions?: SalaryRevisionDto[];
  staffLoans?: StaffLoanDto[];
}

export interface VehicleDto {
  id: string;
  branchId: string;
  registrationNo: string;
  vehicleType: string;
  seatCapacity: number;
  fitnessExpiry: string;
  status: string;
}

export interface DriverDto {
  id: string;
  branchId: string;
  fullNameEn: string;
  fullNameBn: string;
  phoneE164: string;
  licenseNo: string;
  licenseExpiry: string;
  status: string;
}

export interface RouteStopInput {
  stopOrder: number;
  stopNameEn: string;
  stopNameBn: string;
  pickupTime: string;
  dropoffTime: string;
  stopMonthlyFeeBdt?: number | null;
}

export interface RouteStopDto {
  id: string;
  stopOrder: number;
  stopNameEn: string;
  stopNameBn: string;
  pickupTime: string;
  dropoffTime: string;
  stopMonthlyFeeBdt?: number | null;
}

export interface RouteDto {
  id: string;
  branchId: string;
  code: string;
  nameEn: string;
  nameBn: string;
  vehicleId: string;
  driverId: string;
  monthlyFeeBdt: number;
  stops: RouteStopDto[];
}

export interface StudentTransportAssignmentListItemDto {
  id: string;
  branchId: string;
  studentId: string;
  studentCode: string;
  studentNameEn: string;
  enrollmentId: string;
  routeId: string;
  routeCode: string;
  routeNameEn: string;
  stopId: string;
  stopNameEn: string;
  effectiveFrom: string;
  effectiveMonthlyFeeBdt: number;
  status: string;
}

export interface VehicleExpenseListItemDto {
  id: string;
  branchId: string;
  vehicleId: string;
  vehicleRegistrationNo: string;
  expenseCategory: string;
  amountBdt: number;
  odometerKm: number;
  expenseDate: string;
  notes: string;
  expenseVoucherId: string;
}

export interface TransportOverviewDto {
  vehicles: VehicleDto[];
  drivers: DriverDto[];
  routes: RouteDto[];
  assignments: StudentTransportAssignmentListItemDto[];
  expenses: VehicleExpenseListItemDto[];
}

export interface TransportInvoiceBatchResultDto {
  billingYearMonth: string;
  generatedCount: number;
  skippedAlreadyBilledCount: number;
  totalBilledBdt: number;
}

export interface RegisteredBranchNodeDto {
  nodeId: string;
  branchId: string;
  branchCode: string;
  nodeName: string;
  plaintextNodeApiKey: string;
  plaintextHmacSecretBase64: string;
  status: string;
}

export interface FailoverDrillResultDto {
  drillId: string;
  branchId: string;
  outcome: string;
  summary: string;
  reconciledSerial: number;
  executedAt: string;
}

export interface RoleFeatureItemDto {
  featureCode: string;
  roleCode: string;
  category: string;
  labelEn: string;
  labelBn: string;
  isEnabled: boolean;
}

export interface RolePolicyGroupDto {
  roleCode: string;
  labelEn: string;
  labelBn: string;
  summaryEn: string;
  summaryBn: string;
  features: RoleFeatureItemDto[];
}

export interface SignedPolicyLockDto {
  isLocked: boolean;
  isSignatureValid: boolean;
  keyId?: string | null;
  lockedAtUtc?: string | null;
}

export interface RolePolicyMatrixDto {
  institutionId: string;
  policyLock: SignedPolicyLockDto;
  roles: RolePolicyGroupDto[];
}

export interface DemoModeStatusDto {
  demoModeEnabled: boolean;
  isBootstrapped: boolean;
}

export interface DemoRoleCredentialDto {
  roleCode: string;
  labelEn: string;
  labelBn: string;
  username: string;
  demoPassword: string;
  demoTotpBypassCode: string;
  totpSecretBase32: string;
}

export interface DemoWorkspaceInfoDto {
  workspaceCode: string;
  institutionId: string;
  branchId: string;
  branchCode: string;
  institutionNameEn: string;
  institutionNameBn: string;
  demoCredentials: DemoRoleCredentialDto[];
}

export interface DemoSignUpRequest {
  workspaceCode?: string | null;
  roleCode: string;
  username: string;
  email: string;
  phoneE164: string;
  fullNameEn: string;
  fullNameBn?: string | null;
  password: string;
}

export interface DemoSignUpResponse {
  workspaceCode: string;
  userId: string;
  username: string;
  roleCode: string;
  totpSecretBase32: string;
  totpQrDataUri: string;
  demoBypassCode?: string | null;
  isDemoSimulation: boolean;
}

export interface PortalTimetableSlotDto {
  dayOfWeek: string;
  periodNo: number;
  startTime: string;
  endTime: string;
  subjectNameEn: string;
  subjectNameBn: string;
  classroomCode: string;
  teacherNameEn: string;
}

export interface PortalExamRoutineItemDto {
  termNameEn: string;
  termNameBn: string;
  subjectNameEn: string;
  subjectNameBn: string;
  examDate: string;
  startTime: string;
  roomCode: string;
}

export interface PortalSubjectMarkDto {
  subjectCode: string;
  subjectNameEn: string;
  subjectNameBn: string;
  marksObtained: number;
  maxMarks: number;
  letterGrade: string;
  gradePoint: number;
}

export interface PortalTermResultDto {
  termId: string;
  termNameEn: string;
  termNameBn: string;
  totalMarks: number;
  maxTotalMarks: number;
  gpa: number;
  letterGrade: string;
  subjects: PortalSubjectMarkDto[];
}

export interface PortalFeeItemDto {
  scheduleId: string;
  feeType: string;
  billingYearMonth: string;
  netAmount: number;
  paidAmount: number;
  remainingDue: number;
  status: string;
}

export interface PortalTransportAssignmentDto {
  routeNameEn: string;
  stopNameEn: string;
  vehicleCode: string;
  pickupTime: string;
  dropoffTime: string;
}

export interface PortalHomeworkItemDto {
  assignmentId: string;
  subjectNameEn: string;
  titleEn: string;
  titleBn: string;
  instructions: string;
  dueDate: string;
  submissionStatus: string;
}

export interface PortalStudentLeaveDto {
  leaveId: string;
  fromDate: string;
  toDate: string;
  reason: string;
  status: string;
}

export interface PortalDirectMessageDto {
  messageId: string;
  senderRole: string;
  senderName: string;
  messageBody: string;
  sentAt: string;
}

export interface StudentAcademicSnapshotDto {
  studentId: string;
  enrollmentId: string;
  studentCode: string;
  nameEn: string;
  nameBn: string;
  classNameEn: string;
  classNameBn: string;
  sectionName: string;
  rollNumber: number;
  attendancePercent: number;
  presentDays: number;
  lateDays: number;
  absentDays: number;
  classRoutine: PortalTimetableSlotDto[];
  examRoutine: PortalExamRoutineItemDto[];
  termResults: PortalTermResultDto[];
  feeSchedules: PortalFeeItemDto[];
  transportAssignment?: PortalTransportAssignmentDto | null;
  homework?: PortalHomeworkItemDto[];
  leaveApplications?: PortalStudentLeaveDto[];
  directMessages?: PortalDirectMessageDto[];
}

export interface HomeworkAssignmentDto {
  id: string;
  branchId: string;
  sectionId: string;
  sectionName: string;
  classNameEn: string;
  subjectId?: string | null;
  subjectNameEn: string;
  titleEn: string;
  titleBn: string;
  instructions: string;
  dueDate: string;
  submissionCount: number;
  createdAt: string;
}

export interface LessonPlanDto {
  id: string;
  branchId: string;
  sectionId: string;
  sectionName: string;
  classNameEn: string;
  subjectId?: string | null;
  subjectNameEn: string;
  topicTitle: string;
  plannedDate: string;
  completionPercent: number;
  notes?: string | null;
  createdAt: string;
}

export interface StudentBehaviorRemarkDto {
  id: string;
  branchId: string;
  studentId: string;
  studentCode: string;
  studentNameEn: string;
  category: string;
  remarkText: string;
  recordedAt: string;
}

export interface StudentLeaveApplicationDto {
  id: string;
  branchId: string;
  studentId: string;
  studentCode: string;
  studentNameEn: string;
  fromDate: string;
  toDate: string;
  reason: string;
  status: string;
  createdAt: string;
  reviewedAt?: string | null;
}

export interface DirectMessageDto {
  id: string;
  studentId: string;
  senderRole: string;
  senderName: string;
  messageBody: string;
  sentAt: string;
}

export interface VisitorGatePassDto {
  id: string;
  branchId: string;
  passCode: string;
  visitorName: string;
  purpose: string;
  hostName: string;
  status: string;
  checkedInAt: string;
  checkedOutAt?: string | null;
}

export interface SchoolOperationsOverviewDto {
  homeworkAssignments: HomeworkAssignmentDto[];
  lessonPlans: LessonPlanDto[];
  behaviorRemarks: StudentBehaviorRemarkDto[];
  studentLeaves: StudentLeaveApplicationDto[];
  visitorGatePasses: VisitorGatePassDto[];
}

export interface FeeScheduleAdjustmentResultDto {
  scheduleId: string;
  netAmountBdt: number;
  paidAmountBdt: number;
  discountAmountBdt: number;
  lateFineBdt: number;
  status: string;
  discountReason?: string | null;
}

export interface FeeAgingBucketDto {
  bucketLabel: string;
  count: number;
  totalDueBdt: number;
}

export interface FeeDefaulterItemDto {
  scheduleId: string;
  branchId: string;
  studentId: string;
  studentCode: string;
  studentNameEn: string;
  feeType: string;
  billingYearMonth?: string | null;
  effectiveDueDate: string;
  daysOverdue: number;
  bucketLabel: string;
  netAmountBdt: number;
  paidAmountBdt: number;
  dueAmountBdt: number;
  reminderSentAt?: string | null;
}

export interface FeeAgingReportDto {
  buckets: FeeAgingBucketDto[];
  defaulters: FeeDefaulterItemDto[];
  totalOutstandingBdt: number;
}

export interface SendFeeRemindersResponse {
  remindedCount: number;
  noticeId: string;
}

export interface BranchComparisonItemDto {
  branchId: string;
  branchCode: string;
  branchNameEn: string;
  branchNameBn: string;
  activeStudents: number;
  seatCapacity: number;
  occupancyPercent: number;
  attendanceRatePercent: number;
  feeCollectedBdt: number;
  feeDueBdt: number;
  averageGpa: number;
  netSurplusBdt: number;
}

export interface BranchComparisonReportDto {
  branches: BranchComparisonItemDto[];
}

export interface ParentPortalWorkspaceDto {
  userId: string;
  username: string;
  roleCode: string;
  enabledFeatures: string[];
  resultsLocked: boolean;
  feesPayLocked: boolean;
  children: StudentAcademicSnapshotDto[];
  visibleNotices: NoticeDto[];
  recentNotifications: PortalNotificationDto[];
}

export interface PayStudentFeeFromPortalRequest {
  feeScheduleId: string;
  amount: number;
  paymentMethod?: string;
}

export interface PayStudentFeeFromPortalResponse {
  paymentId: string;
  receiptNumber: string;
  paidAmount: number;
  remainingDue: number;
  status: string;
}

export interface TeacherSectionSummaryDto {
  sectionId: string;
  classNameEn: string;
  classNameBn: string;
  sectionName: string;
  activeStudentsCount: number;
}

export interface TeacherPortalWorkspaceDto {
  userId: string;
  username: string;
  enabledFeatures: string[];
  myTimetable: PortalTimetableSlotDto[];
  examRoutine: PortalExamRoutineItemDto[];
  assignedSections: TeacherSectionSummaryDto[];
  todayPresentCount: number;
  todayLateCount: number;
  todayTotalMarked: number;
  visibleNotices: NoticeDto[];
}

export const erpApi = {
  getBootstrapStatus: (base?: string) => apiJson<BootstrapStatusResponse>('/api/v1/bootstrap/status', undefined, base),
  bootstrap: (payload: BootstrapSetupRequest, base?: string) =>
    apiJson<BootstrapSetupResponse>('/api/v1/bootstrap', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  getMe: (base?: string) => apiJson<UserProfileDto>('/api/v1/auth/me', undefined, base),
  login: (
    usernameOrEmail: string,
    password: string,
    base?: string,
    workspaceCode?: string,
    expectedRoleCode?: string,
  ) =>
    apiJson<LoginResponse>('/api/v1/auth/login', {
      method: 'POST',
      body: JSON.stringify({
        usernameOrEmail,
        password,
        clientType: 'WebCookie',
        workspaceCode: workspaceCode ?? null,
        expectedRoleCode: expectedRoleCode ?? null,
      }),
    }, base),
  verify2fa: (pendingSessionId: string, totpCode: string, base?: string) =>
    apiJson<LoginResponse>('/api/v1/auth/2fa/verify', {
      method: 'POST',
      body: JSON.stringify({ pendingSessionId, totpCode }),
    }, base),
  logout: (base?: string) => apiJson<void>('/api/v1/auth/logout', { method: 'POST' }, base),
  recoverPasswordWithTotp: (usernameOrEmail: string, totpCode: string, newPassword: string, base?: string) =>
    apiJson<void>('/api/v1/auth/password/recover', {
      method: 'POST',
      body: JSON.stringify({ usernameOrEmail, totpCode, newPassword }),
    }, base),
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
  getBasicAdminWorkspace: (base?: string) =>
    apiJson<BasicAdminWorkspaceDto>('/api/v1/admin/workspace', undefined, base),
  listBasicAdminUsers: (base?: string) =>
    apiJson<BasicAdminUserDto[]>('/api/v1/admin/users', undefined, base),
  createBasicAdminUser: (req: CreateBasicAdminUserRequest, base?: string) =>
    apiJson<BasicAdminUserDto>('/api/v1/admin/users', {
      method: 'POST',
      body: JSON.stringify(req),
    }, base),
  adminResetUserPassword: (userId: string, newPassword: string, reason: string, base?: string) =>
    apiJson<void>(`/api/v1/auth/users/${userId}/reset-password`, {
      method: 'POST',
      body: JSON.stringify({ newPassword, reason }),
    }, base),
  disableUser: (userId: string, reason: string, base?: string) =>
    apiJson<void>(`/api/v1/auth/users/${userId}/disable`, {
      method: 'POST',
      body: JSON.stringify(reason),
    }, base),
  getBasicAdminJobs: (base?: string) =>
    apiJson<OpsJobRecordDto[]>('/api/v1/admin/troubleshooting/jobs', undefined, base),
  retryBasicAdminJob: (jobId: string, base?: string) =>
    apiJson<void>(`/api/v1/admin/troubleshooting/jobs/${jobId}/retry`, { method: 'POST' }, base),
  getTrialBalance: (branchId: string, base?: string) =>
    apiJson<TrialBalanceLineDto[]>(
      `/api/v1/accounting/trial-balance?branchId=${encodeURIComponent(branchId)}`,
      undefined,
      base,
    ),
  getSyncConflicts: (base?: string) =>
    apiJson<SyncConflictDto[]>('/api/v1/sync/conflicts', undefined, base),
  getOfflineStatus: (branchId: string, base?: string) =>
    apiJson<BranchOfflineStatusDto>(`/api/v1/sync/offline-status/${branchId}`, undefined, base),
  listNotices: (base?: string) =>
    apiJson<NoticeDto[]>('/api/v1/comms/notices', undefined, base),
  getPortalMe: (base?: string) =>
    apiJson<PortalSnapshotDto>('/api/v1/comms/portal/me', undefined, base),
  askChatbot: (question: string, language: string, threadId?: string, base?: string) =>
    apiJson<ChatbotResponseDto>('/api/v1/comms/chatbot/ask', {
      method: 'POST',
      body: JSON.stringify({ threadId: threadId ?? null, question, language }),
    }, base),
  getExecutiveDashboard: (branchId?: string, base?: string) =>
    apiJson<ExecutiveDashboardDto>(
      `/api/v1/reports/dashboard${branchId ? `?branchId=${encodeURIComponent(branchId)}` : ''}`,
      undefined,
      base,
    ),
  getConsolidatedLedger: (branchId?: string, base?: string) =>
    apiJson<ConsolidatedLedgerReportDto>(
      `/api/v1/reports/ledger${branchId ? `?branchId=${encodeURIComponent(branchId)}` : ''}`,
      undefined,
      base,
    ),
  getOpsHealthOverview: (base?: string) =>
    apiJson<OpsHealthOverviewDto>('/api/v1/ops/health-overview', undefined, base),
  listBackups: (base?: string) =>
    apiJson<BackupSnapshotDto[]>('/api/v1/ops/backups', undefined, base),
  createBackup: (payload: { branchId?: string | null; backupScope: string; syncToCloud: boolean }, base?: string) =>
    apiJson<BackupSnapshotDto>('/api/v1/ops/backups', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  runRestoreDrill: (payload: { backupSnapshotId: string; targetBranchCode: string; counterJumpDelta: number }, base?: string) =>
    apiJson<RestoreDrillDto>('/api/v1/ops/drills/restore', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  runUpgradeDrill: (payload: { nodeRole: string; centralVersion: string; targetVersion: string }, base?: string) =>
    apiJson<UpgradeDrillDto>('/api/v1/ops/drills/upgrade', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  runChatRetentionPurge: (base?: string) =>
    apiJson<ChatRetentionRunDto>('/api/v1/ops/retention/chat-purge', { method: 'POST' }, base),
  seedSampleData: (base?: string) =>
    apiJson<DevSeedResultDto>('/api/v1/dev/seed-sample-data', { method: 'POST' }, base),
  getAcademicOverview: (branchId?: string, base?: string) =>
    apiJson<AcademicOverviewDto>(
      `/api/v1/academics/overview${branchId ? `?branchId=${encodeURIComponent(branchId)}` : ''}`,
      undefined,
      base,
    ),
  createAcademicSetup: (
    payload: {
      branchId: string;
      wingId: string;
      sessionCode: string;
      sessionNameEn: string;
      sessionNameBn: string;
      sessionStartDate: string;
      sessionEndDate: string;
      classCode: string;
      classNameEn: string;
      classNameBn: string;
      sortOrder: number;
      shiftCode: string;
      shiftNameEn: string;
      shiftNameBn: string;
      sectionName: string;
      sectionCapacity: number;
      genderPolicy: string;
    },
    base?: string,
  ) =>
    apiJson<AcademicSetupResultDto>('/api/v1/academics/setup', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  createSubject: (
    payload: { code: string; nameEn: string; nameBn: string; paperType: string; evaluationMode: string },
    base?: string,
  ) =>
    apiJson<SubjectDto>('/api/v1/academics/subjects', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  ensureSubjectGroup: (
    payload: { code: string; nameEn: string; nameBn: string },
    base?: string,
  ) =>
    apiJson<{ id: string }>('/api/v1/academics/subject-groups', {
      method: 'POST',
      body: JSON.stringify({ ...payload, paperType: 'SinglePaper', evaluationMode: 'NumericMarks' }),
    }, base),
  createEnrollment: (
    payload: {
      studentId: string;
      academicSessionId: string;
      classId: string;
      sectionId: string;
      subjectGroupId?: string | null;
      rollNumber: number;
      subjects: Array<{ subjectId: string; subjectRole: string }>;
    },
    base?: string,
  ) =>
    apiJson<EnrollmentDto>('/api/v1/academics/enrollments', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  getStudent: (studentId: string, base?: string) =>
    apiJson<StudentProfileDto>(`/api/v1/people/students/${encodeURIComponent(studentId)}`, undefined, base),
  createStudent: (
    payload: {
      branchId: string;
      wingId: string;
      nameEn: string;
      nameBn: string;
      dateOfBirth: string;
      gender: string;
      bloodGroup: string;
      religion: string;
      addressEn: string;
      addressBn: string;
      phoneE164: string;
      birthRegistrationNumber?: string | null;
      nationalIdNumber?: string | null;
      studentCode: string;
    },
    base?: string,
  ) =>
    apiJson<StudentProfileDto>('/api/v1/people/students', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  linkGuardian: (
    studentId: string,
    payload: {
      nameEn: string;
      nameBn: string;
      dateOfBirth: string;
      gender: string;
      addressEn: string;
      addressBn: string;
      phoneE164: string;
      nationalIdNumber?: string | null;
      relationship: string;
      isLegalGuardian: boolean;
      replaceLinkId?: string | null;
    },
    base?: string,
  ) =>
    apiJson<GuardianLinkDto>(`/api/v1/people/students/${encodeURIComponent(studentId)}/guardians`, {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  updateGuardianFlags: (
    studentId: string,
    linkId: string,
    payload: {
      seeResults: boolean;
      seeAttendance: boolean;
      seeFeesAndPay: boolean;
      getSms: boolean;
      pickUpChild: boolean;
      reason: string;
    },
    base?: string,
  ) =>
    apiJson<GuardianLinkDto>(
      `/api/v1/people/students/${encodeURIComponent(studentId)}/guardians/${encodeURIComponent(linkId)}/flags`,
      {
        method: 'PUT',
        body: JSON.stringify(payload),
      },
      base,
    ),
  listEmployees: (branchId?: string, base?: string) =>
    apiJson<EmployeeProfileDto[]>(
      `/api/v1/people/employees${branchId ? `?branchId=${encodeURIComponent(branchId)}` : ''}`,
      undefined,
      base,
    ),
  createEmployee: (
    payload: {
      branchId: string;
      nameEn: string;
      nameBn: string;
      dateOfBirth: string;
      gender: string;
      addressEn: string;
      addressBn: string;
      phoneE164: string;
      nationalIdNumber?: string | null;
      employeeCode: string;
      employmentCategory: string;
      departmentName: string;
      designationName: string;
      payoutDetailsJson?: string | null;
    },
    base?: string,
  ) =>
    apiJson<EmployeeProfileDto>('/api/v1/people/employees', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  createAdmissionCycle: (
    payload: {
      branchId: string;
      wingId: string;
      academicSessionId: string;
      classId: string;
      sectionId: string;
      code: string;
      nameEn: string;
      nameBn: string;
      opensAtUtc: string;
      closesAtUtc: string;
      seatCapacity: number;
      seatHoldTtlMinutes: number;
      minAgeYears?: number | null;
      maxAgeYears?: number | null;
      minPassingScore: number;
      genderPolicy: string;
    },
    base?: string,
  ) =>
    apiJson<AdmissionCycleDto>('/api/v1/admissions/cycles', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  submitAdmissionApplication: (
    payload: {
      cycleId: string;
      idempotencyKey?: string | null;
      applicantNameEn: string;
      applicantNameBn: string;
      dateOfBirth: string;
      gender: string;
      bloodGroup: string;
      religion: string;
      addressEn: string;
      addressBn: string;
      phoneE164: string;
      birthRegistrationNumber?: string | null;
      guardianNameEn: string;
      guardianNameBn: string;
      guardianPhoneE164: string;
      guardianRelationship: string;
      guardianNationalIdNumber?: string | null;
    },
    base?: string,
  ) =>
    apiJson<AdmissionApplicationDto>('/api/v1/admissions/applications', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  listCycleApplications: (cycleId: string, base?: string) =>
    apiJson<AdmissionApplicationDto[]>(
      `/api/v1/admissions/cycles/${encodeURIComponent(cycleId)}/applications`,
      undefined,
      base,
    ),
  publishMeritList: (
    cycleId: string,
    scores: Array<{ applicationId: string; examScore: number }>,
    base?: string,
  ) =>
    apiJson<MeritListPublishResultDto>(
      `/api/v1/admissions/cycles/${encodeURIComponent(cycleId)}/merit-list`,
      {
        method: 'POST',
        body: JSON.stringify({ scores }),
      },
      base,
    ),
  reserveSeatHold: (applicationId: string, overrideTtlMinutes?: number, base?: string) =>
    apiJson<SeatHoldDto>(
      `/api/v1/admissions/applications/${encodeURIComponent(applicationId)}/hold-seat`,
      {
        method: 'POST',
        body: JSON.stringify({ overrideTtlMinutes: overrideTtlMinutes ?? null }),
      },
      base,
    ),
  expireAndPromoteWaitlist: (cycleId: string, base?: string) =>
    apiJson<ExpireAndPromoteResultDto>(
      `/api/v1/admissions/cycles/${encodeURIComponent(cycleId)}/expire-and-promote`,
      { method: 'POST' },
      base,
    ),
  confirmAdmission: (applicationId: string, customStudentCode?: string, base?: string) =>
    apiJson<AdmissionConfirmationDto>(
      `/api/v1/admissions/applications/${encodeURIComponent(applicationId)}/confirm`,
      {
        method: 'POST',
        body: JSON.stringify({ customStudentCode: customStudentCode ?? null }),
      },
      base,
    ),
  getAttendanceOverview: (branchId?: string, base?: string) =>
    apiJson<AttendanceOverviewDto>(
      `/api/v1/attendance/overview${branchId ? `?branchId=${encodeURIComponent(branchId)}` : ''}`,
      undefined,
      base,
    ),
  markStudentAttendance: (
    payload: {
      branchId: string;
      academicSessionId: string;
      sectionId: string;
      subjectId?: string | null;
      attendanceDate: string;
      mode: string;
      isOfflineLanEntry: boolean;
      entries: Array<{ studentId: string; status: string; remarks?: string | null }>;
    },
    base?: string,
  ) =>
    apiJson<unknown>('/api/v1/attendance/students/mark', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  getStudentAttendanceSummary: (studentId: string, base?: string) =>
    apiJson<StudentAttendanceSummaryDto>(
      `/api/v1/attendance/students/${encodeURIComponent(studentId)}/summary`,
      undefined,
      base,
    ),
  requestAttendanceCorrection: (
    payload: { attendanceRecordId: string; requestedStatus: string; reason: string },
    base?: string,
  ) =>
    apiJson<AttendanceCorrectionListItemDto>('/api/v1/attendance/corrections', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  reviewAttendanceCorrection: (
    correctionId: string,
    payload: { approve: boolean; reviewNote: string },
    base?: string,
  ) =>
    apiJson<AttendanceCorrectionListItemDto>(
      `/api/v1/attendance/corrections/${encodeURIComponent(correctionId)}/review`,
      {
        method: 'POST',
        body: JSON.stringify(payload),
      },
      base,
    ),
  markStaffAttendance: (
    payload: {
      branchId: string;
      employeeId: string;
      attendanceDate: string;
      status: string;
      checkInUtc?: string | null;
      checkOutUtc?: string | null;
      remarks?: string | null;
    },
    base?: string,
  ) =>
    apiJson<StaffAttendanceListItemDto>('/api/v1/attendance/staff/mark', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  getExamsOverview: (branchId?: string, base?: string) =>
    apiJson<ExamsOverviewDto>(
      `/api/v1/exams/overview${branchId ? `?branchId=${encodeURIComponent(branchId)}` : ''}`,
      undefined,
      base,
    ),
  createGradingScale: (
    payload: {
      wingId: string;
      nameEn: string;
      nameBn: string;
      maxGpa: number;
      fourthSubjectBonusThreshold: number;
      bands: GradingBandDto[];
    },
    base?: string,
  ) =>
    apiJson<GradingScaleDto>('/api/v1/exams/grading-scales', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  createExamTerm: (
    payload: {
      branchId: string;
      wingId: string;
      academicSessionId: string;
      classId: string;
      code: string;
      nameEn: string;
      nameBn: string;
    },
    base?: string,
  ) =>
    apiJson<ExamTermListItemDto>('/api/v1/exams/terms', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  configureExamSubject: (
    examTermId: string,
    payload: {
      subjectId: string;
      pairGroupCode?: string | null;
      isFourthOptional: boolean;
      cqMax: number;
      cqPass: number;
      mcqMax: number;
      mcqPass: number;
      practicalMax: number;
      practicalPass: number;
      requiredStudyGapDays: number;
    },
    base?: string,
  ) =>
    apiJson<void>(`/api/v1/exams/terms/${encodeURIComponent(examTermId)}/subjects`, {
      method: 'PUT',
      body: JSON.stringify(payload),
    }, base),
  suggestExamRoutine: (
    examTermId: string,
    payload: {
      startDate: string;
      weeklyOffDays: string[];
      holidayDates: string[];
      startTime: string;
      endTime: string;
    },
    base?: string,
  ) =>
    apiJson<ExamRoutineListItemDto[]>(
      `/api/v1/exams/terms/${encodeURIComponent(examTermId)}/routine/suggest`,
      {
        method: 'POST',
        body: JSON.stringify(payload),
      },
      base,
    ),
  enterStudentMarks: (
    examTermId: string,
    payload: {
      studentId: string;
      subjectId: string;
      isAbsent: boolean;
      cqObtained: number;
      mcqObtained: number;
      practicalObtained: number;
    },
    base?: string,
  ) =>
    apiJson<void>(`/api/v1/exams/terms/${encodeURIComponent(examTermId)}/marks`, {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  verifyExamTerm: (examTermId: string, base?: string) =>
    apiJson<ExamTermListItemDto>(`/api/v1/exams/terms/${encodeURIComponent(examTermId)}/verify`, { method: 'POST' }, base),
  approveExamTerm: (examTermId: string, base?: string) =>
    apiJson<ExamTermListItemDto>(`/api/v1/exams/terms/${encodeURIComponent(examTermId)}/approve`, { method: 'POST' }, base),
  publishExamTerm: (examTermId: string, base?: string) =>
    apiJson<PublishedResultListItemDto[]>(`/api/v1/exams/terms/${encodeURIComponent(examTermId)}/publish`, { method: 'POST' }, base),
  getTimetableOverview: (branchId?: string, base?: string) =>
    apiJson<TimetableOverviewDto>(
      `/api/v1/timetable/overview${branchId ? `?branchId=${encodeURIComponent(branchId)}` : ''}`,
      undefined,
      base,
    ),
  createHoliday: (
    payload: { branchId: string; holidayDate: string; titleEn: string; titleBn: string },
    base?: string,
  ) =>
    apiJson<SchoolHolidayDto>('/api/v1/timetable/holidays', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  createShiftPeriod: (
    payload: {
      shiftId: string;
      periodNumber: number;
      labelEn: string;
      startTime: string;
      endTime: string;
      isBreak: boolean;
    },
    base?: string,
  ) =>
    apiJson<ShiftPeriodDto>('/api/v1/timetable/shift-periods', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  createClassroom: (
    payload: {
      branchId: string;
      buildingName: string;
      roomCode: string;
      roomType: string;
      capacity: number;
    },
    base?: string,
  ) =>
    apiJson<ClassroomDto>('/api/v1/timetable/classrooms', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  autoGenerateTimetable: (
    payload: {
      branchId: string;
      academicSessionId: string;
      shiftId: string;
      workingDays: string[];
      demands: Array<{
        sectionId: string;
        subjectId: string;
        teacherEmployeeId: string;
        weeklyPeriodsRequired: number;
        preferredRoomId?: string | null;
      }>;
      revisionSummary: string;
    },
    base?: string,
  ) =>
    apiJson<{ revisionNo: number; scheduledCount: number; unscheduledCount: number }>(
      '/api/v1/timetable/auto-generate',
      {
        method: 'POST',
        body: JSON.stringify(payload),
      },
      base,
    ),
  assignSubstitute: (
    payload: {
      timetableSlotId: string;
      substituteDate: string;
      substituteEmployeeId: string;
      reason: string;
    },
    base?: string,
  ) =>
    apiJson<SubstituteListItemDto>('/api/v1/timetable/substitutes', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  getAccountingOverview: (branchId?: string, base?: string) =>
    apiJson<AccountingOverviewDto>(
      `/api/v1/accounting/overview${branchId ? `?branchId=${encodeURIComponent(branchId)}` : ''}`,
      undefined,
      base,
    ),
  createFinancialYear: (payload: { code: string; startDate: string; endDate: string }, base?: string) =>
    apiJson<FinancialYearDto>('/api/v1/accounting/financial-years', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  closeFinancialYear: (financialYearId: string, base?: string) =>
    apiJson<FinancialYearDto>(`/api/v1/accounting/financial-years/${encodeURIComponent(financialYearId)}/close`, { method: 'POST' }, base),
  createAccount: (payload: { code: string; nameEn: string; nameBn: string; accountType: string }, base?: string) =>
    apiJson<AccountDto>('/api/v1/accounting/accounts', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  postJournalEntry: (
    payload: {
      branchId: string;
      wingId?: string | null;
      sourceType: string;
      sourceId: string;
      businessDate?: string | null;
      isSimulated: boolean;
      lines: Array<{ accountId: string; debit: number; credit: number }>;
    },
    base?: string,
  ) =>
    apiJson<JournalEntryListItemDto>('/api/v1/accounting/journals', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  closeCashDay: (
    payload: { branchId: string; businessDate: string; countedCashBdt: number; notes?: string | null },
    base?: string,
  ) =>
    apiJson<CashCloseDto>('/api/v1/accounting/cash-close', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  createExpenseVoucher: (
    payload: {
      branchId: string;
      expenseAccountId: string;
      paymentAccountId: string;
      amountBdt: number;
      description: string;
      businessDate?: string | null;
    },
    base?: string,
  ) =>
    apiJson<ExpenseVoucherListItemDto>('/api/v1/accounting/expenses', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  approveExpenseVoucher: (voucherId: string, approve: boolean, base?: string) =>
    apiJson<ExpenseVoucherListItemDto>(
      `/api/v1/accounting/expenses/${encodeURIComponent(voucherId)}/approve?approve=${approve}`,
      { method: 'POST' },
      base,
    ),
  getFeesOverview: (branchId?: string, base?: string) =>
    apiJson<FeesOverviewDto>(
      `/api/v1/fees/overview${branchId ? `?branchId=${encodeURIComponent(branchId)}` : ''}`,
      undefined,
      base,
    ),
  createFeeFormTemplate: (
    payload: {
      branchId: string;
      wingId: string;
      code: string;
      titleEn: string;
      titleBn: string;
      feeType: string;
      coaAccountId: string;
      minAmountBdt: number;
      maxAmountBdt: number;
      validFrom: string;
      validTo: string;
      fields: Array<{ key: string; labelEn: string; labelBn: string; fieldType: string; required: boolean; options?: string[] | null }>;
    },
    base?: string,
  ) =>
    apiJson<FeeFormTemplateDto>('/api/v1/fees/forms', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  generateStudentFeeSchedule: (
    payload: {
      branchId: string;
      enrollmentId: string;
      cohortCode: string;
      sessionYear: number;
      sessionStartMonth: number;
      sessionEndMonth: number;
      admissionMonth: number;
      midYearBillingMode: string;
      admissionFeeBdt: number;
      monthlyTuitionBdt: number;
    },
    base?: string,
  ) =>
    apiJson<unknown[]>('/api/v1/fees/schedules/generate', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  checkoutFees: (
    payload: {
      branchId: string;
      studentId: string;
      enrollmentId: string;
      idempotencyKey: string;
      paymentChannel: string;
      scheduleIds: string[];
      advanceTopUpBdt: number;
      isSimulated: boolean;
    },
    base?: string,
  ) =>
    apiJson<FeeCheckoutResultDto>('/api/v1/fees/checkout', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  createDoublePaymentCase: (
    payload: {
      branchId: string;
      studentId: string;
      enrollmentId: string;
      originalReceiptNumber: string;
      overpaymentAmountBdt: number;
    },
    base?: string,
  ) =>
    apiJson<DoublePaymentCaseDto>('/api/v1/fees/double-payments', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  resolveDoublePayment: (caseId: string, payload: { resolutionMode: string; isBranchOffline: boolean }, base?: string) =>
    apiJson<DoublePaymentResolutionDto>(`/api/v1/fees/double-payments/${encodeURIComponent(caseId)}/resolve`, {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  verifyOfflineCashback: (caseId: string, fourDigitCode: string, base?: string) =>
    apiJson<DoublePaymentResolutionDto>(`/api/v1/fees/double-payments/${encodeURIComponent(caseId)}/verify-cashback`, {
      method: 'POST',
      body: JSON.stringify({ fourDigitCode }),
    }, base),
  getHrOverview: (branchId?: string, base?: string) =>
    apiJson<HrOverviewDto>(
      `/api/v1/hr/overview${branchId ? `?branchId=${encodeURIComponent(branchId)}` : ''}`,
      undefined,
      base,
    ),
  createEmploymentContract: (
    payload: {
      branchId: string;
      employeeId: string;
      effectiveFrom: string;
      basicSalaryBdt: number;
      mpoShareBdt: number;
      institutionalShareBdt: number;
      houseRentBdt: number;
      medicalAllowanceBdt: number;
      providentFundBdt: number;
      loanInstallmentBdt: number;
      defaultPayoutMethod: string;
      payoutChannel: string;
      payoutAccountNumber?: string | null;
    },
    base?: string,
  ) =>
    apiJson<unknown>('/api/v1/hr/contracts', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  createLeaveType: (
    payload: { code: string; nameEn: string; nameBn: string; annualQuotaDays: number; isPaid: boolean },
    base?: string,
  ) =>
    apiJson<LeaveTypeDto>('/api/v1/hr/leave-types', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  allocateLeaveBalance: (
    payload: { employeeId: string; leaveTypeId: string; yearNumber: number; allocatedDays: number },
    base?: string,
  ) =>
    apiJson<unknown>('/api/v1/hr/leave-balances', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  createLeaveRequest: (
    payload: {
      branchId: string;
      employeeId: string;
      leaveTypeId: string;
      fromDate: string;
      toDate: string;
      totalDays: number;
      reason: string;
    },
    base?: string,
  ) =>
    apiJson<unknown>('/api/v1/hr/leaves', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  decideLeaveRequest: (leaveRequestId: string, approve: boolean, base?: string) =>
    apiJson<unknown>(`/api/v1/hr/leaves/${encodeURIComponent(leaveRequestId)}/decision`, {
      method: 'POST',
      body: JSON.stringify({ approve }),
    }, base),
  setEmployeePayoutPin: (employeeId: string, pin: string, base?: string) =>
    apiJson<unknown>(`/api/v1/hr/employees/${encodeURIComponent(employeeId)}/payout-pin`, {
      method: 'POST',
      body: JSON.stringify({ pin }),
    }, base),
  createIncentive: (
    payload: { branchId: string; employeeId: string; incentiveType: string; description: string; amountBdt: number },
    base?: string,
  ) =>
    apiJson<IncentiveListItemDto>('/api/v1/hr/incentives', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  createPayrollRun: (
    payload: {
      branchId: string;
      payrollYear: number;
      payrollMonth: number;
      totalMonthDays: number;
      employees: Array<{
        employeeId: string;
        workedDays: number;
        extraClassAllowanceBdt: number;
        latePenaltyDeductionBdt: number;
      }>;
    },
    base?: string,
  ) =>
    apiJson<PayrollRunSummaryDto>('/api/v1/hr/payroll-runs', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  approvePayrollRun: (runId: string, base?: string) =>
    apiJson<PayrollRunSummaryDto>(`/api/v1/hr/payroll-runs/${encodeURIComponent(runId)}/approve`, { method: 'POST' }, base),
  paySalaryCash: (itemId: string, employeePin: string, idempotencyKey?: string, base?: string) =>
    apiJson<unknown>(`/api/v1/hr/payroll-items/${encodeURIComponent(itemId)}/pay-cash`, {
      method: 'POST',
      body: JSON.stringify({ employeePin, idempotencyKey: idempotencyKey ?? null }),
    }, base),
  paySalaryDigital: (itemId: string, providerCode: string, idempotencyKey?: string, base?: string) =>
    apiJson<unknown>(`/api/v1/hr/payroll-items/${encodeURIComponent(itemId)}/pay-digital`, {
      method: 'POST',
      body: JSON.stringify({ providerCode, idempotencyKey: idempotencyKey ?? null }),
    }, base),
  getTransportOverview: (branchId?: string, base?: string) =>
    apiJson<TransportOverviewDto>(`/api/v1/transport/overview${branchId ? `?branchId=${encodeURIComponent(branchId)}` : ''}`, undefined, base),
  createVehicle: (
    payload: { branchId: string; registrationNo: string; vehicleType: string; seatCapacity: number; fitnessExpiry: string },
    base?: string,
  ) =>
    apiJson<VehicleDto>('/api/v1/transport/vehicles', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  createDriver: (
    payload: {
      branchId: string;
      employeeId?: string | null;
      fullNameEn: string;
      fullNameBn: string;
      phoneE164: string;
      licenseNo: string;
      licenseExpiry: string;
    },
    base?: string,
  ) =>
    apiJson<DriverDto>('/api/v1/transport/drivers', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  createTransportRoute: (
    payload: {
      branchId: string;
      code: string;
      nameEn: string;
      nameBn: string;
      vehicleId: string;
      driverId: string;
      monthlyFeeBdt: number;
      stops: RouteStopInput[];
    },
    base?: string,
  ) =>
    apiJson<RouteDto>('/api/v1/transport/routes', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  assignStudentTransport: (
    payload: {
      branchId: string;
      studentId: string;
      enrollmentId: string;
      routeId: string;
      stopId: string;
      effectiveFrom: string;
    },
    base?: string,
  ) =>
    apiJson<unknown>('/api/v1/transport/assignments', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  generateTransportInvoices: (payload: { branchId: string; billingYearMonth: string }, base?: string) =>
    apiJson<TransportInvoiceBatchResultDto>('/api/v1/transport/invoices/generate', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  recordVehicleExpense: (
    payload: {
      branchId: string;
      vehicleId: string;
      expenseAccountId: string;
      paymentAccountId: string;
      expenseCategory: string;
      amountBdt: number;
      odometerKm: number;
      expenseDate: string;
      notes: string;
    },
    base?: string,
  ) =>
    apiJson<unknown>('/api/v1/transport/expenses', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  publishNotice: (
    payload: {
      branchId?: string | null;
      titleEn: string;
      titleBn: string;
      bodyEn: string;
      bodyBn: string;
      audienceScope: string;
      isPinned?: boolean;
    },
    base?: string,
  ) =>
    apiJson<NoticeDto>('/api/v1/comms/notices', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  registerSyncNode: (branchId: string, nodeName: string, base?: string) =>
    apiJson<RegisteredBranchNodeDto>('/api/v1/sync/nodes', {
      method: 'POST',
      body: JSON.stringify({ branchId, nodeName }),
    }, base),
  runFailoverDrill: (
    payload: {
      branchId: string;
      oldPrimaryNode: string;
      promotedStandbyNode: string;
      witnessQuorumOk: boolean;
      oldPrimaryFenced: boolean;
      standbyLsnCaughtUp: boolean;
      centralMaxSerial: number;
    },
    base?: string,
  ) =>
    apiJson<FailoverDrillResultDto>('/api/v1/sync/failover/drill', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  getDemoStatus: (base?: string) =>
    apiJson<DemoModeStatusDto>('/api/v1/demo/status', undefined, base),
  initDemoWorkspace: (workspaceCode?: string | null, base?: string) =>
    apiJson<DemoWorkspaceInfoDto>('/api/v1/demo/workspace/init', {
      method: 'POST',
      body: JSON.stringify({ workspaceCode: workspaceCode ?? null }),
    }, base),
  resetDemoWorkspace: (workspaceCode?: string | null, base?: string) =>
    apiJson<DemoWorkspaceInfoDto>('/api/v1/demo/workspace/reset', {
      method: 'POST',
      body: JSON.stringify({ workspaceCode: workspaceCode ?? null }),
    }, base),
  demoSignUp: (payload: DemoSignUpRequest, base?: string) =>
    apiJson<DemoSignUpResponse>('/api/v1/demo/signup', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  completeOnboardingTour: (base?: string) =>
    apiJson<void>('/api/v1/help/onboarding/complete', { method: 'POST' }, base),
  getParentPortal: (base?: string) =>
    apiJson<ParentPortalWorkspaceDto>('/api/v1/portal/parent', undefined, base),
  payFeeFromParentPortal: (payload: PayStudentFeeFromPortalRequest, base?: string) =>
    apiJson<PayStudentFeeFromPortalResponse>('/api/v1/portal/parent/pay-fee', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  getStudentPortal: (base?: string) =>
    apiJson<ParentPortalWorkspaceDto>('/api/v1/portal/student', undefined, base),
  getTeacherPortal: (base?: string) =>
    apiJson<TeacherPortalWorkspaceDto>('/api/v1/portal/teacher', undefined, base),
  getSuperAdminRolePolicy: (base?: string) =>
    apiJson<RolePolicyMatrixDto>('/api/v1/superadmin/role-policy', undefined, base),
  toggleRolePolicyFeature: (roleCode: string, featureCode: string, isEnabled: boolean, base?: string) =>
    apiJson<RolePolicyMatrixDto>('/api/v1/superadmin/role-policy/feature', {
      method: 'PUT',
      body: JSON.stringify({ roleCode, featureCode, isEnabled }),
    }, base),
  batchUpdateRolePolicy: (toggles: Array<{ roleCode: string; featureCode: string; isEnabled: boolean }>, base?: string) =>
    apiJson<RolePolicyMatrixDto>('/api/v1/superadmin/role-policy/batch', {
      method: 'PUT',
      body: JSON.stringify({ toggles }),
    }, base),
  lockRolePolicy: (base?: string) =>
    apiJson<SignedPolicyLockDto>('/api/v1/superadmin/role-policy/lock', { method: 'POST' }, base),
  unlockRolePolicy: (base?: string) =>
    apiJson<SignedPolicyLockDto>('/api/v1/superadmin/role-policy/unlock', { method: 'POST' }, base),
  getOperationsOverview: (branchId?: string, base?: string) =>
    apiJson<SchoolOperationsOverviewDto>(
      `/api/v1/operations/overview${branchId ? `?branchId=${encodeURIComponent(branchId)}` : ''}`,
      undefined,
      base,
    ),
  createHomework: (
    payload: {
      branchId: string;
      sectionId: string;
      subjectId?: string | null;
      titleEn: string;
      titleBn: string;
      instructions: string;
      dueDate: string;
    },
    base?: string,
  ) =>
    apiJson<HomeworkAssignmentDto>('/api/v1/operations/homework', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  submitHomework: (assignmentId: string, payload: { studentId: string; submissionNote?: string | null }, base?: string) =>
    apiJson<{ id: string; assignmentId: string; studentId: string; status: string }>(
      `/api/v1/operations/homework/${encodeURIComponent(assignmentId)}/submit`,
      { method: 'POST', body: JSON.stringify(payload) },
      base,
    ),
  createLessonPlan: (
    payload: {
      branchId: string;
      sectionId: string;
      subjectId?: string | null;
      topicTitle: string;
      plannedDate: string;
      completionPercent: number;
      notes?: string | null;
    },
    base?: string,
  ) =>
    apiJson<LessonPlanDto>('/api/v1/operations/lesson-plans', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  updateLessonPlanProgress: (lessonPlanId: string, payload: { completionPercent: number; notes?: string | null }, base?: string) =>
    apiJson<LessonPlanDto>(`/api/v1/operations/lesson-plans/${encodeURIComponent(lessonPlanId)}`, {
      method: 'PUT',
      body: JSON.stringify(payload),
    }, base),
  createBehaviorRemark: (
    payload: { branchId: string; studentId: string; category: string; remarkText: string },
    base?: string,
  ) =>
    apiJson<StudentBehaviorRemarkDto>('/api/v1/operations/behavior-remarks', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  createStudentLeave: (
    payload: { studentId: string; fromDate: string; toDate: string; reason: string },
    base?: string,
  ) =>
    apiJson<StudentLeaveApplicationDto>('/api/v1/operations/student-leaves', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  decideStudentLeave: (leaveId: string, decision: 'Approved' | 'Rejected', base?: string) =>
    apiJson<StudentLeaveApplicationDto>(
      `/api/v1/operations/student-leaves/${encodeURIComponent(leaveId)}/decision`,
      { method: 'POST', body: JSON.stringify({ decision }) },
      base,
    ),
  listDirectMessages: (studentId: string, base?: string) =>
    apiJson<DirectMessageDto[]>(
      `/api/v1/operations/direct-messages?studentId=${encodeURIComponent(studentId)}`,
      undefined,
      base,
    ),
  sendDirectMessage: (payload: { studentId: string; messageBody: string }, base?: string) =>
    apiJson<DirectMessageDto>('/api/v1/operations/direct-messages', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  checkInVisitor: (
    payload: { branchId: string; visitorName: string; purpose: string; hostName: string },
    base?: string,
  ) =>
    apiJson<VisitorGatePassDto>('/api/v1/operations/visitor-passes', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  checkOutVisitor: (passId: string, base?: string) =>
    apiJson<VisitorGatePassDto>(
      `/api/v1/operations/visitor-passes/${encodeURIComponent(passId)}/checkout`,
      { method: 'POST' },
      base,
    ),
  adjustFeeSchedule: (
    scheduleId: string,
    payload: { adjustmentType: 'Discount' | 'LateFine'; amountBdt: number; reason: string },
    base?: string,
  ) =>
    apiJson<FeeScheduleAdjustmentResultDto>(
      `/api/v1/fees/schedules/${encodeURIComponent(scheduleId)}/adjustment`,
      { method: 'POST', body: JSON.stringify(payload) },
      base,
    ),
  getFeeAging: (branchId?: string, base?: string) =>
    apiJson<FeeAgingReportDto>(
      `/api/v1/fees/aging${branchId ? `?branchId=${encodeURIComponent(branchId)}` : ''}`,
      undefined,
      base,
    ),
  sendFeeReminders: (
    payload: { branchId: string; scheduleIds?: string[] | null; customMessage?: string | null },
    base?: string,
  ) =>
    apiJson<SendFeeRemindersResponse>('/api/v1/fees/defaulters/remind', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  getAttendancePayrollPreview: (branchId: string, year: number, month: number, base?: string) =>
    apiJson<AttendancePayrollPreviewDto>(
      `/api/v1/hr/payroll/attendance-preview?branchId=${encodeURIComponent(branchId)}&year=${year}&month=${month}`,
      undefined,
      base,
    ),
  createStaffLoan: (
    payload: { branchId: string; employeeId: string; principalBdt: number; monthlyInstallmentBdt: number; reason: string },
    base?: string,
  ) =>
    apiJson<StaffLoanDto>('/api/v1/hr/loans', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  getMyLeaveTypes: (base?: string) =>
    apiJson<LeaveTypeDto[]>('/api/v1/hr/my-leave-types', undefined, base),
  getMyLeaves: (base?: string) =>
    apiJson<LeaveRequestListItemDto[]>('/api/v1/hr/my-leaves', undefined, base),
  submitMyLeave: (
    payload: { leaveTypeId: string; fromDate: string; toDate: string; reason: string },
    base?: string,
  ) =>
    apiJson<{ id: string; status: string }>('/api/v1/hr/my-leaves', {
      method: 'POST',
      body: JSON.stringify(payload),
    }, base),
  getBranchComparison: (base?: string) =>
    apiJson<BranchComparisonReportDto>('/api/v1/reports/branch-comparison', undefined, base),
  getStudentIdCardPdfUrl: (studentId: string, base?: string) =>
    `${normalizeApiBaseUrl(base)}/api/v1/people/students/${encodeURIComponent(studentId)}/id-card.pdf`,
  getExamTabulationPdfUrl: (examTermId: string, base?: string) =>
    `${normalizeApiBaseUrl(base)}/api/v1/exams/terms/${encodeURIComponent(examTermId)}/tabulation-sheet.pdf`,
  getMpoSplitCsvUrl: (runId: string, base?: string) =>
    `${normalizeApiBaseUrl(base)}/api/v1/hr/payroll-runs/${encodeURIComponent(runId)}/mpo-split.csv`,
};
