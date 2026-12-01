import { useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { Globe, GraduationCap, Lock, Moon, Sun } from 'lucide-react';
import { ApiClientError, erpApi } from '@sms/shared';
import { useApp } from '../../context/AppContext';
import { ErrorBanner } from '../../components/ErrorBanner';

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
  } = useApp();

  const [username, setUsername] = useState(prefilledUsername);
  const [password, setPassword] = useState('');
  const [pending2FaSession, setPending2FaSession] = useState<string | null>(null);
  const [totpCode, setTotpCode] = useState('');
  const [authError, setAuthError] = useState<string | null>(null);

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

        <div className="flex items-center gap-2">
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

            {!pending2FaSession ? (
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
                  className="w-full rounded-lg bg-blue-700 px-4 py-2.5 text-sm font-semibold text-white hover:bg-blue-800"
                >
                  {language === 'bn' ? 'পরবর্তী ধাপ' : 'Continue'}
                </button>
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
              <Link to="/public/admissions" className="font-medium text-blue-700 dark:text-blue-300 hover:underline">
                {language === 'bn' ? 'অনলাইন ভর্তি পোর্টাল' : 'Public Admissions'}
              </Link>
              <Link to="/public/help" className="font-medium text-blue-700 dark:text-blue-300 hover:underline">
                {language === 'bn' ? 'ব্যবহার নির্দেশিকা' : 'Help Guide'}
              </Link>
            </div>
          </section>
        </div>
      </main>
    </div>
  );
}
