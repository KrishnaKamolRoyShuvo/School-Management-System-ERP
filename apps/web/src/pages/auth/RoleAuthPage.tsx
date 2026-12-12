import { useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router-dom';
import {
  ArrowLeft,
  BookOpen,
  CheckCircle2,
  Eye,
  EyeOff,
  Globe,
  KeyRound,
  Lock,
  Moon,
  ShieldAlert,
  Sun,
  UserPlus,
} from 'lucide-react';
import { erpApi, type DemoSignUpResponse } from '@sms/shared';
import { useApp } from '../../context/AppContext';
import { findRolePortalBySlug } from '../../data/roleGuides';
import { TwoMinuteGuideBanner } from '../../components/TwoMinuteGuideModal';

export function RoleAuthPage() {
  const { roleSlug } = useParams<{ roleSlug: string }>();
  const navigate = useNavigate();
  const {
    apiBase,
    language,
    toggleLanguage,
    theme,
    toggleTheme,
    t,
    demoModeEnabled,
    demoWorkspace,
    demoWorkspaceLoading,
    demoWorkspaceError,
    initDemoWorkspace,
    setCurrentUser,
    openGuide,
    showGuideBanner,
  } = useApp();

  const roleMeta = findRolePortalBySlug(roleSlug);
  const isBn = language === 'bn';

  const [activeTab, setActiveTab] = useState<'login' | 'signup'>('login');
  const [authError, setAuthError] = useState<string | null>(null);
  const [infoMsg, setInfoMsg] = useState<string | null>(null);

  // Login state
  const [username, setUsername] = useState('');
  const [password, setPassword] = useState('');
  const [showPassword, setShowPassword] = useState(false);
  const [pending2FaSession, setPending2FaSession] = useState<string | null>(null);
  const [totpCode, setTotpCode] = useState('');
  const [busy, setBusy] = useState(false);

  // Recovery state
  const [recoveryMode, setRecoveryMode] = useState(false);
  const [recoverTotp, setRecoverTotp] = useState('');
  const [recoverNewPass, setRecoverNewPass] = useState('');

  // Sign-Up state
  const [suFullNameEn, setSuFullNameEn] = useState('');
  const [suFullNameBn, setSuFullNameBn] = useState('');
  const [suUsername, setSuUsername] = useState('');
  const [suEmail, setSuEmail] = useState('');
  const [suPhone, setSuPhone] = useState('+8801711000222');
  const [suPassword, setSuPassword] = useState('');
  const [suConfirmPassword, setSuConfirmPassword] = useState('');
  const [showSuPass, setShowSuPass] = useState(false);
  const [signUpResult, setSignUpResult] = useState<DemoSignUpResponse | null>(null);

  if (!roleMeta) {
    return (
      <div className="min-h-screen bg-slate-50 dark:bg-slate-950 text-slate-900 dark:text-slate-100 flex items-center justify-center p-6">
        <div className="max-w-md w-full rounded-lg border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4 text-center">
          <h1 className="text-lg font-bold">{isBn ? 'রোল পাওয়া যায়নি' : 'Role Portal Not Found'}</h1>
          <Link
            to="/roles"
            className="erp-btn-tap inline-flex items-center gap-2 rounded-md bg-teal-700 px-4 py-2 text-sm font-semibold text-white hover:bg-teal-800"
          >
            <ArrowLeft className="h-4 w-4" aria-hidden="true" />
            <span>{isBn ? 'সব রোলে ফিরে যান' : 'Back to All Roles'}</span>
          </Link>
        </div>
      </div>
    );
  }

  const demoCred = demoWorkspace?.demoCredentials.find(
    (c) => c.roleCode.toUpperCase() === roleMeta.roleCode.toUpperCase(),
  );

  const handleLogin = async (e: React.FormEvent) => {
    e.preventDefault();
    setAuthError(null);
    setInfoMsg(null);
    setBusy(true);
    try {
      const wsCode = demoModeEnabled
        ? (demoWorkspace?.workspaceCode ?? (await initDemoWorkspace(false))?.workspaceCode)
        : undefined;
      const res = await erpApi.login(username, password, apiBase, wsCode, roleMeta.roleCode);
      if (res.requiresTwoFactor && res.pendingSessionId) {
        setPending2FaSession(res.pendingSessionId);
      } else if (res.user) {
        setCurrentUser(res.user);
        navigate('/dashboard');
      }
    } catch (err) {
      setAuthError(err instanceof Error ? err.message : 'Login failed');
    } finally {
      setBusy(false);
    }
  };

  const handleVerify2fa = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!pending2FaSession) return;
    setAuthError(null);
    setBusy(true);
    try {
      const res = await erpApi.verify2fa(pending2FaSession, totpCode, apiBase);
      if (res.user) {
        setCurrentUser(res.user);
        setPending2FaSession(null);
        setTotpCode('');
        navigate('/dashboard');
      }
    } catch (err) {
      setAuthError(err instanceof Error ? err.message : '2FA verification failed');
    } finally {
      setBusy(false);
    }
  };

  const handleRecoverPassword = async (e: React.FormEvent) => {
    e.preventDefault();
    setAuthError(null);
    if (recoverNewPass.length < 10) {
      setAuthError(isBn ? 'নতুন পাসওয়ার্ড কমপক্ষে ১০ অক্ষরের হতে হবে।' : 'New password must be at least 10 characters.');
      return;
    }
    setBusy(true);
    try {
      await erpApi.recoverPasswordWithTotp(username, recoverTotp, recoverNewPass, apiBase);
      setRecoveryMode(false);
      setRecoverTotp('');
      setRecoverNewPass('');
      setPassword('');
      setInfoMsg(isBn ? 'পাসওয়ার্ড রিসেট হয়েছে। এখন নতুন পাসওয়ার্ড দিয়ে সাইন ইন করুন।' : 'Password reset complete. Sign in with your new password.');
    } catch (err) {
      setAuthError(err instanceof Error ? err.message : 'Password recovery failed');
    } finally {
      setBusy(false);
    }
  };

  const handleSignUp = async (e: React.FormEvent) => {
    e.preventDefault();
    setAuthError(null);
    setInfoMsg(null);
    if (suPassword.length < 10) {
      setAuthError(isBn ? 'পাসওয়ার্ড কমপক্ষে ১০ অক্ষরের হতে হবে।' : 'Password must be at least 10 characters.');
      return;
    }
    if (suPassword !== suConfirmPassword) {
      setAuthError(isBn ? 'পাসওয়ার্ড ও নিশ্চিত পাসওয়ার্ড মেলেনি।' : 'Password and confirm password do not match.');
      return;
    }
    setBusy(true);
    try {
      const wsCode = demoModeEnabled
        ? (demoWorkspace?.workspaceCode ?? (await initDemoWorkspace(false))?.workspaceCode)
        : undefined;
      const created = await erpApi.demoSignUp(
        {
          workspaceCode: wsCode ?? null,
          roleCode: roleMeta.roleCode,
          username: suUsername,
          email: suEmail,
          phoneE164: suPhone,
          fullNameEn: suFullNameEn,
          fullNameBn: suFullNameBn || suFullNameEn,
          password: suPassword,
        },
        apiBase,
      );
      setSignUpResult(created);
      setUsername(created.username);
      setPassword(suPassword);
    } catch (err) {
      setAuthError(err instanceof Error ? err.message : 'Sign up failed');
    } finally {
      setBusy(false);
    }
  };

  const fillDemoCredentials = () => {
    if (!demoCred) return;
    setActiveTab('login');
    setPending2FaSession(null);
    setRecoveryMode(false);
    setUsername(demoCred.username);
    setPassword(demoCred.demoPassword);
    setTotpCode(demoCred.demoTotpBypassCode);
    setAuthError(null);
    setInfoMsg(
      isBn
        ? 'ডেমো ইউজারনেম ও পাসওয়ার্ড বসানো হয়েছে। Continue চাপুন এবং 2FA কোড হিসেবে 000000 দিন।'
        : 'Demo credentials filled. Click Continue and enter 000000 (or your Authenticator code) for 2FA.',
    );
  };

  return (
    <div
      data-testid="role-auth-page"
      className="min-h-screen bg-slate-50 text-slate-900 dark:bg-slate-950 dark:text-slate-100 flex flex-col"
    >
      <header className="px-4 sm:px-6 py-4 max-w-5xl w-full mx-auto flex flex-wrap items-center justify-between gap-3">
        <Link
          to="/roles"
          data-testid="back-to-roles-link"
          className="inline-flex items-center gap-1.5 rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-900 px-3 py-2 text-xs sm:text-sm font-medium hover:bg-slate-100 dark:hover:bg-slate-800"
        >
          <ArrowLeft className="h-4 w-4" aria-hidden="true" />
          <span>{isBn ? 'সব রোলে ফিরুন' : 'All 10 Roles'}</span>
        </Link>

        <div className="flex flex-wrap items-center gap-2">
          {!showGuideBanner && (
            <button
              type="button"
              data-testid="two-minute-guide-btn"
              onClick={() => openGuide(roleMeta.roleCode)}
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
            className="inline-flex items-center gap-1.5 rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-900 px-3 py-2 text-xs sm:text-sm font-medium"
          >
            <Globe className="h-4 w-4" aria-hidden="true" />
            <span>{t.langSwitchLabel}</span>
          </button>
          <button
            type="button"
            data-testid="theme-toggle"
            onClick={toggleTheme}
            className="inline-flex items-center gap-1.5 rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-900 px-3 py-2 text-xs sm:text-sm font-medium"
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

      <main className="flex-1 px-4 sm:px-6 pb-10 max-w-5xl w-full mx-auto space-y-5">
        <TwoMinuteGuideBanner roleCode={roleMeta.roleCode} compact />

        <div className="grid grid-cols-1 lg:grid-cols-12 gap-5 items-start">
          {/* Primary Login / Sign-Up Card */}
          <section className="lg:col-span-7 erp-card p-6 sm:p-7 space-y-5">
            <div className="space-y-1.5">
              <div className="inline-flex items-center gap-2">
                <span className="rounded bg-teal-50 dark:bg-teal-950/60 border border-teal-300 dark:border-teal-800 px-2.5 py-0.5 text-xs font-mono font-semibold text-teal-800 dark:text-teal-200">
                  {roleMeta.roleCode}
                </span>
                {demoWorkspace && (
                  <span className="rounded-md bg-emerald-50 dark:bg-emerald-950/40 border border-emerald-300 dark:border-emerald-800 px-2 py-0.5 text-xs font-mono text-emerald-800 dark:text-emerald-200">
                    {demoWorkspace.workspaceCode}
                  </span>
                )}
              </div>
              <h1 className="text-xl font-bold">
                {isBn ? roleMeta.labelBn : roleMeta.labelEn}
              </h1>
              <p className="text-sm text-slate-600 dark:text-slate-300">
                {isBn ? roleMeta.taglineBn : roleMeta.taglineEn}
              </p>
            </div>

            <div className="flex rounded-lg bg-slate-100 dark:bg-slate-800 p-1 gap-1" role="tablist">
              <button
                type="button"
                role="tab"
                aria-selected={activeTab === 'login'}
                data-testid="tab-role-login"
                onClick={() => {
                  setActiveTab('login');
                  setAuthError(null);
                }}
                className={`flex-1 rounded-md py-2 text-sm font-semibold transition-colors ${
                  activeTab === 'login'
                    ? 'bg-white dark:bg-slate-900 text-teal-700 dark:text-teal-300 shadow-xs'
                    : 'text-slate-600 dark:text-slate-300'
                }`}
              >
                {isBn ? 'সাইন ইন (Login)' : 'Sign In'}
              </button>
              <button
                type="button"
                role="tab"
                aria-selected={activeTab === 'signup'}
                data-testid="tab-role-signup"
                onClick={() => {
                  setActiveTab('signup');
                  setAuthError(null);
                  setSignUpResult(null);
                }}
                className={`flex-1 rounded-md py-2 text-sm font-semibold transition-colors ${
                  activeTab === 'signup'
                    ? 'bg-white dark:bg-slate-900 text-teal-700 dark:text-teal-300 shadow-xs'
                    : 'text-slate-600 dark:text-slate-300'
                }`}
              >
                {isBn ? 'নতুন সাইন আপ (Sign Up)' : 'Create Account (Sign Up)'}
              </button>
            </div>

            {authError && (
              <div
                role="alert"
                data-testid="role-auth-error"
                className="rounded-lg border border-rose-400 bg-rose-50 dark:bg-rose-950/50 p-3 text-sm text-rose-800 dark:text-rose-200"
              >
                {authError}
              </div>
            )}

            {infoMsg && (
              <div
                data-testid="role-auth-info"
                className="rounded-lg border border-emerald-400 bg-emerald-50 dark:bg-emerald-950/40 p-3 text-sm text-emerald-900 dark:text-emerald-200"
              >
                {infoMsg}
              </div>
            )}

            {activeTab === 'login' && !pending2FaSession && !recoveryMode && (
              <form data-testid="role-login-form" onSubmit={(e) => void handleLogin(e)} className="space-y-4">
                <div className="flex items-center gap-2 text-xs font-semibold text-teal-700 dark:text-teal-300 bg-teal-50 dark:bg-teal-950/40 border border-teal-200 dark:border-teal-800 rounded-md px-3 py-2">
                  <span>{isBn ? 'ধাপ ১/২: আপনার ইউজারনেম ও পাসওয়ার্ড দিন' : 'Step 1 of 2: Enter your Username & Password'}</span>
                </div>
                <div>
                  <label htmlFor="role-login-user" className="block text-sm font-semibold mb-1.5">
                    {isBn ? 'ইউজারনেম বা ইমেইল' : 'Username or Email'}
                  </label>
                  <input
                    id="role-login-user"
                    required
                    value={username}
                    onChange={(e) => setUsername(e.target.value)}
                    placeholder={demoCred?.username ?? 'username'}
                    className="erp-input"
                  />
                </div>
                <div>
                  <label htmlFor="role-login-pass" className="block text-sm font-semibold mb-1.5">
                    {isBn ? 'পাসওয়ার্ড' : 'Password'}
                  </label>
                  <div className="relative">
                    <input
                      id="role-login-pass"
                      type={showPassword ? 'text' : 'password'}
                      required
                      value={password}
                      onChange={(e) => setPassword(e.target.value)}
                      className="erp-input pr-11"
                    />
                    <button
                      type="button"
                      aria-label={showPassword ? 'Hide password' : 'Show password'}
                      onClick={() => setShowPassword((v) => !v)}
                      className="absolute inset-y-0 right-0 flex items-center px-3 text-slate-500 hover:text-slate-700 dark:text-slate-400"
                    >
                      {showPassword ? <EyeOff className="h-4 w-4" aria-hidden="true" /> : <Eye className="h-4 w-4" aria-hidden="true" />}
                    </button>
                  </div>
                </div>
                <button
                  type="submit"
                  data-testid="role-login-submit"
                  disabled={busy}
                  className="erp-btn-primary w-full"
                >
                  {busy ? (isBn ? 'যাচাই হচ্ছে...' : 'Checking...') : isBn ? 'চালিয়ে যান (ধাপ ২)' : 'Continue to Security Code'}
                </button>
                <div className="text-right">
                  <button
                    type="button"
                    onClick={() => setRecoveryMode(true)}
                    className="inline-block py-1.5 px-1 text-xs font-medium text-teal-700 dark:text-teal-300 hover:underline"
                  >
                    {isBn ? 'পাসওয়ার্ড ভুলে গেছেন? (2FA দিয়ে রিসেট)' : 'Forgot Password? (Reset with 2FA)'}
                  </button>
                </div>
              </form>
            )}

            {activeTab === 'login' && pending2FaSession && (
              <form data-testid="role-2fa-form" onSubmit={(e) => void handleVerify2fa(e)} className="space-y-4">
                <div className="rounded-lg border border-teal-200 dark:border-teal-800 bg-teal-50 dark:bg-teal-950/40 p-4 text-sm space-y-1">
                  <div className="font-bold flex items-center gap-1.5 text-teal-950 dark:text-teal-100">
                    <Lock className="h-4 w-4 text-teal-700 dark:text-teal-300" aria-hidden="true" />
                    <span>{isBn ? 'ধাপ ২/২: ৬ সংখ্যার নিরাপত্তা কোড (2FA)' : 'Step 2 of 2: 6-Digit Security Code (2FA)'}</span>
                  </div>
                  <p className="text-xs sm:text-sm text-slate-700 dark:text-slate-200">
                    {demoModeEnabled
                      ? isBn
                        ? 'আপনার অথেনটিকেটর অ্যাপ থেকে ৬ সংখ্যার কোড দিন — অথবা এই ডেমো ভার্সনে 000000 টাইপ করুন।'
                        : 'Enter the 6-digit code from your Authenticator app — or type 000000 in Demo Mode.'
                      : isBn
                        ? 'আপনার অথেনটিকেটর অ্যাপ থেকে ৬ সংখ্যার কোড দিন।'
                        : 'Enter the 6-digit code from your Authenticator app.'}
                  </p>
                </div>
                <div>
                  <label htmlFor="role-2fa-code" className="block text-sm font-medium mb-1">
                    {isBn ? '৬ সংখ্যার 2FA কোড' : '6-Digit 2FA Code'}
                  </label>
                  <input
                    id="role-2fa-code"
                    required
                    maxLength={6}
                    value={totpCode}
                    onChange={(e) => setTotpCode(e.target.value)}
                    placeholder={demoModeEnabled ? '000000' : '123456'}
                    className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-center font-mono text-lg tracking-widest"
                  />
                </div>
                <div className="flex gap-2">
                  <button
                    type="submit"
                    data-testid="role-2fa-submit"
                    disabled={busy}
                    className="flex-1 rounded-lg bg-emerald-700 px-4 py-2.5 text-sm font-semibold text-white hover:bg-emerald-800 disabled:opacity-50"
                  >
                    {isBn ? 'যাচাই করে ড্যাশবোর্ডে যান' : 'Verify & Open Dashboard'}
                  </button>
                  <button
                    type="button"
                    onClick={() => setPending2FaSession(null)}
                    className="rounded-lg border border-slate-300 dark:border-slate-700 px-4 py-2.5 text-sm font-medium"
                  >
                    {isBn ? 'ফিরুন' : 'Back'}
                  </button>
                </div>
              </form>
            )}

            {activeTab === 'login' && recoveryMode && (
              <form data-testid="role-recover-form" onSubmit={(e) => void handleRecoverPassword(e)} className="space-y-3">
                <div className="text-sm font-semibold flex items-center gap-1.5">
                  <KeyRound className="h-4 w-4 text-teal-700 dark:text-teal-300" aria-hidden="true" />
                  <span>{isBn ? '2FA দিয়ে পাসওয়ার্ড রিসেট' : 'Reset Password with 2FA'}</span>
                </div>
                <input
                  required
                  value={username}
                  onChange={(e) => setUsername(e.target.value)}
                  placeholder={isBn ? 'ইউজারনেম' : 'Username'}
                  className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm"
                />
                <input
                  required
                  maxLength={6}
                  value={recoverTotp}
                  onChange={(e) => setRecoverTotp(e.target.value)}
                  placeholder={isBn ? 'অথেনটিকেটর ৬ সংখ্যার কোড' : 'Authenticator 6-digit code'}
                  className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm font-mono"
                />
                <input
                  type="password"
                  autoComplete="new-password"
                  minLength={10}
                  required
                  value={recoverNewPass}
                  onChange={(e) => setRecoverNewPass(e.target.value)}
                  placeholder={isBn ? 'নতুন পাসওয়ার্ড (১০+ অক্ষর)' : 'New password (10+ characters)'}
                  className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm"
                />
                <div className="flex gap-2">
                  <button
                    type="submit"
                    disabled={busy}
                    className="erp-btn-tap flex-1 rounded-md bg-teal-700 px-4 py-2 text-sm font-semibold text-white hover:bg-teal-800"
                  >
                    {isBn ? 'পাসওয়ার্ড আপডেট করুন' : 'Update Password'}
                  </button>
                  <button
                    type="button"
                    onClick={() => setRecoveryMode(false)}
                    className="rounded-lg border border-slate-300 dark:border-slate-700 px-4 py-2 text-sm"
                  >
                    {isBn ? 'বাতিল' : 'Cancel'}
                  </button>
                </div>
              </form>
            )}

            {activeTab === 'signup' && !signUpResult && (
              <form data-testid="role-signup-form" onSubmit={(e) => void handleSignUp(e)} className="space-y-3.5">
                <div className="rounded-lg border border-amber-300 dark:border-amber-800 bg-amber-50/70 dark:bg-amber-950/30 p-3 text-xs sm:text-sm text-amber-950 dark:text-amber-200">
                  {demoModeEnabled
                    ? isBn
                      ? 'ডেমো সিমুলেশন: আপনি নিজের ইউজারনেম ও পাসওয়ার্ড দিয়ে এখনই এই রোলের প্রোফাইল তৈরি করতে পারেন। বাস্তব প্রোডাকশন ভার্সনে সুপার অ্যাডমিন ঠিক করে দেবেন কোন কোন রোল নিজে সাইন আপ করতে পারবে।'
                      : 'Demo Simulation Mode: Create your own credentials to test this role immediately. In live school production, the Super Admin controls whether Self Sign-Up is enabled or school-issued.'
                    : isBn
                      ? 'আপনার প্রতিষ্ঠানের নীতিমালা অনুযায়ী সুপার অ্যাডমিন অনুমতি দিলে সাইন আপ সম্পন্ন হবে।'
                      : 'Self Sign-Up is governed by your institution’s Super Admin role policy.'}
                </div>

                <div className="grid grid-cols-1 sm:grid-cols-2 gap-3 text-sm">
                  <div>
                    <label htmlFor="su-name-en" className="block text-xs font-medium mb-1">
                      {isBn ? 'পূর্ণ নাম (ইংরেজি)' : 'Full Name (English)'}
                    </label>
                    <input
                      id="su-name-en"
                      required
                      value={suFullNameEn}
                      onChange={(e) => setSuFullNameEn(e.target.value)}
                      placeholder="e.g. Ayesha Siddiqua"
                      className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm"
                    />
                  </div>
                  <div>
                    <label htmlFor="su-name-bn" className="block text-xs font-medium mb-1">
                      {isBn ? 'পূর্ণ নাম (বাংলা - ঐচ্ছিক)' : 'Full Name (Bangla - Optional)'}
                    </label>
                    <input
                      id="su-name-bn"
                      value={suFullNameBn}
                      onChange={(e) => setSuFullNameBn(e.target.value)}
                      placeholder="আয়েশা সিদ্দিকা"
                      className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm"
                    />
                  </div>
                  <div>
                    <label htmlFor="su-username" className="block text-xs font-medium mb-1">
                      {isBn ? 'ইউজারনেম' : 'Username'}
                    </label>
                    <input
                      id="su-username"
                      required
                      minLength={3}
                      value={suUsername}
                      onChange={(e) => setSuUsername(e.target.value)}
                      placeholder="ayesha_parent"
                      className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm"
                    />
                  </div>
                  <div>
                    <label htmlFor="su-email" className="block text-xs font-medium mb-1">
                      {isBn ? 'ইমেইল' : 'Email'}
                    </label>
                    <input
                      id="su-email"
                      type="email"
                      required
                      value={suEmail}
                      onChange={(e) => setSuEmail(e.target.value)}
                      placeholder="ayesha@example.com"
                      className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm"
                    />
                  </div>
                  <div>
                    <label htmlFor="su-phone" className="block text-xs font-medium mb-1">
                      {isBn ? 'মোবাইল নম্বর' : 'Phone (E.164)'}
                    </label>
                    <input
                      id="su-phone"
                      required
                      value={suPhone}
                      onChange={(e) => setSuPhone(e.target.value)}
                      className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm"
                    />
                  </div>
                  <div>
                    <label htmlFor="su-pass" className="block text-xs font-medium mb-1">
                      {isBn ? 'পাসওয়ার্ড (১০+ অক্ষর)' : 'Password (10+ chars)'}
                    </label>
                    <div className="relative">
                      <input
                        id="su-pass"
                        type={showSuPass ? 'text' : 'password'}
                        minLength={10}
                        required
                        value={suPassword}
                        onChange={(e) => setSuPassword(e.target.value)}
                        className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 pl-3 pr-9 py-2 text-sm"
                      />
                      <button
                        type="button"
                        aria-label={showSuPass ? 'Hide password' : 'Show password'}
                        onClick={() => setShowSuPass((v) => !v)}
                        className="absolute inset-y-0 right-0 flex items-center px-2.5 text-slate-500"
                      >
                        {showSuPass ? <EyeOff className="h-4 w-4" aria-hidden="true" /> : <Eye className="h-4 w-4" aria-hidden="true" />}
                      </button>
                    </div>
                  </div>
                  <div className="sm:col-span-2">
                    <label htmlFor="su-pass-confirm" className="block text-xs font-medium mb-1">
                      {isBn ? 'পাসওয়ার্ড নিশ্চিত করুন' : 'Confirm Password'}
                    </label>
                    <input
                      id="su-pass-confirm"
                      type={showSuPass ? 'text' : 'password'}
                      minLength={10}
                      required
                      value={suConfirmPassword}
                      onChange={(e) => setSuConfirmPassword(e.target.value)}
                      className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm"
                    />
                  </div>
                </div>

                <button
                  type="submit"
                  data-testid="role-signup-submit"
                  disabled={busy}
                  className="erp-btn-tap w-full inline-flex items-center justify-center gap-2 rounded-md bg-teal-700 px-4 py-2.5 text-sm font-semibold text-white hover:bg-teal-800 disabled:opacity-50"
                >
                  <UserPlus className="h-4 w-4" aria-hidden="true" />
                  <span>{busy ? (isBn ? 'তৈরি হচ্ছে...' : 'Creating...') : isBn ? 'অ্যাকাউন্ট তৈরি করুন' : 'Create Profile & Generate 2FA QR'}</span>
                </button>
              </form>
            )}

            {activeTab === 'signup' && signUpResult && (
              <div
                data-testid="role-signup-success"
                className="rounded-lg border border-emerald-300 dark:border-emerald-700 bg-emerald-50/70 dark:bg-emerald-950/30 p-4 space-y-3"
              >
                <div className="flex items-center gap-2 font-bold text-emerald-900 dark:text-emerald-200">
                  <CheckCircle2 className="h-5 w-5" aria-hidden="true" />
                  <span>{isBn ? 'অ্যাকাউন্ট সফলভাবে তৈরি হয়েছে!' : 'Profile Created Successfully!'}</span>
                </div>
                <div className="flex flex-wrap items-center gap-4">
                  <img
                    src={signUpResult.totpQrDataUri}
                    alt={`2FA QR for ${signUpResult.username}`}
                    className="h-32 w-32 rounded-lg border border-slate-300 bg-white p-1.5"
                  />
                  <div className="space-y-1.5 flex-1 min-w-[200px] text-xs sm:text-sm">
                    <div><strong>Username:</strong> <span className="font-mono">{signUpResult.username}</span></div>
                    <div><strong>Role:</strong> <span className="font-mono">{signUpResult.roleCode}</span></div>
                    <p className="text-slate-700 dark:text-slate-200">
                      {isBn
                        ? 'এই QR কোডটি Google Authenticator দিয়ে স্ক্যান করুন, অথবা ডেমো মোডে 000000 কোড দিয়ে সাইন ইন করুন।'
                        : 'Scan this QR code in Google Authenticator / Authy — or use demo code 000000 when signing in.'}
                    </p>
                    <div className="font-mono text-xs bg-white dark:bg-slate-900 border border-slate-300 dark:border-slate-700 rounded px-2 py-1 inline-block select-all">
                      {signUpResult.totpSecretBase32}
                    </div>
                  </div>
                </div>
                <button
                  type="button"
                  data-testid="signup-continue-login-btn"
                  onClick={() => {
                    setActiveTab('login');
                    setInfoMsg(
                      isBn
                        ? `এখন '${signUpResult.username}' দিয়ে সাইন ইন করুন (2FA: অথেনটিকেটর কোড অথবা 000000)।`
                        : `Sign in as '${signUpResult.username}' now (2FA: Authenticator code or 000000).`,
                    );
                  }}
                  className="w-full rounded-lg bg-emerald-700 px-4 py-2.5 text-sm font-semibold text-white hover:bg-emerald-800"
                >
                  {isBn ? 'এখন সাইন ইন করুন' : 'Continue to Sign In'}
                </button>
              </div>
            )}
          </section>

          {/* Corner Demo Credentials Helper Card */}
          <aside className="lg:col-span-5 space-y-4">
            {demoModeEnabled && demoCred && (
              <div
                data-testid="demo-credentials-card"
                className="rounded-lg border border-amber-300 dark:border-amber-700 bg-amber-50 dark:bg-amber-950/40 p-5 shadow-card space-y-3"
              >
                <div className="flex items-center justify-between gap-2">
                  <h2 className="text-sm sm:text-base font-bold text-amber-950 dark:text-amber-100">
                    {isBn ? 'দ্রুত ডেমো লগইন তথ্য' : 'Demo Credentials Helper'}
                  </h2>
                  <span className="rounded bg-amber-200/80 dark:bg-amber-900 px-2 py-0.5 text-[11px] font-semibold text-amber-950 dark:text-amber-100">
                    {demoWorkspace ? `SANDBOX · ${demoWorkspace.workspaceCode}` : 'SIMULATION ONLY'}
                  </span>
                </div>
                <p className="text-xs sm:text-sm text-amber-900 dark:text-amber-200 leading-relaxed">
                  {isBn
                    ? 'বারবার সাইন-আপ না করে সরাসরি টেস্ট করতে নিচের তথ্য ব্যবহার করতে পারেন, অথবা নতুন প্রোফাইল তৈরি করতে পারেন।'
                    : 'Use these ready-made workspace credentials inside your private sandbox to test immediately, or create your own profile in the Create Account tab.'}
                </p>
                <div className="rounded-md bg-white dark:bg-slate-900 border border-amber-200 dark:border-amber-800 p-3 space-y-1.5 text-xs font-mono">
                  <div><span className="text-slate-500">Username:</span> <strong>{demoCred.username}</strong></div>
                  <div><span className="text-slate-500">Password:</span> <strong>{demoCred.demoPassword}</strong></div>
                  <div><span className="text-slate-500">2FA (Demo):</span> <strong>{demoCred.demoTotpBypassCode}</strong></div>
                </div>
                <button
                  type="button"
                  data-testid="demo-fill-btn"
                  onClick={fillDemoCredentials}
                  className="w-full rounded-lg bg-amber-700 px-4 py-2 text-xs sm:text-sm font-semibold text-white hover:bg-amber-800"
                >
                  {isBn ? 'এক ক্লিকে ডেমো তথ্য বসান' : 'Fill Demo Credentials'}
                </button>
                <div
                  data-testid="demo-security-warning"
                  className="flex items-start gap-2 text-[11px] sm:text-xs text-amber-950 dark:text-amber-100 pt-2 border-t border-amber-200 dark:border-amber-800"
                >
                  <ShieldAlert className="h-4 w-4 shrink-0 mt-0.5 text-amber-700 dark:text-amber-300" aria-hidden="true" />
                  <span>
                    {isBn
                      ? 'সিমুলেশন সতর্কতা: এটি শুধুমাত্র ডেমো প্রদর্শনের জন্য। বাস্তব প্রোডাকশনে ইউজার আইডি ও পাসওয়ার্ড হার্ডকোড করা অত্যন্ত ঝুঁকিপূর্ণ ও অনিরাপদ।'
                      : 'Simulation Notice: Hardcoding user IDs or passwords is dangerous in real production; shown here strictly for isolated sandbox simulation.'}
                  </span>
                </div>
              </div>
            )}

            {demoModeEnabled && !demoCred && (
              <div
                data-testid="demo-credentials-fallback"
                className="rounded-lg border border-amber-300 dark:border-amber-700 bg-amber-50 dark:bg-amber-950/40 p-5 shadow-card space-y-3 text-xs sm:text-sm"
              >
                <div className="font-bold text-amber-950 dark:text-amber-100">
                  {demoWorkspaceLoading
                    ? isBn ? 'ডেমো স্যান্ডবক্স তথ্য লোড হচ্ছে...' : 'Loading Demo Sandbox Credentials...'
                    : isBn ? 'ডেমো স্যান্ডবক্স সংযোগ পাওয়া যায়নি' : 'Demo Sandbox Unavailable'}
                </div>
                <p className="text-amber-900 dark:text-amber-200">
                  {demoWorkspaceError
                    ? demoWorkspaceError
                    : isBn
                      ? 'সার্ভার থেকে আপনার ব্যক্তিগত স্যান্ডবক্সের লগইন তথ্য প্রস্তুত করা হচ্ছে।'
                      : 'Preparing your isolated sandbox login credentials from the server.'}
                </p>
                {!demoWorkspaceLoading && (
                  <button
                    type="button"
                    data-testid="retry-demo-creds-btn"
                    onClick={() => void initDemoWorkspace(false)}
                    className="w-full rounded-lg bg-amber-700 px-4 py-2 text-xs sm:text-sm font-semibold text-white hover:bg-amber-800"
                  >
                    {isBn ? 'ডেমো তথ্য আবার আনুন' : 'Retry Sandbox Credentials'}
                  </button>
                )}
              </div>
            )}

            <div className="rounded-lg border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-5 space-y-2.5 text-xs sm:text-sm text-slate-700 dark:text-slate-200">
              <div className="font-bold text-slate-900 dark:text-slate-100">
                {isBn ? 'রোল নিরাপত্তার নিয়ম' : 'Role Isolation Rule'}
              </div>
              <p className="leading-relaxed">
                {isBn
                  ? 'লগইন করার পর নিরাপত্তা নিশ্চিত করতে সরাসরি অন্য রোলে যাওয়া যাবে না। অন্য রোল দেখতে অবশ্যই Sign Out বাটনে ক্লিক করে রোল পেজে ফিরে যান।'
                  : 'Once signed in, role switching inside the session is blocked for security. Always click Sign Out to return to the 10-Role Selector.'}
              </p>
            </div>
          </aside>
        </div>
      </main>
    </div>
  );
}
