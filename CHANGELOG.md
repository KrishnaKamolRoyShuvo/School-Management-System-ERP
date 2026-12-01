# Changelog

All notable changes to this project are documented in this file.

## [Unreleased]

### Added — Phase P18 (Pilot Rollout, Login UX Polish & Complete Mastery Curriculum — Stage 1 Complete)
- Replaced initial planning `README.md` with top-loaded quick-start, bootstrap/2FA authentication, module map, and build-time stripping documentation.
- Added prominent header **Sign In** / **লগইন** button (`header-signin-btn`) and active user badge (`header-user-badge`) in `apps/web/src/App.tsx`.
- Completed local pilot rollout runbooks (`PILOT_BRANCH_DEPLOYMENT_RUNBOOK.md`, `DATA_MIGRATION_CHECKLIST.md`, `ACCOUNTANT_COA_SIGNOFF_CHECKLIST.md`) and full `P0`–`P18` mastery curriculum (`docs/learning/00_COMPLETE_MASTERY_CURRICULUM.md`).

### Added — Phase P17 (Autonomous Security, Layout, Concurrency & 10,000-Student Load Audit)
- Added `P17SecurityAuditMatrixTests` (`SEC_N01..N12` real PG16 negative security suite covering unauthenticated blocks, forged JWT rejection, brute-force lockout, cross-branch isolation, vertical privilege escalation, SQL/CSV/prompt injection neutralization, tampered ECDSA licenses, security headers, DB immutability triggers, and DR counter-jump/upgrade guards).
- Added `P17TenThousandStudentLoadTests` seeding 10,000 real students, 10,000 enrollments across 200 sections, 10,000 attendance records, and 10,000 fee schedules via PostgreSQL binary `COPY` and verifying exact dashboard aggregates + 60 concurrent mixed reads with 0 failures and sub-500ms p95 latency.
- Extended `deployment/scripts/load-test.k6.js` with `ten_k_executive_reports`, added `deployment/scripts/owasp-zap-baseline.sh`, and added `tests/e2e/p17-bilingual-responsive-audit.spec.ts` auditing Desktop/Mobile × EN/BN × Light/Dark WCAG 2.1 AA and Bangla overflow.

### Added — Phase P16 (Backup, Disaster Recovery, Retention & Ops + Full-Stack Audit)
- Added Phase P16 PostgreSQL schema (`database/schema/16_p16_backup_dr_and_ops.sql`) for `core.backup_snapshots`, `core.restore_drills`, and `core.ops_upgrade_drills`, plus `PermissionCodes.OpsView` and `PermissionCodes.OpsManage`.
- Implemented `NumberCounterJumpPolicy` (`>= +1000` serial jump), `CentralFirstUpgradePolicy`, `BackupIntegrityHelper`, `OpsAndDrService`, and `OpsController` (`/api/v1/ops/*`) with encrypted cloud-synced backups, SHA-256 restore drills, 120-day chat retention purge, and Vault audit logging.
- Fixed full-stack audit bugs: typed `NpgsqlParameter` `Uuid` casts in `PeopleService.ListStudentsAsync` and `SuperAdminControlPlaneService`, empty-body JSON parse protection in `apiJson`, `SameSite=Lax` session cookies, First-Time Bootstrap UI, and live data + non-technical error handling across web tabs.
- Added `OpsDomainTests` (including FsCheck 100-case property tests), `P16OpsAndDrTests` (real PG16), WCAG 2.1 AA checks on `nav-ops`, and `p16-full-functionality-audit.spec.ts` asserting 0 HTTP 500s across all tabs.

### Added — Phase P15 (Interactive Visual Dashboards & Reconciliation Reports)
- Added `PermissionCodes.ReportsView` (`reports.view`) and `PermissionCodes.ReportsExport` (`reports.export`) seeded for `SuperAdmin`, `Owner`, `InstitutionAdmin`, and `BranchAdmin`.
- Implemented `CsvFormulaSanitizer` (OWASP CSV formula-injection protection + RFC-4180 quoting), `DashboardMetricsCalculator`, `ReportingService`, `BanglaReceiptPdfGenerator.GenerateExecutiveReportPdf(...)`, and `ReportsController` (`/api/v1/reports/dashboard`, `/ledger`, `/ledger.csv`, `/executive.pdf`) with Vault audit logging (`REPORT_EXPORTED_CSV`, `REPORT_EXPORTED_PDF`).
- Added bilingual Light/Dark **Reports & Charts** web tab (`nav-reports`, `reports-panel`), FsCheck CSV-injection property tests, real PG16 integration tests, and Playwright WCAG 2.1 AA coverage.

