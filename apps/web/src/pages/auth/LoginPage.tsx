import { useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { BookOpen, Eye, EyeOff, Globe, GraduationCap, Lock, Moon, Sun } from 'lucide-react';
import { ApiClientError, erpApi } from '@sms/shared';
import { useApp } from '../../context/AppContext';
import { ErrorBanner } from '../../components/ErrorBanner';
import { TwoMinuteGuideBanner } from '../../components/TwoMinuteGuideModal';

export function LoginPage() {
  const navigate = useNavigate();
  const {
    apiBase,
    language,
    toggleLanguage,
    theme,
    toggleTheme,
    t,
    serverUnreachable,
    bootstrapStatus,
    prefilledUsername,
    setCurrentUser,
    refreshAll,
    openGuide,
  } = useApp();

  const [username, setUsername] = useState(prefilledUsername);
  const [password, setPassword] = useState('');
  const [showPassword, setShowPassword] = useState(false);
  const [pending2FaSession, setPending2FaSession] = useState<string | null>(null);
  const [totpCode, setTotpCode] = useState('');
  const [authError, setAuthError] = useState<string | null>(null);
  const [recoveryMode, setRecoveryMode] = useState(false);
  const [recoverUser, setRecoverUser] = useState(prefilledUsername);
  const [recoverTotp, setRecoverTotp] = useState('');
  const [recoverNewPass, setRecoverNewPass] = useState('');
  const [recoverConfirmPass, setRecoverConfirmPass] = useState('');
  const [showRecoverPass, setShowRecoverPass] = useState(false);
  const [recoverBusy, setRecoverBusy] = useState(false);
  const [recoverSuccess, setRecoverSuccess] = useState<string | null>(null);

  const institutionLabel =
    language === 'bn'
      ? bootstrapStatus?.institutionNameBn ?? t.appName
      : bootstrapStatus?.institutionNameEn ?? t.appName;

  const handleLogin = async (e: React.FormEvent) => {
    e.preventDefault();
    setAuthError(null);
    try {
      const res = await erpApi.login(username, password, apiBase);
      if (res.requiresTwoFactor && res.pendingSessionId) {
        setPending2FaSession(res.pendingSessionId);
      } else if (res.user) {
        setCurrentUser(res.user);
        navigate('/dashboard');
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
        navigate('/dashboard');
      }
    } catch (err) {
      setAuthError(err instanceof Error ? err.message : '2FA verification failed');
    }
  };

  const handleRecoverPassword = async (e: React.FormEvent) => {
    e.preventDefault();
    setAuthError(null);
    setRecoverSuccess(null);
    if (recoverNewPass.length < 10) {
      setAuthError(language === 'bn' ? 'নতুন পাসওয়ার্ড কমপক্ষে ১০ অক্ষরের হতে হবে।' : 'New password must be at least 10 characters.');
      return;
    }
    if (recoverNewPass !== recoverConfirmPass) {
      setAuthError(language === 'bn' ? 'নতুন পাসওয়ার্ড ও নিশ্চিত পাসওয়ার্ড মেলেনি।' : 'New password and confirm password do not match.');
      return;
    }
    setRecoverBusy(true);
    try {
      await erpApi.recoverPasswordWithTotp(recoverUser, recoverTotp, recoverNewPass, apiBase);
      setUsername(recoverUser);
      setPassword('');
      setRecoverTotp('');
      setRecoverNewPass('');
      setRecoverConfirmPass('');
      setRecoveryMode(false);
      setRecoverSuccess(
        language === 'bn'
          ? 'পাসওয়ার্ড সফলভাবে রিসেট হয়েছে। এখন নতুন পাসওয়ার্ড দিয়ে সাইন ইন করুন।'
          : 'Password reset complete. Sign in with your new password and authenticator code.',
      );
    } catch (err) {
      setAuthError(err instanceof Error ? err.message : 'Password recovery failed');
    } finally {
      setRecoverBusy(false);
    }
  };

  return (
    <div className="min-h-screen bg-slate-50 text-slate-900 dark:bg-slate-950 dark:text-slate-100 flex flex-col">
      <header className="px-4 py-4 max-w-5xl w-full mx-auto flex flex-wrap items-center justify-between gap-2">
        <div className="flex items-center gap-2.5">
          <div className="flex h-9 w-9 items-center justify-center rounded-lg bg-blue-700 text-white font-bold">
            <GraduationCap className="h-5 w-5" aria-hidden="true" />
          </div>
          <div>
            <div className="font-bold text-sm sm:text-base">{institutionLabel}</div>
            <div className="text-xs text-slate-600 dark:text-slate-300">{t.subtitle}</div>
          </div>
        </div>

        <div className="flex flex-wrap items-center gap-2">
          <button
            type="button"
            data-testid="two-minute-guide-btn"
            onClick={() => openGuide('GUARDIAN')}
            className="inline-flex items-center gap-1.5 rounded-lg bg-blue-700 px-3 py-1.5 text-sm font-semibold text-white hover:bg-blue-800"
          >
            <BookOpen className="h-4 w-4" aria-hidden="true" />
            <span>{language === 'bn' ? '২ মিনিটের গাইড' : '2-Minute Guide'}</span>
          </button>
          <button
            type="button"
            data-testid="lang-toggle"
            onClick={toggleLanguage}
            className="inline-flex items-center gap-1.5 rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-900 px-3 py-1.5 text-sm font-medium"
          >
            <Globe className="h-4 w-4" aria-hidden="true" />
            <span>{t.langSwitchLabel}</span>
          </button>
          <button
            type="button"
            data-testid="theme-toggle"
            onClick={toggleTheme}
            className="inline-flex items-center gap-1.5 rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-900 px-3 py-1.5 text-sm font-medium"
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

      <main className="flex-1 flex items-center justify-center p-4">
        <div className="w-full max-w-md space-y-4">
          {serverUnreachable && (
            <ErrorBanner
              error={new ApiClientError(0, 'NETWORK_UNREACHABLE', t.statusUnreachableBody)}
              onRetry={() => void refreshAll()}
            />
          )}

          <TwoMinuteGuideBanner compact />

          <section
            data-testid="login-panel"
            aria-labelledby="login-heading"
            className="rounded-2xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 shadow-sm space-y-4"
          >
            <div className="flex items-center gap-2">
              <Lock className="h-5 w-5 text-blue-700 dark:text-blue-400" aria-hidden="true" />
              <h1 id="login-heading" className="text-lg font-bold">
                {t.signInTitle}
              </h1>
            </div>

            {authError && (
              <p role="alert" className="rounded-lg border border-rose-300 dark:border-rose-800 bg-rose-50 dark:bg-rose-950/40 p-3 text-sm text-rose-800 dark:text-rose-200">
                {authError}
              </p>
            )}

            {recoverSuccess && (
              <p data-testid="recover-password-success" role="status" className="rounded-lg border border-emerald-300 dark:border-emerald-800 bg-emerald-50 dark:bg-emerald-950/40 p-3 text-sm text-emerald-900 dark:text-emerald-200">
                {recoverSuccess}
              </p>
            )}

            {recoveryMode ? (
              <form data-testid="recover-password-form" onSubmit={(e) => void handleRecoverPassword(e)} className="space-y-3">
                <div>
                  <label htmlFor="recover-user" className="block text-sm font-medium mb-1">
                    {language === 'bn' ? 'ইউজারনেম বা ইমেইল' : 'Username or Email'}
                  </label>
                  <input
                    id="recover-user"
                    type="text"
                    value={recoverUser}
                    onChange={(e) => setRecoverUser(e.target.value)}
                    required
                    className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm"
                  />
                </div>
                <div>
                  <label htmlFor="recover-totp" className="block text-sm font-medium mb-1">
                    {language === 'bn' ? '৬-ডিজিট ২FA কোড' : '6-Digit Authenticator Code'}
                  </label>
                  <input
                    id="recover-totp"
                    type="text"
                    value={recoverTotp}
                    onChange={(e) => setRecoverTotp(e.target.value)}
                    required
                    maxLength={6}
                    className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm font-mono"
                  />
                </div>
                <div>
                  <label htmlFor="recover-new-pass" className="block text-sm font-medium mb-1">
                    {language === 'bn' ? 'নতুন পাসওয়ার্ড (১০+ অক্ষর)' : 'New Password (10+ characters)'}
                  </label>
                  <div className="relative">
                    <input
                      id="recover-new-pass"
                      type={showRecoverPass ? 'text' : 'password'}
                      value={recoverNewPass}
                      onChange={(e) => setRecoverNewPass(e.target.value)}
                      minLength={10}
                      required
                      className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 pr-10 text-sm"
                    />
                    <button
                      type="button"
                      aria-label={showRecoverPass ? 'Hide password' : 'Show password'}
                      onClick={() => setShowRecoverPass((prev) => !prev)}
                      className="absolute inset-y-0 right-0 flex items-center px-3 text-slate-500 hover:text-slate-700 dark:text-slate-400 dark:hover:text-slate-200"
                    >
                      {showRecoverPass ? <EyeOff className="h-4 w-4" aria-hidden="true" /> : <Eye className="h-4 w-4" aria-hidden="true" />}
                    </button>
                  </div>
                </div>
                <div>
                  <label htmlFor="recover-confirm-pass" className="block text-sm font-medium mb-1">
                    {language === 'bn' ? 'নতুন পাসওয়ার্ড নিশ্চিত করুন' : 'Confirm New Password'}
                  </label>
                  <input
                    id="recover-confirm-pass"
                    type={showRecoverPass ? 'text' : 'password'}
                    value={recoverConfirmPass}
                    onChange={(e) => setRecoverConfirmPass(e.target.value)}
                    minLength={10}
                    required
                    className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm"
                  />
                </div>
                <button
                  type="submit"
                  disabled={recoverBusy}
                  data-testid="recover-password-submit"
                  className="w-full rounded-lg bg-blue-700 px-4 py-2.5 text-sm font-semibold text-white hover:bg-blue-800 disabled:opacity-50"
                >
                  {recoverBusy
                    ? language === 'bn'
                      ? 'রিসেট হচ্ছে...'
                      : 'Resetting...'
                    : language === 'bn'
                      ? '২FA দিয়ে পাসওয়ার্ড রিসেট করুন'
                      : 'Reset Password with 2FA'}
                </button>
                <button
                  type="button"
                  onClick={() => {
                    setAuthError(null);
                    setRecoveryMode(false);
                  }}
                  className="w-full rounded-lg border border-slate-300 dark:border-slate-700 px-4 py-2 text-xs font-medium"
                >
                  {language === 'bn' ? 'সাইন ইনে ফিরুন' : 'Back to Sign In'}
                </button>
              </form>
            ) : !pending2FaSession ? (
              <form onSubmit={(e) => void handleLogin(e)} className="space-y-3">
                <div>
                  <label htmlFor="login-user" className="block text-sm font-medium mb-1">
                    {language === 'bn' ? 'ইউজারনেম বা ইমেইল' : 'Username or Email'}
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
                    {language === 'bn' ? 'পাসওয়ার্ড' : 'Password'}
                  </label>
                  <div className="relative">
                    <input
                      id="login-pass"
                      type={showPassword ? 'text' : 'password'}
                      value={password}
                      onChange={(e) => setPassword(e.target.value)}
                      required
                      className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 pr-10 text-sm"
                    />
                    <button
                      type="button"
                      data-testid="toggle-login-pass"
                      aria-label={showPassword ? 'Hide password' : 'Show password'}
                      onClick={() => setShowPassword((prev) => !prev)}
                      className="absolute inset-y-0 right-0 flex items-center px-3 text-slate-500 hover:text-slate-700 dark:text-slate-400 dark:hover:text-slate-200"
                    >
                      {showPassword ? <EyeOff className="h-4 w-4" aria-hidden="true" /> : <Eye className="h-4 w-4" aria-hidden="true" />}
                    </button>
                  </div>
                </div>
                <button
                  type="submit"
                  className="w-full rounded-lg bg-blue-700 px-4 py-2.5 text-sm font-semibold text-white hover:bg-blue-800"
                >
                  {language === 'bn' ? 'পরবর্তী ধাপ' : 'Continue'}
                </button>
                <div className="text-right">
                  <button
                    type="button"
                    data-testid="forgot-password-toggle"
                    onClick={() => {
                      setAuthError(null);
                      setRecoverSuccess(null);
                      setRecoverUser(username);
                      setRecoveryMode(true);
                    }}
                    className="inline-block py-1.5 px-1 text-xs font-medium text-blue-700 dark:text-blue-300 hover:underline"
                  >
                    {language === 'bn' ? 'পাসওয়ার্ড ভুলে গেছেন? (২FA দিয়ে রিসেট)' : 'Forgot Password? (Reset with 2FA)'}
                  </button>
                </div>
              </form>
            ) : (
              <form onSubmit={(e) => void handleVerify2fa(e)} className="space-y-3">
                <div>
                  <label htmlFor="totp-input" className="block text-sm font-medium mb-1">
                    {language === 'bn' ? '৬-ডিজিট ২FA কোড' : '6-Digit Authenticator Code'}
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
                  className="w-full rounded-lg bg-blue-700 px-4 py-2.5 text-sm font-semibold text-white hover:bg-blue-800"
                >
                  {language === 'bn' ? 'যাচাই ও লগইন' : 'Verify 2FA'}
                </button>
              </form>
            )}

            <div className="pt-3 border-t border-slate-200 dark:border-slate-800 flex flex-wrap items-center justify-between gap-2 text-xs">
              <Link to="/roles" className="font-medium text-blue-700 dark:text-blue-300 hover:underline py-1">
                {language === 'bn' ? '১০-রোল পোর্টাল' : '10-Role Portal'}
              </Link>
              <Link to="/public/admissions" className="font-medium text-blue-700 dark:text-blue-300 hover:underline py-1">
                {language === 'bn' ? 'অনলাইন ভর্তি পোর্টাল' : 'Public Admissions'}
              </Link>
              <Link to="/public/help" className="font-medium text-blue-700 dark:text-blue-300 hover:underline py-1">
                {language === 'bn' ? 'ব্যবহার নির্দেশিকা' : 'Help Guide'}
              </Link>
            </div>
          </section>
        </div>
      </main>
    </div>
  );
}
