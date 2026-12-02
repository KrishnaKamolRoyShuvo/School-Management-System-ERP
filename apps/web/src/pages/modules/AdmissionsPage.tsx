import { useCallback, useEffect, useState } from 'react';
import { GraduationCap, PlusCircle, RefreshCw } from 'lucide-react';
import {
  type AcademicOverviewDto,
  type AdmissionApplicationDto,
  type AdmissionConfirmationDto,
  type AdmissionCycleDto,
  type ApiClientError,
  erpApi,
  localizeDigits,
} from '@sms/shared';
import { ErrorBanner } from '../../components/ErrorBanner';
import { toApiError, useApp } from '../../context/AppContext';

export function AdmissionsPage() {
  const { apiBase, language, activeBranchId, hasPermission } = useApp();
  const canManageAdmissions = hasPermission('admission.manage');

  const [cycles, setCycles] = useState<AdmissionCycleDto[]>([]);
  const [overview, setOverview] = useState<AcademicOverviewDto | null>(null);
  const [error, setError] = useState<ApiClientError | null>(null);
  const [busy, setBusy] = useState(false);

  // Create Cycle form (staff)
  const [showCreateCycle, setShowCreateCycle] = useState(false);
  const [cycleSectionId, setCycleSectionId] = useState('');
  const [cycleCode, setCycleCode] = useState('');
  const [cycleNameEn, setCycleNameEn] = useState('');
  const [cycleNameBn, setCycleNameBn] = useState('');
  const [seatCapacity, setSeatCapacity] = useState(30);
  const [holdTtl, setHoldTtl] = useState(60);
  const [minScore, setMinScore] = useState(40);
  const [cycleGenderPolicy, setCycleGenderPolicy] = useState('CoEducation');

  // Public Online Application form
  const [applyCycle, setApplyCycle] = useState<AdmissionCycleDto | null>(null);
  const [appNameEn, setAppNameEn] = useState('');
  const [appNameBn, setAppNameBn] = useState('');
  const [appDob, setAppDob] = useState('2013-02-14');
  const [appGender, setAppGender] = useState('Female');
  const [appBlood, setAppBlood] = useState('A+');
  const [appReligion, setAppReligion] = useState('Islam');
  const [appPhone, setAppPhone] = useState('+8801715000111');
  const [appAddrEn, setAppAddrEn] = useState('Banani, Dhaka');
  const [appAddrBn, setAppAddrBn] = useState('বনানী, ঢাকা');
  const [appGuardianEn, setAppGuardianEn] = useState('');
  const [appGuardianBn, setAppGuardianBn] = useState('');
  const [appGuardianPhone, setAppGuardianPhone] = useState('+8801715000222');
  const [appGuardianRel, setAppGuardianRel] = useState('Mother');
  const [submittedApp, setSubmittedApp] = useState<AdmissionApplicationDto | null>(null);

  // Staff Applications Desk
  const [managedCycle, setManagedCycle] = useState<AdmissionCycleDto | null>(null);
  const [applications, setApplications] = useState<AdmissionApplicationDto[]>([]);
  const [scoreDrafts, setScoreDrafts] = useState<Record<string, string>>({});
  const [confirmation, setConfirmation] = useState<AdmissionConfirmationDto | null>(null);
  const [deskStatusMsg, setDeskStatusMsg] = useState<string | null>(null);

  const loadCycles = useCallback(async () => {
    setError(null);
    try {
      const list = await erpApi.listOpenAdmissionCycles(apiBase);
      setCycles(list);
      if (canManageAdmissions) {
        const ov = await erpApi.getAcademicOverview(activeBranchId ?? undefined, apiBase);
        setOverview(ov);
      }
    } catch (err) {
      setError(toApiError(err));
    }
  }, [activeBranchId, apiBase, canManageAdmissions]);

  useEffect(() => {
    void loadCycles();
  }, [loadCycles]);

  const loadApplications = async (cycle: AdmissionCycleDto) => {
    setError(null);
    setManagedCycle(cycle);
    setDeskStatusMsg(null);
    try {
      const apps = await erpApi.listCycleApplications(cycle.cycleId, apiBase);
      setApplications(apps);
      const nextScores: Record<string, string> = {};
      for (const a of apps) {
        nextScores[a.applicationId] = a.examScore != null ? String(a.examScore) : '';
      }
      setScoreDrafts(nextScores);
    } catch (err) {
      setError(toApiError(err));
    }
  };

  const handleCreateCycle = async (e: React.FormEvent) => {
    e.preventDefault();
    const sec = overview?.sections.find((s) => s.id === cycleSectionId);
    if (!sec) return;
    setError(null);
    setBusy(true);
    try {
      const now = new Date();
      const opensAtUtc = new Date(now.getTime() - 60_000).toISOString();
      const closesAtUtc = new Date(now.getTime() + 90 * 24 * 60 * 60_000).toISOString();
      await erpApi.createAdmissionCycle(
        {
          branchId: sec.branchId,
          wingId: sec.wingId,
          academicSessionId: sec.academicSessionId,
          classId: sec.classId,
          sectionId: sec.id,
          code: cycleCode,
          nameEn: cycleNameEn,
          nameBn: cycleNameBn,
          opensAtUtc,
          closesAtUtc,
          seatCapacity: Number(seatCapacity),
          seatHoldTtlMinutes: Number(holdTtl),
          minPassingScore: Number(minScore),
          genderPolicy: cycleGenderPolicy,
        },
        apiBase,
      );
      setShowCreateCycle(false);
      setCycleCode('');
      setCycleNameEn('');
      setCycleNameBn('');
      await loadCycles();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleSubmitApplication = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!applyCycle) return;
    setError(null);
    setBusy(true);
    try {
      const created = await erpApi.submitAdmissionApplication(
        {
          cycleId: applyCycle.cycleId,
          idempotencyKey: `ui-app-${Date.now()}-${Math.random().toString(36).slice(2, 8)}`,
          applicantNameEn: appNameEn,
          applicantNameBn: appNameBn,
          dateOfBirth: appDob,
          gender: appGender,
          bloodGroup: appBlood,
          religion: appReligion,
          addressEn: appAddrEn,
          addressBn: appAddrBn,
          phoneE164: appPhone,
          guardianNameEn: appGuardianEn,
          guardianNameBn: appGuardianBn,
          guardianPhoneE164: appGuardianPhone,
          guardianRelationship: appGuardianRel,
        },
        apiBase,
      );
      setSubmittedApp(created);
      setApplyCycle(null);
      setAppNameEn('');
      setAppNameBn('');
      setAppGuardianEn('');
      setAppGuardianBn('');
      if (managedCycle && managedCycle.cycleId === created.cycleId) {
        await loadApplications(managedCycle);
      }
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handlePublishMerit = async () => {
    if (!managedCycle) return;
    const scores = applications
      .filter((a) => scoreDrafts[a.applicationId] !== '' && !Number.isNaN(Number(scoreDrafts[a.applicationId])))
      .map((a) => ({
        applicationId: a.applicationId,
        examScore: Number(scoreDrafts[a.applicationId]),
      }));
    if (scores.length === 0) return;

    setError(null);
    setBusy(true);
    try {
      const res = await erpApi.publishMeritList(managedCycle.cycleId, scores, apiBase);
      setDeskStatusMsg(
        `Merit list published: ${res.meritListedCount} merit-listed, ${res.waitlistedCount} waitlisted, ${res.rejectedCount} rejected.`,
      );
      await loadApplications(managedCycle);
      await loadCycles();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleExpireAndPromote = async () => {
    if (!managedCycle) return;
    setError(null);
    setBusy(true);
    try {
      const res = await erpApi.expireAndPromoteWaitlist(managedCycle.cycleId, apiBase);
      setDeskStatusMsg(
        `Expired ${res.expiredHoldCount} hold(s), promoted ${res.promotedWaitlistCount} waitlisted applicant(s).`,
      );
      await loadApplications(managedCycle);
      await loadCycles();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleReserveHold = async (applicationId: string) => {
    if (!managedCycle) return;
    setError(null);
    setBusy(true);
    try {
      const hold = await erpApi.reserveSeatHold(applicationId, undefined, apiBase);
      setDeskStatusMsg(
        `Seat hold reserved (${hold.remainingAvailableSeats} seats remaining).`,
      );
      await loadApplications(managedCycle);
      await loadCycles();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleConfirmAdmission = async (applicationId: string) => {
    if (!managedCycle) return;
    setError(null);
    setBusy(true);
    try {
      const conf = await erpApi.confirmAdmission(applicationId, undefined, apiBase);
      setConfirmation(conf);
      await loadApplications(managedCycle);
      await loadCycles();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="space-y-6">
      <section
        data-testid="admissions-panel"
        className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4"
      >
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div className="flex items-center gap-2">
            <GraduationCap className="h-5 w-5 text-blue-700 dark:text-blue-400" aria-hidden="true" />
            <div>
              <h1 className="text-lg font-semibold">
                {language === 'bn' ? 'ভর্তি পোর্টাল ও আসন সংরক্ষণ' : 'Admission Portal & Live Seat Availability'}
              </h1>
              <p className="text-xs text-slate-600 dark:text-slate-300">
                Protected by PostgreSQL advisory locks and triggers to guarantee zero overbooking.
              </p>
            </div>
          </div>
          <div className="flex flex-wrap items-center gap-2">
            {canManageAdmissions && (
              <button
                type="button"
                data-testid="toggle-create-cycle"
                onClick={() => setShowCreateCycle((v) => !v)}
                className="inline-flex items-center gap-1.5 rounded-lg bg-blue-700 px-3 py-1.5 text-sm font-semibold text-white hover:bg-blue-800"
              >
                <PlusCircle className="h-4 w-4" aria-hidden="true" />
                <span>{language === 'bn' ? 'নতুন ভর্তি চক্র' : 'New Admission Cycle'}</span>
              </button>
            )}
            <button
              type="button"
              onClick={() => void loadCycles()}
              className="inline-flex items-center gap-1.5 rounded-lg border border-slate-300 dark:border-slate-700 px-3 py-1.5 text-sm font-medium hover:bg-slate-100 dark:hover:bg-slate-800"
            >
              <RefreshCw className="h-4 w-4" aria-hidden="true" />
              <span>{language === 'bn' ? 'রিফ্রেশ' : 'Refresh'}</span>
            </button>
          </div>
        </div>

        <ErrorBanner error={error} onRetry={() => void loadCycles()} />

        {submittedApp && (
          <div
            data-testid="application-tracking-code"
            role="status"
            className="rounded-lg border border-emerald-300 dark:border-emerald-800 bg-emerald-50 dark:bg-emerald-950/40 p-4 text-sm text-emerald-900 dark:text-emerald-200"
          >
            Application submitted for <strong>{submittedApp.applicantNameEn}</strong>. Tracking Code:{' '}
            <span className="font-mono font-bold">{submittedApp.trackingCode}</span>
          </div>
        )}

        {showCreateCycle && canManageAdmissions && (
          <form
            data-testid="create-cycle-form"
            onSubmit={(e) => void handleCreateCycle(e)}
            className="rounded-xl border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/60 p-4 space-y-3"
          >
            <h2 className="text-sm font-semibold">Create Admission Cycle</h2>
            <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-3">
              <div className="sm:col-span-2 lg:col-span-3">
                <label htmlFor="cyc-section" className="block text-xs font-medium mb-1">Target Section</label>
                <select
                  id="cyc-section"
                  required
                  value={cycleSectionId}
                  onChange={(e) => setCycleSectionId(e.target.value)}
                  className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm"
                >
                  <option value="">-- Select Section --</option>
                  {(overview?.sections ?? []).map((sec) => (
                    <option key={sec.id} value={sec.id}>
                      {sec.sessionCode} · {sec.classNameEn} · {sec.name} ({sec.capacity} seats)
                    </option>
                  ))}
                </select>
              </div>
              <div>
                <label htmlFor="cyc-code" className="block text-xs font-medium mb-1">Cycle Code</label>
                <input id="cyc-code" required placeholder="ADM-2027-CLS08" value={cycleCode} onChange={(e) => setCycleCode(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
              </div>
              <div>
                <label htmlFor="cyc-en" className="block text-xs font-medium mb-1">Title (EN)</label>
                <input id="cyc-en" required placeholder="Class 8 Admission 2027" value={cycleNameEn} onChange={(e) => setCycleNameEn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
              </div>
              <div>
                <label htmlFor="cyc-bn" className="block text-xs font-medium mb-1">Title (BN)</label>
                <input id="cyc-bn" required placeholder="অষ্টম শ্রেণি ভর্তি ২০২৭" value={cycleNameBn} onChange={(e) => setCycleNameBn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
              </div>
              <div>
                <label htmlFor="cyc-cap" className="block text-xs font-medium mb-1">Seat Capacity</label>
                <input id="cyc-cap" type="number" min={1} max={500} required value={seatCapacity} onChange={(e) => setSeatCapacity(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
              </div>
              <div>
                <label htmlFor="cyc-ttl" className="block text-xs font-medium mb-1">Hold TTL (minutes)</label>
                <input id="cyc-ttl" type="number" min={1} max={10080} required value={holdTtl} onChange={(e) => setHoldTtl(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
              </div>
              <div>
                <label htmlFor="cyc-pass" className="block text-xs font-medium mb-1">Min Passing Score</label>
                <input id="cyc-pass" type="number" min={0} max={100} required value={minScore} onChange={(e) => setMinScore(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
              </div>
              <div>
                <label htmlFor="cyc-gp" className="block text-xs font-medium mb-1">Gender Policy</label>
                <select id="cyc-gp" value={cycleGenderPolicy} onChange={(e) => setCycleGenderPolicy(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                  <option value="CoEducation">CoEducation</option>
                  <option value="BoysOnly">BoysOnly</option>
                  <option value="GirlsOnly">GirlsOnly</option>
                </select>
              </div>
            </div>
            <button
              type="submit"
              disabled={busy || !cycleSectionId}
              data-testid="create-cycle-submit"
              className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white hover:bg-blue-800 disabled:opacity-50"
            >
              Create Cycle
            </button>
          </form>
        )}

        {!error && cycles.length === 0 ? (
          <p className="text-sm text-slate-600 dark:text-slate-300">No open admission cycles right now.</p>
        ) : (
          <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
            {cycles.map((cycle) => (
              <div
                key={cycle.cycleId}
                data-testid="admission-cycle-card"
                className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-3"
              >
                <div className="flex items-center justify-between gap-2">
                  <span className="font-mono text-xs font-semibold text-blue-700 dark:text-blue-300">{cycle.code}</span>
                  <span className="rounded-full bg-emerald-100 dark:bg-emerald-950/60 px-2.5 py-0.5 text-xs font-medium text-emerald-800 dark:text-emerald-200">
                    {cycle.genderPolicy}
                  </span>
                </div>
                <h2 className="text-base font-semibold">{language === 'bn' ? cycle.nameBn : cycle.nameEn}</h2>
                <div className="text-sm text-slate-700 dark:text-slate-300">
                  Available Seats:{' '}
                  <strong>
                    {localizeDigits(String(cycle.availableSeats), language)} /{' '}
                    {localizeDigits(String(cycle.seatCapacity), language)}
                  </strong>
                </div>
                <div className="flex flex-wrap items-center gap-2 pt-1">
                  <button
                    type="button"
                    data-testid="open-apply-btn"
                    onClick={() => {
                      setApplyCycle(cycle);
                      setSubmittedApp(null);
                    }}
                    className="rounded-lg bg-blue-700 px-3 py-1.5 text-xs font-semibold text-white hover:bg-blue-800"
                  >
                    {language === 'bn' ? 'অনলাইনে আবেদন করুন' : 'Apply Online'}
                  </button>
                  {canManageAdmissions && (
                    <button
                      type="button"
                      data-testid="manage-applications-btn"
                      onClick={() => void loadApplications(cycle)}
                      className="rounded-lg border border-slate-300 dark:border-slate-700 px-3 py-1.5 text-xs font-medium hover:bg-slate-100 dark:hover:bg-slate-800"
                    >
                      {language === 'bn' ? 'আবেদন পরিচালনা' : 'Manage Applications'}
                    </button>
                  )}
                </div>
              </div>
            ))}
          </div>
        )}
      </section>

      {/* Online Application Form */}
      {applyCycle && (
        <form
          data-testid="admission-apply-form"
          onSubmit={(e) => void handleSubmitApplication(e)}
          className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4"
        >
          <div className="flex items-center justify-between gap-2">
            <h2 className="text-base font-semibold">
              Online Application — {language === 'bn' ? applyCycle.nameBn : applyCycle.nameEn} ({applyCycle.code})
            </h2>
            <button
              type="button"
              onClick={() => setApplyCycle(null)}
              className="rounded-lg border border-slate-300 dark:border-slate-700 px-3 py-1 text-xs font-medium"
            >
              Cancel
            </button>
          </div>
          <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-3">
            <div>
              <label htmlFor="app-name-en" className="block text-xs font-medium mb-1">Applicant Name (EN)</label>
              <input id="app-name-en" required value={appNameEn} onChange={(e) => setAppNameEn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
            </div>
            <div>
              <label htmlFor="app-name-bn" className="block text-xs font-medium mb-1">Applicant Name (BN)</label>
              <input id="app-name-bn" required value={appNameBn} onChange={(e) => setAppNameBn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
            </div>
            <div>
              <label htmlFor="app-dob" className="block text-xs font-medium mb-1">Date of Birth</label>
              <input id="app-dob" type="date" required value={appDob} onChange={(e) => setAppDob(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
            </div>
            <div>
              <label htmlFor="app-gender" className="block text-xs font-medium mb-1">Gender</label>
              <select id="app-gender" value={appGender} onChange={(e) => setAppGender(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                <option value="Female">Female</option>
                <option value="Male">Male</option>
                <option value="Other">Other</option>
              </select>
            </div>
            <div>
              <label htmlFor="app-blood" className="block text-xs font-medium mb-1">Blood Group</label>
              <input id="app-blood" required value={appBlood} onChange={(e) => setAppBlood(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
            </div>
            <div>
              <label htmlFor="app-religion" className="block text-xs font-medium mb-1">Religion</label>
              <input id="app-religion" required value={appReligion} onChange={(e) => setAppReligion(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
            </div>
            <div>
              <label htmlFor="app-phone" className="block text-xs font-medium mb-1">Phone (E.164)</label>
              <input id="app-phone" required value={appPhone} onChange={(e) => setAppPhone(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
            </div>
            <div>
              <label htmlFor="app-addr-en" className="block text-xs font-medium mb-1">Address (EN)</label>
              <input id="app-addr-en" required value={appAddrEn} onChange={(e) => setAppAddrEn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
            </div>
            <div>
              <label htmlFor="app-addr-bn" className="block text-xs font-medium mb-1">Address (BN)</label>
              <input id="app-addr-bn" required value={appAddrBn} onChange={(e) => setAppAddrBn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
            </div>
            <div>
              <label htmlFor="app-g-en" className="block text-xs font-medium mb-1">Guardian Name (EN)</label>
              <input id="app-g-en" required value={appGuardianEn} onChange={(e) => setAppGuardianEn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
            </div>
            <div>
              <label htmlFor="app-g-bn" className="block text-xs font-medium mb-1">Guardian Name (BN)</label>
              <input id="app-g-bn" required value={appGuardianBn} onChange={(e) => setAppGuardianBn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
            </div>
            <div>
              <label htmlFor="app-g-phone" className="block text-xs font-medium mb-1">Guardian Phone (E.164)</label>
              <input id="app-g-phone" required value={appGuardianPhone} onChange={(e) => setAppGuardianPhone(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
            </div>
            <div>
              <label htmlFor="app-g-rel" className="block text-xs font-medium mb-1">Guardian Relationship</label>
              <select id="app-g-rel" value={appGuardianRel} onChange={(e) => setAppGuardianRel(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                <option value="Father">Father</option>
                <option value="Mother">Mother</option>
                <option value="LegalGuardian">LegalGuardian</option>
              </select>
            </div>
          </div>
          <button
            type="submit"
            disabled={busy}
            data-testid="admission-apply-submit"
            className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white hover:bg-blue-800 disabled:opacity-50"
          >
            Submit Application
          </button>
        </form>
      )}

      {/* Staff Applications Desk */}
      {managedCycle && canManageAdmissions && (
        <section
          data-testid="cycle-applications-panel"
          className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4"
        >
          <div className="flex flex-wrap items-center justify-between gap-2">
            <div>
              <h2 className="text-base font-semibold">
                Applications — {managedCycle.code} ({managedCycle.nameEn})
              </h2>
              <p className="text-xs text-slate-600 dark:text-slate-300">
                Min passing score: {managedCycle.minPassingScore} · Hold TTL: {managedCycle.seatHoldTtlMinutes}m
              </p>
            </div>
            <div className="flex flex-wrap items-center gap-2">
              <button
                type="button"
                disabled={busy || applications.length === 0}
                data-testid="publish-merit-btn"
                onClick={() => void handlePublishMerit()}
                className="rounded-lg bg-blue-700 px-3 py-1.5 text-xs font-semibold text-white hover:bg-blue-800 disabled:opacity-50"
              >
                Publish Merit List
              </button>
              <button
                type="button"
                disabled={busy}
                data-testid="expire-promote-btn"
                onClick={() => void handleExpireAndPromote()}
                className="rounded-lg border border-slate-300 dark:border-slate-700 px-3 py-1.5 text-xs font-medium hover:bg-slate-100 dark:hover:bg-slate-800 disabled:opacity-50"
              >
                Expire Holds &amp; Promote Waitlist
              </button>
            </div>
          </div>

          {deskStatusMsg && (
            <div
              role="status"
              className="rounded-lg border border-blue-300 dark:border-blue-800 bg-blue-50 dark:bg-blue-950/40 p-3 text-sm text-blue-900 dark:text-blue-200"
            >
              {deskStatusMsg}
            </div>
          )}

          {confirmation && (
            <div
              data-testid="admission-confirmed-banner"
              role="status"
              className="rounded-lg border border-emerald-300 dark:border-emerald-800 bg-emerald-50 dark:bg-emerald-950/40 p-4 text-sm text-emerald-900 dark:text-emerald-200 space-y-1"
            >
              <div className="font-semibold">Admission Confirmed!</div>
              <div>
                Student Code: <strong className="font-mono">{confirmation.studentCode}</strong> · Roll:{' '}
                <strong>{confirmation.rollNumber}</strong>
              </div>
              {confirmation.firstTimeGuardianCode && (
                <div>
                  First-Time Guardian Onboarding Code:{' '}
                  <strong className="font-mono">{confirmation.firstTimeGuardianCode}</strong>
                </div>
              )}
            </div>
          )}

          {applications.length === 0 ? (
            <p className="text-sm text-slate-600 dark:text-slate-300">No applications submitted for this cycle yet.</p>
          ) : (
            <div className="space-y-3">
              {applications.map((app) => {
                const canHold = app.status === 'MeritListed' || app.status === 'Waitlisted';
                const canConfirm = app.status === 'SeatHeld' || app.status === 'MeritListed';
                return (
                  <div
                    key={app.applicationId}
                    data-testid="application-row"
                    className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 flex flex-wrap items-center justify-between gap-3"
                  >
                    <div className="space-y-1">
                      <div className="flex items-center gap-2">
                        <span className="font-mono text-xs font-semibold text-blue-700 dark:text-blue-300">
                          {app.trackingCode}
                        </span>
                        <span className="rounded-full bg-slate-100 dark:bg-slate-800 px-2 py-0.5 text-xs font-medium">
                          {app.status}
                        </span>
                        {app.meritRank != null && (
                          <span className="text-xs text-emerald-700 dark:text-emerald-300">
                            Merit #{app.meritRank}
                          </span>
                        )}
                        {app.waitlistPosition != null && (
                          <span className="text-xs text-amber-700 dark:text-amber-300">
                            Waitlist #{app.waitlistPosition}
                          </span>
                        )}
                      </div>
                      <div className="font-semibold">
                        {language === 'bn' ? app.applicantNameBn : app.applicantNameEn}
                      </div>
                      <div className="text-xs text-slate-600 dark:text-slate-300">
                        Guardian: {app.guardianNameEn} ({app.guardianPhoneE164})
                      </div>
                    </div>

                    <div className="flex flex-wrap items-center gap-2">
                      <div>
                        <label htmlFor={`score-${app.applicationId}`} className="sr-only">
                          Exam Score for {app.applicantNameEn}
                        </label>
                        <input
                          id={`score-${app.applicationId}`}
                          data-testid="score-input"
                          type="number"
                          min={0}
                          max={100}
                          placeholder="Score"
                          value={scoreDrafts[app.applicationId] ?? ''}
                          onChange={(e) =>
                            setScoreDrafts((prev) => ({ ...prev, [app.applicationId]: e.target.value }))
                          }
                          className="w-24 rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-2.5 py-1.5 text-xs"
                        />
                      </div>
                      <button
                        type="button"
                        disabled={busy || !canHold}
                        data-testid="reserve-hold-btn"
                        title={!canHold ? 'Publish merit list first (MeritListed/Waitlisted)' : undefined}
                        onClick={() => void handleReserveHold(app.applicationId)}
                        className="rounded-lg border border-blue-700 px-3 py-1.5 text-xs font-semibold text-blue-700 dark:text-blue-300 dark:border-blue-400 disabled:opacity-40"
                      >
                        Reserve Seat Hold
                      </button>
                      <button
                        type="button"
                        disabled={busy || !canConfirm}
                        data-testid="confirm-admission-btn"
                        title={!canConfirm ? 'Reserve seat hold or merit list first' : undefined}
                        onClick={() => void handleConfirmAdmission(app.applicationId)}
                        className="rounded-lg bg-emerald-700 px-3 py-1.5 text-xs font-semibold text-white hover:bg-emerald-800 disabled:opacity-40"
                      >
                        Confirm Admission
                      </button>
                    </div>
                  </div>
                );
              })}
            </div>
          )}
        </section>
      )}
    </div>
  );
}