### Added — Phase P14 (Targeted Notices, Rate-Limited Notifications, Portals, Zero-Leak v1 Chatbot & Mobile Cache)
- Added Phase P14 PostgreSQL schema (`database/schema/15_p14_comms_portals_and_chatbot.sql`) for `comms.notices`, `comms.notification_deliveries`, `comms.chat_threads`, and `comms.chat_messages`, plus `Teacher`, `Student`, `Guardian`, and `Staff` portal roles.
- Implemented `NotificationRateAndQuietHoursPolicy`, `NoticeAudienceEvaluator`, `ZeroLeakChatbotGuard`, `CommsAndPortalService`, and `CommsController` (`/api/v1/comms/*`) with role-targeted notices, hourly rate ceilings (`429`), caller-scoped portals, prompt-injection blocking, cross-user thread isolation (`404`), and 120-day inactive chat purge.
- Added HTTPS enforcement and WebCrypto `AES-GCM` read-only offline snapshot caching in `apps/mobile/src/offlineCache.ts` and `apps/mobile/App.tsx`.
- Added bilingual Light/Dark **Notices & Portal** web tab (`nav-comms`, `comms-panel`), FsCheck chatbot red-team property tests, and real PG16 integration tests.

### Added — Phase P13 (Multi-Node Sync, Failover & 7-Day Offline Lock)
- Added Phase P13 PostgreSQL schema (`database/schema/14_p13_sync_and_failover.sql`) for `sync.branch_nodes`, `sync.cross_branch_transfer_handshakes`, and `sync.failover_drills`, plus `pg_advisory_xact_lock` idempotency hardening in `OutboxSyncCoordinator`.
- Implemented `MoneyLockPolicy`, `ClockDriftPolicy`, `PatroniFailoverEvaluator`, `SyncService`, `MoneyLockMiddleware`, `SyncController` (`/api/v1/sync/*`), and `docker/patroni-two-node.yml` (Main + Standby + Witness HA reference).
- Enforced AES-256-GCM + HMAC-SHA256 signed sync batches, instant node key revocation (`403 NODE_KEY_REVOKED`), >5-minute clock drift alert jobs, One-Owner conflict resolution, cross-branch transfer completion, and Day-7 `MONEY_LOCK` with automatic sync-clear.
- Added bilingual Light/Dark **Sync & Failover** web tab (`nav-sync`, `sync-panel`), FsCheck offline-lock property tests, real PG16 integration tests, and 20-way parallel duplicate sync push concurrency tests.

### Added — Phase P12 (Transport Fleet, Capacity Guard, Monthly Invoicing & Expenses)
- Added Phase P12 PostgreSQL schema (`database/schema/13_p12_transport.sql`) with `transport.vehicles`, `transport.drivers`, `transport.routes`, `transport.route_stops`, `transport.student_assignments` (with seat-capacity trigger `VEHICLE_CAPACITY_EXCEEDED` and 1-active-assignment unique index), `transport.vehicle_expenses`, and idempotent monthly `TRANSPORT` fee schedule index.
- Implemented `TransportFareAndCapacityEvaluator`, `TransportService`, and `TransportController` (`/api/v1/transport/*`) plugged into `P11.5` ECDSA licensing (`TRANSPORT`) and MSBuild/Vite build-time stripping (`-p:IncludeTransport=false`).
- Added bilingual Light/Dark **Transport** web tab (`nav-transport`, `transport-panel`), FsCheck fare/capacity property tests, real PG16 integration tests, and 15-way parallel 3-seat microbus capacity concurrency tests.

