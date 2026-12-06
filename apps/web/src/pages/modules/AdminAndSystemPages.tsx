import { useCallback, useEffect, useState } from 'react';
import { Eye, EyeOff, KeyRound, RefreshCw, ShieldAlert, UserPlus } from 'lucide-react';
import {
  ApiClientError,
  erpApi,
  formatCurrencyBdt,
  formatDocumentNumber,
  type BasicAdminUserDto,
  type BasicAdminWorkspaceDto,
  type OpsJobRecordDto,
  type VaultAuditEntryDto,
  type VaultIntegrityResultDto,
} from '@sms/shared';
import { useApp, toApiError } from '../../context/AppContext';
import { ErrorBanner } from '../../components/ErrorBanner';
import { SuperAdminRolePolicyPanel } from '../../components/SuperAdminRolePolicyPanel';

const ASSIGNABLE_ROLES = [
  'BRANCH_ADMIN',
  'INSTITUTION_ADMIN',
  'OWNER',
  'TEACHER',
  'ACCOUNTANT',
  'HR_MANAGER',
  'STUDENT',
  'GUARDIAN',
  'STAFF',
  'AUDITOR',
] as const;

export function BasicAdminPage() {
  const { apiBase, controlPlane, hasPermission } = useApp();
  const canManageUsers = hasPermission('admin.users.manage');
  const [workspace, setWorkspace] = useState<BasicAdminWorkspaceDto | null>(null);
  const [jobs, setJobs] = useState<OpsJobRecordDto[]>([]);
  const [users, setUsers] = useState<BasicAdminUserDto[]>([]);
  const [error, setError] = useState<ApiClientError | null>(null);
  const [actionNotice, setActionNotice] = useState<string | null>(null);

  // Create user state
  const [username, setUsername] = useState('');
  const [email, setEmail] = useState('');
  const [phoneE164, setPhoneE164] = useState('+8801711000000');
  const [fullNameEn, setFullNameEn] = useState('');
  const [fullNameBn, setFullNameBn] = useState('');
  const [roleCode, setRoleCode] = useState<string>('TEACHER');
  const [branchId, setBranchId] = useState('');
  const [password, setPassword] = useState('');
  const [showPassword, setShowPassword] = useState(false);
  const [creating, setCreating] = useState(false);
  const [createdUser2Fa, setCreatedUser2Fa] = useState<BasicAdminUserDto | null>(null);

  // Inline password reset / disable state
  const [resetTarget, setResetTarget] = useState<BasicAdminUserDto | null>(null);
  const [resetNewPass, setResetNewPass] = useState('');
  const [resetReason, setResetReason] = useState('');
  const [disableTarget, setDisableTarget] = useState<BasicAdminUserDto | null>(null);
  const [disableReason, setDisableReason] = useState('');

  const branchOptions =
    workspace?.accessibleBranches && workspace.accessibleBranches.length > 0
      ? workspace.accessibleBranches
      : (controlPlane?.branches ?? []).map((b) => ({
          id: b.id,
          branchCode: b.branchCode,
          nameEn: b.nameEn,
          nameBn: b.nameBn,
        }));

  const effectiveBranchId = branchId || branchOptions[0]?.id || '';

  const load = useCallback(async () => {
    setError(null);
    try {
      const [ws, j, u] = await Promise.all([
        erpApi.getBasicAdminWorkspace(apiBase),
        erpApi.getBasicAdminJobs(apiBase),
        canManageUsers ? erpApi.listBasicAdminUsers(apiBase) : Promise.resolve([]),
      ]);
      setWorkspace(ws);
      setJobs(j);
      setUsers(u);
    } catch (err) {
      setError(toApiError(err));
    }
  }, [apiBase, canManageUsers]);

  useEffect(() => {
    void load();
  }, [load]);

  const handleCreateUser = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!effectiveBranchId) return;
    setError(null);
    setActionNotice(null);
    setCreating(true);
    try {
      const created = await erpApi.createBasicAdminUser(
        {
          branchId: effectiveBranchId,
          username,
          email,
          phoneE164,
          fullNameEn,
          fullNameBn,
          password,
          roleCode,
        },
        apiBase,
      );
      setCreatedUser2Fa(created);
      setActionNotice(`Created ${created.username} (${created.roleCode}). Share the one-time 2FA QR below.`);
      setUsername('');
      setEmail('');
      setFullNameEn('');
      setFullNameBn('');
      setPassword('');
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setCreating(false);
    }
  };

  const handleResetPassword = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!resetTarget) return;
    setError(null);
    setActionNotice(null);
    try {
      await erpApi.adminResetUserPassword(resetTarget.userId, resetNewPass, resetReason, apiBase);
      setActionNotice(`Password reset for ${resetTarget.username}. Existing sessions revoked.`);
      setResetTarget(null);
      setResetNewPass('');
      setResetReason('');
    } catch (err) {
      setError(toApiError(err));
    }
  };

  const handleDisableUser = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!disableTarget) return;
    setError(null);
    setActionNotice(null);
    try {
      await erpApi.disableUser(disableTarget.userId, disableReason, apiBase);
      setActionNotice(`Disabled account ${disableTarget.username}.`);
      setDisableTarget(null);
      setDisableReason('');
      await load();
    } catch (err) {
      setError(toApiError(err));
    }
  };

  return (
    <section data-testid="admin-panel" className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-5">
      <h1 className="text-lg font-semibold">Basic Admin Control Panel (Licensed Modules Only)</h1>
      <ErrorBanner error={error} onRetry={() => void load()} />
      {actionNotice && (
        <div
          data-testid="admin-action-notice"
          className="rounded-lg border border-emerald-400 bg-emerald-50 dark:bg-emerald-950/40 p-3 text-xs text-emerald-900 dark:text-emerald-200"
        >
          {actionNotice}
        </div>
      )}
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

      {canManageUsers && (
        <div data-testid="admin-users-section" className="space-y-4 border-t border-slate-200 dark:border-slate-800 pt-5">
          <div className="flex items-center gap-2">
            <UserPlus className="h-4 w-4 text-blue-700 dark:text-blue-400" aria-hidden="true" />
            <h2 className="text-base font-semibold">User Accounts &amp; Role Management</h2>
          </div>

          <form
            data-testid="create-user-form"
            onSubmit={(e) => void handleCreateUser(e)}
            className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-3"
          >
            <div className="text-xs font-semibold text-slate-700 dark:text-slate-200">
              Create Role Account (Teacher, Student, Guardian, Branch Admin, Staff, Auditor)
            </div>
            <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-3 text-xs">
              <div>
                <label htmlFor="admin-user-username" className="block font-medium mb-1">Username</label>
                <input id="admin-user-username" required value={username} onChange={(e) => setUsername(e.target.value)} placeholder="e.g. teacher_amina" className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2" />
              </div>
              <div>
                <label htmlFor="admin-user-email" className="block font-medium mb-1">Email</label>
                <input id="admin-user-email" type="email" required value={email} onChange={(e) => setEmail(e.target.value)} placeholder="amina@school.edu.bd" className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2" />
              </div>
              <div>
                <label htmlFor="admin-user-phone" className="block font-medium mb-1">Phone (E.164)</label>
                <input id="admin-user-phone" required value={phoneE164} onChange={(e) => setPhoneE164(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2" />
              </div>
              <div>
                <label htmlFor="admin-user-role" className="block font-medium mb-1">Role</label>
                <select id="admin-user-role" value={roleCode} onChange={(e) => setRoleCode(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2">
                  {ASSIGNABLE_ROLES.map((r) => (
                    <option key={r} value={r}>{r}</option>
                  ))}
                </select>
              </div>
              <div>
                <label htmlFor="admin-user-name-en" className="block font-medium mb-1">Full Name (EN)</label>
                <input id="admin-user-name-en" required value={fullNameEn} onChange={(e) => setFullNameEn(e.target.value)} placeholder="Amina Begum" className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2" />
              </div>
              <div>
                <label htmlFor="admin-user-name-bn" className="block font-medium mb-1">Full Name (BN)</label>
                <input id="admin-user-name-bn" required value={fullNameBn} onChange={(e) => setFullNameBn(e.target.value)} placeholder="আমিনা বেগম" className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2" />
              </div>
              <div>
                <label htmlFor="admin-user-branch" className="block font-medium mb-1">Branch Scope</label>
                <select id="admin-user-branch" value={effectiveBranchId} onChange={(e) => setBranchId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2">
                  {branchOptions.map((b) => (
                    <option key={b.id} value={b.id}>{b.branchCode} · {b.nameEn}</option>
                  ))}
                </select>
              </div>
              <div>
                <label htmlFor="admin-user-pass" className="block font-medium mb-1">Initial Password (10+ chars)</label>
                <div className="relative">
                  <input
                    id="admin-user-pass"
                    type={showPassword ? 'text' : 'password'}
                    minLength={10}
                    required
                    value={password}
                    onChange={(e) => setPassword(e.target.value)}
                    placeholder="At least 10 characters"
                    className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 pl-3 pr-9 py-2"
                  />
                  <button
                    type="button"
                    data-testid="toggle-admin-user-pass"
                    aria-label={showPassword ? 'Hide password' : 'Show password'}
                    onClick={() => setShowPassword((v) => !v)}
                    className="absolute inset-y-0 right-0 flex items-center px-2.5 text-slate-500 hover:text-slate-700 dark:text-slate-400"
                  >
                    {showPassword ? <EyeOff className="h-4 w-4" aria-hidden="true" /> : <Eye className="h-4 w-4" aria-hidden="true" />}
                  </button>
                </div>
              </div>
            </div>
            <button
              type="submit"
              data-testid="create-user-submit"
              disabled={creating || !effectiveBranchId}
              className="rounded-lg bg-blue-700 px-4 py-2 text-xs font-semibold text-white hover:bg-blue-800 disabled:opacity-50"
            >
              {creating ? 'Creating...' : 'Create User & Generate 2FA QR'}
            </button>
          </form>

          {createdUser2Fa && (
            <div
              data-testid="created-user-2fa-card"
              className="rounded-lg border border-emerald-300 dark:border-emerald-700 bg-emerald-50/70 dark:bg-emerald-950/30 p-4 flex flex-wrap items-center gap-4 text-xs"
            >
              {createdUser2Fa.totpQrDataUri && (
                <img
                  src={createdUser2Fa.totpQrDataUri}
                  alt={`2FA QR for ${createdUser2Fa.username}`}
                  className="h-28 w-28 rounded border border-slate-300 bg-white p-1"
                />
              )}
              <div className="space-y-1.5 flex-1 min-w-[220px]">
                <div className="font-semibold text-sm text-emerald-900 dark:text-emerald-200">
                  One-Time 2FA Setup: {createdUser2Fa.username} ({createdUser2Fa.roleCode})
                </div>
                <p className="text-slate-700 dark:text-slate-300">
                  Have the user scan this QR code in Google Authenticator / Authy. This secret is shown once and never stored in plain text.
                </p>
                {createdUser2Fa.totpSecretBase32 && (
                  <div className="font-mono rounded bg-white dark:bg-slate-900 border border-slate-300 dark:border-slate-700 px-2.5 py-1 inline-block select-all">
                    {createdUser2Fa.totpSecretBase32}
                  </div>
                )}
              </div>
              <button
                type="button"
                onClick={() => setCreatedUser2Fa(null)}
                className="rounded-lg border border-slate-300 dark:border-slate-700 px-3 py-1.5 font-medium"
              >
                Dismiss
              </button>
            </div>
          )}

          {resetTarget && (
            <form
              data-testid="admin-reset-password-form"
              onSubmit={(e) => void handleResetPassword(e)}
              className="rounded-lg border border-blue-300 dark:border-blue-800 bg-blue-50/50 dark:bg-blue-950/20 p-4 space-y-2 text-xs"
            >
              <div className="font-semibold flex items-center gap-1.5">
                <KeyRound className="h-3.5 w-3.5" aria-hidden="true" />
                <span>Reset Password for {resetTarget.username}</span>
              </div>
              <div className="grid grid-cols-1 sm:grid-cols-3 gap-2">
                <input
                  type="password"
                  minLength={10}
                  required
                  value={resetNewPass}
                  onChange={(e) => setResetNewPass(e.target.value)}
                  placeholder="New password (10+ chars)"
                  className="rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-1.5"
                />
                <input
                  required
                  value={resetReason}
                  onChange={(e) => setResetReason(e.target.value)}
                  placeholder="Audit reason (e.g. Lost phone)"
                  className="rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-1.5"
                />
                <div className="flex gap-2">
                  <button type="submit" className="rounded-lg bg-blue-700 px-3 py-1.5 font-semibold text-white">Save Password</button>
                  <button type="button" onClick={() => setResetTarget(null)} className="rounded-lg border border-slate-300 dark:border-slate-700 px-3 py-1.5">Cancel</button>
                </div>
              </div>
            </form>
          )}

          {disableTarget && (
            <form
              data-testid="admin-disable-user-form"
              onSubmit={(e) => void handleDisableUser(e)}
              className="rounded-lg border border-rose-300 dark:border-rose-800 bg-rose-50/50 dark:bg-rose-950/20 p-4 space-y-2 text-xs"
            >
              <div className="font-semibold flex items-center gap-1.5 text-rose-800 dark:text-rose-200">
                <ShieldAlert className="h-3.5 w-3.5" aria-hidden="true" />
                <span>Disable Account: {disableTarget.username}</span>
              </div>
              <div className="flex flex-wrap gap-2">
                <input
                  required
                  value={disableReason}
                  onChange={(e) => setDisableReason(e.target.value)}
                  placeholder="Reason for disabling account"
                  className="flex-1 min-w-[200px] rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-1.5"
                />
                <button type="submit" className="rounded-lg bg-rose-700 px-3 py-1.5 font-semibold text-white">Confirm Disable</button>
                <button type="button" onClick={() => setDisableTarget(null)} className="rounded-lg border border-slate-300 dark:border-slate-700 px-3 py-1.5">Cancel</button>
              </div>
            </form>
          )}

          <div className="overflow-x-auto rounded-lg border border-slate-200 dark:border-slate-800">
            <table data-testid="admin-users-table" className="w-full text-left text-xs">
              <thead className="bg-slate-50 dark:bg-slate-800/60 text-slate-600 dark:text-slate-300">
                <tr>
                  <th className="px-3 py-2">Username</th>
                  <th className="px-3 py-2">Full Name</th>
                  <th className="px-3 py-2">Role</th>
                  <th className="px-3 py-2">Branch</th>
                  <th className="px-3 py-2">Status</th>
                  <th className="px-3 py-2 text-right">Actions</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-200 dark:divide-slate-800">
                {users.map((u) => (
                  <tr key={`${u.userId}-${u.roleCode}-${u.branchId}`}>
                    <td className="px-3 py-2 font-mono font-semibold">{u.username}</td>
                    <td className="px-3 py-2">{u.fullNameEn ?? u.username}</td>
                    <td className="px-3 py-2">
                      <span className="rounded bg-slate-100 dark:bg-slate-800 px-2 py-0.5 font-mono">{u.roleCode}</span>
                    </td>
                    <td className="px-3 py-2 font-mono">{u.branchCode ?? 'ALL'}</td>
                    <td className="px-3 py-2">
                      <span className={u.isActive ? 'text-emerald-700 dark:text-emerald-300 font-semibold' : 'text-rose-700 dark:text-rose-300 font-semibold'}>
                        {u.isActive ? 'Active' : 'Disabled'}
                      </span>
                    </td>
                    <td className="px-3 py-2 text-right space-x-2">
                      <button
                        type="button"
                        onClick={() => { setResetTarget(u); setDisableTarget(null); }}
                        className="rounded border border-slate-300 dark:border-slate-700 px-2 py-1 hover:bg-slate-100 dark:hover:bg-slate-800"
                      >
                        Reset Password
                      </button>
                      <button
                        type="button"
                        disabled={!u.isActive}
                        onClick={() => { setDisableTarget(u); setResetTarget(null); }}
                        className="rounded border border-rose-300 dark:border-rose-800 px-2 py-1 text-rose-700 dark:text-rose-300 disabled:opacity-40"
                      >
                        Disable
                      </button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}
    </section>
  );
}

export function SuperAdminPage() {
  const { apiBase, language, controlPlane, refreshControlPlane } = useApp();
  const [activeTab, setActiveTab] = useState<'policy' | 'platform'>('policy');
  const isBn = language === 'bn';
  if (!controlPlane) return null;

  return (
    <section data-testid="superadmin-panel" className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-5">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-lg font-bold">
            {isBn
              ? `সুপার অ্যাডমিন কন্ট্রোল প্লেন (${controlPlane.topologyMode})`
              : `Super Admin Control Plane (${controlPlane.topologyMode})`}
          </h1>
          <p className="text-xs sm:text-sm text-slate-600 dark:text-slate-300">
            {isBn
              ? '১০টি রোলের ১১৫টি ফিচার সুইচ ও ECDSA পলিসি লক নিয়ন্ত্রণ করুন'
              : 'No-code 10-role × 115-feature configurator, ECDSA Policy Lock, and platform feature flags'}
          </p>
        </div>
        <div role="tablist" className="flex rounded-xl bg-slate-100 dark:bg-slate-800 p-1 gap-1">
          <button
            type="button"
            role="tab"
            aria-selected={activeTab === 'policy'}
            data-testid="tab-superadmin-policy"
            onClick={() => setActiveTab('policy')}
            className={`rounded-lg px-3 py-1.5 text-xs sm:text-sm font-semibold transition-colors ${
              activeTab === 'policy'
                ? 'bg-white dark:bg-slate-900 text-blue-700 dark:text-blue-300 shadow-xs'
                : 'text-slate-600 dark:text-slate-300'
            }`}
          >
            {isBn ? 'রোল × ফিচার পলিসি (১১৫)' : 'Role × Feature Policy'}
          </button>
          <button
            type="button"
            role="tab"
            aria-selected={activeTab === 'platform'}
            data-testid="tab-superadmin-platform"
            onClick={() => setActiveTab('platform')}
            className={`rounded-lg px-3 py-1.5 text-xs sm:text-sm font-semibold transition-colors ${
              activeTab === 'platform'
                ? 'bg-white dark:bg-slate-900 text-blue-700 dark:text-blue-300 shadow-xs'
                : 'text-slate-600 dark:text-slate-300'
            }`}
          >
            {isBn ? 'প্ল্যাটফর্ম ফ্ল্যাগ' : 'Platform Feature Flags'}
          </button>
        </div>
      </div>

      {activeTab === 'policy' ? (
        <SuperAdminRolePolicyPanel />
      ) : (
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
      )}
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
