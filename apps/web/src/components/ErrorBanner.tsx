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
        className="rounded-xl border border-amber-300 dark:border-amber-700 bg-amber-50 dark:bg-amber-950/40 p-4 text-sm text-amber-900 dark:text-amber-200 flex flex-wrap items-center justify-between gap-3"
      >
        <div className="flex items-start gap-2.5">
          <AlertCircle className="h-5 w-5 shrink-0 mt-0.5" aria-hidden="true" />
          <div>
            <div className="font-semibold">{t.statusUnreachableTitle}</div>
            <p className="text-xs mt-0.5">{t.statusUnreachableBody}</p>
          </div>
        </div>
        {onRetry && (
          <button
            type="button"
            onClick={onRetry}
            className="inline-flex items-center gap-1.5 rounded-lg bg-blue-700 px-3 py-1.5 text-xs font-semibold text-white hover:bg-blue-800"
          >
            <RefreshCw className="h-3.5 w-3.5" aria-hidden="true" />
            <span>{t.retryButton}</span>
          </button>
        )}
      </div>
    );
  }

  return (
    <div
      role="alert"
      className="rounded-xl border border-rose-300 dark:border-rose-800 bg-rose-50 dark:bg-rose-950/40 p-4 text-sm text-rose-900 dark:text-rose-200 flex flex-wrap items-center justify-between gap-2"
    >
      <span>{error.message}</span>
      {onRetry && (
        <button
          type="button"
          onClick={onRetry}
          className="rounded-md border border-rose-400 px-3 py-1 text-xs font-semibold"
        >
          {language === 'bn' ? 'আবার চেষ্টা করুন' : 'Retry'}
        </button>
      )}
    </div>
  );
}