### Added — Phase P11.5 (Basic Admin Panel, ECDSA Module Licensing & Build-Time Stripping)
- Added Phase P11.5 PostgreSQL schema (`database/schema/12_p11_5_basic_admin_and_licensing.sql`) for `core.license_entitlements`, `core.basic_admin_module_settings`, and the `security.enforce_no_superadmin_permission_leak` trigger (`SUPERADMIN_PERMISSION_LOCKED`).
- Implemented `EcdsaLicenseCryptoService` (ECDSA P-256 asymmetric signing/verification), `ModuleEntitlementMiddleware`, and `BasicAdminAndLicenseService` + `BasicAdminController` (`/api/v1/admin/*`) plus Super Admin license issuance/installation (`/api/v1/superadmin/license*`).
- Added deterministic MSBuild (`-p:Include*=false`) and Vite (`VITE_ENABLED_MODULES`) build-time module stripping without touching core security/auth pipelines.
- Added bilingual Light/Dark **Admin Settings** web tab (`nav-admin`, `admin-panel`), FsCheck licensing property tests, and real PG16 integration tests for licensing, tamper detection, anti-escalation triggers, and live license upgrades.

### Added — Phase P11 (HR, Leave & PIN-Protected Payroll)
- Added Phase P11 PostgreSQL schema (`database/schema/11_p11_hr_and_payroll.sql`) for `employment_contracts`, `leave_types`, `leave_balances`, `leave_requests`, `employee_payout_pins`, `payroll_runs`, `payroll_items` (immutable after approval via DB trigger), `employee_incentives` (`INV-10` double-pay trigger), and `salary_payments` (`INV-09` unique constraint).
- Implemented `PayrollCalculationEngine`, `PayoutPinPolicy`, `SimulatedDigitalPayoutProvider` (`SIM_BEFTN`, `SIM_BKASH`, `SIM_NAGAD`), `HrPayrollService` (`/api/v1/hr/*`), and bilingual QR-signed Payslip PDFs (`BanglaReceiptPdfGenerator.GeneratePayslipPdf`).
- Enforced AES-GCM encrypted payout details, persistent 5-attempt counter PIN lockout with HR reset, bundled anytime incentives, and 2-approver digital Bulk Pay (keeping `CASH` items pending).
- Added bilingual Light/Dark **HR & Payroll** web tab, FsCheck pro-rata/net-pay property tests, real PG16 integration tests, and 20-way parallel `INV-09`/`INV-10` cash payout concurrency tests.

### Added — Phase P10 (Dynamic Fee Forms, Whole-Year Checkout, Anti-Fraud Cashback & Security CI)
- Added unified `npm run verify` command and parallel CI `security-scan` job (Gitleaks secret scan, Trivy CVE scan, Semgrep OSS OWASP Top-10 SAST).
- Added Phase P10 PostgreSQL schema (`database/schema/10_p10_fees_forms_and_cashback.sql`) for `fee_form_templates`, `fee_payments`, and `double_payment_cases`.
- Implemented `DynamicFeeFormValidator`, `MidYearFeeScheduleGenerator`, `CashbackCodePolicy`, and `FeeService` (`/api/v1/fees/*`) with XSS-safe dynamic fee forms, mid-year billing, `INV-13` one-time Admission Fee checkout, QR-signed Bangla receipt PDFs, and 3-way double-payment resolution (`NextMonthCredit`, offline-resilient `OnlineCashback`, and SHA-256 hashed 4-digit `OfflineCounterCashback`).
- Added bilingual Light/Dark **Fees & Billing** web tab, FsCheck schedule property tests, `CrossModuleGoldenPathTests` (`P2 -> P10 -> P9` on one PG16 DB), and 20-way `INV-13` concurrency tests.

### Added — Phase P9 (Double-Entry Cash-Basis Accounting Core)
- Added Phase P9 PostgreSQL schema (`database/schema/09_p9_accounting_core.sql`) for `financial_years`, `cash_closes`, `deletion_requests`, immutable `deletion_archive`, and `expense_vouchers`.
- Implemented `AccountingService` & `AccountingController` (`/api/v1/accounting/*`) with `NumberHold`/`NumberCounter` wiring, closed-financial-year guard, strict yesterday-closed cash gate, immediate Branch Admin + 6h Owner cash mismatch alert jobs, Maker-Checker expenses, Trial Balance, and 2-approver contra-journal deletion reversals.
- Added bilingual Light/Dark **Accounting** web tab, FsCheck balance property tests, real PostgreSQL integration tests, and 30-way parallel journal posting concurrency tests.

