import type { ReactNode } from 'react';
import { Globe, Moon, Sun } from 'lucide-react';
import { Link, Navigate, Route, Routes } from 'react-router-dom';
import { AppProvider, useApp } from './context/AppContext';
import { AppShell, isRouteFeatureEnabled } from './layouts/AppShell';
import { LoginPage } from './pages/auth/LoginPage';
import { RoleAuthPage } from './pages/auth/RoleAuthPage';
import { RoleLandingPage } from './pages/auth/RoleLandingPage';
import { SetupWizardPage } from './pages/auth/SetupWizardPage';
import { TwoMinuteGuideModal } from './components/TwoMinuteGuideModal';
import { DashboardPage } from './pages/dashboard/DashboardPage';
import { HelpPage, LifecyclePage } from './pages/modules/CoreAcademicPages';
import { AcademicsPage } from './pages/modules/AcademicsPage';
import { AdmissionsPage } from './pages/modules/AdmissionsPage';
import { PeoplePage } from './pages/modules/PeoplePage';
import { AttendancePage } from './pages/modules/AttendancePage';
import { ClassroomOpsPage } from './pages/modules/ClassroomOpsPage';
import { ExamsPage } from './pages/modules/ExamsPage';
import { TimetablePage } from './pages/modules/TimetablePage';
import { ReportsPage } from './pages/modules/FinanceAndReportsPages';
import { AccountingPage } from './pages/modules/AccountingPage';
import { FeesPage } from './pages/modules/FeesPage';
import { HrPayrollPage } from './pages/modules/HrPayrollPage';
import { TransportPage } from './pages/modules/TransportPage';
import { CommsPage, OpsPage, SyncPage } from './pages/modules/OpsAndCommsPages';
import {
  BasicAdminPage,
  BranchesPage,
  DiagnosticsPage,
  SuperAdminPage,
  VaultPage,
} from './pages/modules/AdminAndSystemPages';

function ProtectedRoute({ children, routePath }: { children: ReactNode; routePath?: string }) {
  const { authChecked, currentUser, bootstrapStatus, lastBootstrapResult, demoModeEnabled, hasFeature } = useApp();

  if (!authChecked) {
    return (
      <div className="min-h-screen flex items-center justify-center bg-slate-50 dark:bg-slate-950 text-slate-700 dark:text-slate-200 text-sm">
        Loading workspace...
      </div>
    );
  }

  if (!demoModeEnabled && lastBootstrapResult) {
    return <Navigate to="/setup" replace />;
  }

  if (!demoModeEnabled && bootstrapStatus && !bootstrapStatus.isBootstrapped) {
    return <Navigate to="/setup" replace />;
  }

  if (!currentUser) {
    return <Navigate to={demoModeEnabled ? '/roles' : '/login'} replace />;
  }

  const primaryRole = (currentUser.roles?.[0] ?? '').toUpperCase();
  if (routePath && !isRouteFeatureEnabled(routePath, primaryRole, hasFeature)) {
    return <Navigate to="/dashboard" replace />;
  }

  return <AppShell>{children}</AppShell>;
}

function HomeGate() {
  const { authChecked, currentUser, bootstrapStatus, demoModeEnabled } = useApp();
  if (!authChecked) return null;
  if (currentUser) return <Navigate to="/dashboard" replace />;
  if (demoModeEnabled) return <RoleLandingPage />;
  if (bootstrapStatus && !bootstrapStatus.isBootstrapped) return <Navigate to="/setup" replace />;
  return <Navigate to="/login" replace />;
}

function RoleLandingGate() {
  const { authChecked, currentUser } = useApp();
  if (!authChecked) return null;
  if (currentUser) return <Navigate to="/dashboard" replace />;
  return <RoleLandingPage />;
}

function RoleAuthGate() {
  const { authChecked, currentUser } = useApp();
  if (!authChecked) return null;
  if (currentUser) return <Navigate to="/dashboard" replace />;
  return <RoleAuthPage />;
}

function LoginRouteGate() {
  const { authChecked, currentUser, bootstrapStatus, lastBootstrapResult, demoModeEnabled } = useApp();
  if (!authChecked) return null;
  if (!demoModeEnabled && (lastBootstrapResult || (bootstrapStatus && !bootstrapStatus.isBootstrapped))) {
    return <Navigate to="/setup" replace />;
  }
  if (currentUser) {
    return <Navigate to="/dashboard" replace />;
  }
  return <LoginPage />;
}

function SetupRouteGate() {
  const { authChecked, currentUser, bootstrapStatus, lastBootstrapResult, demoModeEnabled } = useApp();
  if (!authChecked) return null;
  if (currentUser) {
    return <Navigate to="/dashboard" replace />;
  }
  if (demoModeEnabled) {
    return <Navigate to="/roles" replace />;
  }
  if (bootstrapStatus?.isBootstrapped && !lastBootstrapResult) {
    return <Navigate to="/login" replace />;
  }
  return <SetupWizardPage />;
}

