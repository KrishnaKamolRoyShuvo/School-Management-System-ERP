import { useCallback, useEffect, useMemo, useState } from 'react';
import { Download, Lock, Search, ShieldCheck, Unlock } from 'lucide-react';
import {
  type ApiClientError,
  erpApi,
  localizeDigits,
  type RolePolicyMatrixDto,
} from '@sms/shared';
import { toApiError, useApp } from '../context/AppContext';
import { ErrorBanner } from './ErrorBanner';

export function SuperAdminRolePolicyPanel() {
  const { apiBase, language } = useApp();
  const isBn = language === 'bn';

  const [matrix, setMatrix] = useState<RolePolicyMatrixDto | null>(null);
  const [selectedRoleCode, setSelectedRoleCode] = useState<string>('GUARDIAN');
  const [searchTerm, setSearchTerm] = useState('');
  const [categoryFilter, setCategoryFilter] = useState<string>('ALL');
  const [busyKey, setBusyKey] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [error, setError] = useState<ApiClientError | null>(null);

  const loadMatrix = useCallback(async () => {
    setError(null);
    try {
      const res = await erpApi.getSuperAdminRolePolicy(apiBase);
      setMatrix(res);
      setSelectedRoleCode((prev) =>
        prev && res.roles.some((r) => r.roleCode === prev)
          ? prev
          : (res.roles[0]?.roleCode ?? 'GUARDIAN'),
      );
    } catch (err) {
      setError(toApiError(err));
    }
  }, [apiBase]);

  useEffect(() => {
    void loadMatrix();
  }, [loadMatrix]);

  const activeRole = useMemo(
    () => matrix?.roles.find((r) => r.roleCode === selectedRoleCode) ?? matrix?.roles[0] ?? null,
    [matrix, selectedRoleCode],
  );

  const categories = useMemo(() => {
    if (!activeRole) return ['ALL'];
    const unique = Array.from(new Set(activeRole.features.map((f) => f.category)));
    return ['ALL', ...unique];
  }, [activeRole]);

  const filteredFeatures = useMemo(() => {
    if (!activeRole) return [];
    const q = searchTerm.trim().toLowerCase();
    return activeRole.features.filter((feat) => {
      if (categoryFilter !== 'ALL' && feat.category !== categoryFilter) return false;
      if (!q) return true;
      return (
        feat.featureCode.toLowerCase().includes(q) ||
        feat.labelEn.toLowerCase().includes(q) ||
        feat.labelBn.toLowerCase().includes(q) ||
        feat.category.toLowerCase().includes(q)
      );
    });
  }, [activeRole, categoryFilter, searchTerm]);

  const totalFeaturesCount = useMemo(
    () => matrix?.roles.reduce((sum, r) => sum + r.features.length, 0) ?? 0,
    [matrix],
  );

  const totalEnabledCount = useMemo(
    () => matrix?.roles.reduce((sum, r) => sum + r.features.filter((f) => f.isEnabled).length, 0) ?? 0,
    [matrix],
  );

  const handleToggleFeature = async (roleCode: string, featureCode: string, nextEnabled: boolean) => {
    setBusyKey(`${roleCode}:${featureCode}`);
    setError(null);
    setNotice(null);
    try {
      const updated = await erpApi.toggleRolePolicyFeature(roleCode, featureCode, nextEnabled, apiBase);
      setMatrix(updated);
      setNotice(
        isBn
          ? `${featureCode} ${nextEnabled ? 'চালু' : 'বন্ধ'} করা হয়েছে।`
          : `Updated ${featureCode} -> ${nextEnabled ? 'Enabled' : 'Disabled'}.`,
      );
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusyKey(null);
    }
  };

  const handleBatchRole = async (enableAll: boolean) => {
    if (!activeRole) return;
    setBusyKey('BATCH');
    setError(null);
    setNotice(null);
    try {
      const toggles = activeRole.features
        .filter((f) => enableAll || !f.featureCode.endsWith('.dashboard'))
        .map((f) => ({
          roleCode: activeRole.roleCode,
          featureCode: f.featureCode,
          isEnabled: enableAll ? true : f.featureCode.endsWith('.dashboard') || f.featureCode.endsWith('.require_2fa'),
        }));
      const updated = await erpApi.batchUpdateRolePolicy(toggles, apiBase);
      setMatrix(updated);
      setNotice(
        isBn
          ? `${activeRole.labelBn} রোলের ফিচারসমূহ আপডেট করা হয়েছে।`
          : `Batch updated ${activeRole.labelEn} features.`,
      );
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusyKey(null);
    }
  };

  const handleLockToggle = async (lock: boolean) => {
    setBusyKey('POLICY_LOCK');
    setError(null);
    setNotice(null);
    try {
      const lockDto = lock
        ? await erpApi.lockRolePolicy(apiBase)
        : await erpApi.unlockRolePolicy(apiBase);
      setMatrix((prev) => (prev ? { ...prev, policyLock: lockDto } : prev));
      setNotice(
        lock
          ? isBn
            ? 'পলিসি সফলভাবে ECDSA স্বাক্ষরসহ লক করা হয়েছে।'
            : 'Policy locked and signed with ECDSA.'
          : isBn
            ? 'পলিসি আনলক করা হয়েছে।'
            : 'Policy unlocked.',
      );
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusyKey(null);
    }
  };

  const handleExportJson = () => {
    if (!matrix) return;
    const blob = new Blob([JSON.stringify(matrix, null, 2)], { type: 'application/json' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = `role-policy-${matrix.institutionId}.json`;
    a.click();
    URL.revokeObjectURL(url);
  };

  return (
    <div data-testid="role-policy-configurator" className="space-y-5">
      <ErrorBanner error={error} onRetry={() => void loadMatrix()} />

      {notice && (
        <div
          data-testid="role-policy-notice"
          className="rounded-xl border border-emerald-400 bg-emerald-50 dark:bg-emerald-950/40 px-4 py-2.5 text-xs sm:text-sm text-emerald-950 dark:text-emerald-100"
        >
          {notice}
        </div>
      )}

      {matrix && (
        <>
          <div
            data-testid="policy-lock-status"
            className={`rounded-xl border p-4 flex flex-wrap items-center justify-between gap-4 ${
              matrix.policyLock.isLocked
                ? 'border-blue-300 dark:border-blue-700 bg-blue-50/70 dark:bg-blue-950/30'
                : 'border-slate-200 dark:border-slate-800 bg-slate-50/70 dark:bg-slate-950/50'
            }`}
          >
            <div className="space-y-1">
              <div className="flex flex-wrap items-center gap-2">
                <ShieldCheck className="h-5 w-5 text-blue-700 dark:text-blue-300" aria-hidden="true" />
                <span className="font-bold text-sm sm:text-base">
                  {matrix.policyLock.isLocked
                    ? isBn ? 'ECDSA পলিসি লক: সক্রিয় (Locked)' : 'ECDSA Policy Lock: Locked & Signed'
                    : isBn ? 'ECDSA পলিসি লক: আনলকড' : 'ECDSA Policy Lock: Unlocked'}
                </span>
                <span
                  className={`rounded px-2 py-0.5 text-[11px] font-mono font-semibold ${
                    matrix.policyLock.isSignatureValid
                      ? 'bg-emerald-100 text-emerald-900 dark:bg-emerald-950/60 dark:text-emerald-200'
                      : 'bg-amber-100 text-amber-900 dark:bg-amber-950/60 dark:text-amber-200'
                  }`}
                >
                  {matrix.policyLock.isSignatureValid ? 'SIG VALID' : 'UNSIGNED'}
                </span>
              </div>
              <div className="text-xs text-slate-600 dark:text-slate-300 font-mono">
                {localizeDigits(totalEnabledCount, language)} / {localizeDigits(totalFeaturesCount, language)}{' '}
                {isBn ? 'টি ফিচার সক্রিয় (১০ রোল)' : 'features enabled across 10 roles'}
                {matrix.policyLock.keyId ? ` · Key: ${matrix.policyLock.keyId}` : ''}
              </div>
            </div>

            <div className="flex flex-wrap items-center gap-2">
              <button
                type="button"
                data-testid="btn-lock-policy"
                disabled={busyKey === 'POLICY_LOCK'}
                onClick={() => void handleLockToggle(true)}
                className="inline-flex items-center gap-1.5 rounded-lg bg-blue-700 px-3.5 py-2 text-xs sm:text-sm font-semibold text-white hover:bg-blue-800 disabled:opacity-50"
              >
                <Lock className="h-4 w-4" aria-hidden="true" />
                <span>{isBn ? 'পলিসি লক ও সাইন (ECDSA)' : 'Lock & Sign Policy (ECDSA)'}</span>
              </button>
              <button
                type="button"
                data-testid="btn-unlock-policy"
                disabled={busyKey === 'POLICY_LOCK' || !matrix.policyLock.isLocked}
                onClick={() => void handleLockToggle(false)}
                className="inline-flex items-center gap-1.5 rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-900 px-3.5 py-2 text-xs sm:text-sm font-semibold hover:bg-slate-100 dark:hover:bg-slate-800 disabled:opacity-40"
              >
                <Unlock className="h-4 w-4" aria-hidden="true" />
                <span>{isBn ? 'আনলক' : 'Unlock Policy'}</span>
              </button>
              <button
                type="button"
                data-testid="btn-export-policy"
                onClick={handleExportJson}
                className="inline-flex items-center gap-1.5 rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-900 px-3 py-2 text-xs sm:text-sm font-medium hover:bg-slate-100 dark:hover:bg-slate-800"
              >
                <Download className="h-4 w-4" aria-hidden="true" />
                <span>{isBn ? 'JSON এক্সপোর্ট' : 'Export Policy JSON'}</span>
              </button>
            </div>
          </div>

          <div
            role="tablist"
            aria-label={isBn ? '১০টি রোল নির্বাচন' : 'Select Role to Configure'}
            className="flex flex-wrap gap-1.5"
          >
            {matrix.roles.map((role) => {
              const enabledCount = role.features.filter((f) => f.isEnabled).length;
              const selected = activeRole?.roleCode === role.roleCode;
              return (
                <button
                  key={role.roleCode}
                  type="button"
                  role="tab"
                  aria-selected={selected}
                  data-testid={`policy-role-tab-${role.roleCode}`}
                  onClick={() => {
                    setSelectedRoleCode(role.roleCode);
                    setCategoryFilter('ALL');
                  }}
                  className={`rounded-lg border px-3 py-2 text-xs sm:text-sm font-semibold transition-colors flex items-center gap-2 ${
                    selected
                      ? 'border-blue-700 bg-blue-700 text-white'
                      : 'border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/60 text-slate-800 dark:text-slate-200 hover:bg-slate-100 dark:hover:bg-slate-800'
                  }`}
                >
                  <span>{isBn ? role.labelBn : role.labelEn}</span>
                  <span
                    className={`rounded px-1.5 py-0.5 text-[11px] font-mono ${
                      selected
                        ? 'bg-blue-800 text-blue-100'
                        : 'bg-white dark:bg-slate-900 text-slate-600 dark:text-slate-300'
                    }`}
                  >
                    {enabledCount}/{role.features.length}
                  </span>
                </button>
              );
            })}
          </div>

          {activeRole && (
            <div className="rounded-xl border border-slate-200 dark:border-slate-800 p-4 space-y-4">
              <div className="flex flex-wrap items-start justify-between gap-3">
                <div>
                  <h2 className="text-base font-bold">
                    {isBn ? activeRole.labelBn : activeRole.labelEn}{' '}
                    <span className="font-mono text-xs text-slate-500">({activeRole.roleCode})</span>
                  </h2>
                  <p className="text-xs sm:text-sm text-slate-600 dark:text-slate-300 mt-0.5">
                    {isBn ? activeRole.summaryBn : activeRole.summaryEn}
                  </p>
                </div>

                <div className="flex flex-wrap items-center gap-2">
                  <button
                    type="button"
                    data-testid={`batch-enable-${activeRole.roleCode}`}
                    disabled={busyKey === 'BATCH'}
                    onClick={() => void handleBatchRole(true)}
                    className="rounded-lg bg-emerald-700 px-3 py-1.5 text-xs font-semibold text-white hover:bg-emerald-800 disabled:opacity-50"
                  >
                    {isBn ? 'সব চালু করুন' : 'Enable All for Role'}
                  </button>
                  <button
                    type="button"
                    data-testid={`batch-lock-optional-${activeRole.roleCode}`}
                    disabled={busyKey === 'BATCH'}
                    onClick={() => void handleBatchRole(false)}
                    className="rounded-lg border border-slate-300 dark:border-slate-700 px-3 py-1.5 text-xs font-semibold hover:bg-slate-100 dark:hover:bg-slate-800 disabled:opacity-50"
                  >
                    {isBn ? 'ঐচ্ছিক ফিচার বন্ধ করুন' : 'Lock Optional Features'}
                  </button>
                </div>
              </div>

              <div className="flex flex-wrap items-center justify-between gap-3">
                <div className="relative flex-1 min-w-[200px] max-w-sm">
                  <Search className="h-4 w-4 text-slate-400 absolute left-3 top-2.5" aria-hidden="true" />
                  <input
                    type="search"
                    aria-label={isBn ? 'ফিচার খুঁজুন' : 'Filter features'}
                    placeholder={isBn ? 'ফিচার বা কোড খুঁজুন...' : 'Search feature name or code...'}
                    value={searchTerm}
                    onChange={(e) => setSearchTerm(e.target.value)}
                    className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 pl-9 pr-3 py-1.5 text-xs sm:text-sm"
                  />
                </div>

                <div className="flex flex-wrap gap-1.5">
                  {categories.map((cat) => (
                    <button
                      key={cat}
                      type="button"
                      onClick={() => setCategoryFilter(cat)}
                      className={`rounded-md px-2.5 py-1 text-xs font-medium ${
                        categoryFilter === cat
                          ? 'bg-slate-900 text-white dark:bg-slate-100 dark:text-slate-900'
                          : 'bg-slate-100 dark:bg-slate-800 text-slate-700 dark:text-slate-300'
                      }`}
                    >
                      {cat}
                    </button>
                  ))}
                </div>
              </div>

              <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
                {filteredFeatures.map((feat) => {
                  const key = `${activeRole.roleCode}:${feat.featureCode}`;
                  return (
                    <div
                      key={feat.featureCode}
                      className="flex items-center justify-between gap-3 rounded-xl border border-slate-200 dark:border-slate-800 bg-slate-50/50 dark:bg-slate-950/40 p-3.5"
                    >
                      <div className="min-w-0">
                        <div className="text-sm font-semibold text-slate-900 dark:text-slate-100">
                          {isBn ? feat.labelBn : feat.labelEn}
                        </div>
                        <div className="text-[11px] font-mono text-slate-600 dark:text-slate-300 truncate">
                          {feat.featureCode} · {feat.category}
                        </div>
                      </div>
                      <button
                        type="button"
                        role="switch"
                        aria-checked={feat.isEnabled}
                        aria-label={`${isBn ? feat.labelBn : feat.labelEn} (${feat.featureCode})`}
                        data-testid={`feature-toggle-${activeRole.roleCode}-${feat.featureCode}`}
                        disabled={busyKey === key}
                        onClick={() => void handleToggleFeature(activeRole.roleCode, feat.featureCode, !feat.isEnabled)}
                        className={`shrink-0 rounded-lg px-3 py-1.5 text-xs font-semibold transition-colors disabled:opacity-50 ${
                          feat.isEnabled
                            ? 'bg-emerald-700 text-white hover:bg-emerald-800'
                            : 'bg-slate-200 text-slate-800 dark:bg-slate-800 dark:text-slate-200 hover:bg-slate-300 dark:hover:bg-slate-700'
                        }`}
                      >
                        {feat.isEnabled ? (isBn ? 'চালু' : 'Enabled') : (isBn ? 'বন্ধ' : 'Disabled')}
                      </button>
                    </div>
                  );
                })}
              </div>
            </div>
          )}
        </>
      )}
    </div>
  );
}
