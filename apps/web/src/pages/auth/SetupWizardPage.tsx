import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { Eye, EyeOff, Globe, GraduationCap, Moon, Sun } from 'lucide-react';
import { ApiClientError, erpApi } from '@sms/shared';
import { useApp, toApiError } from '../../context/AppContext';
import { ErrorBanner } from '../../components/ErrorBanner';

export function SetupWizardPage() {
  const navigate = useNavigate();
  const {
    apiBase,
    language,
    toggleLanguage,
    theme,
    toggleTheme,
    t,
    serverUnreachable,
    refreshAll,
    lastBootstrapResult,
    setLastBootstrapResult,
    setPrefilledUsername,
  } = useApp();

  const [instEn, setInstEn] = useState('Dhaka Model School');
  const [instBn, setInstBn] = useState('ঢাকা মডেল স্কুল');
  const [branchCode, setBranchCode] = useState('DHKA');
  const [saUser, setSaUser] = useState('superadmin');
  const [saPass, setSaPass] = useState('');
  const [saPassConfirm, setSaPassConfirm] = useState('');
  const [vaultPass, setVaultPass] = useState('');
  const [showSaPass, setShowSaPass] = useState(false);
  const [showSaPassConfirm, setShowSaPassConfirm] = useState(false);
  const [showVaultPass, setShowVaultPass] = useState(false);
  const [error, setError] = useState<ReturnType<typeof toApiError> | null>(null);
  const [submitting, setSubmitting] = useState(false);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setError(null);
    if (saPass.length < 10) {
      setError(new ApiClientError(400, 'WEAK_PASSWORD', language === 'bn' ? 'পাসওয়ার্ড কমপক্ষে ১০ অক্ষরের হতে হবে।' : 'Password must be at least 10 characters.'));
      return;
    }
    if (saPass !== saPassConfirm) {
      setError(new ApiClientError(400, 'PASSWORD_MISMATCH', language === 'bn' ? 'পাসওয়ার্ড ও নিশ্চিত পাসওয়ার্ড মেলেনি।' : 'Password and Confirm Password do not match.'));
      return;
    }
    if (vaultPass.length < 10) {
      setError(new ApiClientError(400, 'WEAK_VAULT_PASSPHRASE', language === 'bn' ? 'ভল্ট পাসফ্রেজ কমপক্ষে ১০ অক্ষরের হতে হবে।' : 'Security Vault Passphrase must be at least 10 characters.'));
      return;
    }
    setSubmitting(true);
    try {
      const res = await erpApi.bootstrap(
        {
          institutionNameEn: instEn,
          institutionNameBn: instBn,
          eiin: '108918',
          topologyMode: 'Hybrid',
          initialWingCode: 'MAIN',
          initialWingNameEn: 'Main Wing',
          initialWingNameBn: 'মূল শাখা',
          initialBranchCode: branchCode.trim().toUpperCase(),
          initialBranchNameEn: 'Main Branch',
          initialBranchNameBn: 'প্রধান শাখা',
          superAdminUsername: saUser,
          superAdminEmail: `${saUser}@school.edu.bd`,
          superAdminPhoneE164: '+8801711000001',
          superAdminPassword: saPass,
          superAdminVaultPassphrase: vaultPass,
          ownerUsername: 'owner',
          ownerEmail: 'owner@school.edu.bd',
          ownerPhoneE164: '+8801711000002',
          ownerPassword: saPass,
        },
        apiBase,
      );
      setLastBootstrapResult(res);
      setPrefilledUsername(saUser);
      await refreshAll();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div className="min-h-screen bg-slate-50 text-slate-900 dark:bg-slate-950 dark:text-slate-100 flex flex-col">
      <header className="px-4 py-4 max-w-4xl w-full mx-auto flex flex-wrap items-center justify-between gap-2">
        <div className="flex items-center gap-2.5">
          <div className="flex h-9 w-9 items-center justify-center rounded-lg bg-blue-700 text-white font-bold">
            <GraduationCap className="h-5 w-5" aria-hidden="true" />
          </div>
          <span className="font-bold text-base sm:text-lg">{t.appName}</span>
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
        <div className="w-full max-w-2xl space-y-4">
          {serverUnreachable && (
            <ErrorBanner error={toApiError(new Error('Network down'))} onRetry={() => void refreshAll()} />
          )}

          {lastBootstrapResult ? (
            <section
              data-testid="bootstrap-success"
              className="rounded-2xl border border-emerald-400 bg-white dark:bg-slate-900 p-6 space-y-4 shadow-sm"
            >
              <h1 className="text-xl font-bold text-emerald-800 dark:text-emerald-300">
                {language === 'bn' ? 'প্রতিষ্ঠান সফলভাবে চালু হয়েছে!' : 'Institution Setup Complete!'}
              </h1>
              <p className="text-sm text-slate-600 dark:text-slate-300">
                {language === 'bn'
                  ? 'আপনার Authenticator অ্যাপে নিচের QR কোডটি স্ক্যান করুন অথবা সিক্রেট কী সংরক্ষণ করুন:'
                  : 'Scan this QR code in Google Authenticator / Authy, or save the Base32 secret key below:'}
              </p>

              <div className="flex flex-col sm:flex-row items-center gap-4 rounded-xl border border-slate-200 dark:border-slate-800 p-4">
                {lastBootstrapResult.superAdminTotpQrDataUri && (
                  <img
                    data-testid="bootstrap-totp-qr"
                    src={lastBootstrapResult.superAdminTotpQrDataUri}
                    alt="Super Admin 2FA QR Code"
                    className="h-36 w-36 rounded-lg bg-white p-1"
                  />
                )}
                <div className="space-y-1 min-w-0">
                  <div className="text-xs font-semibold uppercase tracking-wider text-slate-500 dark:text-slate-400">
                    Super Admin Username
                  </div>
                  <div className="font-mono text-sm font-bold">{saUser}</div>
                  <div className="text-xs font-semibold uppercase tracking-wider text-slate-500 dark:text-slate-400 pt-2">
                    Super Admin 2FA Secret (Base32)
                  </div>
                  <div
                    data-testid="bootstrap-totp-secret"
                    className="font-mono text-sm font-bold break-all select-all"
                  >
                    {lastBootstrapResult.superAdminTotpSecretBase32}
                  </div>
                </div>
              </div>

              <button
                type="button"
                data-testid="proceed-to-signin"
                onClick={() => {
                  setLastBootstrapResult(null);
                  navigate('/login');
                }}
                className="rounded-lg bg-blue-700 px-5 py-2.5 text-sm font-semibold text-white hover:bg-blue-800"
              >
                {language === 'bn' ? 'লগইনে যান' : 'Proceed to Sign In'}
              </button>
            </section>
          ) : (
            <section
              data-testid="bootstrap-panel"
              className="rounded-2xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-5 shadow-sm"
            >
              <div>
                <h1 className="text-xl font-bold">
                  {language === 'bn' ? 'প্রাথমিক প্রতিষ্ঠান সেটআপ' : 'First-Time School Setup'}
                </h1>
                <p className="text-sm text-slate-600 dark:text-slate-300 mt-1">
                  {language === 'bn'
                    ? 'আপনার স্কুল বা কলেজের মূল শাখা ও সুপার অ্যাডমিন অ্যাকাউন্ট তৈরি করুন।'
                    : 'Configure your institution, primary 4-letter branch code, and Super Admin credentials.'}
                </p>
              </div>

              <ErrorBanner error={error} />

              <form
                data-testid="bootstrap-form"
                onSubmit={(e) => void handleSubmit(e)}
                className="grid grid-cols-1 sm:grid-cols-2 gap-4 text-sm"
              >
                <div>
                  <label htmlFor="boot-inst-en" className="block text-xs font-medium mb-1">
                    Institution Name (English)
                  </label>
                  <input
                    id="boot-inst-en"
                    value={instEn}
                    onChange={(e) => setInstEn(e.target.value)}
                    required
                    className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2"
                  />
                </div>
                <div>
                  <label htmlFor="boot-inst-bn" className="block text-xs font-medium mb-1">
                    Institution Name (বাংলা)
                  </label>
                  <input
                    id="boot-inst-bn"
                    value={instBn}
                    onChange={(e) => setInstBn(e.target.value)}
                    required
                    className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2"
                  />
                </div>
                <div>
                  <label htmlFor="boot-branch-code" className="block text-xs font-medium mb-1">
                    Branch Code (4 Uppercase Letters)
                  </label>
                  <input
                    id="boot-branch-code"
                    value={branchCode}
                    onChange={(e) => setBranchCode(e.target.value)}
                    maxLength={4}
                    required
                    className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 font-mono uppercase"
                  />
                </div>
                <div>
                  <label htmlFor="boot-sa-user" className="block text-xs font-medium mb-1">
                    Super Admin Username
                  </label>
                  <input
                    id="boot-sa-user"
                    value={saUser}
                    onChange={(e) => setSaUser(e.target.value)}
                    required
                    className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2"
                  />
                </div>
                <div>
                  <label htmlFor="boot-sa-pass" className="block text-xs font-medium mb-1">
                    Password (10+ characters)
                  </label>
                  <div className="relative">
                    <input
                      id="boot-sa-pass"
                      type={showSaPass ? 'text' : 'password'}
                      value={saPass}
                      onChange={(e) => setSaPass(e.target.value)}
                      placeholder="At least 10 characters"
                      minLength={10}
                      required
                      className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 pr-10"
                    />
                    <button
                      type="button"
                      data-testid="toggle-boot-sa-pass"
                      aria-label={showSaPass ? 'Hide password' : 'Show password'}
                      onClick={() => setShowSaPass((prev) => !prev)}
                      className="absolute inset-y-0 right-0 flex items-center px-3 text-slate-500 hover:text-slate-700 dark:text-slate-400 dark:hover:text-slate-200"
                    >
                      {showSaPass ? <EyeOff className="h-4 w-4" aria-hidden="true" /> : <Eye className="h-4 w-4" aria-hidden="true" />}
                    </button>
                  </div>
                </div>
                <div>
                  <label htmlFor="boot-sa-pass-confirm" className="block text-xs font-medium mb-1">
                    Confirm Password
                  </label>
                  <div className="relative">
                    <input
                      id="boot-sa-pass-confirm"
                      type={showSaPassConfirm ? 'text' : 'password'}
                      value={saPassConfirm}
                      onChange={(e) => setSaPassConfirm(e.target.value)}
                      placeholder="Re-enter password"
                      minLength={10}
                      required
                      className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 pr-10"
                    />
                    <button
                      type="button"
                      data-testid="toggle-boot-sa-pass-confirm"
                      aria-label={showSaPassConfirm ? 'Hide confirm password' : 'Show confirm password'}
                      onClick={() => setShowSaPassConfirm((prev) => !prev)}
                      className="absolute inset-y-0 right-0 flex items-center px-3 text-slate-500 hover:text-slate-700 dark:text-slate-400 dark:hover:text-slate-200"
                    >
                      {showSaPassConfirm ? <EyeOff className="h-4 w-4" aria-hidden="true" /> : <Eye className="h-4 w-4" aria-hidden="true" />}
                    </button>
                  </div>
                </div>
                <div className="sm:col-span-2">
                  <label htmlFor="boot-vault-pass" className="block text-xs font-medium mb-1">
                    Security Vault Passphrase (10+ chars)
                  </label>
                  <div className="relative">
                    <input
                      id="boot-vault-pass"
                      type={showVaultPass ? 'text' : 'password'}
                      value={vaultPass}
                      onChange={(e) => setVaultPass(e.target.value)}
                      placeholder="At least 10 characters"
                      minLength={10}
                      required
                      className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 pr-10"
                    />
                    <button
                      type="button"
                      data-testid="toggle-boot-vault-pass"
                      aria-label={showVaultPass ? 'Hide vault passphrase' : 'Show vault passphrase'}
                      onClick={() => setShowVaultPass((prev) => !prev)}
                      className="absolute inset-y-0 right-0 flex items-center px-3 text-slate-500 hover:text-slate-700 dark:text-slate-400 dark:hover:text-slate-200"
                    >
                      {showVaultPass ? <EyeOff className="h-4 w-4" aria-hidden="true" /> : <Eye className="h-4 w-4" aria-hidden="true" />}
                    </button>
                  </div>
                </div>
                <div className="sm:col-span-2 pt-2">
                  <button
                    type="submit"
                    data-testid="bootstrap-submit"
                    disabled={submitting}
                    className="rounded-lg bg-blue-700 px-5 py-2.5 text-sm font-semibold text-white hover:bg-blue-800 disabled:opacity-50"
                  >
                    {submitting
                      ? language === 'bn'
                        ? 'তৈরি হচ্ছে...'
                        : 'Initializing...'
                      : language === 'bn'
                        ? 'প্রতিষ্ঠান চালু করুন'
                        : 'Initialize Institution'}
                  </button>
                </div>
              </form>
            </section>
          )}
        </div>
      </main>
    </div>
  );
}
