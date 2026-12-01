import { useCallback, useEffect, useState } from 'react';
import { RefreshCw } from 'lucide-react';
import {
  ApiClientError,
  erpApi,
  formatCurrencyBdt,
  formatDocumentNumber,
  type BasicAdminWorkspaceDto,
  type OpsJobRecordDto,
  type VaultAuditEntryDto,
  type VaultIntegrityResultDto,
} from '@sms/shared';
import { useApp, toApiError } from '../../context/AppContext';
import { ErrorBanner } from '../../components/ErrorBanner';

export function BasicAdminPage() {
  const { apiBase } = useApp();
  const [workspace, setWorkspace] = useState<BasicAdminWorkspaceDto | null>(null);
  const [jobs, setJobs] = useState<OpsJobRecordDto[]>([]);
  const [error, setError] = useState<ApiClientError | null>(null);

  const load = useCallback(async () => {
    setError(null);
    try {
      const [ws, j] = await Promise.all([erpApi.getBasicAdminWorkspace(apiBase), erpApi.getBasicAdminJobs(apiBase)]);
      setWorkspace(ws);
      setJobs(j);
    } catch (err) {
      setError(toApiError(err));
    }
  }, [apiBase]);

  useEffect(() => {
    void load();
  }, [load]);

  return (
    <section data-testid="admin-panel" className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4">
      <h1 className="text-lg font-semibold">Basic Admin Control Panel (Licensed Modules Only)</h1>
      <ErrorBanner error={error} onRetry={() => void load()} />
      {workspace && (
        <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-2 text-xs">
          <div className="font-semibold text-sm">
            Active License Modules:{' '}
            {workspace.license.enabledModules.length > 0
              ? workspace.license.enabledModules.join(', ')
              : 'All Core Modules (Unrestricted)'}
          </div>
          <div>Background Jobs in Scope: <strong>{jobs.length}</strong></div>
          {jobs.slice(0, 5).map((j) => (
            <div key={j.jobId} className="flex items-center justify-between rounded border border-slate-200 dark:border-slate-800 p-2">
              <span className="font-mono">{j.jobType} · {j.status}</span>
              {j.status === 'Failed' && (
                <button type="button" onClick={() => void erpApi.retryBasicAdminJob(j.jobId, apiBase).then(load)} className="rounded bg-blue-700 px-2 py-1 text-white font-semibold">
                  Retry
                </button>
              )}
            </div>
          ))}
        </div>
      )}
    </section>
  );
}

export function SuperAdminPage() {
  const { apiBase, controlPlane, refreshControlPlane } = useApp();
  if (!controlPlane) return null;

  return (
    <section data-testid="superadmin-panel" className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4">
      <h1 className="text-lg font-semibold">Super Admin Control Plane ({controlPlane.topologyMode})</h1>
      <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
        {controlPlane.features.map((f) => (
          <div key={f.featureCode} className="flex items-center justify-between rounded-lg border border-slate-200 dark:border-slate-800 p-3">
            <div>
              <div className="font-mono text-sm font-semibold">{f.featureCode}</div>
              <div className="text-xs text-slate-600 dark:text-slate-300">{f.moduleCode}</div>
            </div>
            <button
              type="button"
              onClick={() => void erpApi.toggleFeature(f.featureCode, f.moduleCode, !f.isEnabled, f.parametersJson, apiBase).then(refreshControlPlane)}
              className={`rounded-md px-3 py-1 text-xs font-semibold ${f.isEnabled ? 'bg-emerald-700 text-white' : 'bg-slate-200 dark:bg-slate-800'}`}
            >
              {f.isEnabled ? 'Enabled' : 'Disabled'}
            </button>
          </div>
        ))}
      </div>
    </section>
  );
}

export function BranchesPage() {
  const { apiBase, language, controlPlane, refreshControlPlane } = useApp();
  const [code, setCode] = useState('');
  const [nameEn, setNameEn] = useState('');
  const [nameBn, setNameBn] = useState('');
  const [error, setError] = useState<ApiClientError | null>(null);

  if (!controlPlane) return null;

  return (
    <section data-testid="branches-panel" className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4">
      <h1 className="text-lg font-semibold">Branch Code Directory</h1>
      <ErrorBanner error={error} />
      <div className="grid grid-cols-1 sm:grid-cols-3 gap-3">
        {controlPlane.branches.map((b) => (
          <div key={b.id} className="rounded-lg border border-slate-200 dark:border-slate-800 p-3">
            <span className="font-mono font-bold text-blue-700 dark:text-blue-300">{b.branchCode}</span>
            <div className="text-sm font-medium">{language === 'bn' ? b.nameBn : b.nameEn}</div>
          </div>
        ))}
      </div>
      <form
        onSubmit={(e) => {
          e.preventDefault();
          setError(null);
          void erpApi.createBranch(code, nameEn, nameBn, apiBase)
            .then(() => { setCode(''); setNameEn(''); setNameBn(''); return refreshControlPlane(); })
            .catch((err) => setError(toApiError(err)));
        }}
        className="grid grid-cols-1 sm:grid-cols-4 gap-2 pt-2"
      >
        <input placeholder="Code (e.g. DHKD)" value={code} onChange={(e) => setCode(e.target.value)} required maxLength={4} className="rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm font-mono uppercase" />
        <input placeholder="Branch Name (EN)" value={nameEn} onChange={(e) => setNameEn(e.target.value)} required className="rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
        <input placeholder="Branch Name (BN)" value={nameBn} onChange={(e) => setNameBn(e.target.value)} required className="rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
        <button type="submit" className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white">Add Branch</button>
      </form>
    </section>
  );
}