### Added — Phase P8 (Smart Class Timetable)
- Added Phase P8 PostgreSQL schema (`database/schema/08_p8_smart_timetable.sql`) for `core.school_holidays`, `academics.shift_periods`, `academics.classrooms`, `academics.timetable_slots` (with 3 zero-clash partial unique indexes), `academics.substitute_assignments`, and `academics.timetable_revisions`.
- Implemented `ClassTimetableAutoSuggester` and `TimetableService` (`/api/v1/timetable/*`) with break-period exclusion, Vault-audited timetable revisions, holiday-blocked & availability-checked substitute assignments, and advisory-locked concurrency safety.
- Added bilingual Light/Dark **Timetable** web tab, FsCheck zero-clash property tests, real PostgreSQL integration tests, and 20-way substitute assignment concurrency tests.

### Added — Phase P7 (Exams, Smart Study-Gap Routine Auto-Suggester & Results)
- Added Phase P7 PostgreSQL schema (`database/schema/07_p7_exams_and_results.sql`) for configurable `grading_scales`, `grading_scale_bands`, `exam_terms`, `exam_subject_configs`, `exam_routine_entries`, `student_marks`, and `published_results`.
- Implemented `ExamRoutineAutoSuggester` (skipping weekly off days & holidays while honoring per-subject study gaps), `ExamResultEvaluator` (CQ/MCQ/Practical component pass, paired-paper pass, 4th-subject GPA bonus), `ExamPublishGuard` (Verify -> Approve -> Publish + grading-scale gate), and `BanglaExamDocumentPdfGenerator` (QR-signed Bangla Report Card & Admit Card PDFs).
- Added `/api/v1/exams/*` endpoints, bilingual Light/Dark **Exams & Results** web tab, FsCheck property tests, real PostgreSQL integration tests, and 15-way parallel exam publish concurrency tests.

### Added — Phase P6 (Student & Staff Attendance)
- Added Phase P6 PostgreSQL schema (`database/schema/06_p6_attendance.sql`) for Daily & SubjectWise student attendance sessions, immutable `original_status` student attendance records, Maker-Checker correction requests, and staff attendance logs.
- Implemented `AttendanceService` & `AttendanceController` (`/api/v1/attendance/*`) with teacher assignment checks, advisory-locked upsert concurrency safety, atomic `SEND_ABSENCE_NOTIFICATION` job enqueueing in `core.job_records`, self-approval-blocked correction reviews + Vault audit logs, and staff attendance tracking.
- Added bilingual Light/Dark **Attendance** web tab, FsCheck summary property tests, real PostgreSQL integration tests, and 20-way concurrent attendance submission tests.

### Added — Phase P5 (Student Lifecycle, Clearance & Idempotent CSV/Excel Import)
- Added Phase P5 PostgreSQL schema (`database/schema/05_p5_lifecycle_and_import.sql`) for configurable `student_id_configs`/`counters`, idempotent `promotion_batches`, `student_transfers`, `tc_withdrawals`, and `import_batches`/`import_batch_rows`.
- Implemented `StudentIdFormatter`, `TcClearanceEvaluator`, `DuplicatePersonDetector`, RFC-4180 `TabularImportParser`, and `StudentLifecycleService` with atomic Student ID allocation, idempotent session rollover, capacity-locked section/branch transfers, Vault-audited TC clearance/overrides, and Dry-Run + Idempotent Commit CSV import.
- Added `/api/v1/lifecycle/*` API endpoints, bilingual **Lifecycle & Import** web preview UI, FsCheck property tests, real PostgreSQL integration tests, and 25-way ID / 20-way transfer concurrency tests.

### Added — Phase P4 (Concurrency-Safe Admission & Merit-List Engine)
- Added Phase P4 PostgreSQL schema (`database/schema/04_p4_admission_engine.sql`) with `admission_cycles`, `applications`, `seat_holds`, `guardian_onboarding_codes`, blind-index duplicate-application protection, and `trg_prevent_admission_seat_overbooking`.
- Implemented `AdmissionEligibilityEvaluator`, deterministic `MeritListRanker`, and `AdmissionService` (`pg_advisory_xact_lock` + `FOR UPDATE` seat holds, stale-hold expiry + waitlist promotion, idempotent confirmation, sibling guardian matching, and SHA-256 hashed expiring onboarding codes).
- Added Admission API endpoints (`/api/v1/admissions/*`), bilingual Light/Dark Admissions web portal tab, FsCheck property tests, real PostgreSQL integration tests, and 50-way seat-storm (`CON-01`) + 15-way confirmation-storm (`CON-02`) concurrency tests.

