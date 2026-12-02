import { type FormEvent, useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { RefreshCw } from 'lucide-react';
import {
  type AccountDto,
  type ApiClientError,
  type EnrollmentSummaryDto,
  erpApi,
  formatCurrencyBdt,
  type TransportInvoiceBatchResultDto,
  type TransportOverviewDto,
} from '@sms/shared';
import { useApp, toApiError } from '../../context/AppContext';
import { ErrorBanner } from '../../components/ErrorBanner';

type TransportTab = 'fleet' | 'riders' | 'expenses';

function normalizeTimeOnly(value: string): string {
  const trimmed = value.trim();
  return /^\d{2}:\d{2}$/.test(trimmed) ? `${trimmed}:00` : trimmed;
}

export function TransportPage() {
  const { apiBase, language, activeBranchId, controlPlane } = useApp();
  const branchId = activeBranchId ?? controlPlane?.branches?.[0]?.id ?? '';

  const [tab, setTab] = useState<TransportTab>('fleet');
  const [overview, setOverview] = useState<TransportOverviewDto | null>(null);
  const [enrollments, setEnrollments] = useState<EnrollmentSummaryDto[]>([]);
  const [accounts, setAccounts] = useState<AccountDto[]>([]);
  const [error, setError] = useState<ApiClientError | null>(null);
  const [successMsg, setSuccessMsg] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  // Vehicle form
  const [vehReg, setVehReg] = useState('DHK-METRO-BA-11-2027');
  const [vehType, setVehType] = useState('Bus');
  const [vehCap, setVehCap] = useState(30);
  const [vehFit, setVehFit] = useState('2028-12-31');

  // Driver form
  const [drvEn, setDrvEn] = useState('Abdul Halim');
  const [drvBn, setDrvBn] = useState('আবদুল হালিম');
  const [drvPhone, setDrvPhone] = useState('+8801711009988');
  const [drvLic, setDrvLic] = useState('DL-DHK-2027-01');
  const [drvExp, setDrvExp] = useState('2029-12-31');

  // Route + Stop 1 form
  const [rtCode, setRtCode] = useState('RT-UTTARA-01');
  const [rtEn, setRtEn] = useState('Uttara Sector 7 Express');
  const [rtBn, setRtBn] = useState('উত্তরা সেক্টর ৭ এক্সপ্রেস');
  const [rtVehId, setRtVehId] = useState('');
  const [rtDrvId, setRtDrvId] = useState('');
  const [rtFee, setRtFee] = useState(2200);
  const [stop1En, setStop1En] = useState('Sector 7 Mor');
  const [stop1Bn, setStop1Bn] = useState('সেক্টর ৭ মোড়');
  const [stop1Pick, setStop1Pick] = useState('07:30');
  const [stop1Drop, setStop1Drop] = useState('14:30');
  const [stop1Fee, setStop1Fee] = useState(2200);

  // Rider assignment & monthly invoicing
  const [asgEnrId, setAsgEnrId] = useState('');
  const [asgRouteId, setAsgRouteId] = useState('');
  const [asgStopId, setAsgStopId] = useState('');
  const [asgFrom, setAsgFrom] = useState('2027-02-01');
  const [invYm, setInvYm] = useState('2027-02');
  const [invResult, setInvResult] = useState<TransportInvoiceBatchResultDto | null>(null);

  // Vehicle expense form
  const [texpVehId, setTexpVehId] = useState('');
  const [texpCat, setTexpCat] = useState('Fuel');
  const [texpExpAccId, setTexpExpAccId] = useState('');
  const [texpPayAccId, setTexpPayAccId] = useState('');
  const [texpAmt, setTexpAmt] = useState(2500);
  const [texpOdo, setTexpOdo] = useState(12500);
  const [texpDate, setTexpDate] = useState('2027-02-15');
  const [texpNotes, setTexpNotes] = useState('Diesel refill Uttara pump');

  const loadSeqRef = useRef(0);

  const load = useCallback(async () => {
    const seq = ++loadSeqRef.current;
    setError(null);
    try {
      const [tr, acad, acc] = await Promise.all([
        erpApi.getTransportOverview(branchId || undefined, apiBase),
        erpApi.getAcademicOverview(branchId || undefined, apiBase),
        erpApi.getAccountingOverview(branchId || undefined, apiBase),
      ]);
      if (seq !== loadSeqRef.current) return;
      setOverview(tr);
      setEnrollments(acad.enrollments);
      setAccounts(acc.accounts);

      setRtVehId((prev) => (tr.vehicles.some((v) => v.id === prev) ? prev : (tr.vehicles[0]?.id ?? '')));
      setTexpVehId((prev) => (tr.vehicles.some((v) => v.id === prev) ? prev : (tr.vehicles[0]?.id ?? '')));
      setRtDrvId((prev) => (tr.drivers.some((d) => d.id === prev) ? prev : (tr.drivers[0]?.id ?? '')));
      setAsgRouteId((prev) => (tr.routes.some((r) => r.id === prev) ? prev : (tr.routes[0]?.id ?? '')));
      setAsgEnrId((prev) => (acad.enrollments.some((e) => e.enrollmentId === prev) ? prev : (acad.enrollments[0]?.enrollmentId ?? '')));

      const expDefault = acc.accounts.find((a) => a.accountType === 'Expense') ?? acc.accounts[0];
      const payDefault = acc.accounts.find((a) => a.accountType === 'Asset') ?? acc.accounts[0];
      if (expDefault) {
        setTexpExpAccId((prev) => (acc.accounts.some((a) => a.accountId === prev) ? prev : expDefault.accountId));
      }
      if (payDefault) {
        setTexpPayAccId((prev) => (acc.accounts.some((a) => a.accountId === prev) ? prev : payDefault.accountId));
      }
    } catch (err) {
      if (seq !== loadSeqRef.current) return;
      setError(toApiError(err));
    }
  }, [apiBase, branchId]);

  useEffect(() => {
    void load();
  }, [load]);

  const selectedRoute = useMemo(
    () => overview?.routes.find((r) => r.id === asgRouteId) ?? null,
    [overview, asgRouteId],
  );

  useEffect(() => {
    if (!selectedRoute) return;
    if (!selectedRoute.stops.some((s) => s.id === asgStopId)) {
      setAsgStopId(selectedRoute.stops[0]?.id ?? '');
    }
  }, [selectedRoute, asgStopId]);

  async function handleCreateVehicle(e: FormEvent) {
    e.preventDefault();
    if (!branchId) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      const created = await erpApi.createVehicle(
        { branchId, registrationNo: vehReg, vehicleType: vehType, seatCapacity: vehCap, fitnessExpiry: vehFit },
        apiBase,
      );
      setOverview((prev) =>
        prev
          ? { ...prev, vehicles: [created, ...prev.vehicles.filter((v) => v.id !== created.id)] }
          : { vehicles: [created], drivers: [], routes: [], assignments: [], expenses: [] },
      );
      setRtVehId(created.id);
      setTexpVehId(created.id);
      setSuccessMsg(`Registered vehicle ${created.registrationNo}.`);
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  }

  async function handleCreateDriver(e: FormEvent) {
    e.preventDefault();
    if (!branchId) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      const created = await erpApi.createDriver(
        {
          branchId,
          fullNameEn: drvEn,
          fullNameBn: drvBn,
          phoneE164: drvPhone,
          licenseNo: drvLic,
          licenseExpiry: drvExp,
        },
        apiBase,
      );
      setOverview((prev) =>
        prev
          ? { ...prev, drivers: [created, ...prev.drivers.filter((d) => d.id !== created.id)] }
          : { vehicles: [], drivers: [created], routes: [], assignments: [], expenses: [] },
      );
      setRtDrvId(created.id);
      setSuccessMsg(`Registered driver ${created.fullNameEn}.`);
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  }

  async function handleCreateRoute(e: FormEvent) {
    e.preventDefault();
    if (!branchId || !rtVehId || !rtDrvId) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      const created = await erpApi.createTransportRoute(
        {
          branchId,
          code: rtCode,
          nameEn: rtEn,
          nameBn: rtBn,
          vehicleId: rtVehId,
          driverId: rtDrvId,
          monthlyFeeBdt: rtFee,
          stops: [
            {
              stopOrder: 1,
              stopNameEn: stop1En,
              stopNameBn: stop1Bn,
              pickupTime: normalizeTimeOnly(stop1Pick),
              dropoffTime: normalizeTimeOnly(stop1Drop),
              stopMonthlyFeeBdt: stop1Fee,
            },
          ],
        },
        apiBase,
      );
      setOverview((prev) =>
        prev
          ? { ...prev, routes: [created, ...prev.routes.filter((r) => r.id !== created.id)] }
          : { vehicles: [], drivers: [], routes: [created], assignments: [], expenses: [] },
      );
      setAsgRouteId(created.id);
      setAsgStopId(created.stops[0]?.id ?? '');
      setSuccessMsg(`Created route ${created.code} (${created.stops.length} stop).`);
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  }

  async function handleAssignRider(e: FormEvent) {
    e.preventDefault();
    const enr = enrollments.find((item) => item.enrollmentId === asgEnrId);
    if (!branchId || !enr || !asgRouteId || !asgStopId) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      await erpApi.assignStudentTransport(
        {
          branchId,
          studentId: enr.studentId,
          enrollmentId: enr.enrollmentId,
          routeId: asgRouteId,
          stopId: asgStopId,
          effectiveFrom: asgFrom,
        },
        apiBase,
      );
      setSuccessMsg(`Assigned ${enr.studentNameEn} (${enr.studentCode}) to transport route.`);
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  }

  async function handleGenerateInvoices(e: FormEvent) {
    e.preventDefault();
    if (!branchId) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      const res = await erpApi.generateTransportInvoices({ branchId, billingYearMonth: invYm }, apiBase);
      setInvResult(res);
      setSuccessMsg(`Monthly invoicing (${res.billingYearMonth}): ${res.generatedCount} generated, ${res.skippedAlreadyBilledCount} skipped.`);
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  }

  async function handleRecordExpense(e: FormEvent) {
    e.preventDefault();
    if (!branchId || !texpVehId || !texpExpAccId || !texpPayAccId) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      await erpApi.recordVehicleExpense(
        {
          branchId,
          vehicleId: texpVehId,
          expenseAccountId: texpExpAccId,
          paymentAccountId: texpPayAccId,
          expenseCategory: texpCat,
          amountBdt: texpAmt,
          odometerKm: texpOdo,
          expenseDate: texpDate,
          notes: texpNotes,
        },
        apiBase,
      );
      setSuccessMsg(`Recorded ${texpCat} expense voucher.`);
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  }

  return (
    <div data-testid="transport-panel" className="space-y-4">
      <section className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-5 space-y-4">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div>
            <h1 className="text-lg font-semibold">
              {language === 'bn' ? 'পরিবহন, রুট ও যানবাহন ব্যয়' : 'Campus Transport, Fleet & Route Billing'}
            </h1>
            <p className="text-xs text-slate-600 dark:text-slate-300">
              {language === 'bn'
                ? 'যানবাহন, চালক, রুট-স্টপেজ, আসন-সীমা, মাসিক বিলিং ও ভাউচার-সংযুক্ত ব্যয়।'
                : 'Fleet registry, driver compliance, route stops, seat-capacity enforcement, idempotent monthly billing, and voucher-linked expenses.'}
            </p>
          </div>
          <div className="flex flex-wrap items-center gap-2">
            {(
              [
                ['fleet', `Fleet & Routes (${overview?.routes.length ?? 0})`],
                ['riders', `Riders & Billing (${overview?.assignments.length ?? 0})`],
                ['expenses', `Expenses (${overview?.expenses.length ?? 0})`],
              ] as const
            ).map(([key, label]) => (
              <button
                key={key}
                type="button"
                data-testid={`tab-tr-${key}`}
                onClick={() => setTab(key)}
                className={`rounded-lg px-3 py-1.5 text-xs font-semibold ${
                  tab === key
                    ? 'bg-blue-700 text-white'
                    : 'border border-slate-300 dark:border-slate-700 text-slate-800 dark:text-slate-200'
                }`}
              >
                {label}
              </button>
            ))}
            <button
              type="button"
              onClick={() => void load()}
              className="inline-flex items-center gap-1.5 rounded-lg border border-slate-300 dark:border-slate-700 px-3 py-1.5 text-xs font-medium"
            >
              <RefreshCw className="h-3.5 w-3.5" aria-hidden="true" />
              <span>Refresh</span>
            </button>
          </div>
        </div>

        <ErrorBanner error={error} onRetry={() => void load()} />
        {successMsg && (
          <div
            data-testid="transport-success"
            role="status"
            className="rounded-lg border border-emerald-300 dark:border-emerald-800 bg-emerald-50 dark:bg-emerald-950/40 p-3 text-sm text-emerald-900 dark:text-emerald-200"
          >
            {successMsg}
          </div>
        )}

        {tab === 'fleet' && (
          <div className="space-y-6">
            <div className="grid grid-cols-1 lg:grid-cols-2 gap-4">
              <form onSubmit={(e) => void handleCreateVehicle(e)} className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-3">
                <h2 className="text-sm font-semibold">Register Vehicle</h2>
                <div className="grid grid-cols-1 sm:grid-cols-2 gap-2 text-xs">
                  <div>
                    <label htmlFor="veh-reg" className="block font-medium mb-1">Registration No</label>
                    <input id="veh-reg" value={vehReg} onChange={(e) => setVehReg(e.target.value)} required className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 font-mono uppercase" />
                  </div>
                  <div>
                    <label htmlFor="veh-type" className="block font-medium mb-1">Vehicle Type</label>
                    <select id="veh-type" value={vehType} onChange={(e) => setVehType(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2">
                      <option value="Bus">Bus</option>
                      <option value="Microbus">Microbus</option>
                      <option value="Van">Van</option>
                    </select>
                  </div>
                  <div>
                    <label htmlFor="veh-cap" className="block font-medium mb-1">Seat Capacity</label>
                    <input id="veh-cap" type="number" min={1} max={120} value={vehCap} onChange={(e) => setVehCap(Number(e.target.value))} required className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2" />
                  </div>
                  <div>
                    <label htmlFor="veh-fit" className="block font-medium mb-1">Fitness Expiry</label>
                    <input id="veh-fit" type="date" value={vehFit} onChange={(e) => setVehFit(e.target.value)} required className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2" />
                  </div>
                </div>
                <button type="submit" disabled={busy || !branchId} data-testid="create-vehicle-submit" className="rounded-lg bg-blue-700 px-4 py-2 text-xs font-semibold text-white disabled:opacity-50">
                  Register Vehicle
                </button>
              </form>

              <form onSubmit={(e) => void handleCreateDriver(e)} className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-3">
                <h2 className="text-sm font-semibold">Register Driver</h2>
                <div className="grid grid-cols-1 sm:grid-cols-2 gap-2 text-xs">
                  <div>
                    <label htmlFor="drv-en" className="block font-medium mb-1">Driver Name (EN)</label>
                    <input id="drv-en" value={drvEn} onChange={(e) => setDrvEn(e.target.value)} required className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2" />
                  </div>
                  <div>
                    <label htmlFor="drv-bn" className="block font-medium mb-1">Driver Name (BN)</label>
                    <input id="drv-bn" value={drvBn} onChange={(e) => setDrvBn(e.target.value)} required className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2" />
                  </div>
                  <div>
                    <label htmlFor="drv-phone" className="block font-medium mb-1">Phone (E.164)</label>
                    <input id="drv-phone" value={drvPhone} onChange={(e) => setDrvPhone(e.target.value)} required className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 font-mono" />
                  </div>
                  <div>
                    <label htmlFor="drv-lic" className="block font-medium mb-1">License No</label>
                    <input id="drv-lic" value={drvLic} onChange={(e) => setDrvLic(e.target.value)} required className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 font-mono uppercase" />
                  </div>
                  <div className="sm:col-span-2">
                    <label htmlFor="drv-exp" className="block font-medium mb-1">License Expiry</label>
                    <input id="drv-exp" type="date" value={drvExp} onChange={(e) => setDrvExp(e.target.value)} required className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2" />
                  </div>
                </div>
                <button type="submit" disabled={busy || !branchId} data-testid="create-driver-submit" className="rounded-lg bg-blue-700 px-4 py-2 text-xs font-semibold text-white disabled:opacity-50">
                  Register Driver
                </button>
              </form>
            </div>

            <form onSubmit={(e) => void handleCreateRoute(e)} className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-3">
              <h2 className="text-sm font-semibold">Create Route &amp; Initial Pickup Stop</h2>
              <div className="grid grid-cols-1 sm:grid-cols-3 gap-2 text-xs">
                <div>
                  <label htmlFor="rt-code" className="block font-medium mb-1">Route Code</label>
                  <input id="rt-code" value={rtCode} onChange={(e) => setRtCode(e.target.value)} required className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 font-mono uppercase" />
                </div>
                <div>
                  <label htmlFor="rt-en" className="block font-medium mb-1">Route Name (EN)</label>
                  <input id="rt-en" value={rtEn} onChange={(e) => setRtEn(e.target.value)} required className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2" />
                </div>
                <div>
                  <label htmlFor="rt-bn" className="block font-medium mb-1">Route Name (BN)</label>
                  <input id="rt-bn" value={rtBn} onChange={(e) => setRtBn(e.target.value)} required className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2" />
                </div>
                <div>
                  <label htmlFor="rt-veh" className="block font-medium mb-1">Assigned Vehicle</label>
                  <select id="rt-veh" value={rtVehId} onChange={(e) => setRtVehId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2">
                    {overview?.vehicles.map((v) => (
                      <option key={v.id} value={v.id}>{v.registrationNo} ({v.seatCapacity} seats)</option>
                    ))}
                  </select>
                </div>
                <div>
                  <label htmlFor="rt-drv" className="block font-medium mb-1">Assigned Driver</label>
                  <select id="rt-drv" value={rtDrvId} onChange={(e) => setRtDrvId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2">
                    {overview?.drivers.map((d) => (
                      <option key={d.id} value={d.id}>{d.fullNameEn} ({d.licenseNo})</option>
                    ))}
                  </select>
                </div>
                <div>
                  <label htmlFor="rt-fee" className="block font-medium mb-1">Monthly Fee (BDT)</label>
                  <input id="rt-fee" type="number" min={0} value={rtFee} onChange={(e) => setRtFee(Number(e.target.value))} required className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2" />
                </div>
                <div>
                  <label htmlFor="rt-stop1-en" className="block font-medium mb-1">Stop 1 Name (EN)</label>
                  <input id="rt-stop1-en" value={stop1En} onChange={(e) => setStop1En(e.target.value)} required className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2" />
                </div>
                <div>
                  <label htmlFor="rt-stop1-bn" className="block font-medium mb-1">Stop 1 Name (BN)</label>
                  <input id="rt-stop1-bn" value={stop1Bn} onChange={(e) => setStop1Bn(e.target.value)} required className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2" />
                </div>
                <div className="grid grid-cols-3 gap-1.5">
                  <div>
                    <label htmlFor="rt-stop1-pick" className="block font-medium mb-1">Pickup</label>
                    <input id="rt-stop1-pick" type="time" value={stop1Pick} onChange={(e) => setStop1Pick(e.target.value)} required className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-2 py-2" />
                  </div>
                  <div>
                    <label htmlFor="rt-stop1-drop" className="block font-medium mb-1">Drop</label>
                    <input id="rt-stop1-drop" type="time" value={stop1Drop} onChange={(e) => setStop1Drop(e.target.value)} required className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-2 py-2" />
                  </div>
                  <div>
                    <label htmlFor="rt-stop1-fee" className="block font-medium mb-1">Stop Fee</label>
                    <input id="rt-stop1-fee" type="number" min={0} value={stop1Fee} onChange={(e) => setStop1Fee(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-2 py-2" />
                  </div>
                </div>
              </div>
              <button type="submit" disabled={busy || !rtVehId || !rtDrvId} data-testid="create-route-submit" className="rounded-lg bg-blue-700 px-4 py-2 text-xs font-semibold text-white disabled:opacity-50">
                Create Route &amp; Stop
              </button>
            </form>

            <div className="grid grid-cols-1 md:grid-cols-3 gap-3 text-xs">
              <div className="space-y-2">
                <h3 className="font-semibold text-sm">Vehicles</h3>
                {overview?.vehicles.map((v) => (
                  <div key={v.id} data-testid="vehicle-card" className="rounded-lg border border-slate-200 dark:border-slate-800 p-3">
                    <div className="font-mono font-bold">{v.registrationNo}</div>
                    <div className="text-slate-600 dark:text-slate-300">{v.vehicleType} · {v.seatCapacity} seats · {v.status}</div>
                  </div>
                ))}
              </div>
              <div className="space-y-2">
                <h3 className="font-semibold text-sm">Drivers</h3>
                {overview?.drivers.map((d) => (
                  <div key={d.id} data-testid="driver-card" className="rounded-lg border border-slate-200 dark:border-slate-800 p-3">
                    <div className="font-semibold">{language === 'bn' ? d.fullNameBn : d.fullNameEn}</div>
                    <div className="font-mono text-slate-600 dark:text-slate-300">{d.licenseNo} · {d.phoneE164}</div>
                  </div>
                ))}
              </div>
              <div className="space-y-2">
                <h3 className="font-semibold text-sm">Routes</h3>
                {overview?.routes.map((r) => (
                  <div key={r.id} data-testid="route-card" className="rounded-lg border border-slate-200 dark:border-slate-800 p-3">
                    <div className="font-semibold">{r.code} · {language === 'bn' ? r.nameBn : r.nameEn}</div>
                    <div className="text-slate-600 dark:text-slate-300">
                      {formatCurrencyBdt(r.monthlyFeeBdt, language)} / mo · {r.stops.length} stop(s)
                    </div>
                  </div>
                ))}
              </div>
            </div>
          </div>
        )}

        {tab === 'riders' && (
          <div className="space-y-6">
            <div className="grid grid-cols-1 lg:grid-cols-2 gap-4">
              <form onSubmit={(e) => void handleAssignRider(e)} className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-3">
                <h2 className="text-sm font-semibold">Assign Student Rider (Capacity-Enforced)</h2>
                <div className="grid grid-cols-1 sm:grid-cols-2 gap-2 text-xs">
                  <div className="sm:col-span-2">
                    <label htmlFor="asg-enr" className="block font-medium mb-1">Student Enrollment</label>
                    <select id="asg-enr" value={asgEnrId} onChange={(e) => setAsgEnrId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2">
                      {enrollments.map((enr) => (
                        <option key={enr.enrollmentId} value={enr.enrollmentId}>
                          {enr.studentCode} — {enr.studentNameEn} ({enr.classNameEn})
                        </option>
                      ))}
                    </select>
                  </div>
                  <div>
                    <label htmlFor="asg-route" className="block font-medium mb-1">Route</label>
                    <select id="asg-route" value={asgRouteId} onChange={(e) => setAsgRouteId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2">
                      {overview?.routes.map((r) => (
                        <option key={r.id} value={r.id}>{r.code} — {r.nameEn}</option>
                      ))}
                    </select>
                  </div>
                  <div>
                    <label htmlFor="asg-stop" className="block font-medium mb-1">Pickup / Drop Stop</label>
                    <select id="asg-stop" value={asgStopId} onChange={(e) => setAsgStopId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2">
                      {selectedRoute?.stops.map((s) => (
                        <option key={s.id} value={s.id}>{s.stopOrder}. {s.stopNameEn}</option>
                      ))}
                    </select>
                  </div>
                  <div className="sm:col-span-2">
                    <label htmlFor="asg-from" className="block font-medium mb-1">Effective From</label>
                    <input id="asg-from" type="date" value={asgFrom} onChange={(e) => setAsgFrom(e.target.value)} required className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2" />
                  </div>
                </div>
                <button type="submit" disabled={busy || !asgEnrId || !asgRouteId || !asgStopId} data-testid="assign-rider-submit" className="rounded-lg bg-blue-700 px-4 py-2 text-xs font-semibold text-white disabled:opacity-50">
                  Assign Rider
                </button>
              </form>

              <form onSubmit={(e) => void handleGenerateInvoices(e)} className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-3">
                <h2 className="text-sm font-semibold">Generate Monthly Transport Invoices (Idempotent)</h2>
                <div className="text-xs">
                  <label htmlFor="inv-ym" className="block font-medium mb-1">Billing Month (YYYY-MM)</label>
                  <input id="inv-ym" value={invYm} onChange={(e) => setInvYm(e.target.value)} required pattern="\d{4}-(0[1-9]|1[0-2])" className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 font-mono" />
                </div>
                <button type="submit" disabled={busy || !branchId} data-testid="generate-tr-inv-submit" className="rounded-lg bg-emerald-700 px-4 py-2 text-xs font-semibold text-white disabled:opacity-50">
                  Generate Monthly Invoices
                </button>
                {invResult && (
                  <div data-testid="tr-invoice-result" className="rounded-lg border border-slate-200 dark:border-slate-800 p-3 text-xs">
                    Month <strong>{invResult.billingYearMonth}</strong> · Generated: <strong>{invResult.generatedCount}</strong> · Skipped: <strong>{invResult.skippedAlreadyBilledCount}</strong> · Total: {formatCurrencyBdt(invResult.totalBilledBdt, language)}
                  </div>
                )}
              </form>
            </div>

            <div className="space-y-2 text-xs">
              <h3 className="font-semibold text-sm">Active Rider Assignments</h3>
              {overview?.assignments.map((a) => (
                <div key={a.id} data-testid="rider-row" className="flex flex-wrap items-center justify-between gap-2 rounded-lg border border-slate-200 dark:border-slate-800 p-3">
                  <div>
                    <span className="font-semibold">{a.studentCode} · {a.studentNameEn}</span>
                    <div className="text-slate-600 dark:text-slate-300">{a.routeCode} ({a.stopNameEn}) · From {a.effectiveFrom}</div>
                  </div>
                  <div className="font-semibold">{formatCurrencyBdt(a.effectiveMonthlyFeeBdt, language)}/mo · {a.status}</div>
                </div>
              ))}
            </div>
          </div>
        )}

        {tab === 'expenses' && (
          <div className="space-y-6">
            <form onSubmit={(e) => void handleRecordExpense(e)} className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-3">
              <h2 className="text-sm font-semibold">Record Vehicle Expense (Voucher-Linked)</h2>
              <div className="grid grid-cols-1 sm:grid-cols-3 gap-2 text-xs">
                <div>
                  <label htmlFor="texp-veh" className="block font-medium mb-1">Vehicle</label>
                  <select id="texp-veh" value={texpVehId} onChange={(e) => setTexpVehId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2">
                    {overview?.vehicles.map((v) => (
                      <option key={v.id} value={v.id}>{v.registrationNo}</option>
                    ))}
                  </select>
                </div>
                <div>
                  <label htmlFor="texp-cat" className="block font-medium mb-1">Category</label>
                  <select id="texp-cat" value={texpCat} onChange={(e) => setTexpCat(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2">
                    <option value="Fuel">Fuel</option>
                    <option value="Maintenance">Maintenance</option>
                    <option value="Repair">Repair</option>
                    <option value="Insurance">Insurance</option>
                    <option value="Toll">Toll</option>
                  </select>
                </div>
                <div>
                  <label htmlFor="texp-date" className="block font-medium mb-1">Expense Date</label>
                  <input id="texp-date" type="date" value={texpDate} onChange={(e) => setTexpDate(e.target.value)} required className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2" />
                </div>
                <div>
                  <label htmlFor="texp-exp-acc" className="block font-medium mb-1">Expense Account</label>
                  <select id="texp-exp-acc" value={texpExpAccId} onChange={(e) => setTexpExpAccId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2">
                    {accounts.map((a) => (
                      <option key={a.accountId} value={a.accountId}>{a.code} — {a.nameEn}</option>
                    ))}
                  </select>
                </div>
                <div>
                  <label htmlFor="texp-pay-acc" className="block font-medium mb-1">Payment Account</label>
                  <select id="texp-pay-acc" value={texpPayAccId} onChange={(e) => setTexpPayAccId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2">
                    {accounts.map((a) => (
                      <option key={a.accountId} value={a.accountId}>{a.code} — {a.nameEn}</option>
                    ))}
                  </select>
                </div>
                <div className="grid grid-cols-2 gap-1.5">
                  <div>
                    <label htmlFor="texp-amt" className="block font-medium mb-1">Amount (BDT)</label>
                    <input id="texp-amt" type="number" min={1} value={texpAmt} onChange={(e) => setTexpAmt(Number(e.target.value))} required className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2" />
                  </div>
                  <div>
                    <label htmlFor="texp-odo" className="block font-medium mb-1">Odometer (km)</label>
                    <input id="texp-odo" type="number" min={0} value={texpOdo} onChange={(e) => setTexpOdo(Number(e.target.value))} required className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2" />
                  </div>
                </div>
                <div className="sm:col-span-3">
                  <label htmlFor="texp-notes" className="block font-medium mb-1">Notes</label>
                  <input id="texp-notes" value={texpNotes} onChange={(e) => setTexpNotes(e.target.value)} required className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2" />
                </div>
              </div>
              <button type="submit" disabled={busy || !texpVehId || !texpExpAccId || !texpPayAccId} data-testid="record-veh-exp-submit" className="rounded-lg bg-blue-700 px-4 py-2 text-xs font-semibold text-white disabled:opacity-50">
                Record Expense Voucher
              </button>
            </form>

            <div className="space-y-2 text-xs">
              <h3 className="font-semibold text-sm">Vehicle Expense Ledger</h3>
              {overview?.expenses.map((ex) => (
                <div key={ex.id} data-testid="veh-expense-row" className="flex flex-wrap items-center justify-between gap-2 rounded-lg border border-slate-200 dark:border-slate-800 p-3">
                  <div>
                    <span className="font-semibold">{ex.vehicleRegistrationNo} · {ex.expenseCategory}</span>
                    <div className="text-slate-600 dark:text-slate-300">{ex.expenseDate} · {ex.odometerKm} km · {ex.notes}</div>
                  </div>
                  <div className="font-semibold">{formatCurrencyBdt(ex.amountBdt, language)}</div>
                </div>
              ))}
            </div>
          </div>
        )}
      </section>
    </div>
  );
}
