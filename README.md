# School Management System ERP

Multi-branch School & College Management ERP (**Classes 1–12**, up to **10 branches**, **10,000+ students**) built in **English** & **বাংলা** across Web, Offline LAN Branch Nodes, and Mobile (`apps/mobile`).

---

## Quick Start

### Prerequisites
- `.NET 10 SDK`
- `Node.js 22+` & `npm`
- `Docker` (for PostgreSQL 16)

### 1. Start PostgreSQL 16
```bash
docker compose up -d postgres
```

### 2. Run Backend API (`http://127.0.0.1:8080`)
```bash
dotnet run --project backend/src/Sms.Api/Sms.Api.csproj --urls http://127.0.0.1:8080
```

### 3. Run Web App (`http://127.0.0.1:5173`)
```bash
npm install
npm run dev --workspace=apps/web -- --port 5173
```

### 4. Client-First 10-Role Demo Mode (`DEMO_MODE=true`)
Set `DEMO_MODE=true` on the Backend API (including Render Web Service environment variables) to launch the client-first evaluation experience:
- **10-Role Selector (`/roles` & `/`):** Visitors pick any of the 10 perspectives (`GUARDIAN`, `STUDENT`, `TEACHER`, `ACCOUNTANT`, `HR_MANAGER`, `BRANCH_ADMIN`, `INSTITUTION_ADMIN`, `OWNER`, `STAFF`, `SUPER_ADMIN`) and get dedicated Login + Sign-Up pages (`/portal/:roleSlug`) with a corner Demo Credentials helper and `000000` Demo Mode 2FA support.
- **Isolated Per-Visitor Sandboxes:** Each browser receives its own `institution_id` workspace (`WSDEMO...`) so cross-role actions (such as a Parent paying a fee and Accounts seeing it immediately) persist without affecting other visitors.
- **2-Minute Bilingual Guide & First-Login Tour:** Available in English and বাংলা on the Role Page, Login, Sign-Up, and App Header.
- **Super Admin 10-Role × 115-Feature Configurator:** Toggle any role's features without code changes and apply an ECDSA Policy Lock in `/superadmin`.

### 5. Run Full Verification Suite
```bash
npm run verify
npx playwright test
```

---

## First-Time Setup & Authentication
1. On a fresh database, open `http://127.0.0.1:5173` — the **Initial School Setup (First-Time Bootstrap)** form (`POST /api/v1/bootstrap`) creates your institution, primary 4-letter branch code, Owner account, and Super Admin account with a 2FA TOTP secret.
2. Sign in from the top-right **Sign In** button or the Diagnostics panel using your username, password, and 6-digit authenticator code:
   - **Web:** `HttpOnly`, `SameSite=Lax` session cookie (`POST /api/v1/auth/login` -> `POST /api/v1/auth/2fa/verify`).
   - **Mobile:** Short-lived JWT + rotating refresh token (`POST /api/v1/auth/mobile/refresh`).
   - **Brute-Force Protection:** 5 consecutive invalid passwords trigger temporary lockout and log to the tamper-evident Security Vault.

---

## Architecture & Stage 1 Modules
Clean Architecture monorepo (`Sms.Domain`, `Sms.Application`, `Sms.Contracts`, `Sms.Infrastructure`, `Sms.Api`) paired with `@sms/shared`, `apps/web`, and `apps/mobile`:

| Area | Capabilities |
| :--- | :--- |
| **Foundation & Security (`P0`–`P2`)** | Bootstrap, TOTP 2FA, RBAC + branch query filters, AES-256-GCM field encryption + HMAC blind indexes, hash-chained Security Vault with step-up unlock, Help Center (`pg_trgm`) |
| **People & Academics (`P3`–`P5`)** | Persons, Students, max-2 Guardians with audited flags, Employees, Classes 1–12, Sections, Shifts, Group Change (`Science ↔ Business ↔ Arts`), concurrency-safe Admissions, ID generator, Rollover & Dry-Run CSV Importer |
| **Attendance, Exams & Timetable (`P6`–`P8`)** | Daily/Subject attendance + Maker-Checker corrections, grading scales, study-gap Exam Routine Auto-Suggester, Verify/Approve/Publish + QR Report/Admit PDFs, conflict-free Class Timetable + substitutes |
| **Accounting, Fees & HR (`P9`–`P11`)** | Double-entry cash-basis ledger (`DEFERRABLE` balanced triggers), strict yesterday-closed Cash Close gate, 2-approver reversal archive, Dynamic Fee Form Builder, 3-way anti-fraud cashback, contracts, leave & PIN-protected payroll + 2-approver Bulk Pay |
| **Licensing & Basic Admin (`P11.5`)** | ECDSA P-256 signed module licensing (`ModuleEntitlementMiddleware`), anti-escalation DB trigger (`SUPERADMIN_PERMISSION_LOCKED`), Basic Admin workspace, MSBuild/Vite build-time stripping |
| **Transport, Sync, Portals & Reports (`P12`–`P15`)** | Seat-capacity-guarded Transport + monthly billing, AES-GCM/HMAC Branch ↔ Central sync + 7-day `MONEY_LOCK` + Patroni failover drill, targeted notices, Zero-Leak v1 Chatbot, Mobile encrypted cache, Executive Charts & OWASP-safe CSV/PDF exports |
| **Ops, DR & Audit (`P16`–`P18`)** | AES-256-GCM encrypted backups, `+1000` `NumberCounter` restore drill verification, 120-day chat purge, `SEC_N01..N12` security suite, 10,000-student `COPY` load benchmark, EN/BN Desktop+Mobile WCAG 2.1 AA audit |

---

## Build-Time Module Stripping (Scoped School Delivery)
Exclude optional modules from compiled binaries and frontend bundles when delivering a tailored package:
```bash
dotnet build backend/Sms.slnx --configuration Release -p:IncludeTransport=false
VITE_ENABLED_MODULES=CORE,FEES,EXAMS npm run build --workspace=apps/web
```

---

## Maintainer
**Krishna Kamol Roy Shuvo**