function PublicPageShell({ children }: { children: ReactNode }) {
  const { language, toggleLanguage, theme, toggleTheme, t } = useApp();
  return (
    <div className="min-h-screen bg-slate-50 dark:bg-slate-950 text-slate-900 dark:text-slate-100 p-4 sm:p-6">
      <div className="max-w-5xl mx-auto space-y-4">
        <header className="flex flex-wrap items-center justify-between gap-2">
          <div className="flex items-center gap-2">
            <button
              type="button"
              data-testid="lang-toggle"
              onClick={toggleLanguage}
              className="inline-flex items-center gap-1.5 rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-900 px-3 py-1.5 text-sm font-medium hover:bg-slate-100 dark:hover:bg-slate-800"
            >
              <Globe className="h-4 w-4" aria-hidden="true" />
              <span>{language === 'en' ? 'বাংলা' : 'English'}</span>
            </button>
            <button
              type="button"
              data-testid="theme-toggle"
              onClick={toggleTheme}
              className="inline-flex items-center gap-1.5 rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-900 px-3 py-1.5 text-sm font-medium hover:bg-slate-100 dark:hover:bg-slate-800"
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
          <Link to="/login" className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white hover:bg-blue-800">
            {language === 'bn' ? 'সাইন ইনে ফিরুন' : 'Back to Sign In'}
          </Link>
        </header>
        <main>{children}</main>
      </div>
    </div>
  );
}

export function App() {
  return (
    <AppProvider>
      <TwoMinuteGuideModal />
      <Routes>
        <Route path="/roles" element={<RoleLandingGate />} />
        <Route path="/portal/:roleSlug" element={<RoleAuthGate />} />
        <Route path="/login" element={<LoginRouteGate />} />
        <Route path="/setup" element={<SetupRouteGate />} />
        <Route path="/public/admissions" element={<PublicPageShell><AdmissionsPage /></PublicPageShell>} />
        <Route path="/public/help" element={<PublicPageShell><HelpPage /></PublicPageShell>} />

        <Route path="/dashboard" element={<ProtectedRoute><DashboardPage /></ProtectedRoute>} />
        <Route path="/academics" element={<ProtectedRoute routePath="/academics"><AcademicsPage /></ProtectedRoute>} />
        <Route path="/students" element={<ProtectedRoute routePath="/students"><PeoplePage /></ProtectedRoute>} />
        <Route path="/admissions" element={<ProtectedRoute routePath="/admissions"><AdmissionsPage /></ProtectedRoute>} />
        <Route path="/lifecycle" element={<ProtectedRoute routePath="/lifecycle"><LifecyclePage /></ProtectedRoute>} />
        <Route path="/attendance" element={<ProtectedRoute routePath="/attendance"><AttendancePage /></ProtectedRoute>} />
        <Route path="/classroom" element={<ProtectedRoute routePath="/classroom"><ClassroomOpsPage /></ProtectedRoute>} />
        <Route path="/exams" element={<ProtectedRoute routePath="/exams"><ExamsPage /></ProtectedRoute>} />
        <Route path="/timetable" element={<ProtectedRoute routePath="/timetable"><TimetablePage /></ProtectedRoute>} />
        <Route path="/accounting" element={<ProtectedRoute routePath="/accounting"><AccountingPage /></ProtectedRoute>} />
        <Route path="/fees" element={<ProtectedRoute routePath="/fees"><FeesPage /></ProtectedRoute>} />
        <Route path="/hr" element={<ProtectedRoute routePath="/hr"><HrPayrollPage /></ProtectedRoute>} />
        <Route path="/reports" element={<ProtectedRoute routePath="/reports"><ReportsPage /></ProtectedRoute>} />
        <Route path="/transport" element={<ProtectedRoute routePath="/transport"><TransportPage /></ProtectedRoute>} />
        <Route path="/sync" element={<ProtectedRoute routePath="/sync"><SyncPage /></ProtectedRoute>} />
        <Route path="/ops" element={<ProtectedRoute routePath="/ops"><OpsPage /></ProtectedRoute>} />
        <Route path="/comms" element={<ProtectedRoute routePath="/comms"><CommsPage /></ProtectedRoute>} />
        <Route path="/help" element={<ProtectedRoute routePath="/help"><HelpPage /></ProtectedRoute>} />
        <Route path="/admin" element={<ProtectedRoute routePath="/admin"><BasicAdminPage /></ProtectedRoute>} />
        <Route path="/superadmin" element={<ProtectedRoute routePath="/superadmin"><SuperAdminPage /></ProtectedRoute>} />
        <Route path="/branches" element={<ProtectedRoute routePath="/branches"><BranchesPage /></ProtectedRoute>} />
        <Route path="/vault" element={<ProtectedRoute routePath="/vault"><VaultPage /></ProtectedRoute>} />
        <Route path="/diagnostics" element={<ProtectedRoute routePath="/diagnostics"><DiagnosticsPage /></ProtectedRoute>} />

        <Route path="/" element={<HomeGate />} />
        <Route path="*" element={<HomeGate />} />
      </Routes>
    </AppProvider>
  );
}
