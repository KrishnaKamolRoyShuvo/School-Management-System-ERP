import { useCallback, useEffect, useState } from 'react';
import { Search } from 'lucide-react';
import {
  type ApiClientError,
  erpApi,
  type BulkImportResultDto,
  type HelpSearchResponse,
} from '@sms/shared';
import { useApp, toApiError } from '../../context/AppContext';
import { ErrorBanner } from '../../components/ErrorBanner';

export function LifecyclePage() {
  const { apiBase, language, controlPlane } = useApp();
  const [importCsv, setImportCsv] = useState(
    'name_en,name_bn,date_of_birth,gender,blood_group,religion,address_en,address_bn,phone_e164,birth_reg_no\nArif Hasan,আরিফ হাসান,2014-02-10,Male,O+,Islam,Uttara,উত্তরা,+8801711112233,20141234567899001',
  );
  const [importIdemKey, setImportIdemKey] = useState('ui-import-2026-01');
  const [importPreview, setImportPreview] = useState<BulkImportResultDto | null>(null);
  const [error, setError] = useState<ApiClientError | null>(null);

  const branchId = controlPlane?.branches?.[0]?.id;
  const wingId = controlPlane?.wings?.[0]?.id;

  return (
    <section data-testid="lifecycle-panel" className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4">
      <h1 className="text-lg font-semibold">
        {language === 'bn' ? 'শিক্ষার্থী প্রমোশন ও ইম্পোর্ট' : 'Student Lifecycle & Idempotent Bulk CSV Importer'}
      </h1>
      <ErrorBanner error={error} />
      <div className="space-y-2">
        <label htmlFor="import-idem-key" className="block text-xs font-medium">Idempotency Key</label>
        <input id="import-idem-key" value={importIdemKey} onChange={(e) => setImportIdemKey(e.target.value)} className="w-full sm:w-80 rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm font-mono" />
      </div>
      <div className="space-y-2">
        <label htmlFor="import-csv-input" className="block text-xs font-medium">CSV Data (UTF-8 English + বাংলা)</label>
        <textarea id="import-csv-input" rows={4} value={importCsv} onChange={(e) => setImportCsv(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-xs font-mono" />
      </div>
      <div className="flex flex-wrap items-center gap-3">
        <button
          type="button"
          disabled={!branchId || !wingId}
          onClick={() => {
            if (!branchId || !wingId) return;
            setError(null);
            void erpApi.dryRunStudentImport(branchId, wingId, importIdemKey, importCsv, apiBase)
              .then(setImportPreview)
              .catch((e) => setError(toApiError(e)));
          }}
          className="rounded-lg border border-blue-700 px-4 py-2 text-sm font-semibold text-blue-700 dark:text-blue-300 dark:border-blue-400 disabled:border-slate-300 disabled:text-slate-600 dark:disabled:border-slate-700 dark:disabled:text-slate-400"
        >
          Run Dry-Run Check
        </button>
        <button
          type="button"
          disabled={!branchId || !wingId || !importPreview || importPreview.validRows === 0}
          onClick={() => {
            if (!branchId || !wingId) return;
            setError(null);
            void erpApi.commitStudentImport(branchId, wingId, importIdemKey, importCsv, apiBase)
              .then(setImportPreview)
              .catch((e) => setError(toApiError(e)));
          }}
          className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white disabled:opacity-50"
        >
          Commit Valid Rows
        </button>
        {importPreview && (
          <span className="text-xs font-medium">
            {importPreview.validRows} valid · {importPreview.duplicateRows} duplicate · {importPreview.invalidRows} invalid
          </span>
        )}
      </div>
    </section>
  );
}

export function HelpPage() {
  const { apiBase, language, t } = useApp();
  const [query, setQuery] = useState('');
  const [results, setResults] = useState<HelpSearchResponse | null>(null);
  const [error, setError] = useState<ApiClientError | null>(null);

  const search = useCallback(async (q: string) => {
    setQuery(q);
    setError(null);
    try {
      setResults(await erpApi.searchHelp(q, apiBase));
    } catch (err) {
      setError(toApiError(err));
    }
  }, [apiBase]);

  useEffect(() => {
    void search('');
  }, [search]);

  return (
    <section data-testid="help-panel" className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4">
      <h1 className="text-lg font-semibold">{t.navHelp}</h1>
      <div className="relative">
        <Search className="h-4 w-4 absolute left-3 top-3 text-slate-500" aria-hidden="true" />
        <input
          type="search"
          aria-label={t.navHelp}
          placeholder={t.helpSearchPlaceholder}
          value={query}
          onChange={(e) => void search(e.target.value)}
          className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 pl-9 pr-4 py-2 text-sm"
        />
      </div>
      <ErrorBanner error={error} onRetry={() => void search(query)} />
      {results && (() => {
        const seen = new Set<string>();
        const combined = [...results.exactMatches, ...results.closeMatches, ...results.relatedTopics].filter((item) => {
          if (seen.has(item.slug)) return false;
          seen.add(item.slug);
          return true;
        });
        return (
          <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
            {combined.map((item) => (
              <div key={item.slug} data-testid="help-article-card" className="rounded-lg border border-slate-200 dark:border-slate-800 p-4">
                <div className="font-semibold">{language === 'bn' ? item.titleBn : item.titleEn}</div>
                <p className="mt-1 text-sm text-slate-600 dark:text-slate-300">
                  {language === 'bn' ? item.summaryBn : item.summaryEn}
                </p>
              </div>
            ))}
          </div>
        );
      })()}
    </section>
  );
}
