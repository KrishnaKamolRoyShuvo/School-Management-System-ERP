import { useCallback, useEffect, useState } from 'react';
import { RefreshCw } from 'lucide-react';
import {
  type ApiClientError,
  erpApi,
  type BackupSnapshotDto,
  type BranchOfflineStatusDto,
  type ChatRetentionRunDto,
  type ChatbotResponseDto,
  type FailoverDrillResultDto,
  type NoticeDto,
  type OpsHealthOverviewDto,
  type PortalSnapshotDto,
  type RegisteredBranchNodeDto,
  type RestoreDrillDto,
  type SyncConflictDto,
  type UpgradeDrillDto,
  type VisitorGatePassDto,
} from '@sms/shared';
import { useApp, toApiError } from '../../context/AppContext';
import { ErrorBanner } from '../../components/ErrorBanner';

export function CommsPage() {
  const { apiBase, language, activeBranchId, controlPlane, currentUser, hasPermission, hasFeature } = useApp();
  const primaryRole = (currentUser?.roles?.[0] ?? '').toUpperCase();
  const noticesFeatureMap: Record<string, string> = {
    GUARDIAN: 'guardian.notices',
    STUDENT: 'student.notices',
    TEACHER: 'teacher.notices',
    ACCOUNTANT: 'accountant.notices',
    HR_MANAGER: 'hr.notices',
    INSTITUTION_ADMIN: 'inst_admin.comms',
    STAFF: 'staff.notices',
  };
  const chatbotFeatureMap: Record<string, string> = {
    GUARDIAN: 'guardian.chatbot',
    STUDENT: 'student.chatbot',
    TEACHER: 'teacher.chatbot',
    ACCOUNTANT: 'accountant.chatbot',
    INSTITUTION_ADMIN: 'inst_admin.comms',
    STAFF: 'staff.chatbot',
  };
  const canSeeNotices = hasFeature(noticesFeatureMap[primaryRole]);
  const canSeeChatbot = hasFeature(chatbotFeatureMap[primaryRole]);
  const canPublishNotice = canSeeNotices && hasPermission('comms.notices.manage');
  const canVisitorPass =
    hasPermission('transport.manage') ||
    hasPermission('students.lifecycle.manage') ||
    hasPermission('academics.structure.manage') ||
    hasPermission('admin.settings.manage');
  const branchId = activeBranchId ?? controlPlane?.branches?.[0]?.id ?? null;
  const [resolvedBranchId, setResolvedBranchId] = useState<string>('');
  const [notices, setNotices] = useState<NoticeDto[]>([]);
  const [portal, setPortal] = useState<PortalSnapshotDto | null>(null);
  const [visitorPasses, setVisitorPasses] = useState<VisitorGatePassDto[]>([]);
  const [visName, setVisName] = useState('');
  const [visPurpose, setVisPurpose] = useState('');
  const [visHost, setVisHost] = useState('Front Desk');
  const [visBusy, setVisBusy] = useState(false);
  const [chatPrompt, setChatPrompt] = useState('');
  const [chatResponse, setChatResponse] = useState<ChatbotResponseDto | null>(null);
  const [noticeTitleEn, setNoticeTitleEn] = useState('Annual Sports Day 2027');
  const [noticeTitleBn, setNoticeTitleBn] = useState('বার্ষিক ক্রীড়া দিবস ২০২৭');
  const [noticeBodyEn, setNoticeBodyEn] = useState('All students assemble on the main field at 8:30 AM.');
  const [noticeBodyBn, setNoticeBodyBn] = useState('সকল শিক্ষার্থী সকাল ৮:৩০ টায় মূল মাঠে উপস্থিত থাকবে।');
  const [noticeScope, setNoticeScope] = useState('General');
  const [noticePinned, setNoticePinned] = useState(true);
  const [error, setError] = useState<ApiClientError | null>(null);

  const load = useCallback(async () => {
    setError(null);
    try {
      const [n, p, ops] = await Promise.all([
        canSeeNotices ? erpApi.listNotices(apiBase) : Promise.resolve([]),
        erpApi.getPortalMe(apiBase),
        canVisitorPass ? erpApi.getOperationsOverview(branchId ?? undefined, apiBase).catch(() => null) : Promise.resolve(null),
      ]);
      setNotices(n);
      setPortal(p);
      setVisitorPasses(ops?.visitorGatePasses ?? []);
      if (!branchId && !resolvedBranchId && canVisitorPass) {
        try {
          const acad = await erpApi.getAcademicOverview(undefined, apiBase);
          if (acad.sections[0]?.branchId) setResolvedBranchId(acad.sections[0].branchId);
        } catch {
          // fallback ignored
        }
      }
    } catch (err) {
      setError(toApiError(err));
    }
  }, [apiBase, branchId, canSeeNotices, canVisitorPass, resolvedBranchId]);

  useEffect(() => {
    void load();
  }, [load]);

  return (
    <section data-testid="comms-panel" className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4">
      <h1 className="text-lg font-semibold">
        {canSeeNotices && canSeeChatbot
          ? (language === 'bn' ? 'নোটিশ বোর্ড, পোর্টাল ও জিরো-লিক চ্যাটবট' : 'Targeted Notice Board, Role Portal & Zero-Leak Assistant')
          : canSeeNotices
            ? (language === 'bn' ? 'নোটিশ বোর্ড ও পোর্টাল' : 'Targeted Notice Board & Role Portal')
            : (language === 'bn' ? 'জিরো-লিক সহায়ক চ্যাটবট' : 'Zero-Leak Assistant')}
      </h1>
      <ErrorBanner error={error} onRetry={() => void load()} />
      {portal && (
        <div className="space-y-4 text-sm">
          <div className="text-xs font-semibold">
            Portal: {portal.username} ({portal.primaryRole})
            {canSeeNotices ? ` · Visible Notices: ${notices.length}` : ''}
          </div>
          {canPublishNotice && (
            <form
              onSubmit={(e) => {
                e.preventDefault();
                setError(null);
                void erpApi.publishNotice({
                  branchId,
                  titleEn: noticeTitleEn,
                  titleBn: noticeTitleBn,
                  bodyEn: noticeBodyEn,
                  bodyBn: noticeBodyBn,
                  audienceScope: noticeScope,
                  isPinned: noticePinned,
                }, apiBase)
                  .then(load)
                  .catch((err) => setError(toApiError(err)));
              }}
              className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-3"
            >
              <h2 className="text-sm font-semibold">Publish Bilingual Notice</h2>
              <div className="grid grid-cols-1 sm:grid-cols-2 gap-2 text-xs">
                <div>
                  <label htmlFor="notice-title-en" className="block font-medium mb-1">Title (EN)</label>
                  <input id="notice-title-en" value={noticeTitleEn} onChange={(e) => setNoticeTitleEn(e.target.value)} required className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2" />
                </div>
                <div>
                  <label htmlFor="notice-title-bn" className="block font-medium mb-1">Title (BN)</label>
                  <input id="notice-title-bn" value={noticeTitleBn} onChange={(e) => setNoticeTitleBn(e.target.value)} required className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2" />
                </div>
                <div>
                  <label htmlFor="notice-body-en" className="block font-medium mb-1">Body (EN)</label>
                  <input id="notice-body-en" value={noticeBodyEn} onChange={(e) => setNoticeBodyEn(e.target.value)} required className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2" />
                </div>
                <div>
                  <label htmlFor="notice-body-bn" className="block font-medium mb-1">Body (BN)</label>
                  <input id="notice-body-bn" value={noticeBodyBn} onChange={(e) => setNoticeBodyBn(e.target.value)} required className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2" />
                </div>
                <div>
                  <label htmlFor="notice-scope" className="block font-medium mb-1">Audience Scope</label>
                  <select id="notice-scope" value={noticeScope} onChange={(e) => setNoticeScope(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2">
                    <option value="General">General</option>
                    <option value="Students">Students</option>
                    <option value="Guardians">Guardians</option>
                    <option value="Employees">Employees</option>
                    <option value="Teachers">Teachers</option>
                  </select>
                </div>
                <div className="flex items-end pb-2">
                  <label className="inline-flex items-center gap-2 text-xs font-medium">
                    <input id="notice-pinned" type="checkbox" checked={noticePinned} onChange={(e) => setNoticePinned(e.target.checked)} />
                    <span>Pin Notice</span>
                  </label>
                </div>
              </div>
              <button type="submit" data-testid="publish-notice-submit" className="rounded-lg bg-blue-700 px-4 py-2 text-xs font-semibold text-white">
                Publish Notice
              </button>
            </form>
          )}
          {canSeeNotices && (
            <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
              {notices.map((n) => (
                <div key={n.id} data-testid="notice-card" className="rounded-lg border border-slate-200 dark:border-slate-800 p-3">
                  <div className="font-semibold">{language === 'bn' ? n.titleBn : n.titleEn}</div>
                  <p className="text-xs text-slate-600 dark:text-slate-300 mt-1">{language === 'bn' ? n.bodyBn : n.bodyEn}</p>
                </div>
              ))}
            </div>
          )}
          {canSeeChatbot && (
            <>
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
            </>
          )}
        </div>
      )}

      {canVisitorPass && (
        <div data-testid="visitor-gate-pass-panel" className="border-t border-slate-200 dark:border-slate-800 pt-5 space-y-3">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <div>
              <h2 className="text-sm font-bold">
                {language === 'bn' ? 'ফ্রন্ট-ডেস্ক ভিজিটর ও গেট পাস লগ' : 'Front-Desk Visitor & Gate Pass Log'}
              </h2>
              <p className="text-xs text-slate-600 dark:text-slate-400">
                {language === 'bn' ? 'অভিভাবক ও অতিথি প্রবেশ ও প্রস্থান রেকর্ড করুন।' : 'Issue GP-YYYY-XXXX visitor gate passes and log check-out times.'}
              </p>
            </div>
          </div>

          <form
            data-testid="visitor-checkin-form"
            onSubmit={async (e) => {
              e.preventDefault();
              const targetBranch = branchId || resolvedBranchId;
              if (!targetBranch || !visName.trim() || !visPurpose.trim()) return;
              setVisBusy(true);
              setError(null);
              try {
                await erpApi.checkInVisitor(
                  { branchId: targetBranch, visitorName: visName, purpose: visPurpose, hostName: visHost },
                  apiBase,
                );
                setVisName('');
                setVisPurpose('');
                await load();
              } catch (err) {
                setError(toApiError(err));
              } finally {
                setVisBusy(false);
              }
            }}
            className="grid grid-cols-1 sm:grid-cols-4 gap-2"
          >
            <input
              required
              value={visName}
              onChange={(e) => setVisName(e.target.value)}
              placeholder={language === 'bn' ? 'অতিথির নাম' : 'Visitor name'}
              className="erp-input text-xs"
            />
            <input
              required
              value={visPurpose}
              onChange={(e) => setVisPurpose(e.target.value)}
              placeholder={language === 'bn' ? 'উদ্দেশ্য' : 'Purpose of visit'}
              className="erp-input text-xs"
            />
            <input
              value={visHost}
              onChange={(e) => setVisHost(e.target.value)}
              placeholder={language === 'bn' ? 'সাক্ষাৎকারী' : 'Host / Office'}
              className="erp-input text-xs"
            />
            <button type="submit" disabled={visBusy || !(branchId || resolvedBranchId)} className="erp-btn-primary text-xs">
              {language === 'bn' ? 'চেক-ইন পাস দিন' : 'Issue Gate Pass'}
            </button>
          </form>

          {visitorPasses.length > 0 && (
            <div className="space-y-1.5">
              {visitorPasses.map((vp) => (
                <div key={vp.id} data-testid="visitor-pass-row" className="rounded-md border border-slate-200 dark:border-slate-800 px-3 py-2 flex flex-wrap items-center justify-between gap-2 text-xs">
                  <div>
                    <span className="font-mono font-bold text-teal-700 dark:text-teal-300 mr-2">{vp.passCode}</span>
                    <span className="font-semibold">{vp.visitorName}</span>
                    <span className="text-slate-600 dark:text-slate-400 ml-2">({vp.purpose} · {vp.hostName})</span>
                  </div>
                  <div className="flex items-center gap-2">
                    <span className="erp-badge bg-slate-100 dark:bg-slate-800">{vp.status}</span>
                    {vp.status === 'CheckedIn' && (
                      <button
                        type="button"
                        disabled={visBusy}
                        onClick={async () => {
                          setVisBusy(true);
                          try {
                            await erpApi.checkOutVisitor(vp.id, apiBase);
                            await load();
                          } catch (err) {
                            setError(toApiError(err));
                          } finally {
                            setVisBusy(false);
                          }
                        }}
                        className="erp-btn-secondary text-xs py-1 px-2.5 min-h-[30px]"
                      >
                        Check Out
                      </button>
                    )}
                  </div>
                </div>
              ))}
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
  const [nodeName, setNodeName] = useState('DHKA-Local-Node-01');
  const [registeredNode, setRegisteredNode] = useState<RegisteredBranchNodeDto | null>(null);
  const [failoverResult, setFailoverResult] = useState<FailoverDrillResultDto | null>(null);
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
      <div className="grid grid-cols-1 md:grid-cols-2 gap-4 text-xs">
        <form
          onSubmit={(e) => {
            e.preventDefault();
            if (!branchId) return;
            setError(null);
            void erpApi.registerSyncNode(branchId, nodeName, apiBase)
              .then(setRegisteredNode)
              .catch((err) => setError(toApiError(err)));
          }}
          className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-3"
        >
          <h2 className="text-sm font-semibold">Register Branch Sync Node</h2>
          <div>
            <label htmlFor="sync-node-name" className="block font-medium mb-1">Node Name</label>
            <input id="sync-node-name" value={nodeName} onChange={(e) => setNodeName(e.target.value)} required className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 font-mono" />
          </div>
          <button type="submit" disabled={!branchId} data-testid="register-node-submit" className="rounded-lg bg-blue-700 px-4 py-2 font-semibold text-white disabled:opacity-50">
            Register Branch Node
          </button>
          {registeredNode && (
            <div data-testid="sync-node-result" className="rounded-lg border border-emerald-400 p-3">
              Node <strong>{registeredNode.nodeName}</strong> ({registeredNode.branchCode}) · Status: <strong>{registeredNode.status}</strong>
            </div>
          )}
        </form>

        <div className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-3">
          <h2 className="text-sm font-semibold">Patroni HA Failover Drill</h2>
          <p className="text-slate-600 dark:text-slate-300">
            Verify witness quorum, primary fencing, standby LSN catch-up, and central serial reconciliation.
          </p>
          <button
            type="button"
            disabled={!branchId}
            data-testid="run-failover-drill-btn"
            onClick={() => {
              if (!branchId) return;
              setError(null);
              void erpApi.runFailoverDrill({
                branchId,
                oldPrimaryNode: 'pg-primary-01',
                promotedStandbyNode: 'pg-standby-02',
                witnessQuorumOk: true,
                oldPrimaryFenced: true,
                standbyLsnCaughtUp: true,
                centralMaxSerial: 1000,
              }, apiBase)
                .then(setFailoverResult)
                .catch((err) => setError(toApiError(err)));
            }}
            className="rounded-lg bg-emerald-700 px-4 py-2 font-semibold text-white disabled:opacity-50"
          >
            Run Patroni Failover Drill
          </button>
          {failoverResult && (
            <div data-testid="failover-drill-result" className="rounded-lg border border-emerald-400 p-3">
              Failover Drill: <strong>{failoverResult.outcome}</strong> · Reconciled Serial: {failoverResult.reconciledSerial}
            </div>
          )}
        </div>
      </div>
    </section>
  );
}
