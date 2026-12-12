import { useCallback, useEffect, useMemo, useState } from 'react';
import { Landmark, RefreshCw } from 'lucide-react';
import {
  type AccountingOverviewDto,
  type ApiClientError,
  type HrOverviewDto,
  erpApi,
  formatCurrencyBdt,
  normalizeApiBaseUrl,
} from '@sms/shared';
import { ErrorBanner } from '../../components/ErrorBanner';
import { toApiError, useApp } from '../../context/AppContext';

export function AccountingPage() {
  const { apiBase, language, activeBranchId, controlPlane, currentUser, hasPermission } = useApp();
  const [activeTab, setActiveTab] = useState<'coa' | 'journals' | 'expenses'>('coa');
  const [overview, setOverview] = useState<AccountingOverviewDto | null>(null);
  const [hrOverview, setHrOverview] = useState<HrOverviewDto | null>(null);
  const [error, setError] = useState<ApiClientError | null>(null);
  const [successMsg, setSuccessMsg] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const branches = useMemo(() => controlPlane?.branches ?? [], [controlPlane]);
  const accounts = useMemo(() => overview?.accounts ?? [], [overview]);

  // Create Account state
  const [accCode, setAccCode] = useState('');
  const [accNameEn, setAccNameEn] = useState('');
  const [accNameBn, setAccNameBn] = useState('');
  const [accType, setAccType] = useState('Liability');

  // Post Balanced Journal state
  const [jeBranchId, setJeBranchId] = useState('');
  const [jeDate, setJeDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [jeSourceType, setJeSourceType] = useState('MANUAL_ADJUSTMENT');
  const [jeDebitAccId, setJeDebitAccId] = useState('');
  const [jeCreditAccId, setJeCreditAccId] = useState('');
  const [jeAmount, setJeAmount] = useState(1000);

  // Cash Close state
  const [ccBranchId, setCcBranchId] = useState('');
  const [ccDate, setCcDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [ccCounted, setCcCounted] = useState(14000);
  const [ccNotes, setCcNotes] = useState('End of day counter close');

  // Expense Voucher state
  const [expBranchId, setExpBranchId] = useState('');
  const [expAccountId, setExpAccountId] = useState('');
  const [payAccountId, setPayAccountId] = useState('');
  const [expAmount, setExpAmount] = useState(500);
  const [expDesc, setExpDesc] = useState('Stationery & classroom supplies');

  // Financial Year state
  const [fyCode, setFyCode] = useState('FY-2027');
  const [fyStart, setFyStart] = useState('2027-01-01');
  const [fyEnd, setFyEnd] = useState('2027-12-31');

  const load = useCallback(async () => {
    setError(null);
    try {
      const [acct, hr] = await Promise.all([
        erpApi.getAccountingOverview(activeBranchId ?? undefined, apiBase),
        erpApi.getHrOverview(activeBranchId ?? undefined, apiBase).catch(() => null),
      ]);
      setOverview(acct);
      setHrOverview(hr);
    } catch (err) {
      setError(toApiError(err));
    }
  }, [activeBranchId, apiBase]);

  useEffect(() => {
    void load();
  }, [load]);

  useEffect(() => {
    const b = activeBranchId ?? branches[0]?.id ?? '';
    if (!jeBranchId && b) setJeBranchId(b);
    if (!ccBranchId && b) setCcBranchId(b);
    if (!expBranchId && b) setExpBranchId(b);
  }, [activeBranchId, branches, jeBranchId, ccBranchId, expBranchId]);

  useEffect(() => {
    if (accounts.length > 0) {
      if (!jeDebitAccId) setJeDebitAccId(accounts[0].accountId);
      if (!jeCreditAccId) setJeCreditAccId((accounts[1] ?? accounts[0]).accountId);
      if (!expAccountId) {
        const exp = accounts.find((a) => a.accountType === 'Expense') ?? accounts[0];
        setExpAccountId(exp.accountId);
      }
      if (!payAccountId) {
        const asset = accounts.find((a) => a.accountType === 'Asset') ?? accounts[0];
        setPayAccountId(asset.accountId);
      }
    }
  }, [accounts, jeDebitAccId, jeCreditAccId, expAccountId, payAccountId]);

  const handleCreateAccount = async (e: React.FormEvent) => {
    e.preventDefault();
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      const created = await erpApi.createAccount(
        { code: accCode, nameEn: accNameEn, nameBn: accNameBn, accountType: accType },
        apiBase,
      );
      setSuccessMsg(`Created COA account ${created.code} (${created.nameEn}).`);
      setAccCode('');
      setAccNameEn('');
      setAccNameBn('');
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handlePostJournal = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!jeBranchId || !jeDebitAccId || !jeCreditAccId) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      const amt = Number(jeAmount);
      const posted = await erpApi.postJournalEntry(
        {
          branchId: jeBranchId,
          sourceType: jeSourceType,
          sourceId: crypto.randomUUID(),
          businessDate: jeDate,
          isSimulated: false,
          lines: [
            { accountId: jeDebitAccId, debit: amt, credit: 0 },
            { accountId: jeCreditAccId, debit: 0, credit: amt },
          ],
        },
        apiBase,
      );
      setSuccessMsg(`Posted balanced journal ${posted.referenceNumber} (${formatCurrencyBdt(amt, language)}).`);
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleCashClose = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!ccBranchId) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      const res = await erpApi.closeCashDay(
        {
          branchId: ccBranchId,
          businessDate: ccDate,
          countedCashBdt: Number(ccCounted),
          notes: ccNotes,
        },
        apiBase,
      );
      setSuccessMsg(`Cash close ${res.status} (variance ${formatCurrencyBdt(res.varianceBdt, language)}).`);
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleCreateExpense = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!expBranchId || !expAccountId || !payAccountId) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      await erpApi.createExpenseVoucher(
        {
          branchId: expBranchId,
          expenseAccountId: expAccountId,
          paymentAccountId: payAccountId,
          amountBdt: Number(expAmount),
          description: expDesc,
        },
        apiBase,
      );
      setSuccessMsg('Created pending expense voucher for Maker-Checker approval.');
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleApproveExpense = async (voucherId: string, approve: boolean) => {
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      await erpApi.approveExpenseVoucher(voucherId, approve, apiBase);
      setSuccessMsg(`Expense voucher ${approve ? 'approved & posted' : 'rejected'}.`);
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleCreateFy = async (e: React.FormEvent) => {
    e.preventDefault();
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      const fy = await erpApi.createFinancialYear(
        { code: fyCode, startDate: fyStart, endDate: fyEnd },
        apiBase,
      );
      setSuccessMsg(`Created financial year ${fy.code}.`);
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const canApproveExpense = hasPermission('finance.approve_reversal');

  return (
    <div data-testid="accounting-panel" className="space-y-6">
      <section className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div className="flex items-center gap-2">
            <Landmark className="h-5 w-5 text-blue-700 dark:text-blue-400" aria-hidden="true" />
            <div>
              <h1 className="text-lg font-semibold">
                {language === 'bn' ? 'হিসাববিজ্ঞান ও ডাবল-এন্ট্রি লেজার' : 'Double-Entry Accounting & Cash Close'}
              </h1>
              <p className="text-xs text-slate-600 dark:text-slate-400">
                PostgreSQL trigger-enforced balanced journals, Chart of Accounts, expense vouchers, and daily cash close.
              </p>
            </div>
          </div>
          <div className="flex flex-wrap items-center gap-2">
            <button
              type="button"
              data-testid="tab-acc-coa"
              onClick={() => setActiveTab('coa')}
              className={`rounded-lg px-3 py-1.5 text-sm font-medium ${
                activeTab === 'coa'
                  ? 'bg-blue-700 text-white'
                  : 'border border-slate-300 dark:border-slate-700 hover:bg-slate-100 dark:hover:bg-slate-800'
              }`}
            >
              Trial Balance &amp; COA
            </button>
            <button
              type="button"
              data-testid="tab-acc-journals"
              onClick={() => setActiveTab('journals')}
              className={`rounded-lg px-3 py-1.5 text-sm font-medium ${
                activeTab === 'journals'
                  ? 'bg-blue-700 text-white'
                  : 'border border-slate-300 dark:border-slate-700 hover:bg-slate-100 dark:hover:bg-slate-800'
              }`}
            >
              Journals &amp; Cash Close ({overview?.recentJournals.length ?? 0})
            </button>
            <button
              type="button"
              data-testid="tab-acc-expenses"
              onClick={() => setActiveTab('expenses')}
              className={`rounded-lg px-3 py-1.5 text-sm font-medium ${
                activeTab === 'expenses'
                  ? 'bg-blue-700 text-white'
                  : 'border border-slate-300 dark:border-slate-700 hover:bg-slate-100 dark:hover:bg-slate-800'
              }`}
            >
              Expenses &amp; Years ({overview?.expenseVouchers.length ?? 0})
            </button>
            <button
              type="button"
              onClick={() => void load()}
              className="inline-flex items-center gap-1.5 rounded-lg border border-slate-300 dark:border-slate-700 px-3 py-1.5 text-sm font-medium hover:bg-slate-100 dark:hover:bg-slate-800"
            >
              <RefreshCw className="h-4 w-4" aria-hidden="true" />
              <span>{language === 'bn' ? 'রিফ্রেশ' : 'Refresh'}</span>
            </button>
          </div>
        </div>

        <ErrorBanner error={error} onRetry={() => void load()} />

        {successMsg && (
          <div
            data-testid="accounting-success"
            role="status"
            className="rounded-lg border border-emerald-300 dark:border-emerald-800 bg-emerald-50 dark:bg-emerald-950/40 p-3 text-sm text-emerald-900 dark:text-emerald-200"
          >
            {successMsg}
          </div>
        )}

        {activeTab === 'coa' && (
          <div className="space-y-6">
            <div className="space-y-2">
              <h2 className="text-sm font-semibold">Live Trial Balance</h2>
              {!overview || overview.trialBalance.length === 0 ? (
                <p className="text-sm text-slate-600 dark:text-slate-400">
                  No posted journals yet for this branch. Post a journal below or seed sample data on the Dashboard.
                </p>
              ) : (
                <div className="overflow-x-auto">
                  <table className="w-full text-left text-sm">
                    <thead>
                      <tr className="border-b border-slate-200 dark:border-slate-800 text-xs text-slate-600 dark:text-slate-400">
                        <th className="py-2 pr-3">Code</th>
                        <th className="py-2 pr-3">Account</th>
                        <th className="py-2 pr-3">Type</th>
                        <th className="py-2 pr-3">Debit</th>
                        <th className="py-2">Credit</th>
                      </tr>
                    </thead>
                    <tbody>
                      {overview.trialBalance.map((line) => (
                        <tr key={line.accountCode} className="border-b border-slate-100 dark:border-slate-800/60">
                          <td className="py-2 pr-3 font-mono text-xs">{line.accountCode}</td>
                          <td className="py-2 pr-3">{line.accountNameEn}</td>
                          <td className="py-2 pr-3 text-xs">{line.accountType}</td>
                          <td className="py-2 pr-3">{formatCurrencyBdt(line.totalDebit, language)}</td>
                          <td className="py-2">{formatCurrencyBdt(line.totalCredit, language)}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}
            </div>

            <form
              data-testid="create-account-form"
              onSubmit={(e) => void handleCreateAccount(e)}
              className="rounded-xl border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/50 p-4 space-y-3"
            >
              <h2 className="text-sm font-semibold">Add Chart of Accounts Entry</h2>
              <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-3">
                <div>
                  <label htmlFor="coa-code" className="block text-xs font-medium mb-1">Account Code</label>
                  <input id="coa-code" required placeholder="2200" value={accCode} onChange={(e) => setAccCode(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                </div>
                <div>
                  <label htmlFor="coa-en" className="block text-xs font-medium mb-1">Name (EN)</label>
                  <input id="coa-en" required placeholder="Student Advance Liability" value={accNameEn} onChange={(e) => setAccNameEn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                </div>
                <div>
                  <label htmlFor="coa-bn" className="block text-xs font-medium mb-1">Name (BN)</label>
                  <input id="coa-bn" required placeholder="অগ্রিম ফি দায়" value={accNameBn} onChange={(e) => setAccNameBn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                </div>
                <div>
                  <label htmlFor="coa-type" className="block text-xs font-medium mb-1">Account Type</label>
                  <select id="coa-type" value={accType} onChange={(e) => setAccType(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                    <option value="Asset">Asset</option>
                    <option value="Liability">Liability</option>
                    <option value="Equity">Equity</option>
                    <option value="Income">Income</option>
                    <option value="Expense">Expense</option>
                  </select>
                </div>
              </div>
              <button
                type="submit"
                disabled={busy}
                data-testid="create-account-submit"
                className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white disabled:opacity-50"
              >
                Create Account
              </button>
            </form>

            <div className="space-y-2">
              <h2 className="text-sm font-semibold">Chart of Accounts ({accounts.length})</h2>
              <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-2">
                {accounts.map((a) => (
                  <div key={a.accountId} data-testid="account-row" className="rounded-lg border border-slate-200 dark:border-slate-800 p-3 text-xs">
                    <span className="font-mono font-semibold text-blue-700 dark:text-blue-300 mr-2">{a.code}</span>
                    <span className="font-medium">{language === 'bn' ? a.nameBn : a.nameEn}</span>
                    <span className="ml-2 text-slate-600 dark:text-slate-400">({a.accountType})</span>
                  </div>
                ))}
              </div>
            </div>
          </div>
        )}

        {activeTab === 'journals' && (
          <div className="space-y-6">
            <div className="grid grid-cols-1 lg:grid-cols-2 gap-6">
              <form
                data-testid="post-journal-form"
                onSubmit={(e) => void handlePostJournal(e)}
                className="rounded-xl border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/50 p-4 space-y-3"
              >
                <h2 className="text-sm font-semibold">Post Balanced Journal Entry</h2>
                <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                  <div>
                    <label htmlFor="je-branch" className="block text-xs font-medium mb-1">Branch</label>
                    <select id="je-branch" value={jeBranchId} onChange={(e) => setJeBranchId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                      {branches.map((b) => <option key={b.id} value={b.id}>{b.branchCode} — {b.nameEn}</option>)}
                    </select>
                  </div>
                  <div>
                    <label htmlFor="je-date" className="block text-xs font-medium mb-1">Business Date</label>
                    <input id="je-date" type="date" required value={jeDate} onChange={(e) => setJeDate(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="je-dr" className="block text-xs font-medium mb-1">Debit Account</label>
                    <select id="je-dr" value={jeDebitAccId} onChange={(e) => setJeDebitAccId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                      {accounts.map((a) => <option key={a.accountId} value={a.accountId}>{a.code} — {a.nameEn}</option>)}
                    </select>
                  </div>
                  <div>
                    <label htmlFor="je-cr" className="block text-xs font-medium mb-1">Credit Account</label>
                    <select id="je-cr" value={jeCreditAccId} onChange={(e) => setJeCreditAccId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                      {accounts.map((a) => <option key={a.accountId} value={a.accountId}>{a.code} — {a.nameEn}</option>)}
                    </select>
                  </div>
                  <div>
                    <label htmlFor="je-src" className="block text-xs font-medium mb-1">Source Type</label>
                    <input id="je-src" required value={jeSourceType} onChange={(e) => setJeSourceType(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="je-amt" className="block text-xs font-medium mb-1">Amount (BDT)</label>
                    <input id="je-amt" type="number" min={1} required value={jeAmount} onChange={(e) => setJeAmount(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                </div>
                <button
                  type="submit"
                  disabled={busy || !jeBranchId || !jeDebitAccId || !jeCreditAccId}
                  data-testid="post-journal-submit"
                  className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white disabled:opacity-50"
                >
                  Post Journal
                </button>
              </form>

              <form
                data-testid="cash-close-form"
                onSubmit={(e) => void handleCashClose(e)}
                className="rounded-xl border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/50 p-4 space-y-3"
              >
                <h2 className="text-sm font-semibold">Daily Cash Close</h2>
                <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                  <div>
                    <label htmlFor="cc-branch" className="block text-xs font-medium mb-1">Branch</label>
                    <select id="cc-branch" value={ccBranchId} onChange={(e) => setCcBranchId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                      {branches.map((b) => <option key={b.id} value={b.id}>{b.branchCode} — {b.nameEn}</option>)}
                    </select>
                  </div>
                  <div>
                    <label htmlFor="cc-date" className="block text-xs font-medium mb-1">Business Date</label>
                    <input id="cc-date" type="date" required value={ccDate} onChange={(e) => setCcDate(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="cc-amt" className="block text-xs font-medium mb-1">Counted Cash (BDT)</label>
                    <input id="cc-amt" type="number" min={0} required value={ccCounted} onChange={(e) => setCcCounted(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="cc-notes" className="block text-xs font-medium mb-1">Notes</label>
                    <input id="cc-notes" value={ccNotes} onChange={(e) => setCcNotes(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                </div>
                <button
                  type="submit"
                  disabled={busy || !ccBranchId}
                  data-testid="cash-close-submit"
                  className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white disabled:opacity-50"
                >
                  Submit Cash Close
                </button>
              </form>
            </div>

            <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
              <div className="space-y-2">
                <h2 className="text-sm font-semibold">Recent Journals</h2>
                {(overview?.recentJournals ?? []).map((j) => (
                  <div key={j.entryId} data-testid="journal-row" className="rounded-lg border border-slate-200 dark:border-slate-800 p-3 text-xs flex items-center justify-between gap-2">
                    <div>
                      <span className="font-mono font-semibold text-blue-700 dark:text-blue-300 mr-2">{j.referenceNumber}</span>
                      <span>{j.sourceType}</span>
                    </div>
                    <span className="font-semibold">{formatCurrencyBdt(j.totalAmount, language)}</span>
                  </div>
                ))}
              </div>
              <div className="space-y-2">
                <h2 className="text-sm font-semibold">Cash Closes</h2>
                {(overview?.cashCloses ?? []).map((c) => (
                  <div key={c.cashCloseId} data-testid="cash-close-row" className="rounded-lg border border-slate-200 dark:border-slate-800 p-3 text-xs flex items-center justify-between gap-2">
                    <span>{c.businessDate} · {c.status}</span>
                    <span>Variance: {formatCurrencyBdt(c.varianceBdt, language)}</span>
                  </div>
                ))}
              </div>
            </div>
          </div>
        )}

        {activeTab === 'expenses' && (
          <div className="space-y-6">
            <div className="grid grid-cols-1 lg:grid-cols-2 gap-6">
              <form
                data-testid="create-expense-form"
                onSubmit={(e) => void handleCreateExpense(e)}
                className="rounded-xl border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/50 p-4 space-y-3"
              >
                <h2 className="text-sm font-semibold">Create Expense Voucher</h2>
                <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                  <div>
                    <label htmlFor="exp-branch" className="block text-xs font-medium mb-1">Branch</label>
                    <select id="exp-branch" value={expBranchId} onChange={(e) => setExpBranchId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                      {branches.map((b) => <option key={b.id} value={b.id}>{b.branchCode} — {b.nameEn}</option>)}
                    </select>
                  </div>
                  <div>
                    <label htmlFor="exp-amt" className="block text-xs font-medium mb-1">Amount (BDT)</label>
                    <input id="exp-amt" type="number" min={1} required value={expAmount} onChange={(e) => setExpAmount(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="exp-acc" className="block text-xs font-medium mb-1">Expense Account</label>
                    <select id="exp-acc" value={expAccountId} onChange={(e) => setExpAccountId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                      {accounts.map((a) => <option key={a.accountId} value={a.accountId}>{a.code} — {a.nameEn}</option>)}
                    </select>
                  </div>
                  <div>
                    <label htmlFor="exp-pay" className="block text-xs font-medium mb-1">Payment Account</label>
                    <select id="exp-pay" value={payAccountId} onChange={(e) => setPayAccountId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                      {accounts.map((a) => <option key={a.accountId} value={a.accountId}>{a.code} — {a.nameEn}</option>)}
                    </select>
                  </div>
                  <div className="sm:col-span-2">
                    <label htmlFor="exp-desc" className="block text-xs font-medium mb-1">Description</label>
                    <input id="exp-desc" required value={expDesc} onChange={(e) => setExpDesc(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                </div>
                <button
                  type="submit"
                  disabled={busy || !expBranchId || !expAccountId || !payAccountId}
                  data-testid="create-expense-submit"
                  className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white disabled:opacity-50"
                >
                  Submit Voucher
                </button>
              </form>

              <form
                data-testid="create-fy-form"
                onSubmit={(e) => void handleCreateFy(e)}
                className="rounded-xl border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/50 p-4 space-y-3"
              >
                <h2 className="text-sm font-semibold">Financial Years</h2>
                <div className="grid grid-cols-1 sm:grid-cols-3 gap-3">
                  <div>
                    <label htmlFor="fy-code" className="block text-xs font-medium mb-1">Code</label>
                    <input id="fy-code" required value={fyCode} onChange={(e) => setFyCode(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="fy-start" className="block text-xs font-medium mb-1">Start Date</label>
                    <input id="fy-start" type="date" required value={fyStart} onChange={(e) => setFyStart(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="fy-end" className="block text-xs font-medium mb-1">End Date</label>
                    <input id="fy-end" type="date" required value={fyEnd} onChange={(e) => setFyEnd(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                </div>
                <button
                  type="submit"
                  disabled={busy}
                  data-testid="create-fy-submit"
                  className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white disabled:opacity-50"
                >
                  Create Financial Year
                </button>
                <div className="space-y-1.5 pt-2">
                  {(overview?.financialYears ?? []).map((fy) => (
                    <div key={fy.financialYearId} data-testid="fy-row" className="rounded-lg border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 px-3 py-2 text-xs flex justify-between">
                      <span className="font-mono font-semibold">{fy.code} ({fy.startDate} → {fy.endDate})</span>
                      <span>{fy.status}</span>
                    </div>
                  ))}
                </div>
              </form>
            </div>

            <div className="space-y-3">
              <h2 className="text-sm font-semibold">Expense Vouchers</h2>
              {(overview?.expenseVouchers ?? []).map((v) => {
                const isSelf = v.requestedByUserId === currentUser?.userId;
                const canAct = canApproveExpense && v.status === 'Pending' && !isSelf;
                return (
                  <div key={v.voucherId} data-testid="expense-row" className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-2">
                    <div className="flex flex-wrap items-center justify-between gap-2">
                      <div className="text-sm font-semibold">
                        {v.expenseAccountCode} / {v.paymentAccountCode} · {formatCurrencyBdt(v.amountBdt, language)}
                      </div>
                      <span className="rounded-full bg-slate-100 dark:bg-slate-800 px-2.5 py-0.5 text-xs font-medium">
                        {v.status}
                      </span>
                    </div>
                    <p className="text-xs text-slate-600 dark:text-slate-400">{v.description} ({v.businessDate})</p>
                    {v.status === 'Pending' && (
                      <div className="flex flex-wrap items-center gap-2 pt-1">
                        <button
                          type="button"
                          disabled={busy || !canAct}
                          data-testid="approve-expense-btn"
                          onClick={() => void handleApproveExpense(v.voucherId, true)}
                          className="rounded-lg bg-emerald-700 px-3 py-1 text-xs font-semibold text-white disabled:opacity-40"
                        >
                          Approve &amp; Post
                        </button>
                        <button
                          type="button"
                          disabled={busy || !canAct}
                          data-testid="reject-expense-btn"
                          onClick={() => void handleApproveExpense(v.voucherId, false)}
                          className="rounded-lg bg-rose-700 px-3 py-1 text-xs font-semibold text-white disabled:opacity-40"
                        >
                          Reject
                        </button>
                        {isSelf && (
                          <span className="text-xs text-amber-700 dark:text-amber-300">
                            Maker-Checker: a different approver must approve your expense voucher.
                          </span>
                        )}
                      </div>
                    )}
                  </div>
                );
              })}
            </div>

            {hrOverview && hrOverview.salaryPayments.length > 0 && (
              <div
                data-testid="accounting-salary-disbursements"
                className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-2"
              >
                <h2 className="text-sm font-semibold">Issued Salary Disbursements (Read-Only Reconciliation)</h2>
                <div className="overflow-x-auto">
                  <table className="w-full text-left text-sm">
                    <thead>
                      <tr className="border-b border-slate-200 dark:border-slate-800 text-xs text-slate-600 dark:text-slate-400">
                        <th className="py-2 pr-3">Employee</th>
                        <th className="py-2 pr-3">Method</th>
                        <th className="py-2 pr-3">Net Disbursed</th>
                        <th className="py-2">Payslip</th>
                      </tr>
                    </thead>
                    <tbody>
                      {hrOverview.salaryPayments.map((sp) => (
                        <tr key={sp.paymentId} className="border-b border-slate-100 dark:border-slate-800/60">
                          <td className="py-2 pr-3">{sp.employeeCode} · {sp.employeeNameEn}</td>
                          <td className="py-2 pr-3 text-xs">{sp.paymentMethod} ({sp.providerCode})</td>
                          <td className="py-2 pr-3 font-mono">{formatCurrencyBdt(sp.netDisbursedBdt, language)}</td>
                          <td className="py-2">
                            <a
                              href={`${normalizeApiBaseUrl(apiBase)}/api/v1/hr/salary-payments/${sp.paymentId}/payslip.pdf`}
                              target="_blank"
                              rel="noreferrer"
                              className="text-xs text-teal-700 dark:text-teal-300 underline"
                            >
                              Payslip PDF
                            </a>
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              </div>
            )}
          </div>
        )}
      </section>
    </div>
  );
}