export function VaultPage() {
  const { apiBase } = useApp();
  const [logs, setLogs] = useState<VaultAuditEntryDto[]>([]);
  const [passphrase, setPassphrase] = useState('');
  const [totp, setTotp] = useState('');
  const [reason, setReason] = useState('');
  const [integrity, setIntegrity] = useState<VaultIntegrityResultDto | null>(null);
  const [error, setError] = useState<ApiClientError | null>(null);

  const load = useCallback(async () => {
    setError(null);
    try {
      setLogs(await erpApi.getVaultLogs(apiBase));
    } catch (err) {
      setError(toApiError(err));
    }
  }, [apiBase]);

  useEffect(() => {
    void load();
  }, [load]);

  return (
    <section data-testid="vault-panel" className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h1 className="text-lg font-semibold">Hash-Chained Security Vault</h1>
        <button type="button" onClick={() => void erpApi.verifyVaultIntegrity(apiBase).then(setIntegrity).catch((e) => setError(toApiError(e)))} className="rounded-lg bg-emerald-700 px-3 py-2 text-sm font-semibold text-white">
          Run Integrity Check
        </button>
      </div>
      <ErrorBanner error={error} onRetry={() => void load()} />
      {integrity && (
        <div className="rounded-lg border border-emerald-400 p-3 text-sm">
          Chain Intact: <strong>{String(integrity.isIntact)}</strong> · Verified Rows: {integrity.verifiedRowCount}
        </div>
      )}
      <form
        onSubmit={(e) => {
          e.preventDefault();
          void erpApi.unlockVault(passphrase, totp, reason, apiBase).then(load).catch((err) => setError(toApiError(err)));
        }}
        className="grid grid-cols-1 sm:grid-cols-4 gap-2"
      >
        <input type="password" placeholder="Vault Passphrase" value={passphrase} onChange={(e) => setPassphrase(e.target.value)} required className="rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
        <input placeholder="2FA Code" value={totp} onChange={(e) => setTotp(e.target.value)} required className="rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm font-mono" />
        <input placeholder="Inspection Reason" value={reason} onChange={(e) => setReason(e.target.value)} required className="rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
        <button type="submit" className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white">Unlock 10m</button>
      </form>
      <div className="space-y-2">
        {logs.map((log) => (
          <div key={log.id} className="rounded-lg border border-slate-200 dark:border-slate-800 p-3 text-xs">
            <div className="font-semibold">#{log.sequenceNo} · {log.actionCode} ({log.entityType})</div>
            <div className="font-mono mt-1 text-slate-600 dark:text-slate-300">{log.sensitivePayloadOrMask}</div>
          </div>
        ))}
      </div>
    </section>
  );
}

export function DiagnosticsPage() {
  const { language, t, readiness, serverUnreachable, refreshAll } = useApp();
  return (
    <div className="space-y-4">
      <section data-testid="readiness-panel" className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <h1 className="text-lg font-semibold">Platform Readiness &amp; Node Diagnostics</h1>
          <button type="button" onClick={() => void refreshAll()} className="inline-flex items-center gap-1.5 rounded-lg border border-slate-300 dark:border-slate-700 px-3 py-1.5 text-sm font-medium">
            <RefreshCw className="h-4 w-4" aria-hidden="true" />
            <span>Refresh</span>
          </button>
        </div>
        {serverUnreachable ? (
          <ErrorBanner error={new ApiClientError(0, 'NETWORK_UNREACHABLE', t.statusUnreachableBody)} onRetry={() => void refreshAll()} />
        ) : readiness && (
          <div className="grid grid-cols-1 sm:grid-cols-3 gap-3 text-sm">
            <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-3">
              <div className="text-xs text-slate-600 dark:text-slate-300">Status / Topology</div>
              <div className="font-semibold">{readiness.status} · {readiness.topologyMode}</div>
            </div>
            <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-3">
              <div className="text-xs text-slate-600 dark:text-slate-300">{t.sampleDocLabel}</div>
              <div className="font-mono font-bold" data-testid="sample-doc-number">{formatDocumentNumber(readiness.branchCode, 123)}</div>
            </div>
            <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-3">
              <div className="text-xs text-slate-600 dark:text-slate-300">{t.sampleFeeLabel}</div>
              <div className="font-bold" data-testid="sample-fee-amount">{formatCurrencyBdt(5000, language)}</div>
            </div>
          </div>
        )}
      </section>
    </div>
  );
}

export function ModulePendingWavePage({ titleEn, titleBn, apiPrefix }: { titleEn: string; titleBn: string; apiPrefix: string }) {
  const { language } = useApp();
  return (
    <section className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-2">
      <h1 className="text-lg font-semibold">{language === 'bn' ? titleBn : titleEn}</h1>
      <p className="text-sm text-slate-600 dark:text-slate-300">
        {language === 'bn'
          ? `ব্যাকএন্ড API (${apiPrefix}) সম্পূর্ণ সক্রিয় ও পরীক্ষিত; ইন্টারঅ্যাক্টিভ ফর্ম পরবর্তী UI ওয়েভে যুক্ত হচ্ছে।`
          : `Backend API (${apiPrefix}) is fully verified and active; interactive CRUD forms for this module are scheduled in the upcoming UI wave.`}
      </p>
    </section>
  );
}
