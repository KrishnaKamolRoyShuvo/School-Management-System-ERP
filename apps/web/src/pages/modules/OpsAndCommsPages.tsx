import { useCallback, useEffect, useState } from 'react';
import { RefreshCw } from 'lucide-react';
import {
  type ApiClientError,
  erpApi,
  type BackupSnapshotDto,
  type BranchOfflineStatusDto,
  type ChatRetentionRunDto,
  type ChatbotResponseDto,
  type NoticeDto,
  type OpsHealthOverviewDto,
  type PortalSnapshotDto,
  type RestoreDrillDto,
  type SyncConflictDto,
  type UpgradeDrillDto,
} from '@sms/shared';
import { useApp, toApiError } from '../../context/AppContext';
import { ErrorBanner } from '../../components/ErrorBanner';

export function CommsPage() {
  const { apiBase, language } = useApp();
  const [notices, setNotices] = useState<NoticeDto[]>([]);
  const [portal, setPortal] = useState<PortalSnapshotDto | null>(null);
  const [chatPrompt, setChatPrompt] = useState('');
  const [chatResponse, setChatResponse] = useState<ChatbotResponseDto | null>(null);
  const [error, setError] = useState<ApiClientError | null>(null);

  const load = useCallback(async () => {
    setError(null);
    try {
      const [n, p] = await Promise.all([erpApi.listNotices(apiBase), erpApi.getPortalMe(apiBase)]);
      setNotices(n);
      setPortal(p);
    } catch (err) {
      setError(toApiError(err));
    }
  }, [apiBase]);

  useEffect(() => {
    void load();
  }, [load]);

  return (
    <section data-testid="comms-panel" className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4">
      <h1 className="text-lg font-semibold">
        {language === 'bn' ? 'নোটিশ বোর্ড, পোর্টাল ও জিরো-লিক চ্যাটবট' : 'Targeted Notice Board, Role Portal & Zero-Leak Assistant'}
      </h1>
      <ErrorBanner error={error} onRetry={() => void load()} />
      {portal && (
        <div className="space-y-4 text-sm">
          <div className="text-xs font-semibold">
            Portal: {portal.username} ({portal.primaryRole}) · Visible Notices: {notices.length}
          </div>
          <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
            {notices.map((n) => (
              <div key={n.id} className="rounded-lg border border-slate-200 dark:border-slate-800 p-3">
                <div className="font-semibold">{language === 'bn' ? n.titleBn : n.titleEn}</div>
                <p className="text-xs text-slate-600 dark:text-slate-300 mt-1">{language === 'bn' ? n.bodyBn : n.bodyEn}</p>
              </div>
            ))}
          </div>
          <form
            onSubmit={(e) => {
              e.preventDefault();
              if (!chatPrompt.trim()) return;
              void erpApi.askChatbot(chatPrompt, language, chatResponse?.threadId, apiBase)
                .then(setChatResponse)
                .catch((err) => setError(toApiError(err)));
            }}
            className="flex flex-wrap gap-2"
          >
            <input
              data-testid="chatbot-input"
              value={chatPrompt}
              onChange={(e) => setChatPrompt(e.target.value)}
              placeholder="Ask Zero-Leak Assistant..."
              className="flex-1 min-w-[220px] rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm"
            />
            <button type="submit" data-testid="chatbot-send" className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white">
              Ask
            </button>
          </form>
          {chatResponse && (
            <div data-testid="chatbot-reply" className="rounded-lg border border-slate-200 dark:border-slate-800 p-3 text-xs">
              {chatResponse.answer}
            </div>
          )}
        </div>
      )}
    </section>
  );
}

