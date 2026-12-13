import { useCallback, useEffect, useState } from 'react';
import {
  type ApiClientError,
  erpApi,
  formatCurrencyBdt,
  normalizeApiBaseUrl,
  type ConsolidatedLedgerReportDto,
  type ExecutiveDashboardDto,
} from '@sms/shared';
import { useApp, toApiError } from '../../context/AppContext';
import { ErrorBanner } from '../../components/ErrorBanner';
import { ExecutiveAnalyticsPanel } from '../../components/ExecutiveAnalyticsPanel';
import { BranchComparisonPanel } from '../../components/BranchComparisonPanel';

export function ReportsPage() {
  const { apiBase, language, activeBranchId, currentUser, hasPermission, hasFeature } = useApp();
  const primaryRole = (currentUser?.roles?.[0] ?? '').toUpperCase();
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
    <section data-testid="reports-panel" className="erp-card p-6 space-y-5">
      <h1 className="text-lg font-semibold tracking-tight">
        {language === 'bn' ? 'ইন্টারেক্টিভ ভিজ্যুয়াল ড্যাশবোর্ড ও সমন্বয় প্রতিবেদন' : 'Executive Visual Dashboards & Reconciliation Reports'}
      </h1>
      <ErrorBanner error={error} onRetry={() => void load()} />

      {dashboard && (
        <ExecutiveAnalyticsPanel
          dashboard={dashboard}
          language={language}
          primaryRole={primaryRole}
          hasPermission={hasPermission}
          hasFeature={hasFeature}
        />
      )}

      <BranchComparisonPanel />

      <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 text-xs flex flex-wrap items-center justify-between gap-3">
        <div>
          <div className="font-semibold text-sm">Consolidated Ledger &amp; Safe Exports</div>
          <div className="erp-num">
            {ledger
              ? `Debit ${formatCurrencyBdt(ledger.totalDebit, language)} · Credit ${formatCurrencyBdt(ledger.totalCredit, language)} (${ledger.isBalanced ? 'Balanced' : 'Unbalanced'})`
              : 'Loading ledger...'}
          </div>
        </div>
        <div className="flex flex-wrap gap-2">
          <a href={`${baseUrl}/api/v1/reports/ledger.csv`} className="erp-btn-secondary min-h-[36px] px-3 py-1.5 text-xs font-semibold">
            Download Ledger CSV
          </a>
          <a href={`${baseUrl}/api/v1/reports/executive.pdf`} className="erp-btn-primary min-h-[36px] px-3 py-1.5 text-xs font-semibold">
            Download Executive PDF
          </a>
        </div>
      </div>
    </section>
  );
}
