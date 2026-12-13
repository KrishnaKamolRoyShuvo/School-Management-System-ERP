import { useCallback, useEffect, useMemo, useState } from 'react';
import { CreditCard, RefreshCw } from 'lucide-react';
import {
  type AcademicOverviewDto,
  type AccountingOverviewDto,
  type ApiClientError,
  type FeeAgingReportDto,
  type FeeCheckoutResultDto,
  type FeesOverviewDto,
  erpApi,
  formatCurrencyBdt,
  normalizeApiBaseUrl,
} from '@sms/shared';
import { ErrorBanner } from '../../components/ErrorBanner';
import { toApiError, useApp } from '../../context/AppContext';

export function FeesPage() {
  const { apiBase, language, activeBranchId, controlPlane } = useApp();
  const [activeTab, setActiveTab] = useState<'checkout' | 'forms' | 'dp' | 'aging'>('checkout');
  const [feesOverview, setFeesOverview] = useState<FeesOverviewDto | null>(null);
  const [agingReport, setAgingReport] = useState<FeeAgingReportDto | null>(null);
  const [acadOverview, setAcadOverview] = useState<AcademicOverviewDto | null>(null);
  const [accOverview, setAccOverview] = useState<AccountingOverviewDto | null>(null);
  const [error, setError] = useState<ApiClientError | null>(null);
  const [successMsg, setSuccessMsg] = useState<string | null>(null);
  const [receiptResult, setReceiptResult] = useState<FeeCheckoutResultDto | null>(null);
  const [busy, setBusy] = useState(false);

  const branches = useMemo(() => controlPlane?.branches ?? [], [controlPlane]);
  const wings = useMemo(() => controlPlane?.wings ?? [], [controlPlane]);
  const enrollments = useMemo(() => acadOverview?.enrollments ?? [], [acadOverview]);
  const sections = useMemo(() => acadOverview?.sections ?? [], [acadOverview]);

  // Generate schedule state
  const [genEnrollmentId, setGenEnrollmentId] = useState('');
  const [cohortCode, setCohortCode] = useState('COH-2027');
  const [sessionYear, setSessionYear] = useState(2027);
  const [admissionFee, setAdmissionFee] = useState(5000);
  const [monthlyTuition, setMonthlyTuition] = useState(2000);

  // Checkout state
  const [chkEnrollmentId, setChkEnrollmentId] = useState('');
  const [selectedScheduleIds, setSelectedScheduleIds] = useState<string[]>([]);
  const [paymentChannel, setPaymentChannel] = useState('CounterCash');
  const [advanceTopUp, setAdvanceTopUp] = useState(0);

  // Fee Form Template state
  const [formBranchId, setFormBranchId] = useState('');
  const [formWingId, setFormWingId] = useState('');
  const [formCoaId, setFormCoaId] = useState('');
  const [formCode, setFormCode] = useState('BOARD-2027');
  const [formTitleEn, setFormTitleEn] = useState('Board Exam Registration');
  const [formTitleBn, setFormTitleBn] = useState('বোর্ড পরীক্ষা নিবন্ধন');
  const [formFeeType, setFormFeeType] = useState('BOARD_EXAM');
  const [formMinAmt, setFormMinAmt] = useState(1200);
  const [formMaxAmt, setFormMaxAmt] = useState(2500);

  // Double-payment state
  const [dpPaymentId, setDpPaymentId] = useState('');
  const [dpOverpayAmt, setDpOverpayAmt] = useState(500);
  const [cashbackCodes, setCashbackCodes] = useState<Record<string, string>>({});

  // Discounts, Late Fines & Reminders state
  const [adjScheduleId, setAdjScheduleId] = useState('');
  const [adjType, setAdjType] = useState<'Discount' | 'LateFine'>('Discount');
  const [adjAmount, setAdjAmount] = useState(500);
  const [adjReason, setAdjReason] = useState('Sibling Discount');

  const load = useCallback(async () => {
    setError(null);
    try {
      const [fe, ac, acc, ag] = await Promise.all([
        erpApi.getFeesOverview(activeBranchId ?? undefined, apiBase),
        erpApi.getAcademicOverview(activeBranchId ?? undefined, apiBase),
        erpApi.getAccountingOverview(activeBranchId ?? undefined, apiBase),
        erpApi.getFeeAging(activeBranchId ?? undefined, apiBase).catch(() => null),
      ]);
      setFeesOverview(fe);
      setAcadOverview(ac);
      setAccOverview(acc);
      setAgingReport(ag);
      if (ag?.defaulters.length) {
        setAdjScheduleId((prev) => prev || ag.defaulters[0].scheduleId);
      }
    } catch (err) {
      setError(toApiError(err));
    }
  }, [activeBranchId, apiBase]);

  useEffect(() => {
    void load();
  }, [load]);

  useEffect(() => {
    const b = activeBranchId ?? branches[0]?.id ?? '';
    if (!formBranchId && b) setFormBranchId(b);
    if (!formWingId && wings[0]?.id) setFormWingId(wings[0].id);
  }, [activeBranchId, branches, wings, formBranchId, formWingId]);

  useEffect(() => {
    if (!genEnrollmentId && enrollments[0]?.enrollmentId) setGenEnrollmentId(enrollments[0].enrollmentId);
    if (!chkEnrollmentId && enrollments[0]?.enrollmentId) setChkEnrollmentId(enrollments[0].enrollmentId);
  }, [enrollments, genEnrollmentId, chkEnrollmentId]);

  useEffect(() => {
    if (!formCoaId && accOverview?.accounts.length) {
      const inc = accOverview.accounts.find((a) => a.accountType === 'Income') ?? accOverview.accounts[0];
      setFormCoaId(inc.accountId);
    }
  }, [accOverview, formCoaId]);

  useEffect(() => {
    if (!dpPaymentId && feesOverview?.payments[0]?.paymentId) {
      setDpPaymentId(feesOverview.payments[0].paymentId);
    }
  }, [feesOverview, dpPaymentId]);

  const unpaidSchedulesForEnrollment = useMemo(
    () =>
      (feesOverview?.schedules ?? []).filter(
        (s) => s.enrollmentId === chkEnrollmentId && s.status !== 'PAID' && s.status !== 'WAIVED',
      ),
    [feesOverview, chkEnrollmentId],
  );

  const resolveEnrollmentBranchId = (enrollmentId: string): string | undefined => {
    const enr = enrollments.find((e) => e.enrollmentId === enrollmentId);
    if (!enr) return activeBranchId ?? branches[0]?.id;
    const sec = sections.find((s) => s.id === enr.sectionId);
    return sec?.branchId ?? activeBranchId ?? branches[0]?.id;
  };

  const handleGenerateSchedule = async (e: React.FormEvent) => {
    e.preventDefault();
    const branchId = resolveEnrollmentBranchId(genEnrollmentId);
    if (!genEnrollmentId || !branchId) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      const created = await erpApi.generateStudentFeeSchedule(
        {
          branchId,
          enrollmentId: genEnrollmentId,
          cohortCode,
          sessionYear: Number(sessionYear),
          sessionStartMonth: 1,
          sessionEndMonth: 12,
          admissionMonth: 1,
          midYearBillingMode: 'FullSession',
          admissionFeeBdt: Number(admissionFee),
          monthlyTuitionBdt: Number(monthlyTuition),
        },
        apiBase,
      );
      setChkEnrollmentId(genEnrollmentId);
      setSuccessMsg(`Generated ${created.length} fee schedule items.`);
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleCheckout = async (e: React.FormEvent) => {
    e.preventDefault();
    const enr = enrollments.find((item) => item.enrollmentId === chkEnrollmentId);
    const branchId = resolveEnrollmentBranchId(chkEnrollmentId);
    if (!enr || !branchId) return;
    if (selectedScheduleIds.length === 0 && Number(advanceTopUp) <= 0) return;

    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      const res = await erpApi.checkoutFees(
        {
          branchId,
          studentId: enr.studentId,
          enrollmentId: enr.enrollmentId,
          idempotencyKey: `ui-fee-${Date.now()}-${Math.random().toString(36).slice(2, 7)}`,
          paymentChannel,
          scheduleIds: selectedScheduleIds,
          advanceTopUpBdt: Number(advanceTopUp),
          isSimulated: paymentChannel === 'OnlineSimulated',
        },
        apiBase,
      );
      setReceiptResult(res);
      setSelectedScheduleIds([]);
      setSuccessMsg(`Collected ${formatCurrencyBdt(res.totalPaidBdt, language)} · Receipt ${res.receiptNumber}.`);
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleCreateFeeForm = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!formBranchId || !formWingId || !formCoaId) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      const created = await erpApi.createFeeFormTemplate(
        {
          branchId: formBranchId,
          wingId: formWingId,
          code: formCode,
          titleEn: formTitleEn,
          titleBn: formTitleBn,
          feeType: formFeeType,
          coaAccountId: formCoaId,
          minAmountBdt: Number(formMinAmt),
          maxAmountBdt: Number(formMaxAmt),
          validFrom: '2027-01-01',
          validTo: '2027-12-31',
          fields: [
            {
              key: 'remarks',
              labelEn: 'Applicant Remarks',
              labelBn: 'মন্তব্য',
              fieldType: 'Text',
              required: false,
            },
          ],
        },
        apiBase,
      );
      setSuccessMsg(`Published fee form ${created.code}.`);
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleAdjustSchedule = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!adjScheduleId || Number(adjAmount) <= 0) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      const res = await erpApi.adjustFeeSchedule(
        adjScheduleId,
        { adjustmentType: adjType, amountBdt: Number(adjAmount), reason: adjReason },
        apiBase,
      );
      setSuccessMsg(`Updated fee schedule (${res.status}) · Net ${formatCurrencyBdt(res.netAmountBdt, language)}.`);
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleSendReminders = async () => {
    const targetBranch = activeBranchId ?? agingReport?.defaulters[0]?.branchId ?? branches[0]?.id;
    if (!targetBranch) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      const res = await erpApi.sendFeeReminders({ branchId: targetBranch }, apiBase);
      setSuccessMsg(`Sent fee reminder notice for ${res.remindedCount} overdue invoice(s).`);
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleCreateDoublePayment = async (e: React.FormEvent) => {
    e.preventDefault();
    const pay = feesOverview?.payments.find((p) => p.paymentId === dpPaymentId);
    if (!pay) return;
    const enr = enrollments.find((item) => item.studentId === pay.studentId);
    if (!enr) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      await erpApi.createDoublePaymentCase(
        {
          branchId: pay.branchId,
          studentId: pay.studentId,
          enrollmentId: enr.enrollmentId,
          originalReceiptNumber: pay.receiptNumber,
          overpaymentAmountBdt: Number(dpOverpayAmt),
        },
        apiBase,
      );
      setSuccessMsg(`Created double-payment resolution case for receipt ${pay.receiptNumber}.`);
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleResolveDp = async (caseId: string, resolutionMode: string) => {
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      const res = await erpApi.resolveDoublePayment(caseId, { resolutionMode, isBranchOffline: false }, apiBase);
      setSuccessMsg(
        res.oneTimeFourDigitCode
          ? `Cashback code issued: ${res.oneTimeFourDigitCode}`
          : res.noticeMessage ?? `Resolved via ${res.resolutionMode}.`,
      );
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleVerifyCashback = async (caseId: string) => {
    const code = cashbackCodes[caseId]?.trim();
    if (!code) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      const res = await erpApi.verifyOfflineCashback(caseId, code, apiBase);
      setSuccessMsg(res.noticeMessage ?? `Case status: ${res.status}`);
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const base = normalizeApiBaseUrl(apiBase);

  return (
    <div data-testid="fees-panel" className="space-y-6">
      <section className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div className="flex items-center gap-2">
            <CreditCard className="h-5 w-5 text-blue-700 dark:text-blue-400" aria-hidden="true" />
            <div>
              <h1 className="text-lg font-semibold">
                {language === 'bn' ? 'ফি, বিলিং ও রসিদ ব্যবস্থাপনা' : 'Fees, Billing & Receipts'}
              </h1>
              <p className="text-xs text-slate-600 dark:text-slate-400">
                Idempotent fee checkout, Bangla/English PDF receipts, dynamic fee forms, and 3-way double-payment resolution.
              </p>
            </div>
          </div>
          <div className="flex flex-wrap items-center gap-2">
            <button
              type="button"
              data-testid="tab-fees-checkout"
              onClick={() => setActiveTab('checkout')}
              className={`rounded-lg px-3 py-1.5 text-sm font-medium ${
                activeTab === 'checkout'
                  ? 'bg-blue-700 text-white'
                  : 'border border-slate-300 dark:border-slate-700 hover:bg-slate-100 dark:hover:bg-slate-800'
              }`}
            >
              Schedules &amp; Checkout ({feesOverview?.payments.length ?? 0})
            </button>
            <button
              type="button"
              data-testid="tab-fees-forms"
              onClick={() => setActiveTab('forms')}
              className={`rounded-lg px-3 py-1.5 text-sm font-medium ${
                activeTab === 'forms'
                  ? 'bg-blue-700 text-white'
                  : 'border border-slate-300 dark:border-slate-700 hover:bg-slate-100 dark:hover:bg-slate-800'
              }`}
            >
              Fee Forms ({feesOverview?.formTemplates.length ?? 0})
            </button>
            <button
              type="button"
              data-testid="tab-fees-dp"
              onClick={() => setActiveTab('dp')}
              className={`rounded-md px-3 py-1.5 text-sm font-medium ${
                activeTab === 'dp'
                  ? 'bg-teal-700 text-white'
                  : 'border border-slate-300 dark:border-slate-700 hover:bg-slate-100 dark:hover:bg-slate-800'
              }`}
            >
              Double-Payment ({feesOverview?.doublePaymentCases.length ?? 0})
            </button>
            <button
              type="button"
              data-testid="tab-fees-aging"
              onClick={() => setActiveTab('aging')}
              className={`rounded-md px-3 py-1.5 text-sm font-medium ${
                activeTab === 'aging'
                  ? 'bg-teal-700 text-white'
                  : 'border border-slate-300 dark:border-slate-700 hover:bg-slate-100 dark:hover:bg-slate-800'
              }`}
            >
              Defaulters, Discounts &amp; Aging ({agingReport?.defaulters.length ?? 0})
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
            data-testid="fees-success"
            role="status"
            className="rounded-lg border border-emerald-300 dark:border-emerald-800 bg-emerald-50 dark:bg-emerald-950/40 p-3 text-sm text-emerald-900 dark:text-emerald-200"
          >
            {successMsg}
          </div>
        )}

        {receiptResult && (
          <div
            data-testid="fee-receipt-banner"
            className="rounded-lg border border-blue-300 dark:border-blue-800 bg-blue-50 dark:bg-blue-950/40 p-3 text-sm text-blue-900 dark:text-blue-200 flex flex-wrap items-center justify-between gap-2"
          >
            <span>
              Receipt <strong className="font-mono">{receiptResult.receiptNumber}</strong> · Paid{' '}
              <strong>{formatCurrencyBdt(receiptResult.totalPaidBdt, language)}</strong>
            </span>
            <a
              href={`${base}/api/v1/fees/payments/${receiptResult.paymentId}/receipt.pdf`}
              target="_blank"
              rel="noreferrer"
              className="rounded-md bg-blue-700 px-3 py-1 text-xs font-semibold text-white"
            >
              Download Receipt PDF
            </a>
          </div>
        )}

        {activeTab === 'checkout' && (
          <div className="space-y-6">
            <div className="grid grid-cols-1 lg:grid-cols-2 gap-6">
              <form
                data-testid="generate-schedule-form"
                onSubmit={(e) => void handleGenerateSchedule(e)}
                className="rounded-xl border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/50 p-4 space-y-3"
              >
                <h2 className="text-sm font-semibold">Generate Student Fee Schedule</h2>
                <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                  <div className="sm:col-span-2">
                    <label htmlFor="gen-enr" className="block text-xs font-medium mb-1">Student Enrollment</label>
                    <select id="gen-enr" value={genEnrollmentId} onChange={(e) => setGenEnrollmentId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                      {enrollments.map((enr) => (
                        <option key={enr.enrollmentId} value={enr.enrollmentId}>
                          {enr.studentCode} · {enr.studentNameEn} ({enr.sessionCode} {enr.classNameEn})
                        </option>
                      ))}
                    </select>
                  </div>
                  <div>
                    <label htmlFor="gen-cohort" className="block text-xs font-medium mb-1">Cohort Code</label>
                    <input id="gen-cohort" required value={cohortCode} onChange={(e) => setCohortCode(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="gen-year" className="block text-xs font-medium mb-1">Session Year</label>
                    <input id="gen-year" type="number" required value={sessionYear} onChange={(e) => setSessionYear(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="gen-adm" className="block text-xs font-medium mb-1">Admission Fee (BDT)</label>
                    <input id="gen-adm" type="number" min={0} required value={admissionFee} onChange={(e) => setAdmissionFee(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="gen-tui" className="block text-xs font-medium mb-1">Monthly Tuition (BDT)</label>
                    <input id="gen-tui" type="number" min={0} required value={monthlyTuition} onChange={(e) => setMonthlyTuition(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                </div>
                <button
                  type="submit"
                  disabled={busy || !genEnrollmentId}
                  data-testid="generate-schedule-submit"
                  className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white disabled:opacity-50"
                >
                  Generate Fee Schedule
                </button>
              </form>

              <form
                data-testid="fee-checkout-form"
                onSubmit={(e) => void handleCheckout(e)}
                className="rounded-xl border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/50 p-4 space-y-3"
              >
                <h2 className="text-sm font-semibold">Collect Fees (Idempotent Checkout)</h2>
                <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                  <div className="sm:col-span-2">
                    <label htmlFor="chk-enr" className="block text-xs font-medium mb-1">Student Enrollment</label>
                    <select
                      id="chk-enr"
                      value={chkEnrollmentId}
                      onChange={(e) => {
                        setChkEnrollmentId(e.target.value);
                        setSelectedScheduleIds([]);
                      }}
                      className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm"
                    >
                      {enrollments.map((enr) => (
                        <option key={enr.enrollmentId} value={enr.enrollmentId}>
                          {enr.studentCode} · {enr.studentNameEn}
                        </option>
                      ))}
                    </select>
                  </div>
                  <div>
                    <label htmlFor="chk-chan" className="block text-xs font-medium mb-1">Payment Channel</label>
                    <select id="chk-chan" value={paymentChannel} onChange={(e) => setPaymentChannel(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                      <option value="CounterCash">CounterCash</option>
                      <option value="OnlineSimulated">OnlineSimulated</option>
                    </select>
                  </div>
                  <div>
                    <label htmlFor="chk-adv" className="block text-xs font-medium mb-1">Advance Top-Up (BDT)</label>
                    <input id="chk-adv" type="number" min={0} value={advanceTopUp} onChange={(e) => setAdvanceTopUp(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                </div>

                <div className="space-y-1.5 max-h-40 overflow-y-auto">
                  {unpaidSchedulesForEnrollment.length === 0 ? (
                    <p className="text-xs text-slate-600 dark:text-slate-400">No unpaid fee items for this enrollment.</p>
                  ) : (
                    unpaidSchedulesForEnrollment.map((s) => (
                      <label key={s.scheduleId} className="flex items-center justify-between gap-2 rounded-lg border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 px-3 py-1.5 text-xs cursor-pointer">
                        <span className="inline-flex items-center gap-2">
                          <input
                            type="checkbox"
                            data-testid="schedule-checkbox"
                            checked={selectedScheduleIds.includes(s.scheduleId)}
                            onChange={() =>
                              setSelectedScheduleIds((prev) =>
                                prev.includes(s.scheduleId)
                                  ? prev.filter((id) => id !== s.scheduleId)
                                  : [...prev, s.scheduleId],
                              )
                            }
                          />
                          <span>{s.feeType} {s.billingYearMonth ?? ''}</span>
                        </span>
                        <span className="font-semibold">{formatCurrencyBdt(s.netAmountBdt, language)}</span>
                      </label>
                    ))
                  )}
                </div>

                <button
                  type="submit"
                  disabled={busy || !chkEnrollmentId || (selectedScheduleIds.length === 0 && Number(advanceTopUp) <= 0)}
                  data-testid="fee-checkout-submit"
                  className="rounded-lg bg-emerald-700 px-4 py-2 text-sm font-semibold text-white hover:bg-emerald-800 disabled:opacity-50"
                >
                  Collect Payment
                </button>
              </form>
            </div>

            <div className="space-y-2">
              <h2 className="text-sm font-semibold">Recent Fee Payments</h2>
              {!feesOverview || feesOverview.payments.length === 0 ? (
                <p className="text-sm text-slate-600 dark:text-slate-400">No fee payments collected yet.</p>
              ) : (
                <div className="overflow-x-auto">
                  <table className="w-full text-left text-sm">
                    <thead>
                      <tr className="border-b border-slate-200 dark:border-slate-800 text-xs text-slate-600 dark:text-slate-400">
                        <th className="py-2 pr-3">Receipt</th>
                        <th className="py-2 pr-3">Student</th>
                        <th className="py-2 pr-3">Channel</th>
                        <th className="py-2 pr-3">Paid</th>
                        <th className="py-2">PDF</th>
                      </tr>
                    </thead>
                    <tbody>
                      {feesOverview.payments.map((p) => (
                        <tr key={p.paymentId} data-testid="fee-payment-row" className="border-b border-slate-100 dark:border-slate-800/60">
                          <td className="py-2 pr-3 font-mono text-xs">{p.receiptNumber}</td>
                          <td className="py-2 pr-3">{p.studentCode} · {p.studentNameEn}</td>
                          <td className="py-2 pr-3 text-xs">{p.paymentChannel}</td>
                          <td className="py-2 pr-3">{formatCurrencyBdt(p.totalPaidBdt, language)}</td>
                          <td className="py-2">
                            <a href={`${base}/api/v1/fees/payments/${p.paymentId}/receipt.pdf`} target="_blank" rel="noreferrer" className="text-xs text-blue-700 dark:text-blue-400 underline">
                              Receipt PDF
                            </a>
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}
            </div>
          </div>
        )}

        {activeTab === 'forms' && (
          <div className="space-y-6">
            <form
              data-testid="create-fee-form"
              onSubmit={(e) => void handleCreateFeeForm(e)}
              className="rounded-xl border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/50 p-4 space-y-3"
            >
              <h2 className="text-sm font-semibold">Create &amp; Publish Dynamic Fee Form</h2>
              <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-3">
                <div>
                  <label htmlFor="ff-branch" className="block text-xs font-medium mb-1">Branch</label>
                  <select id="ff-branch" value={formBranchId} onChange={(e) => setFormBranchId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                    {branches.map((b) => <option key={b.id} value={b.id}>{b.branchCode} — {b.nameEn}</option>)}
                  </select>
                </div>
                <div>
                  <label htmlFor="ff-wing" className="block text-xs font-medium mb-1">Wing</label>
                  <select id="ff-wing" value={formWingId} onChange={(e) => setFormWingId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                    {wings.map((w) => <option key={w.id} value={w.id}>{w.code} — {w.nameEn}</option>)}
                  </select>
                </div>
                <div>
                  <label htmlFor="ff-coa" className="block text-xs font-medium mb-1">COA Account</label>
                  <select id="ff-coa" value={formCoaId} onChange={(e) => setFormCoaId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                    {(accOverview?.accounts ?? []).map((a) => <option key={a.accountId} value={a.accountId}>{a.code} — {a.nameEn}</option>)}
                  </select>
                </div>
                <div>
                  <label htmlFor="ff-code" className="block text-xs font-medium mb-1">Form Code</label>
                  <input id="ff-code" required value={formCode} onChange={(e) => setFormCode(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                </div>
                <div>
                  <label htmlFor="ff-en" className="block text-xs font-medium mb-1">Title (EN)</label>
                  <input id="ff-en" required value={formTitleEn} onChange={(e) => setFormTitleEn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                </div>
                <div>
                  <label htmlFor="ff-bn" className="block text-xs font-medium mb-1">Title (BN)</label>
                  <input id="ff-bn" required value={formTitleBn} onChange={(e) => setFormTitleBn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                </div>
                <div>
                  <label htmlFor="ff-type" className="block text-xs font-medium mb-1">Fee Type</label>
                  <select id="ff-type" value={formFeeType} onChange={(e) => setFormFeeType(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                    <option value="BOARD_EXAM">BOARD_EXAM</option>
                    <option value="ADMISSION">ADMISSION</option>
                    <option value="MONTHLY_TUITION">MONTHLY_TUITION</option>
                    <option value="TRANSPORT">TRANSPORT</option>
                    <option value="CUSTOM">CUSTOM</option>
                  </select>
                </div>
                <div>
                  <label htmlFor="ff-min" className="block text-xs font-medium mb-1">Min Amount</label>
                  <input id="ff-min" type="number" min={0} required value={formMinAmt} onChange={(e) => setFormMinAmt(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                </div>
                <div>
                  <label htmlFor="ff-max" className="block text-xs font-medium mb-1">Max Amount</label>
                  <input id="ff-max" type="number" min={0} required value={formMaxAmt} onChange={(e) => setFormMaxAmt(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                </div>
              </div>
              <button
                type="submit"
                disabled={busy || !formBranchId || !formWingId || !formCoaId}
                data-testid="create-fee-form-submit"
                className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white disabled:opacity-50"
              >
                Publish Fee Form
              </button>
            </form>

            <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
              {(feesOverview?.formTemplates ?? []).map((ft) => (
                <div key={ft.formId} data-testid="fee-form-card" className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 text-sm">
                  <div className="font-mono text-xs text-blue-700 dark:text-blue-300">{ft.code} · {ft.feeType}</div>
                  <div className="font-semibold">{language === 'bn' ? ft.titleBn : ft.titleEn}</div>
                  <div className="text-xs text-slate-600 dark:text-slate-400 mt-1">Status: {ft.status}</div>
                </div>
              ))}
            </div>
          </div>
        )}

        {activeTab === 'dp' && (
          <div className="space-y-6">
            <form
              data-testid="create-dp-form"
              onSubmit={(e) => void handleCreateDoublePayment(e)}
              className="rounded-xl border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/50 p-4 space-y-3"
            >
              <h2 className="text-sm font-semibold">Report Double Payment / Overpayment Case</h2>
              <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                <div>
                  <label htmlFor="dp-pay" className="block text-xs font-medium mb-1">Original Receipt</label>
                  <select id="dp-pay" value={dpPaymentId} onChange={(e) => setDpPaymentId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                    <option value="">-- Select Payment Receipt --</option>
                    {(feesOverview?.payments ?? []).map((p) => (
                      <option key={p.paymentId} value={p.paymentId}>
                        {p.receiptNumber} · {p.studentCode} ({formatCurrencyBdt(p.totalPaidBdt, language)})
                      </option>
                    ))}
                  </select>
                </div>
                <div>
                  <label htmlFor="dp-amt" className="block text-xs font-medium mb-1">Overpayment Amount (BDT)</label>
                  <input id="dp-amt" type="number" min={1} required value={dpOverpayAmt} onChange={(e) => setDpOverpayAmt(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                </div>
              </div>
              <button
                type="submit"
                disabled={busy || !dpPaymentId}
                data-testid="create-dp-submit"
                className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white disabled:opacity-50"
              >
                Create Case
              </button>
            </form>

            <div className="space-y-3">
              {(feesOverview?.doublePaymentCases ?? []).map((dp) => (
                <div key={dp.caseId} data-testid="dp-case-row" className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-2">
                  <div className="flex flex-wrap items-center justify-between gap-2 text-sm">
                    <span className="font-semibold">
                      Receipt {dp.originalReceiptNumber} · {formatCurrencyBdt(dp.overpaymentAmountBdt, language)}
                    </span>
                    <span className="rounded-full bg-slate-100 dark:bg-slate-800 px-2.5 py-0.5 text-xs">
                      {dp.resolutionMode} · {dp.status}
                    </span>
                  </div>
                  {dp.status === 'Open' && (
                    <div className="flex flex-wrap gap-2">
                      <button type="button" disabled={busy} onClick={() => void handleResolveDp(dp.caseId, 'NextMonthCredit')} className="rounded-lg border border-blue-700 px-2.5 py-1 text-xs font-semibold text-blue-700 dark:text-blue-300 dark:border-blue-400">
                        Next-Month Credit
                      </button>
                      <button type="button" disabled={busy} onClick={() => void handleResolveDp(dp.caseId, 'OnlineCashback')} className="rounded-lg border border-blue-700 px-2.5 py-1 text-xs font-semibold text-blue-700 dark:text-blue-300 dark:border-blue-400">
                        Online Cashback
                      </button>
                      <button type="button" disabled={busy} onClick={() => void handleResolveDp(dp.caseId, 'OfflineCounterCashback')} className="rounded-lg bg-blue-700 px-2.5 py-1 text-xs font-semibold text-white">
                        Offline Counter Cashback
                      </button>
                    </div>
                  )}
                  {dp.status === 'AwaitingCashierCode' && (
                    <div className="flex flex-wrap items-center gap-2">
                      <input
                        aria-label={`Cashback 4-digit code for ${dp.originalReceiptNumber}`}
                        placeholder="4-digit code"
                        value={cashbackCodes[dp.caseId] ?? ''}
                        onChange={(e) => setCashbackCodes((prev) => ({ ...prev, [dp.caseId]: e.target.value }))}
                        className="w-32 rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-2.5 py-1 text-xs"
                      />
                      <button type="button" disabled={busy} onClick={() => void handleVerifyCashback(dp.caseId)} className="rounded-lg bg-emerald-700 px-3 py-1 text-xs font-semibold text-white">
                        Verify Code
                      </button>
                    </div>
                  )}
                </div>
              ))}
            </div>
          </div>
        )}

        {activeTab === 'aging' && (
          <div className="space-y-5" data-testid="fees-aging-panel">
            <div className="grid grid-cols-2 lg:grid-cols-4 gap-3">
              {(agingReport?.buckets ?? []).map((b) => (
                <div key={b.bucketLabel} className="rounded-lg border border-slate-200 dark:border-slate-800 bg-slate-50/70 dark:bg-slate-950/60 p-3.5">
                  <div className="text-xs text-slate-600 dark:text-slate-300">{b.bucketLabel}</div>
                  <div className="text-base font-bold erp-num mt-1">{formatCurrencyBdt(b.totalDueBdt, language)}</div>
                  <div className="text-[11px] text-slate-600 dark:text-slate-400 erp-num">{b.count} invoice(s)</div>
                </div>
              ))}
            </div>

            <div className="flex flex-wrap items-center justify-between gap-3">
              <form onSubmit={(e) => void handleAdjustSchedule(e)} data-testid="adjust-fee-schedule-form" className="flex flex-wrap items-end gap-2.5 flex-1">
                <div>
                  <label htmlFor="adj-sched" className="block text-xs font-medium mb-1">Invoice</label>
                  <select id="adj-sched" value={adjScheduleId} onChange={(e) => setAdjScheduleId(e.target.value)} className="erp-input text-xs">
                    {(agingReport?.defaulters ?? []).map((d) => (
                      <option key={d.scheduleId} value={d.scheduleId}>
                        {d.studentCode} · {d.feeType} ({formatCurrencyBdt(d.dueAmountBdt, language)})
                      </option>
                    ))}
                  </select>
                </div>
                <div>
                  <label htmlFor="adj-type" className="block text-xs font-medium mb-1">Type</label>
                  <select id="adj-type" value={adjType} onChange={(e) => setAdjType(e.target.value as 'Discount' | 'LateFine')} className="erp-input text-xs">
                    <option value="Discount">Sibling / Scholarship Discount</option>
                    <option value="LateFine">Late-Fee Fine</option>
                  </select>
                </div>
                <div>
                  <label htmlFor="adj-amt" className="block text-xs font-medium mb-1">Amount (BDT)</label>
                  <input id="adj-amt" type="number" min={1} value={adjAmount} onChange={(e) => setAdjAmount(Number(e.target.value))} className="erp-input text-xs w-28" />
                </div>
                <div>
                  <label htmlFor="adj-reason" className="block text-xs font-medium mb-1">Reason</label>
                  <input id="adj-reason" required value={adjReason} onChange={(e) => setAdjReason(e.target.value)} className="erp-input text-xs" />
                </div>
                <button type="submit" disabled={busy || !adjScheduleId} className="erp-btn-primary text-xs">
                  Apply Adjustment
                </button>
              </form>

              <button
                type="button"
                disabled={busy || (agingReport?.defaulters.length ?? 0) === 0}
                data-testid="send-fee-reminders-btn"
                onClick={() => void handleSendReminders()}
                className="erp-btn-secondary text-xs"
              >
                Send 1-Click Fee Reminder
              </button>
            </div>

            <div className="overflow-x-auto">
              <table className="w-full text-left text-xs sm:text-sm border-collapse">
                <thead>
                  <tr className="border-b border-slate-200 dark:border-slate-800 text-slate-600 dark:text-slate-300">
                    <th className="py-2 pr-3">Student</th>
                    <th className="py-2 pr-3">Fee Type</th>
                    <th className="py-2 pr-3">Due Date</th>
                    <th className="py-2 pr-3">Aging</th>
                    <th className="py-2 pr-3">Due (BDT)</th>
                    <th className="py-2">Reminded</th>
                  </tr>
                </thead>
                <tbody>
                  {(agingReport?.defaulters ?? []).map((d) => (
                    <tr key={d.scheduleId} className="border-b border-slate-100 dark:border-slate-800/60">
                      <td className="py-2 pr-3 font-semibold">{d.studentCode} · {d.studentNameEn}</td>
                      <td className="py-2 pr-3">{d.feeType}</td>
                      <td className="py-2 pr-3 font-mono">{d.effectiveDueDate}</td>
                      <td className="py-2 pr-3"><span className="erp-badge bg-amber-50 dark:bg-amber-950/50 text-amber-800 dark:text-amber-200">{d.bucketLabel}</span></td>
                      <td className="py-2 pr-3 font-mono font-bold erp-num">{formatCurrencyBdt(d.dueAmountBdt, language)}</td>
                      <td className="py-2 text-xs text-slate-600 dark:text-slate-400">{d.reminderSentAt ? 'Sent' : '—'}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </div>
        )}
      </section>
    </div>
  );
}
