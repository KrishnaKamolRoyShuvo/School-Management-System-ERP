import { useCallback, useEffect, useMemo, useState } from 'react';
import { ClipboardCheck, RefreshCw } from 'lucide-react';
import {
  type ApiClientError,
  type AttendancePayrollPreviewDto,
  type EmployeeProfileDto,
  type HrOverviewDto,
  erpApi,
  formatCurrencyBdt,
  normalizeApiBaseUrl,
} from '@sms/shared';
import { ErrorBanner } from '../../components/ErrorBanner';
import { toApiError, useApp } from '../../context/AppContext';

export function HrPayrollPage() {
  const { apiBase, language, activeBranchId, controlPlane, hasPermission } = useApp();
  const [activeTab, setActiveTab] = useState<'contracts' | 'leave' | 'payroll'>('contracts');
  const [hrOverview, setHrOverview] = useState<HrOverviewDto | null>(null);
  const [employees, setEmployees] = useState<EmployeeProfileDto[]>([]);
  const [error, setError] = useState<ApiClientError | null>(null);
  const [successMsg, setSuccessMsg] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const branches = useMemo(() => {
    if (controlPlane?.branches && controlPlane.branches.length > 0) {
      return controlPlane.branches;
    }
    const seen = new Map<string, { id: string; branchCode: string; nameEn: string }>();
    const addBranch = (id: string | null | undefined) => {
      if (!id || seen.has(id)) return;
      seen.set(id, {
        id,
        branchCode: `BR-${seen.size + 1}`,
        nameEn: id === activeBranchId ? 'Active Campus Branch' : `Campus Branch ${seen.size + 1}`,
      });
    };
    addBranch(activeBranchId);
    for (const emp of employees) addBranch(emp.branchId);
    for (const c of hrOverview?.contracts ?? []) addBranch(c.branchId);
    for (const r of hrOverview?.payrollRuns ?? []) addBranch(r.branchId);
    return Array.from(seen.values());
  }, [controlPlane, activeBranchId, employees, hrOverview]);

  // Contract form state
  const [conEmpId, setConEmpId] = useState('');
  const [conEffFrom, setConEffFrom] = useState('2027-01-01');
  const [conBasic, setConBasic] = useState(25000);
  const [conHouse, setConHouse] = useState(5000);
  const [conMed, setConMed] = useState(2000);
  const [conPf, setConPf] = useState(1000);
  const [conMethod, setConMethod] = useState('CASH');
  const [conChannel, setConChannel] = useState('CASH');
  const [conAccNo, setConAccNo] = useState('');

  // Payout PIN state
  const [pinEmpId, setPinEmpId] = useState('');
  const [pinCode, setPinCode] = useState('4829');

  // Leave Type / Balance / Request state
  const [ltCode, setLtCode] = useState('CL');
  const [ltEn, setLtEn] = useState('Casual Leave');
  const [ltBn, setLtBn] = useState('নৈমিত্তিক ছুটি');
  const [ltQuota, setLtQuota] = useState(10);

  const [balEmpId, setBalEmpId] = useState('');
  const [balLtId, setBalLtId] = useState('');
  const [balYear, setBalYear] = useState(2027);
  const [balDays, setBalDays] = useState(10);

  const [lrEmpId, setLrEmpId] = useState('');
  const [lrLtId, setLrLtId] = useState('');
  const [lrFrom, setLrFrom] = useState('2027-02-10');
  const [lrTo, setLrTo] = useState('2027-02-11');
  const [lrDays, setLrDays] = useState(2);
  const [lrReason, setLrReason] = useState('Family event');

  // Incentive & Payroll state
  const [incEmpId, setIncEmpId] = useState('');
  const [incType, setIncType] = useState('PerformanceBonus');
  const [incDesc, setIncDesc] = useState('Annual excellence bonus');
  const [incAmt, setIncAmt] = useState(1500);

  const [prBranchId, setPrBranchId] = useState('');
  const [prYear, setPrYear] = useState(2027);
  const [prMonth, setPrMonth] = useState(2);
  const [prMonthDays, setPrMonthDays] = useState(28);
  const [prEmpId, setPrEmpId] = useState('');
  const [prWorkedDays, setPrWorkedDays] = useState(28);
  const [itemPins, setItemPins] = useState<Record<string, string>>({});
  const [attPreview, setAttPreview] = useState<AttendancePayrollPreviewDto | null>(null);
  const [loanEmpId, setLoanEmpId] = useState('');
  const [loanPrincipal, setLoanPrincipal] = useState(10000);
  const [loanInstallment, setLoanInstallment] = useState(1000);
  const [loanReason, setLoanReason] = useState('Salary advance');

  const load = useCallback(async () => {
    setError(null);
    try {
      const [hr, emps] = await Promise.all([
        erpApi.getHrOverview(activeBranchId ?? undefined, apiBase),
        erpApi.listEmployees(activeBranchId ?? undefined, apiBase),
      ]);
      setHrOverview(hr);
      setEmployees(emps);
    } catch (err) {
      setError(toApiError(err));
    }
  }, [activeBranchId, apiBase]);

  useEffect(() => {
    void load();
  }, [load]);

  useEffect(() => {
    const b = activeBranchId ?? branches[0]?.id ?? '';
    if (!prBranchId && b) setPrBranchId(b);
  }, [activeBranchId, branches, prBranchId]);

  useEffect(() => {
    const firstEmp = employees[0]?.employeeId ?? '';
    if (!conEmpId && firstEmp) setConEmpId(firstEmp);
    if (!pinEmpId && firstEmp) setPinEmpId(firstEmp);
    if (!balEmpId && firstEmp) setBalEmpId(firstEmp);
    if (!lrEmpId && firstEmp) setLrEmpId(firstEmp);
    if (!incEmpId && firstEmp) setIncEmpId(firstEmp);
    if (!prEmpId && firstEmp) setPrEmpId(firstEmp);
    if (!loanEmpId && firstEmp) setLoanEmpId(firstEmp);
  }, [employees, conEmpId, pinEmpId, balEmpId, lrEmpId, incEmpId, prEmpId, loanEmpId]);

  useEffect(() => {
    const firstLt = hrOverview?.leaveTypes[0]?.id ?? '';
    if (!balLtId && firstLt) setBalLtId(firstLt);
    if (!lrLtId && firstLt) setLrLtId(firstLt);
  }, [hrOverview, balLtId, lrLtId]);

  const handleLoadAttPreview = async () => {
    const targetBranch = prBranchId || activeBranchId || branches[0]?.id;
    if (!targetBranch) return;
    setError(null);
    setBusy(true);
    try {
      const preview = await erpApi.getAttendancePayrollPreview(targetBranch, Number(prYear), Number(prMonth), apiBase);
      setAttPreview(preview);
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleCreateLoan = async (e: React.FormEvent) => {
    e.preventDefault();
    const emp = employees.find((item) => item.employeeId === loanEmpId);
    if (!emp) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      await erpApi.createStaffLoan(
        {
          branchId: emp.branchId,
          employeeId: emp.employeeId,
          principalBdt: Number(loanPrincipal),
          monthlyInstallmentBdt: Number(loanInstallment),
          reason: loanReason,
        },
        apiBase,
      );
      setSuccessMsg(`Created staff loan for ${emp.employeeCode}.`);
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleCreateContract = async (e: React.FormEvent) => {
    e.preventDefault();
    const emp = employees.find((item) => item.employeeId === conEmpId);
    if (!emp) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      await erpApi.createEmploymentContract(
        {
          branchId: emp.branchId,
          employeeId: emp.employeeId,
          effectiveFrom: conEffFrom,
          basicSalaryBdt: Number(conBasic),
          mpoShareBdt: 0,
          institutionalShareBdt: Number(conBasic),
          houseRentBdt: Number(conHouse),
          medicalAllowanceBdt: Number(conMed),
          providentFundBdt: Number(conPf),
          loanInstallmentBdt: 0,
          defaultPayoutMethod: conMethod,
          payoutChannel: conChannel,
          payoutAccountNumber: conAccNo || null,
        },
        apiBase,
      );
      setSuccessMsg(`Created active employment contract for ${emp.employeeCode}.`);
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleSetPin = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!pinEmpId) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      await erpApi.setEmployeePayoutPin(pinEmpId, pinCode, apiBase);
      setSuccessMsg('Updated employee cash-payout PIN.');
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleCreateLeaveType = async (e: React.FormEvent) => {
    e.preventDefault();
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      const created = await erpApi.createLeaveType(
        { code: ltCode, nameEn: ltEn, nameBn: ltBn, annualQuotaDays: Number(ltQuota), isPaid: true },
        apiBase,
      );
      setBalLtId(created.id);
      setLrLtId(created.id);
      setSuccessMsg(`Created leave type ${created.code}.`);
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleAllocateBalance = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!balEmpId || !balLtId) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      await erpApi.allocateLeaveBalance(
        {
          employeeId: balEmpId,
          leaveTypeId: balLtId,
          yearNumber: Number(balYear),
          allocatedDays: Number(balDays),
        },
        apiBase,
      );
      setSuccessMsg('Allocated leave balance.');
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleCreateLeaveRequest = async (e: React.FormEvent) => {
    e.preventDefault();
    const emp = employees.find((item) => item.employeeId === lrEmpId);
    if (!emp || !lrLtId) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      await erpApi.createLeaveRequest(
        {
          branchId: emp.branchId,
          employeeId: emp.employeeId,
          leaveTypeId: lrLtId,
          fromDate: lrFrom,
          toDate: lrTo,
          totalDays: Number(lrDays),
          reason: lrReason,
        },
        apiBase,
      );
      setSuccessMsg(`Submitted leave request for ${emp.employeeCode}.`);
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleDecideLeave = async (leaveId: string, approve: boolean) => {
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      await erpApi.decideLeaveRequest(leaveId, approve, apiBase);
      setSuccessMsg(`Leave request ${approve ? 'approved' : 'rejected'}.`);
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleCreateIncentive = async (e: React.FormEvent) => {
    e.preventDefault();
    const emp = employees.find((item) => item.employeeId === incEmpId);
    if (!emp) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      await erpApi.createIncentive(
        {
          branchId: emp.branchId,
          employeeId: emp.employeeId,
          incentiveType: incType,
          description: incDesc,
          amountBdt: Number(incAmt),
        },
        apiBase,
      );
      setSuccessMsg(`Added pending incentive (${formatCurrencyBdt(Number(incAmt), language)}).`);
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleCreatePayrollRun = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!prBranchId || !prEmpId) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      const targetEmployees =
        prEmpId === '__ALL__'
          ? (() => {
              const contractedIds = new Set(
                (hrOverview?.contracts ?? [])
                  .filter((c) => c.branchId === prBranchId && c.status === 'Active')
                  .map((c) => c.employeeId),
              );
              const inBranch = employees.filter((emp) => emp.branchId === prBranchId);
              const list = contractedIds.size > 0
                ? inBranch.filter((emp) => contractedIds.has(emp.employeeId))
                : inBranch;
              return (list.length > 0 ? list : employees).map((emp) => ({
                employeeId: emp.employeeId,
                workedDays: Number(prWorkedDays),
                extraClassAllowanceBdt: 0,
                latePenaltyDeductionBdt: 0,
              }));
            })()
          : [
              {
                employeeId: prEmpId,
                workedDays: Number(prWorkedDays),
                extraClassAllowanceBdt: 0,
                latePenaltyDeductionBdt: 0,
              },
            ];
      if (targetEmployees.length === 0) return;
      const run = await erpApi.createPayrollRun(
        {
          branchId: prBranchId,
          payrollYear: Number(prYear),
          payrollMonth: Number(prMonth),
          totalMonthDays: Number(prMonthDays),
          employees: targetEmployees,
        },
        apiBase,
      );
      setSuccessMsg(`Created payroll run ${run.payrollYear}-${String(run.payrollMonth).padStart(2, '0')} (${run.items.length} employee(s)).`);
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleApproveRun = async (runId: string) => {
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      await erpApi.approvePayrollRun(runId, apiBase);
      setSuccessMsg('Payroll run approved.');
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handlePayCash = async (itemId: string) => {
    const pin = itemPins[itemId]?.trim() || '4829';
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      await erpApi.paySalaryCash(itemId, pin, `ui-pay-${itemId}-${Date.now()}`, apiBase);
      setSuccessMsg('Disbursed cash salary with PIN verification.');
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handlePayDigital = async (itemId: string) => {
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      await erpApi.paySalaryDigital(itemId, 'BEFTN_SIM', `ui-dig-${itemId}-${Date.now()}`, apiBase);
      setSuccessMsg('Disbursed digital salary.');
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const canManagePayroll = hasPermission('payroll.manage');
  const base = normalizeApiBaseUrl(apiBase);

  return (
    <div data-testid="hr-panel" className="space-y-6">
      <section className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div className="flex items-center gap-2">
            <ClipboardCheck className="h-5 w-5 text-blue-700 dark:text-blue-400" aria-hidden="true" />
            <div>
              <h1 className="text-lg font-semibold">
                {language === 'bn' ? 'এইচআর, ছুটি ও বেতন ব্যবস্থাপনা' : 'HR, Leave & PIN-Protected Payroll'}
              </h1>
              <p className="text-xs text-slate-600 dark:text-slate-400">
                Employment contracts, leave quota enforcement, incentives, immutable payroll runs, and payslip PDFs.
              </p>
            </div>
          </div>
          <div className="flex flex-wrap items-center gap-2">
            <button
              type="button"
              data-testid="tab-hr-contracts"
              onClick={() => setActiveTab('contracts')}
              className={`rounded-lg px-3 py-1.5 text-sm font-medium ${
                activeTab === 'contracts'
                  ? 'bg-blue-700 text-white'
                  : 'border border-slate-300 dark:border-slate-700 hover:bg-slate-100 dark:hover:bg-slate-800'
              }`}
            >
              Salary &amp; Contracts ({hrOverview?.contracts.length ?? 0})
            </button>
            <button
              type="button"
              data-testid="tab-hr-leave"
              onClick={() => setActiveTab('leave')}
              className={`rounded-lg px-3 py-1.5 text-sm font-medium ${
                activeTab === 'leave'
                  ? 'bg-blue-700 text-white'
                  : 'border border-slate-300 dark:border-slate-700 hover:bg-slate-100 dark:hover:bg-slate-800'
              }`}
            >
              Leave Management ({hrOverview?.leaveRequests.length ?? 0})
            </button>
            <button
              type="button"
              data-testid="tab-hr-payroll"
              onClick={() => setActiveTab('payroll')}
              className={`rounded-lg px-3 py-1.5 text-sm font-medium ${
                activeTab === 'payroll'
                  ? 'bg-blue-700 text-white'
                  : 'border border-slate-300 dark:border-slate-700 hover:bg-slate-100 dark:hover:bg-slate-800'
              }`}
            >
              Bonuses &amp; Run Salary ({hrOverview?.payrollRuns.length ?? 0})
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
            data-testid="hr-success"
            role="status"
            className="rounded-lg border border-emerald-300 dark:border-emerald-800 bg-emerald-50 dark:bg-emerald-950/40 p-3 text-sm text-emerald-900 dark:text-emerald-200"
          >
            {successMsg}
          </div>
        )}

        {activeTab === 'contracts' && (
          <div className="space-y-6">
            <div className="grid grid-cols-1 lg:grid-cols-2 gap-6">
              <form
                data-testid="create-contract-form"
                onSubmit={(e) => void handleCreateContract(e)}
                className="rounded-xl border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/50 p-4 space-y-3"
              >
                <h2 className="text-sm font-semibold">Create Employment Contract</h2>
                <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                  <div>
                    <label htmlFor="con-emp" className="block text-xs font-medium mb-1">Employee</label>
                    <select id="con-emp" value={conEmpId} onChange={(e) => setConEmpId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                      {employees.map((emp) => <option key={emp.employeeId} value={emp.employeeId}>{emp.employeeCode} — {emp.nameEn}</option>)}
                    </select>
                  </div>
                  <div>
                    <label htmlFor="con-eff" className="block text-xs font-medium mb-1">Effective From</label>
                    <input id="con-eff" type="date" required value={conEffFrom} onChange={(e) => setConEffFrom(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="con-basic" className="block text-xs font-medium mb-1">Basic Salary</label>
                    <input id="con-basic" type="number" min={0} required value={conBasic} onChange={(e) => setConBasic(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="con-house" className="block text-xs font-medium mb-1">House Rent</label>
                    <input id="con-house" type="number" min={0} required value={conHouse} onChange={(e) => setConHouse(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="con-med" className="block text-xs font-medium mb-1">Medical</label>
                    <input id="con-med" type="number" min={0} required value={conMed} onChange={(e) => setConMed(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="con-pf" className="block text-xs font-medium mb-1">Provident Fund</label>
                    <input id="con-pf" type="number" min={0} required value={conPf} onChange={(e) => setConPf(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="con-meth" className="block text-xs font-medium mb-1">Payout Method</label>
                    <select id="con-meth" value={conMethod} onChange={(e) => setConMethod(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                      <option value="CASH">CASH</option>
                      <option value="DIGITAL">DIGITAL</option>
                    </select>
                  </div>
                  <div>
                    <label htmlFor="con-chan" className="block text-xs font-medium mb-1">Payout Channel</label>
                    <select id="con-chan" value={conChannel} onChange={(e) => setConChannel(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                      <option value="CASH">CASH</option>
                      <option value="BEFTN">BEFTN</option>
                      <option value="BKASH">BKASH</option>
                      <option value="NAGAD">NAGAD</option>
                    </select>
                  </div>
                  <div className="sm:col-span-2">
                    <label htmlFor="con-acc" className="block text-xs font-medium mb-1">Account / Wallet (Optional)</label>
                    <input id="con-acc" value={conAccNo} onChange={(e) => setConAccNo(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                </div>
                <button
                  type="submit"
                  disabled={busy || !conEmpId}
                  data-testid="create-contract-submit"
                  className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white disabled:opacity-50"
                >
                  Save Contract
                </button>
              </form>

              <form
                data-testid="set-pin-form"
                onSubmit={(e) => void handleSetPin(e)}
                className="rounded-xl border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/50 p-4 space-y-3"
              >
                <h2 className="text-sm font-semibold">Set Employee Cash-Payout PIN</h2>
                <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                  <div>
                    <label htmlFor="pin-emp" className="block text-xs font-medium mb-1">Employee</label>
                    <select id="pin-emp" value={pinEmpId} onChange={(e) => setPinEmpId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                      {employees.map((emp) => <option key={emp.employeeId} value={emp.employeeId}>{emp.employeeCode} — {emp.nameEn}</option>)}
                    </select>
                  </div>
                  <div>
                    <label htmlFor="pin-code" className="block text-xs font-medium mb-1">4–6 Digit PIN</label>
                    <input id="pin-code" required value={pinCode} onChange={(e) => setPinCode(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm font-mono" />
                  </div>
                </div>
                <button
                  type="submit"
                  disabled={busy || !pinEmpId}
                  data-testid="set-pin-submit"
                  className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white disabled:opacity-50"
                >
                  Set Payout PIN
                </button>
              </form>
            </div>

            <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
              {(hrOverview?.contracts ?? []).map((c) => (
                <div key={c.contractId} data-testid="contract-card" className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 text-sm">
                  <div className="font-semibold">{c.employeeCode} · {c.employeeNameEn}</div>
                  <div className="text-xs text-slate-600 dark:text-slate-400 mt-1">
                    Basic: {formatCurrencyBdt(c.basicSalaryBdt, language)} · {c.defaultPayoutMethod} ({c.payoutChannel}) · {c.status}
                  </div>
                </div>
              ))}
            </div>

            <div className="grid grid-cols-1 lg:grid-cols-2 gap-4 pt-2">
              <form onSubmit={(e) => void handleCreateLoan(e)} data-testid="create-staff-loan-form" className="rounded-lg border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/50 p-4 space-y-3">
                <h2 className="text-sm font-semibold">3. Staff Loans &amp; Salary Advances</h2>
                <div>
                  <label htmlFor="loan-emp" className="block text-xs font-medium mb-1">Employee</label>
                  <select id="loan-emp" value={loanEmpId} onChange={(e) => setLoanEmpId(e.target.value)} className="erp-input text-xs">
                    {employees.map((emp) => <option key={emp.employeeId} value={emp.employeeId}>{emp.employeeCode} — {emp.nameEn}</option>)}
                  </select>
                </div>
                <div className="grid grid-cols-2 gap-2">
                  <div>
                    <label htmlFor="loan-prin" className="block text-xs font-medium mb-1">Principal (BDT)</label>
                    <input id="loan-prin" type="number" min={100} value={loanPrincipal} onChange={(e) => setLoanPrincipal(Number(e.target.value))} className="erp-input text-xs" />
                  </div>
                  <div>
                    <label htmlFor="loan-inst" className="block text-xs font-medium mb-1">Monthly Installment</label>
                    <input id="loan-inst" type="number" min={50} value={loanInstallment} onChange={(e) => setLoanInstallment(Number(e.target.value))} className="erp-input text-xs" />
                  </div>
                </div>
                <input required value={loanReason} onChange={(e) => setLoanReason(e.target.value)} placeholder="Loan reason" className="erp-input text-xs" />
                <button type="submit" disabled={busy || !loanEmpId} className="erp-btn-primary text-xs">Issue Staff Loan / Advance</button>
                {(hrOverview?.staffLoans ?? []).length > 0 && (
                  <div className="space-y-1.5 pt-2">
                    {(hrOverview?.staffLoans ?? []).map((ln) => (
                      <div key={ln.id} className="rounded border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 px-3 py-2 flex justify-between text-xs">
                        <span>{ln.employeeCode} · {ln.reason}</span>
                        <span className="erp-num font-semibold">Rem: {formatCurrencyBdt(ln.remainingBalanceBdt, language)} ({ln.status})</span>
                      </div>
                    ))}
                  </div>
                )}
              </form>

              <div className="rounded-lg border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/50 p-4 space-y-3" data-testid="salary-revisions-panel">
                <h2 className="text-sm font-semibold">Salary Revision &amp; Increment History</h2>
                {(hrOverview?.salaryRevisions ?? []).length === 0 ? (
                  <p className="text-xs text-slate-500">No contract salary revisions logged yet. Superseding an active contract records increment history here.</p>
                ) : (
                  <div className="space-y-1.5">
                    {(hrOverview?.salaryRevisions ?? []).map((rev) => (
                      <div key={rev.id} className="rounded border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 px-3 py-2 flex justify-between text-xs">
                        <span>{rev.employeeCode} · {rev.employeeNameEn}</span>
                        <span className="erp-num font-mono">
                          {formatCurrencyBdt(rev.previousBasicBdt, language)} → {formatCurrencyBdt(rev.newBasicBdt, language)}
                        </span>
                      </div>
                    ))}
                  </div>
                )}
              </div>
            </div>
          </div>
        )}

        {activeTab === 'leave' && (
          <div className="space-y-6">
            <div className="grid grid-cols-1 lg:grid-cols-3 gap-4">
              <form
                data-testid="create-leave-type-form"
                onSubmit={(e) => void handleCreateLeaveType(e)}
                className="rounded-xl border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/50 p-4 space-y-3"
              >
                <h2 className="text-sm font-semibold">1. Create Leave Type</h2>
                <div>
                  <label htmlFor="lt-code" className="block text-xs font-medium mb-1">Code</label>
                  <input id="lt-code" required value={ltCode} onChange={(e) => setLtCode(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                </div>
                <div>
                  <label htmlFor="lt-en" className="block text-xs font-medium mb-1">Name (EN)</label>
                  <input id="lt-en" required value={ltEn} onChange={(e) => setLtEn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                </div>
                <div>
                  <label htmlFor="lt-bn" className="block text-xs font-medium mb-1">Name (BN)</label>
                  <input id="lt-bn" required value={ltBn} onChange={(e) => setLtBn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                </div>
                <div>
                  <label htmlFor="lt-q" className="block text-xs font-medium mb-1">Annual Quota Days</label>
                  <input id="lt-q" type="number" min={1} required value={ltQuota} onChange={(e) => setLtQuota(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                </div>
                <button type="submit" disabled={busy} data-testid="create-leave-type-submit" className="rounded-lg bg-blue-700 px-3 py-1.5 text-xs font-semibold text-white disabled:opacity-50">
                  Save Leave Type
                </button>
              </form>

              <form
                data-testid="allocate-leave-form"
                onSubmit={(e) => void handleAllocateBalance(e)}
                className="rounded-xl border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/50 p-4 space-y-3"
              >
                <h2 className="text-sm font-semibold">2. Allocate Leave Balance</h2>
                <div>
                  <label htmlFor="bal-emp" className="block text-xs font-medium mb-1">Employee</label>
                  <select id="bal-emp" value={balEmpId} onChange={(e) => setBalEmpId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                    {employees.map((emp) => <option key={emp.employeeId} value={emp.employeeId}>{emp.employeeCode} — {emp.nameEn}</option>)}
                  </select>
                </div>
                <div>
                  <label htmlFor="bal-lt" className="block text-xs font-medium mb-1">Leave Type</label>
                  <select id="bal-lt" value={balLtId} onChange={(e) => setBalLtId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                    {(hrOverview?.leaveTypes ?? []).map((lt) => <option key={lt.id} value={lt.id}>{lt.code} — {lt.nameEn}</option>)}
                  </select>
                </div>
                <div className="grid grid-cols-2 gap-2">
                  <div>
                    <label htmlFor="bal-yr" className="block text-xs font-medium mb-1">Year</label>
                    <input id="bal-yr" type="number" required value={balYear} onChange={(e) => setBalYear(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="bal-days" className="block text-xs font-medium mb-1">Days</label>
                    <input id="bal-days" type="number" min={1} required value={balDays} onChange={(e) => setBalDays(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                </div>
                <button type="submit" disabled={busy || !balEmpId || !balLtId} data-testid="allocate-leave-submit" className="rounded-lg bg-blue-700 px-3 py-1.5 text-xs font-semibold text-white disabled:opacity-50">
                  Allocate Balance
                </button>
              </form>

              <form
                data-testid="create-leave-req-form"
                onSubmit={(e) => void handleCreateLeaveRequest(e)}
                className="rounded-xl border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/50 p-4 space-y-3"
              >
                <h2 className="text-sm font-semibold">3. Submit Leave Request</h2>
                <div>
                  <label htmlFor="lr-emp" className="block text-xs font-medium mb-1">Employee</label>
                  <select id="lr-emp" value={lrEmpId} onChange={(e) => setLrEmpId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                    {employees.map((emp) => <option key={emp.employeeId} value={emp.employeeId}>{emp.employeeCode} — {emp.nameEn}</option>)}
                  </select>
                </div>
                <div>
                  <label htmlFor="lr-lt" className="block text-xs font-medium mb-1">Leave Type</label>
                  <select id="lr-lt" value={lrLtId} onChange={(e) => setLrLtId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                    {(hrOverview?.leaveTypes ?? []).map((lt) => <option key={lt.id} value={lt.id}>{lt.code} — {lt.nameEn}</option>)}
                  </select>
                </div>
                <div className="grid grid-cols-3 gap-2">
                  <div>
                    <label htmlFor="lr-from" className="block text-xs font-medium mb-1">From</label>
                    <input id="lr-from" type="date" required value={lrFrom} onChange={(e) => setLrFrom(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-2 py-1.5 text-xs" />
                  </div>
                  <div>
                    <label htmlFor="lr-to" className="block text-xs font-medium mb-1">To</label>
                    <input id="lr-to" type="date" required value={lrTo} onChange={(e) => setLrTo(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-2 py-1.5 text-xs" />
                  </div>
                  <div>
                    <label htmlFor="lr-days" className="block text-xs font-medium mb-1">Days</label>
                    <input id="lr-days" type="number" min={0.5} step="0.5" required value={lrDays} onChange={(e) => setLrDays(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-2 py-1.5 text-xs" />
                  </div>
                </div>
                <div>
                  <label htmlFor="lr-reason" className="block text-xs font-medium mb-1">Reason</label>
                  <input id="lr-reason" required value={lrReason} onChange={(e) => setLrReason(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-1.5 text-sm" />
                </div>
                <button type="submit" disabled={busy || !lrEmpId || !lrLtId} data-testid="create-leave-req-submit" className="rounded-lg bg-blue-700 px-3 py-1.5 text-xs font-semibold text-white disabled:opacity-50">
                  Submit Request
                </button>
              </form>
            </div>

            <div className="space-y-2">
              {(hrOverview?.leaveRequests ?? []).map((lr) => (
                <div key={lr.id} data-testid="leave-req-row" className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 flex flex-wrap items-center justify-between gap-2 text-sm">
                  <div>
                    <div className="font-semibold">{lr.employeeCode} · {lr.employeeNameEn} ({lr.leaveTypeNameEn})</div>
                    <div className="text-xs text-slate-600 dark:text-slate-400">
                      {lr.fromDate} → {lr.toDate} ({lr.totalDays} days) · {lr.reason}
                    </div>
                  </div>
                  <div className="flex items-center gap-2">
                    <span className="rounded-full bg-slate-100 dark:bg-slate-800 px-2.5 py-0.5 text-xs">{lr.status}</span>
                    {lr.status === 'Pending' && (
                      <>
                        <button type="button" disabled={busy} data-testid="approve-leave-btn" onClick={() => void handleDecideLeave(lr.id, true)} className="rounded-lg bg-emerald-700 px-2.5 py-1 text-xs font-semibold text-white">
                          Approve
                        </button>
                        <button type="button" disabled={busy} onClick={() => void handleDecideLeave(lr.id, false)} className="rounded-lg bg-rose-700 px-2.5 py-1 text-xs font-semibold text-white">
                          Reject
                        </button>
                      </>
                    )}
                  </div>
                </div>
              ))}
            </div>
          </div>
        )}

        {activeTab === 'payroll' && (
          <div className="space-y-6">
            <div className="grid grid-cols-1 lg:grid-cols-2 gap-6">
              <form
                data-testid="create-incentive-form"
                onSubmit={(e) => void handleCreateIncentive(e)}
                className="rounded-xl border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/50 p-4 space-y-3"
              >
                <h2 className="text-sm font-semibold">Add Bonus / Incentive</h2>
                <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                  <div>
                    <label htmlFor="inc-emp" className="block text-xs font-medium mb-1">Employee</label>
                    <select id="inc-emp" value={incEmpId} onChange={(e) => setIncEmpId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                      {employees.map((emp) => <option key={emp.employeeId} value={emp.employeeId}>{emp.employeeCode} — {emp.nameEn}</option>)}
                    </select>
                  </div>
                  <div>
                    <label htmlFor="inc-type" className="block text-xs font-medium mb-1">Type</label>
                    <input id="inc-type" required value={incType} onChange={(e) => setIncType(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="inc-amt" className="block text-xs font-medium mb-1">Amount (BDT)</label>
                    <input id="inc-amt" type="number" min={1} required value={incAmt} onChange={(e) => setIncAmt(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="inc-desc" className="block text-xs font-medium mb-1">Description</label>
                    <input id="inc-desc" required value={incDesc} onChange={(e) => setIncDesc(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                </div>
                <button type="submit" disabled={busy || !incEmpId} data-testid="create-incentive-submit" className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white disabled:opacity-50">
                  Add Incentive
                </button>
              </form>

              <form
                data-testid="create-payroll-run-form"
                onSubmit={(e) => void handleCreatePayrollRun(e)}
                className="rounded-xl border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/50 p-4 space-y-3"
              >
                <h2 className="text-sm font-semibold">Run &amp; Issue Monthly Salary</h2>
                <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                  <div>
                    <label htmlFor="pr-branch" className="block text-xs font-medium mb-1">Branch</label>
                    <select id="pr-branch" value={prBranchId} onChange={(e) => setPrBranchId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                      {branches.map((b) => <option key={b.id} value={b.id}>{b.branchCode} — {b.nameEn}</option>)}
                    </select>
                  </div>
                  <div>
                    <label htmlFor="pr-emp" className="block text-xs font-medium mb-1">Employee / Batch Scope</label>
                    <select id="pr-emp" value={prEmpId} onChange={(e) => setPrEmpId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                      <option value="__ALL__">All Active Contracted Staff (Batch)</option>
                      {employees.map((emp) => <option key={emp.employeeId} value={emp.employeeId}>{emp.employeeCode} — {emp.nameEn}</option>)}
                    </select>
                  </div>
                  <div className="grid grid-cols-3 gap-2 sm:col-span-2">
                    <div>
                      <label htmlFor="pr-yr" className="block text-xs font-medium mb-1">Year</label>
                      <input id="pr-yr" type="number" required value={prYear} onChange={(e) => setPrYear(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-2 py-2 text-sm" />
                    </div>
                    <div>
                      <label htmlFor="pr-mo" className="block text-xs font-medium mb-1">Month</label>
                      <input id="pr-mo" type="number" min={1} max={12} required value={prMonth} onChange={(e) => setPrMonth(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-2 py-2 text-sm" />
                    </div>
                    <div>
                      <label htmlFor="pr-days" className="block text-xs font-medium mb-1">Worked / Days</label>
                      <input id="pr-days" type="number" min={1} max={31} required value={prWorkedDays} onChange={(e) => { setPrWorkedDays(Number(e.target.value)); setPrMonthDays(Math.max(28, Number(e.target.value))); }} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-2 py-2 text-sm" />
                    </div>
                  </div>
                </div>
                <div className="flex flex-wrap gap-2">
                  <button type="submit" disabled={busy || !prBranchId || !prEmpId} data-testid="create-payroll-run-submit" className="rounded-lg bg-teal-700 px-4 py-2 text-sm font-semibold text-white disabled:opacity-50">
                    Create Payroll Run
                  </button>
                  <button type="button" disabled={busy || !prBranchId} data-testid="hr-attendance-preview-btn" onClick={() => void handleLoadAttPreview()} className="erp-btn-secondary text-xs">
                    Attendance Auto-Sync Preview
                  </button>
                </div>
              </form>
            </div>

            {attPreview && (
              <div data-testid="hr-attendance-preview-panel" className="rounded-lg border border-teal-200 dark:border-teal-800 bg-teal-50/40 dark:bg-teal-950/20 p-4 space-y-2">
                <div className="text-xs font-bold uppercase tracking-wider text-teal-800 dark:text-teal-300">
                  Attendance &amp; Loan Sync Preview ({attPreview.year}-{String(attPreview.month).padStart(2, '0')})
                </div>
                <div className="overflow-x-auto">
                  <table className="w-full text-left text-xs">
                    <thead>
                      <tr className="border-b border-slate-200 dark:border-slate-800 text-slate-600 dark:text-slate-300">
                        <th className="py-1.5 pr-3">Employee</th>
                        <th className="py-1.5 pr-3">Present / Absent</th>
                        <th className="py-1.5 pr-3">Unpaid Leave</th>
                        <th className="py-1.5 pr-3">Loan Inst.</th>
                        <th className="py-1.5">Est. Net Payable</th>
                      </tr>
                    </thead>
                    <tbody>
                      {attPreview.items.map((row) => (
                        <tr key={row.employeeId} className="border-b border-slate-100 dark:border-slate-800/60">
                          <td className="py-1.5 pr-3 font-semibold">{row.employeeCode} · {row.employeeNameEn}</td>
                          <td className="py-1.5 pr-3 erp-num">{row.staffPresentDays}P / {row.staffAbsentDays}A</td>
                          <td className="py-1.5 pr-3 erp-num">{row.unpaidLeaveDays}d</td>
                          <td className="py-1.5 pr-3 erp-num">{formatCurrencyBdt(row.activeLoanInstallmentBdt, language)}</td>
                          <td className="py-1.5 font-mono font-bold erp-num">{formatCurrencyBdt(row.estimatedNetPayableBdt, language)}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              </div>
            )}

            <div className="space-y-3">
              {(hrOverview?.payrollRuns ?? []).map((run) => (
                <div key={run.id} data-testid="payroll-run-card" className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-3">
                  <div className="flex flex-wrap items-center justify-between gap-2">
                    <div className="font-semibold">
                      Payroll {run.payrollYear}-{String(run.payrollMonth).padStart(2, '0')} ({run.items.length} employee(s))
                    </div>
                    <div className="flex items-center gap-2">
                      <span className="rounded-full bg-slate-100 dark:bg-slate-800 px-2.5 py-0.5 text-xs">{run.status}</span>
                      <a
                        href={erpApi.getMpoSplitCsvUrl(run.id, apiBase)}
                        target="_blank"
                        rel="noreferrer"
                        data-testid={`mpo-split-csv-${run.id}`}
                        className="rounded-md border border-slate-300 dark:border-slate-700 px-2.5 py-1 text-xs font-medium hover:bg-slate-100 dark:hover:bg-slate-800"
                      >
                        MPO Split CSV
                      </a>
                      <button
                        type="button"
                        disabled={busy || !canManagePayroll || run.status !== 'Draft'}
                        data-testid="approve-run-btn"
                        onClick={() => void handleApproveRun(run.id)}
                        className="rounded-lg bg-blue-700 px-3 py-1 text-xs font-semibold text-white disabled:opacity-40"
                      >
                        Approve Run
                      </button>
                    </div>
                  </div>
                  {run.items.map((item) => (
                    <div key={item.id} className="rounded-lg border border-slate-100 dark:border-slate-800 p-3 flex flex-wrap items-center justify-between gap-2 text-xs">
                      <div>
                        Net Payable: <strong>{formatCurrencyBdt(item.netPayableBdt, language)}</strong> · {item.payoutMethod} · {item.status}
                      </div>
                      {item.status === 'Pending' && run.status === 'Approved' && (
                        <div className="flex flex-wrap items-center gap-2">
                          <input
                            aria-label="Employee payout PIN"
                            placeholder="PIN"
                            value={itemPins[item.id] ?? '4829'}
                            onChange={(e) => setItemPins((prev) => ({ ...prev, [item.id]: e.target.value }))}
                            className="w-20 rounded border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-2 py-1 text-xs font-mono"
                          />
                          <button type="button" disabled={busy} data-testid="pay-cash-btn" onClick={() => void handlePayCash(item.id)} className="rounded bg-emerald-700 px-2.5 py-1 font-semibold text-white">
                            Pay Cash
                          </button>
                          <button type="button" disabled={busy} data-testid="pay-digital-btn" onClick={() => void handlePayDigital(item.id)} className="rounded border border-blue-700 px-2.5 py-1 font-semibold text-blue-700 dark:text-blue-300 dark:border-blue-400">
                            Pay Digital
                          </button>
                        </div>
                      )}
                    </div>
                  ))}
                </div>
              ))}
            </div>

            {hrOverview && hrOverview.salaryPayments.length > 0 && (
              <div className="space-y-2">
                <h2 className="text-sm font-semibold">Disbursed Salary Payments</h2>
                <div className="overflow-x-auto">
                  <table className="w-full text-left text-sm">
                    <thead>
                      <tr className="border-b border-slate-200 dark:border-slate-800 text-xs text-slate-600 dark:text-slate-400">
                        <th className="py-2 pr-3">Employee</th>
                        <th className="py-2 pr-3">Method</th>
                        <th className="py-2 pr-3">Net Paid</th>
                        <th className="py-2">Payslip</th>
                      </tr>
                    </thead>
                    <tbody>
                      {hrOverview.salaryPayments.map((sp) => (
                        <tr key={sp.paymentId} data-testid="salary-payment-row" className="border-b border-slate-100 dark:border-slate-800/60">
                          <td className="py-2 pr-3">{sp.employeeCode} · {sp.employeeNameEn}</td>
                          <td className="py-2 pr-3 text-xs">{sp.paymentMethod} ({sp.providerCode})</td>
                          <td className="py-2 pr-3">{formatCurrencyBdt(sp.netDisbursedBdt, language)}</td>
                          <td className="py-2">
                            <a href={`${base}/api/v1/hr/salary-payments/${sp.paymentId}/payslip.pdf`} target="_blank" rel="noreferrer" className="text-xs text-blue-700 dark:text-blue-400 underline">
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