### Added — Phase P3 (People, Guardians, Secure Uploads & Class 9–12 Academic Structure)
- Added Phase P3 PostgreSQL schema (`database/schema/03_p3_people_and_academics.sql`) with `people` and `academics` tables, `trg_max_two_active_guardians`, `ux_one_active_enrollment_per_session`, and blind-hash unique PII indexes.
- Implemented `PeopleService` (AES-256-GCM encrypted NID/BCN + HMAC blind-index duplicate detection, max-2 guardian links with legal guardian replacement, audited 5 Guardian Access Flags, employee profiles, magic-byte validated private document upload/download) and `AcademicsService` (sessions, classes 1–12, shifts, sections, enrollments, and configurable Class 9–12 group change).
- Added P3 Web UI tab and full Unit, Real PostgreSQL 16 Security, and Concurrency test suites.

### Added — Phase P2 (Foundation, 2FA Auth, Super Admin Control Plane & Security Vault)
- Added Phase P2 PostgreSQL schema (`database/schema/02_p2_foundation_and_security.sql`) for institutions, wings, 4-letter branches, feature switches, Maker-Checker approval rules, encrypted integration configs, 2FA user accounts, unified Web/Mobile sessions, and onboarding states.
- Implemented `Pbkdf2PasswordHasher`, `Rfc6238TotpService` (offline 6-digit TOTP), `AesGcmFieldEncryptionService`, `JwtTokenService` (with single-use refresh token rotation & replay family revocation), `FoundationBootstrapService`, `SuperAdminControlPlaneService`, and `HelpSearchService` (3-tier `pg_trgm`).
- Added Web UI navigation shell for Diagnostics, Bilingual 3-Tier Help Search, 2FA Login, Super Admin Control Plane, Branch Directory, and Step-Up Security Vault + Integrity Verifier.

### Added — Phase P1 (Database Triggers, Technical Spikes & Full Autonomous Testing Stack)
- Added Stage-1 PostgreSQL 16 DDL (`database/schema/01_stage1_foundation_and_invariants.sql`) with `DEFERRABLE INITIALLY DEFERRED` double-entry balance triggers (`INV-01`), immutability triggers (`INV-02`, `D-043`), single-paid-Admission-Fee partial unique index (`INV-13`), `pg_trgm` 3-tier fuzzy Bangla/English search, and `FOR UPDATE SKIP LOCKED` job queues.
- Implemented and verified all 4 technical spikes: `BanglaReceiptPdfGenerator` (`QuestPDF` HarfBuzz/SkiaSharp + `QRCoder` HMAC QR + bundled OFL `NotoSansBengali.ttf`), `PostgresDurableJobQueue`, `OutboxSyncCoordinator` (One-Owner conflict queue + post-restore counter jump), and `TamperEvidentVaultService` (`AES-256-GCM` + `SHA-256` hash chaining).
- Wired full-spectrum autonomous verification tools: `NetArchTest.Rules`, `FsCheck.Xunit`, `Testcontainers.PostgreSql`, `Respawn`, `Bogus`, `NBomber` + Grafana `k6`, `Stryker.NET` manifest, `ESLint v9 + jsx-a11y`, `Prettier`, `Vitest + fast-check + V8 coverage`, and `Playwright + @axe-core/playwright` API/layout/WCAG suites.

### Added — Phase P0 (Repository & Monorepo Foundation)
- Configured monorepo workspace (`packages/shared`, `apps/web`, `apps/mobile`) and `.NET 10` Clean Architecture solution (`Sms.Domain`, `Sms.Application`, `Sms.Infrastructure`, `Sms.Contracts`, `Sms.Api`).
- Added `/api/v1/health/live` and `/api/v1/health/ready` endpoints with real PostgreSQL connectivity probes, node topology metadata, and RFC 9457 Problem Details error handling.
- Added `UUIDv7` entity base primitives, `Asia/Dhaka` business-date clock utility, and shared bilingual (`English` & `বাংলা`) numeral/date formatting utilities.
- Set up automated test suites across unit (`Sms.UnitTests`), real PostgreSQL integration (`Sms.IntegrationTests`), concurrency (`Sms.ConcurrencyTests`), frontend components (`Vitest`), and multi-viewport Light/Dark bilingual layout verification (`Playwright`).
- Added `docker-compose.yml` (`dev` and `two-node` profiles) and GitHub Actions CI pipeline.
