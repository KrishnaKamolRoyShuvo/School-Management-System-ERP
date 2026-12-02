import type { ReactNode } from 'react';
import { Globe, Moon, Sun } from 'lucide-react';
import { Link, Navigate, Route, Routes } from 'react-router-dom';
import { AppProvider, useApp } from './context/AppContext';
import { AppShell } from './layouts/AppShell';
import { LoginPage } from './pages/auth/LoginPage';
import { SetupWizardPage } from './pages/auth/SetupWizardPage';
import { DashboardPage } from './pages/dashboard/DashboardPage';
import { HelpPage, LifecyclePage } from './pages/modules/CoreAcademicPages';
import { AcademicsPage } from './pages/modules/AcademicsPage';
import { AdmissionsPage } from './pages/modules/AdmissionsPage';
import { PeoplePage } from './pages/modules/PeoplePage';
import { AccountingPage, ReportsPage } from './pages/modules/FinanceAndReportsPages';
import { CommsPage, OpsPage, SyncPage } from './pages/modules/OpsAndCommsPages';
import {
  BasicAdminPage,
  BranchesPage,
  DiagnosticsPage,
  ModulePendingWavePage,
  SuperAdminPage,
  VaultPage,
} from './pages/modules/AdminAndSystemPages';

function ProtectedRoute({ children }: { children: ReactNode }) {
  const { authChecked, currentUser, bootstrapStatus, lastBootstrapResult } = useApp();

  if (!authChecked) {
    return (
      <div className="min-h-screen flex items-center justify-center bg-slate-50 dark:bg-slate-950 text-slate-700 dark:text-slate-200 text-sm">
        Loading workspace...
      </div>
    );
  }

  if (lastBootstrapResult) {
    return <Navigate to="/setup" replace />;
  }

  if (bootstrapStatus && !bootstrapStatus.isBootstrapped) {
    return <Navigate to="/setup" replace />;
  }

  if (!currentUser) {
    return <Navigate to="/login" replace />;
  }

  return <AppShell>{children}</AppShell>;
}

function LoginRouteGate() {
  const { authChecked, currentUser, bootstrapStatus, lastBootstrapResult } = useApp();
  if (!authChecked) return null;
  if (lastBootstrapResult || (bootstrapStatus && !bootstrapStatus.isBootstrapped)) {
    return <Navigate to="/setup" replace />;
  }
  if (currentUser) {
    return <Navigate to="/dashboard" replace />;
  }
  return <LoginPage />;
}

function SetupRouteGate() {
  const { authChecked, currentUser, bootstrapStatus, lastBootstrapResult } = useApp();
  if (!authChecked) return null;
  if (currentUser) {
    return <Navigate to="/dashboard" replace />;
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
      <Routes>
        <Route path="/login" element={<LoginRouteGate />} />
        <Route path="/setup" element={<SetupRouteGate />} />
        <Route path="/public/admissions" element={<PublicPageShell><AdmissionsPage /></PublicPageShell>} />
        <Route path="/public/help" element={<PublicPageShell><HelpPage /></PublicPageShell>} />

        <Route path="/dashboard" element={<ProtectedRoute><DashboardPage /></ProtectedRoute>} />
        <Route path="/academics" element={<ProtectedRoute><AcademicsPage /></ProtectedRoute>} />
        <Route path="/students" element={<ProtectedRoute><PeoplePage /></ProtectedRoute>} />
        <Route path="/admissions" element={<ProtectedRoute><AdmissionsPage /></ProtectedRoute>} />
        <Route path="/lifecycle" element={<ProtectedRoute><LifecyclePage /></ProtectedRoute>} />
        <Route path="/attendance" element={<ProtectedRoute><ModulePendingWavePage titleEn="Attendance" titleBn="উপস্থিতি" apiPrefix="/api/v1/attendance/*" /></ProtectedRoute>} />
        <Route path="/exams" element={<ProtectedRoute><ModulePendingWavePage titleEn="Exams & Results" titleBn="পরীক্ষা ও ফলাফল" apiPrefix="/api/v1/exams/*" /></ProtectedRoute>} />
        <Route path="/timetable" element={<ProtectedRoute><ModulePendingWavePage titleEn="Smart Timetable" titleBn="ক্লাস রুটিন" apiPrefix="/api/v1/timetable/*" /></ProtectedRoute>} />
        <Route path="/accounting" element={<ProtectedRoute><AccountingPage /></ProtectedRoute>} />
        <Route path="/fees" element={<ProtectedRoute><ModulePendingWavePage titleEn="Fees & Billing" titleBn="ফি ও বিলিং" apiPrefix="/api/v1/fees/*" /></ProtectedRoute>} />
        <Route path="/hr" element={<ProtectedRoute><ModulePendingWavePage titleEn="HR & Payroll" titleBn="এইচআর ও বেতন" apiPrefix="/api/v1/hr/*" /></ProtectedRoute>} />
        <Route path="/reports" element={<ProtectedRoute><ReportsPage /></ProtectedRoute>} />
        <Route path="/transport" element={<ProtectedRoute><ModulePendingWavePage titleEn="Transport" titleBn="পরিবহন" apiPrefix="/api/v1/transport/*" /></ProtectedRoute>} />
        <Route path="/sync" element={<ProtectedRoute><SyncPage /></ProtectedRoute>} />
        <Route path="/ops" element={<ProtectedRoute><OpsPage /></ProtectedRoute>} />
        <Route path="/comms" element={<ProtectedRoute><CommsPage /></ProtectedRoute>} />
        <Route path="/help" element={<ProtectedRoute><HelpPage /></ProtectedRoute>} />
        <Route path="/admin" element={<ProtectedRoute><BasicAdminPage /></ProtectedRoute>} />
        <Route path="/superadmin" element={<ProtectedRoute><SuperAdminPage /></ProtectedRoute>} />
        <Route path="/branches" element={<ProtectedRoute><BranchesPage /></ProtectedRoute>} />
        <Route path="/vault" element={<ProtectedRoute><VaultPage /></ProtectedRoute>} />
        <Route path="/diagnostics" element={<ProtectedRoute><DiagnosticsPage /></ProtectedRoute>} />

        <Route path="/" element={<Navigate to="/dashboard" replace />} />
        <Route path="*" element={<Navigate to="/dashboard" replace />} />
      </Routes>
    </AppProvider>
  );
}
