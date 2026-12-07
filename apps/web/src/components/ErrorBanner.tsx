import { AlertCircle, RefreshCw } from 'lucide-react';
import type { ApiClientError } from '@sms/shared';
import { useApp } from '../context/AppContext';

export function ErrorBanner({
  error,
  onRetry,
}: {
  error: ApiClientError | null;
  onRetry?: () => void;
}) {
  const { language, t } = useApp();
  if (!error) return null;

  if (error.status === 0) {
    return (
      <div
        role="alert"
        data-testid="offline-notice"
        className="rounded-2xl border border-amber-300 dark:border-amber-700 bg-amber-50 dark:bg-amber-950/50 p-4 sm:p-5 text-sm text-amber-950 dark:text-amber-100 shadow-card flex flex-wrap items-center justify-between gap-3"
      >
        <div className="flex items-start gap-3">
          <AlertCircle className="h-5 w-5 shrink-0 mt-0.5 text-amber-700 dark:text-amber-300" aria-hidden="true" />
          <div>
            <div className="font-bold">{t.statusUnreachableTitle}</div>
            <p className="text-xs sm:text-sm mt-0.5 text-amber-900 dark:text-amber-200">{t.statusUnreachableBody}</p>
          </div>
        </div>
        {onRetry && (
          <button
            type="button"
            onClick={onRetry}
            className="erp-btn-primary px-3.5 text-xs sm:text-sm"
          >
            <RefreshCw className="h-4 w-4" aria-hidden="true" />
            <span>{t.retryButton}</span>
          </button>
        )}
      </div>
    );
  }

  return (
    <div
      role="alert"
      className="rounded-2xl border border-rose-300 dark:border-rose-800 bg-rose-50 dark:bg-rose-950/50 p-4 text-sm text-rose-950 dark:text-rose-100 shadow-card flex flex-wrap items-center justify-between gap-3"
    >
      <div className="flex items-start gap-2.5">
        <AlertCircle className="h-5 w-5 shrink-0 mt-0.5 text-rose-700 dark:text-rose-300" aria-hidden="true" />
        <span className="leading-relaxed">{error.message}</span>
      </div>
      {onRetry && (
        <button
          type="button"
          onClick={onRetry}
          className="rounded-xl border border-rose-300 dark:border-rose-700 bg-white dark:bg-slate-900 px-3.5 py-2 text-xs font-semibold text-rose-900 dark:text-rose-200 hover:bg-rose-100 dark:hover:bg-rose-900/40"
        >
          {language === 'bn' ? 'আবার চেষ্টা করুন' : 'Retry'}
        </button>
      )}
    </div>
  );
}