export function OpsPage() {
  const { apiBase, controlPlane } = useApp();
  const [health, setHealth] = useState<OpsHealthOverviewDto | null>(null);
  const [backups, setBackups] = useState<BackupSnapshotDto[]>([]);
  const [restoreDrill, setRestoreDrill] = useState<RestoreDrillDto | null>(null);
  const [upgradeDrill, setUpgradeDrill] = useState<UpgradeDrillDto | null>(null);
  const [retentionRun, setRetentionRun] = useState<ChatRetentionRunDto | null>(null);
  const [error, setError] = useState<ApiClientError | null>(null);

  const load = useCallback(async () => {
    setError(null);
    try {
      const [h, b] = await Promise.all([erpApi.getOpsHealthOverview(apiBase), erpApi.listBackups(apiBase)]);
      setHealth(h);
      setBackups(b);
    } catch (err) {
      setError(toApiError(err));
    }
  }, [apiBase]);

  useEffect(() => {
    void load();
  }, [load]);

  return (
    <section data-testid="ops-panel" className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-5">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h1 className="text-lg font-semibold">Backup, Disaster Recovery, Retention &amp; Ops</h1>
        <button type="button" onClick={() => void load()} className="inline-flex items-center gap-1.5 rounded-lg border border-slate-300 dark:border-slate-700 px-3 py-1.5 text-sm font-medium">
          <RefreshCw className="h-4 w-4" aria-hidden="true" />
          <span>Refresh</span>
        </button>
      </div>
      <ErrorBanner error={error} onRetry={() => void load()} />
      {health && (
        <div className="grid grid-cols-2 md:grid-cols-4 gap-3 text-xs">
          <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-3">
            <div className="text-slate-600 dark:text-slate-300">Database Status</div>
            <div className="font-semibold text-sm">{health.databaseStatus}</div>
          </div>
          <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-3">
            <div className="text-slate-600 dark:text-slate-300">Encrypted Backups</div>
            <div className="font-semibold text-sm" data-testid="ops-backup-count">{health.backupCount}</div>
          </div>
          <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-3">
            <div className="text-slate-600 dark:text-slate-300">Failed / DeadLetter Jobs</div>
            <div className="font-semibold text-sm">{health.failedJobs} / {health.deadLetterJobs}</div>
          </div>
          <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-3">
            <div className="text-slate-600 dark:text-slate-300">120d Purge Eligible Chats</div>
            <div className="font-semibold text-sm">{health.staleChatThreadsEligibleForPurge}</div>
          </div>
        </div>
      )}
      <div className="flex flex-wrap gap-2 text-sm">
        <button
          type="button"
          data-testid="ops-create-backup"
          onClick={() => void erpApi.createBackup({ backupScope: 'CentralFull', syncToCloud: true }, apiBase).then(load).catch((e) => setError(toApiError(e)))}
          className="rounded-lg bg-blue-700 px-3 py-2 font-semibold text-white"
        >
          Create Encrypted Cloud Backup
        </button>
        <button
          type="button"
          data-testid="ops-restore-drill"
          disabled={backups.length === 0}
          onClick={() => {
            const snap = backups[0];
            const bcode = controlPlane?.branches?.[0]?.branchCode ?? 'DHKA';
            if (!snap) return;
            void erpApi.runRestoreDrill({ backupSnapshotId: snap.id, targetBranchCode: bcode, counterJumpDelta: 1000 }, apiBase)
              .then((d) => { setRestoreDrill(d); return load(); })
              .catch((e) => setError(toApiError(e)));
          }}
          className="rounded-lg bg-emerald-700 px-3 py-2 font-semibold text-white disabled:opacity-50"
        >
          Run Restore +1000 Drill
        </button>
        <button
          type="button"
          data-testid="ops-chat-purge"
          onClick={() => void erpApi.runChatRetentionPurge(apiBase).then((r) => { setRetentionRun(r); return load(); }).catch((e) => setError(toApiError(e)))}
          className="rounded-lg border border-slate-300 dark:border-slate-700 px-3 py-2 font-semibold"
        >
          Run 120d Chat Purge
        </button>
        <button
          type="button"
          data-testid="ops-upgrade-drill"
          onClick={() => void erpApi.runUpgradeDrill({ nodeRole: 'Central', centralVersion: '1.16.0', targetVersion: '1.16.0' }, apiBase).then(setUpgradeDrill).catch((e) => setError(toApiError(e)))}
          className="rounded-lg border border-slate-300 dark:border-slate-700 px-3 py-2 font-semibold"
        >
          Run Central-First Upgrade Drill
        </button>
      </div>
      {restoreDrill && (
        <div data-testid="ops-restore-result" className="rounded-lg border border-emerald-400 p-3 text-xs">
          Restore Drill <strong>{restoreDrill.status}</strong> · {restoreDrill.targetBranchCode} Serial jumped {restoreDrill.serialBefore} → {restoreDrill.serialAfterJump}
        </div>
      )}
      {retentionRun && (
        <div data-testid="ops-retention-result" className="rounded-lg border border-slate-300 dark:border-slate-700 p-3 text-xs">
          120-Day Chat Retention Purge: <strong>{retentionRun.purgedThreadCount}</strong> inactive threads purged.
        </div>
      )}
      {upgradeDrill && (
        <div data-testid="ops-upgrade-result" className="rounded-lg border border-slate-300 dark:border-slate-700 p-3 text-xs">
          Upgrade Drill: <strong>{upgradeDrill.status}</strong> ({upgradeDrill.schemaMigrationsApplied} migrations verified)
        </div>
      )}
    </section>
  );
}

export function SyncPage() {
  const { apiBase, activeBranchId, controlPlane } = useApp();
  const [conflicts, setConflicts] = useState<SyncConflictDto[]>([]);
  const [offlineStatus, setOfflineStatus] = useState<BranchOfflineStatusDto | null>(null);
  const [error, setError] = useState<ApiClientError | null>(null);

  const branchId = activeBranchId ?? controlPlane?.branches?.[0]?.id;

  const load = useCallback(async () => {
    setError(null);
    try {
      const c = await erpApi.getSyncConflicts(apiBase);
      setConflicts(c);
      if (branchId) {
        setOfflineStatus(await erpApi.getOfflineStatus(branchId, apiBase));
      }
    } catch (err) {
      setError(toApiError(err));
    }
  }, [apiBase, branchId]);

  useEffect(() => {
    void load();
  }, [load]);

  return (
    <section data-testid="sync-panel" className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4">
      <h1 className="text-lg font-semibold">Multi-Node Sync, Patroni Failover &amp; 7-Day Offline Lock</h1>
      <ErrorBanner error={error} onRetry={() => void load()} />
      {!error && (
        <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 text-xs flex flex-wrap items-center justify-between gap-2">
          <span className="font-semibold text-sm">Open Sync Conflicts: {conflicts.length}</span>
          {offlineStatus && (
            <span className="font-mono">
              Branch {offlineStatus.branchCode}: {offlineStatus.remainingDays}d remaining · MONEY_LOCK {String(offlineStatus.isMoneyLocked)}
            </span>
          )}
        </div>
      )}
    </section>
  );
}
