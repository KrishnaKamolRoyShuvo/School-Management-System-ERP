import {
  formatCurrencyBdt,
  formatDocumentNumber,
  translations,
  type Language,
} from '@sms/shared';

/**
 * Online-only Android & iOS mobile shell (D-009).
 * Connects strictly to Central Cloud over HTTPS and renders encrypted read-only snapshots when offline.
 */
export interface MobileBootState {
  language: Language;
  centralHttpsUrl: string;
  isOfflineCachedMode: boolean;
  lastSyncedLabel?: string;
}

export function buildMobileWelcomeSummary(state: MobileBootState) {
  const dict = translations[state.language];
  return {
    title: dict.appName,
    subtitle: dict.subtitle,
    sampleReceipt: formatDocumentNumber('ONLN', 1),
    sampleAmount: formatCurrencyBdt(5000, state.language),
    offlineNotice: state.isOfflineCachedMode ? dict.statusUnreachableBody : null,
  };
}
