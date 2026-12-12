import { useState } from 'react';
import { Link } from 'react-router-dom';
import { ArrowRight, BookOpen, Globe, GraduationCap, Moon, RefreshCw, ShieldCheck, Sun } from 'lucide-react';
import { useApp } from '../../context/AppContext';
import { ROLE_PORTALS } from '../../data/roleGuides';
import { TwoMinuteGuideBanner } from '../../components/TwoMinuteGuideModal';

export function RoleLandingPage() {
  const {
    language,
    toggleLanguage,
    theme,
    toggleTheme,
    t,
    serverUnreachable,
    refreshAll,
    demoModeEnabled,
    demoWorkspace,
    demoWorkspaceLoading,
    demoWorkspaceError,
    initDemoWorkspace,
    resetDemoWorkspace,
    openGuide,
    showGuideBanner,
  } = useApp();
  const [resetting, setResetting] = useState(false);
  const isBn = language === 'bn';

  const handleResetDemo = async () => {
    setResetting(true);
    await resetDemoWorkspace();
    setResetting(false);
  };

  return (
    <div
      data-testid="role-landing-page"
      className="min-h-screen bg-slate-50 text-slate-900 dark:bg-slate-950 dark:text-slate-100 flex flex-col"
    >
      <header className="px-4 sm:px-6 py-4 max-w-6xl w-full mx-auto flex flex-wrap items-center justify-between gap-3">
        <div className="flex items-center gap-2.5">
          <div className="flex h-10 w-10 items-center justify-center rounded-lg bg-teal-700 text-white font-bold">
            <GraduationCap className="h-5 w-5" aria-hidden="true" />
          </div>
          <div>
            <h1 className="font-bold text-base sm:text-lg">
              {demoWorkspace
                ? isBn
                  ? demoWorkspace.institutionNameBn
                  : demoWorkspace.institutionNameEn
                : t.appName}
            </h1>
            <p className="text-xs sm:text-sm text-slate-600 dark:text-slate-300">
              {isBn
                ? 'আপনার রোল নির্বাচন করে নির্দিষ্ট পোর্টালে প্রবেশ করুন'
                : 'Select your role to open its dedicated Login, Sign-Up & Perspective Workspace'}
            </p>
          </div>
        </div>

        <div className="flex flex-wrap items-center gap-2">
          {!showGuideBanner && (
            <button
              type="button"
              data-testid="two-minute-guide-btn"
              onClick={() => openGuide('GUARDIAN')}
              className="erp-btn-tap inline-flex items-center gap-1.5 rounded-md bg-teal-700 px-3.5 py-2 text-xs sm:text-sm font-semibold text-white hover:bg-teal-800"
            >
              <BookOpen className="h-4 w-4" aria-hidden="true" />
              <span>{isBn ? '২ মিনিটের গাইড' : '2-Minute Guide'}</span>
            </button>
          )}
          <button
            type="button"
            data-testid="lang-toggle"
            onClick={toggleLanguage}
            className="inline-flex items-center gap-1.5 rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-900 px-3 py-2 text-xs sm:text-sm font-medium hover:bg-slate-100 dark:hover:bg-slate-800"
          >
            <Globe className="h-4 w-4" aria-hidden="true" />
            <span>{t.langSwitchLabel}</span>
          </button>
          <button
            type="button"
            data-testid="theme-toggle"
            onClick={toggleTheme}
            className="inline-flex items-center gap-1.5 rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-900 px-3 py-2 text-xs sm:text-sm font-medium hover:bg-slate-100 dark:hover:bg-slate-800"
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
      </header>

      <main className="flex-1 px-4 sm:px-6 pb-10 max-w-6xl w-full mx-auto space-y-5">
        {serverUnreachable && (
          <div
            role="alert"
            className="rounded-lg border border-amber-400 bg-amber-50 dark:bg-amber-950/50 p-4 flex flex-wrap items-center justify-between gap-3 text-sm"
          >
            <span>{t.statusUnreachableTitle} — {t.statusUnreachableBody}</span>
            <button
              type="button"
              onClick={() => void refreshAll()}
              className="erp-btn-tap rounded-md bg-teal-700 px-3.5 py-2 text-xs font-semibold text-white hover:bg-teal-800"
            >
              {t.retryButton}
            </button>
          </div>
        )}

        <TwoMinuteGuideBanner roleCode="GUARDIAN" />

        <section
          aria-label={isBn ? 'সহজ ৩ ধাপ' : 'How it works in 3 simple steps'}
          className="grid grid-cols-1 sm:grid-cols-3 gap-3"
        >
          {[
            {
              num: isBn ? '১' : '1',
              title: isBn ? 'আপনার রোল বেছে নিন' : 'Pick Your Role',
              desc: isBn ? 'অভিভাবক, শিক্ষার্থী, শিক্ষক বা অ্যাডমিন' : 'Parent, Student, Teacher, Accounts, or Admin',
            },
            {
              num: isBn ? '২' : '2',
              title: isBn ? '১ ক্লিকে ডেমো তথ্য বসান' : 'Sign In with 1 Click',
              desc: isBn ? 'অথবা নিজের ডেমো প্রোফাইল তৈরি করুন' : 'Use Demo Fill + 000000 or create your own login',
            },
            {
              num: isBn ? '৩' : '3',
              title: isBn ? 'ড্যাশবোর্ড ব্যবহার করুন' : 'Use Your Workspace',
              desc: isBn ? 'প্রতিটি রোল থেকে অন্য রোলে কাজ সংরক্ষিত থাকে' : 'Your actions stay synced inside your private sandbox',
            },
          ].map((step) => (
            <div
              key={step.num}
              className="erp-card px-4 py-3 flex items-start gap-3"
            >
              <span className="flex h-7 w-7 shrink-0 items-center justify-center rounded-full bg-teal-700 text-white text-xs font-bold">
                {step.num}
              </span>
              <div className="min-w-0">
                <div className="text-sm font-bold text-slate-900 dark:text-slate-100">{step.title}</div>
                <p className="text-xs text-slate-600 dark:text-slate-300">{step.desc}</p>
              </div>
            </div>
          ))}
        </section>

        {demoModeEnabled && (
          <section
            data-testid="demo-workspace-banner"
            className="rounded-lg border border-emerald-300 dark:border-emerald-800 bg-emerald-50/70 dark:bg-emerald-950/30 p-4 flex flex-wrap items-center justify-between gap-3"
          >
            <div className="flex items-start gap-2.5 text-sm">
              <ShieldCheck className="h-5 w-5 shrink-0 text-emerald-700 dark:text-emerald-300 mt-0.5" aria-hidden="true" />
              <div className="space-y-0.5">
                <div className="font-semibold text-emerald-950 dark:text-emerald-100">
                  {demoWorkspaceLoading
                    ? isBn ? 'আপনার ব্যক্তিগত ডেমো স্যান্ডবক্স প্রস্তুত হচ্ছে...' : 'Preparing your private demo sandbox...'
                    : demoWorkspace
                      ? isBn
                        ? `আপনার ব্যক্তিগত ডেমো স্যান্ডবক্স: ${demoWorkspace.workspaceCode}`
                        : `Your Private Demo Sandbox: ${demoWorkspace.workspaceCode}`
                      : isBn
                        ? 'ডেমো স্যান্ডবক্স প্রস্তুত করা যায়নি'
                        : 'Demo Sandbox Needs Attention'}
                </div>
                <p className="text-xs sm:text-sm text-emerald-900 dark:text-emerald-200">
                  {demoWorkspaceError
                    ? demoWorkspaceError
                    : isBn
                      ? 'এক রোলে (যেমন অভিভাবক হিসেবে ফি পরিশোধ) কোনো কাজ করলে তা আপনার একই ওয়ার্কস্পেসের অন্য রোলে (যেমন হিসাবরক্ষক) সংরক্ষিত থাকবে, কিন্তু অন্য ভিজিটরদের ডেটা থেকে সম্পূর্ণ আলাদা থাকবে।'
                      : 'Actions you take in one role (like paying a fee as Parent) persist in your private workspace when you Sign Out and log into another role (like Accounts), completely isolated from other visitors.'}
                </p>
              </div>
            </div>
            {demoWorkspaceError && !demoWorkspace ? (
              <button
                type="button"
                data-testid="retry-demo-workspace-btn"
                onClick={() => void initDemoWorkspace(false)}
                className="inline-flex items-center gap-1.5 rounded-lg bg-emerald-700 px-3.5 py-2 text-xs sm:text-sm font-semibold text-white hover:bg-emerald-800"
              >
                <RefreshCw className="h-4 w-4" aria-hidden="true" />
                <span>{isBn ? 'স্যান্ডবক্স চালু করুন' : 'Retry Sandbox'}</span>
              </button>
            ) : (
              <button
                type="button"
                data-testid="reset-demo-workspace-btn"
                disabled={resetting || demoWorkspaceLoading}
                onClick={() => void handleResetDemo()}
                className="inline-flex items-center gap-1.5 rounded-lg border border-emerald-400 dark:border-emerald-700 bg-white dark:bg-slate-900 px-3.5 py-2 text-xs sm:text-sm font-semibold text-emerald-900 dark:text-emerald-200 hover:bg-emerald-100 dark:hover:bg-slate-800 disabled:opacity-50"
              >
                <RefreshCw className={`h-4 w-4 ${resetting ? 'animate-spin' : ''}`} aria-hidden="true" />
                <span>{isBn ? 'নতুন ডেমো শুরু করুন' : 'Start Fresh Demo'}</span>
              </button>
            )}
          </section>
        )}

        <section aria-label={isBn ? 'রোল নির্বাচন প্যানেল' : 'Role Portals'}>
          <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-4">
            {ROLE_PORTALS.map((role) => (
              <Link
                key={role.roleCode}
                to={`/portal/${role.slug}`}
                data-testid={`role-card-${role.slug}`}
                className={`group erp-card-interactive border-t-4 p-5 flex flex-col justify-between gap-4 ${role.accentClass}`}
              >
                <div className="space-y-2">
                  <div className="flex items-center justify-between gap-2">
                    <h2 className="text-base sm:text-lg font-bold text-slate-900 dark:text-slate-100">
                      {isBn ? role.labelBn : role.labelEn}
                    </h2>
                    <span className="rounded-md bg-slate-100 dark:bg-slate-800 border border-slate-200 dark:border-slate-700 px-2 py-0.5 text-[11px] font-mono text-slate-600 dark:text-slate-300">
                      {role.roleCode}
                    </span>
                  </div>
                  <p className="text-sm text-slate-600 dark:text-slate-300 leading-relaxed">
                    {isBn ? role.taglineBn : role.taglineEn}
                  </p>
                </div>

                <div className="inline-flex items-center gap-1.5 text-sm font-semibold text-teal-700 dark:text-teal-300 group-hover:translate-x-0.5 transition-transform">
                  <span>{isBn ? 'পোর্টালে প্রবেশ করুন' : 'Open Portal'}</span>
                  <ArrowRight className="h-4 w-4" aria-hidden="true" />
                </div>
              </Link>
            ))}
          </div>
        </section>

        <footer className="pt-4 border-t border-slate-200 dark:border-slate-800 flex flex-wrap items-center justify-between gap-3 text-xs sm:text-sm text-slate-600 dark:text-slate-300">
          <div className="flex flex-wrap gap-4">
            <Link to="/public/admissions" className="text-teal-700 dark:text-teal-300 hover:underline font-medium">
              {isBn ? 'পাবলিক ভর্তি পোর্টাল' : 'Public Admissions Portal'}
            </Link>
            <Link to="/public/help" className="text-teal-700 dark:text-teal-300 hover:underline font-medium">
              {isBn ? 'সহায়িকা অনুসন্ধান' : 'Searchable Help Center'}
            </Link>
          </div>
          <span>
            {isBn ? 'একাধিক রোল দেখতে প্রতিবার Sign Out করুন' : 'Strict Role Isolation: Sign Out before switching roles'}
          </span>
        </footer>
      </main>
    </div>
  );
}
