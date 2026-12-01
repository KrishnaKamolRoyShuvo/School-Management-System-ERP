import { useCallback, useEffect, useState } from 'react';
import {
  type ApiClientError,
  erpApi,
  formatCurrencyBdt,
  normalizeApiBaseUrl,
  type ConsolidatedLedgerReportDto,
  type ExecutiveDashboardDto,
  type TrialBalanceLineDto,
} from '@sms/shared';
import { useApp, toApiError } from '../../context/AppContext';
import { ErrorBanner } from '../../components/ErrorBanner';

export function AccountingPage() {
  const { apiBase, language, activeBranchId, controlPlane } = useApp();
  const [lines, setLines] = useState<TrialBalanceLineDto[] | null>(null);
  const [error, setError] = useState<ApiClientError | null>(null);

  const branchId = activeBranchId ?? controlPlane?.branches?.[0]?.id;

  const load = useCallback(async () => {
    if (!branchId) return;
    setError(null);
    try {
      setLines(await erpApi.getTrialBalance(branchId, apiBase));
    } catch (err) {
      setError(toApiError(err));
    }
  }, [apiBase, branchId]);

  useEffect(() => {
    void load();
  }, [load]);

  const totalDebit = (lines ?? []).reduce((a, b) => a + b.totalDebit, 0);
  const totalCredit = (lines ?? []).reduce((a, b) => a + b.totalCredit, 0);
  const isBalanced = Math.abs(totalDebit - totalCredit) < 0.005;

  return (
    <section data-testid="accounting-panel" className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4">
      <h1 className="text-lg font-semibold">
        {language === 'bn' ? 'ডাবল-এন্ট্রি অ্যাকাউন্টিং ও ট্রায়াল ব্যালেন্স' : 'Double-Entry Cash-Basis Accounting'}
      </h1>
      <ErrorBanner error={error} onRetry={() => void load()} />
      {lines && (
        <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-3 text-sm">
          <div className="flex flex-wrap items-center justify-between gap-2 font-semibold">
            <span>Live Trial Balance</span>
            <span className={isBalanced ? 'text-emerald-700 dark:text-emerald-300' : 'text-rose-700 dark:text-rose-300'}>
              Debit {formatCurrencyBdt(totalDebit, language)} · Credit {formatCurrencyBdt(totalCredit, language)} ({isBalanced ? 'Balanced' : 'Unbalanced'})
            </span>
          </div>
          {lines.length === 0 ? (
            <p className="text-xs text-slate-600 dark:text-slate-300">No posted journal lines yet.</p>
          ) : (
            <div className="grid grid-cols-1 sm:grid-cols-2 gap-2 text-xs">
              {lines.map((l) => (
                <div key={l.accountCode} className="rounded border border-slate-200 dark:border-slate-800 p-2.5 flex justify-between">
                  <span>{l.accountCode} · {l.accountNameEn}</span>
                  <span className="font-mono">D {l.totalDebit.toFixed(2)} / C {l.totalCredit.toFixed(2)}</span>
                </div>
              ))}
            </div>
          )}
        </div>
      )}
    </section>
  );
}

export function ReportsPage() {
  const { apiBase, language, activeBranchId } = useApp();
  const [dashboard, setDashboard] = useState<ExecutiveDashboardDto | null>(null);
  const [ledger, setLedger] = useState<ConsolidatedLedgerReportDto | null>(null);
  const [error, setError] = useState<ApiClientError | null>(null);

  const load = useCallback(async () => {
    setError(null);
    try {
      const [d, l] = await Promise.all([
        erpApi.getExecutiveDashboard(activeBranchId, apiBase),
        erpApi.getConsolidatedLedger(activeBranchId, apiBase),
      ]);
      setDashboard(d);
      setLedger(l);
    } catch (err) {
      setError(toApiError(err));
    }
  }, [apiBase, activeBranchId]);

  useEffect(() => {
    void load();
  }, [load]);

  const baseUrl = normalizeApiBaseUrl(apiBase);

  return (
    <section data-testid="reports-panel" className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-5">
      <h1 className="text-lg font-semibold">
        {language === 'bn' ? 'ইন্টারেক্টিভ ভিজ্যুয়াল ড্যাশবোর্ড ও সমন্বয় প্রতিবেদন' : 'Executive Visual Dashboards & Reconciliation Reports'}
      </h1>
      <ErrorBanner error={error} onRetry={() => void load()} />

      <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-4 text-sm">
        {[
          {
            title: language === 'bn' ? 'আসন ব্যবহার' : 'Seat Occupancy',
            value: `${(dashboard?.occupancy.occupancyPercent ?? 0).toFixed(1)}%`,
            barClass: 'bg-blue-700 dark:bg-blue-400',
            width: `${Math.min(100, dashboard?.occupancy.occupancyPercent ?? 0)}%`,
          },
          {
            title: language === 'bn' ? 'উপস্থিতির হার' : 'Attendance Rate',
            value: `${(dashboard?.attendance.attendanceRatePercent ?? 0).toFixed(1)}%`,
            barClass: 'bg-emerald-700 dark:bg-emerald-400',
            width: `${Math.min(100, dashboard?.attendance.attendanceRatePercent ?? 0)}%`,
          },
          {
            title: language === 'bn' ? 'ফি আদায় বনাম বকেয়া' : 'Collection vs Dues',
            value: `${(dashboard?.collection.collectionRatePercent ?? 0).toFixed(1)}%`,
            barClass: 'bg-indigo-700 dark:bg-indigo-400',
            width: `${Math.min(100, dashboard?.collection.collectionRatePercent ?? 0)}%`,
          },
        ].map((chart) => (
          <div key={chart.title} className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-2">
            <div className="flex items-center justify-between font-semibold">
              <span>{chart.title}</span>
              <span>{chart.value}</span>
            </div>
            <div role="progressbar" aria-label={chart.title} aria-valuemin={0} aria-valuemax={100} aria-valuenow={Number.parseFloat(chart.width) || 0} className="h-2.5 w-full rounded-full bg-slate-200 dark:bg-slate-800 overflow-hidden">
              <div className={`h-full rounded-full ${chart.barClass}`} style={{ width: chart.width }} />
            </div>
          </div>
        ))}
      </div>

      <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 text-xs flex flex-wrap items-center justify-between gap-3">
        <div>
          <div className="font-semibold text-sm">Consolidated Ledger &amp; Safe Exports</div>
          <div>
            {ledger
              ? `Debit ${formatCurrencyBdt(ledger.totalDebit, language)} · Credit ${formatCurrencyBdt(ledger.totalCredit, language)} (${ledger.isBalanced ? 'Balanced' : 'Unbalanced'})`
              : 'Loading ledger...'}
          </div>
        </div>
        <div className="flex flex-wrap gap-2">
          <a href={`${baseUrl}/api/v1/reports/ledger.csv`} className="rounded-md border border-slate-300 dark:border-slate-700 px-3 py-1.5 font-semibold">
            Download Ledger CSV
          </a>
          <a href={`${baseUrl}/api/v1/reports/executive.pdf`} className="rounded-md bg-blue-700 px-3 py-1.5 font-semibold text-white">
            Download Executive PDF
          </a>
        </div>
      </div>
    </section>
  );
}
