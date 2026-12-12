import { useCallback, useEffect, useMemo, useState } from 'react';
import { Clock, RefreshCw } from 'lucide-react';
import {
  type AcademicOverviewDto,
  type ApiClientError,
  type EmployeeProfileDto,
  type TimetableOverviewDto,
  erpApi,
} from '@sms/shared';
import { ErrorBanner } from '../../components/ErrorBanner';
import { toApiError, useApp } from '../../context/AppContext';

const DAY_NAMES = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'];

function toTimeWithSeconds(t: string): string {
  return t.length === 5 ? `${t}:00` : t;
}

export function TimetablePage() {
  const { apiBase, language, activeBranchId, controlPlane, hasPermission } = useApp();
  const canManageSchedule = hasPermission('academics.structure.manage');
  const [activeTab, setActiveTab] = useState<'grid' | 'setup' | 'subs'>('grid');
  const [ttOverview, setTtOverview] = useState<TimetableOverviewDto | null>(null);
  const [acadOverview, setAcadOverview] = useState<AcademicOverviewDto | null>(null);
  const [employees, setEmployees] = useState<EmployeeProfileDto[]>([]);
  const [error, setError] = useState<ApiClientError | null>(null);
  const [successMsg, setSuccessMsg] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const branches = useMemo(() => controlPlane?.branches ?? [], [controlPlane]);

  // Setup: Period, Room, Holiday
  const [periodShiftId, setPeriodShiftId] = useState('');
  const [periodNumber, setPeriodNumber] = useState(1);
  const [periodLabel, setPeriodLabel] = useState('Period 1');
  const [periodStart, setPeriodStart] = useState('08:00');
  const [periodEnd, setPeriodEnd] = useState('08:45');
  const [periodBreak, setPeriodBreak] = useState(false);

  const [roomBranchId, setRoomBranchId] = useState('');
  const [buildingName, setBuildingName] = useState('Main Building');
  const [roomCode, setRoomCode] = useState('RM-101');
  const [roomType, setRoomType] = useState('Classroom');
  const [roomCapacity, setRoomCapacity] = useState(40);

  const [holBranchId, setHolBranchId] = useState('');
  const [holDate, setHolDate] = useState('2027-12-16');
  const [holTitleEn, setHolTitleEn] = useState('Victory Day');
  const [holTitleBn, setHolTitleBn] = useState('বিজয় দিবস');

  // Auto-generate state
  const [genBranchId, setGenBranchId] = useState('');
  const [genSessionId, setGenSessionId] = useState('');
  const [genShiftId, setGenShiftId] = useState('');
  const [genSectionId, setGenSectionId] = useState('');
  const [genSubjectId, setGenSubjectId] = useState('');
  const [genTeacherId, setGenTeacherId] = useState('');
  const [genRoomId, setGenRoomId] = useState('');
  const [genPeriods, setGenPeriods] = useState(2);
  const [genSummary, setGenSummary] = useState('Wave 2 schedule generation');

  // Substitute state
  const [subSlotId, setSubSlotId] = useState('');
  const [subDate, setSubDate] = useState('2027-02-07');
  const [subEmpId, setSubEmpId] = useState('');
  const [subReason, setSubReason] = useState('Faculty training');

  const load = useCallback(async () => {
    setError(null);
    try {
      const [tt, acad, emps] = await Promise.all([
        erpApi.getTimetableOverview(activeBranchId ?? undefined, apiBase),
        erpApi.getAcademicOverview(activeBranchId ?? undefined, apiBase),
        canManageSchedule ? erpApi.listEmployees(activeBranchId ?? undefined, apiBase) : Promise.resolve([]),
      ]);
      setTtOverview(tt);
      setAcadOverview(acad);
      setEmployees(emps);
    } catch (err) {
      setError(toApiError(err));
    }
  }, [activeBranchId, apiBase, canManageSchedule]);

  useEffect(() => {
    void load();
  }, [load]);

  useEffect(() => {
    const b = activeBranchId ?? branches[0]?.id ?? '';
    if (!roomBranchId && b) setRoomBranchId(b);
    if (!holBranchId && b) setHolBranchId(b);
    if (!genBranchId && b) setGenBranchId(b);
  }, [activeBranchId, branches, roomBranchId, holBranchId, genBranchId]);

  useEffect(() => {
    if (!periodShiftId && acadOverview?.shifts[0]?.id) setPeriodShiftId(acadOverview.shifts[0].id);
    if (!genShiftId && acadOverview?.shifts[0]?.id) setGenShiftId(acadOverview.shifts[0].id);
    if (!genSessionId && acadOverview?.sessions[0]?.id) setGenSessionId(acadOverview.sessions[0].id);
    if (!genSectionId && acadOverview?.sections[0]?.id) setGenSectionId(acadOverview.sections[0].id);
    if (!genSubjectId && acadOverview?.subjects[0]?.id) setGenSubjectId(acadOverview.subjects[0].id);
  }, [acadOverview, periodShiftId, genShiftId, genSessionId, genSectionId, genSubjectId]);

  useEffect(() => {
    if (!genTeacherId && employees[0]?.employeeId) setGenTeacherId(employees[0].employeeId);
    if (!subEmpId && employees[0]?.employeeId) setSubEmpId(employees[0].employeeId);
  }, [employees, genTeacherId, subEmpId]);

  useEffect(() => {
    if (!genRoomId && ttOverview?.classrooms[0]?.roomId) setGenRoomId(ttOverview.classrooms[0].roomId);
    if (!subSlotId && ttOverview?.slots[0]?.slotId) setSubSlotId(ttOverview.slots[0].slotId);
  }, [ttOverview, genRoomId, subSlotId]);

  const handleCreatePeriod = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!periodShiftId) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      await erpApi.createShiftPeriod(
        {
          shiftId: periodShiftId,
          periodNumber: Number(periodNumber),
          labelEn: periodLabel,
          startTime: toTimeWithSeconds(periodStart),
          endTime: toTimeWithSeconds(periodEnd),
          isBreak: periodBreak,
        },
        apiBase,
      );
      setSuccessMsg(`Saved ${periodLabel}.`);
      setPeriodNumber((n) => n + 1);
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleCreateRoom = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!roomBranchId) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      const created = await erpApi.createClassroom(
        {
          branchId: roomBranchId,
          buildingName,
          roomCode,
          roomType,
          capacity: Number(roomCapacity),
        },
        apiBase,
      );
      setSuccessMsg(`Created classroom ${created.roomCode}.`);
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleCreateHoliday = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!holBranchId) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      const created = await erpApi.createHoliday(
        {
          branchId: holBranchId,
          holidayDate: holDate,
          titleEn: holTitleEn,
          titleBn: holTitleBn,
        },
        apiBase,
      );
      setSuccessMsg(`Saved holiday ${created.titleEn} (${created.holidayDate}).`);
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleAutoGenerate = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!genBranchId || !genSessionId || !genShiftId || !genSectionId || !genSubjectId || !genTeacherId) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      const res = await erpApi.autoGenerateTimetable(
        {
          branchId: genBranchId,
          academicSessionId: genSessionId,
          shiftId: genShiftId,
          workingDays: ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday'],
          demands: [
            {
              sectionId: genSectionId,
              subjectId: genSubjectId,
              teacherEmployeeId: genTeacherId,
              weeklyPeriodsRequired: Number(genPeriods),
              preferredRoomId: genRoomId || null,
            },
          ],
          revisionSummary: genSummary,
        },
        apiBase,
      );
      setSuccessMsg(`Timetable Rev #${res.revisionNo}: scheduled ${res.scheduledCount} slot(s), ${res.unscheduledCount} unscheduled.`);
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleAssignSubstitute = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!subSlotId || !subEmpId) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      await erpApi.assignSubstitute(
        {
          timetableSlotId: subSlotId,
          substituteDate: subDate,
          substituteEmployeeId: subEmpId,
          reason: subReason,
        },
        apiBase,
      );
      setSuccessMsg(`Assigned substitute for ${subDate}.`);
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  return (
    <div data-testid="timetable-panel" className="space-y-6">
      <section className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div className="flex items-center gap-2">
            <Clock className="h-5 w-5 text-blue-700 dark:text-blue-400" aria-hidden="true" />
            <div>
              <h1 className="text-lg font-semibold">
                {language === 'bn' ? 'স্মার্ট ক্লাস রুটিন ও বদলি শিক্ষক' : 'Smart Timetable & Substitute Management'}
              </h1>
              <p className="text-xs text-slate-600 dark:text-slate-300">
                Zero section, teacher, or classroom double-booking enforced by PostgreSQL partial unique indexes.
              </p>
            </div>
          </div>
          <div className="flex flex-wrap items-center gap-2">
            <button
              type="button"
              data-testid="tab-tt-grid"
              onClick={() => setActiveTab('grid')}
              className={`rounded-lg px-3 py-1.5 text-sm font-medium ${
                activeTab === 'grid'
                  ? 'bg-blue-700 text-white'
                  : 'border border-slate-300 dark:border-slate-700 hover:bg-slate-100 dark:hover:bg-slate-800'
              }`}
            >
              Timetable ({ttOverview?.slots.length ?? 0})
            </button>
            {canManageSchedule && (
              <button
                type="button"
                data-testid="tab-tt-setup"
                onClick={() => setActiveTab('setup')}
                className={`rounded-lg px-3 py-1.5 text-sm font-medium ${
                  activeTab === 'setup'
                    ? 'bg-blue-700 text-white'
                    : 'border border-slate-300 dark:border-slate-700 hover:bg-slate-100 dark:hover:bg-slate-800'
                }`}
              >
                Periods, Rooms &amp; Holidays
              </button>
            )}
            <button
              type="button"
              data-testid="tab-tt-subs"
              onClick={() => setActiveTab('subs')}
              className={`rounded-lg px-3 py-1.5 text-sm font-medium ${
                activeTab === 'subs'
                  ? 'bg-blue-700 text-white'
                  : 'border border-slate-300 dark:border-slate-700 hover:bg-slate-100 dark:hover:bg-slate-800'
              }`}
            >
              Substitutes ({ttOverview?.substitutes.length ?? 0})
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
            data-testid="timetable-success"
            role="status"
            className="rounded-lg border border-emerald-300 dark:border-emerald-800 bg-emerald-50 dark:bg-emerald-950/40 p-3 text-sm text-emerald-900 dark:text-emerald-200"
          >
            {successMsg}
          </div>
        )}

        {activeTab === 'grid' && (
          <div className="space-y-6">
            {canManageSchedule && (
              <form
                data-testid="auto-generate-tt-form"
                onSubmit={(e) => void handleAutoGenerate(e)}
                className="rounded-xl border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/50 p-4 space-y-3"
              >
              <h2 className="text-sm font-semibold">Auto-Generate Conflict-Free Timetable</h2>
              <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-3">
                <div>
                  <label htmlFor="tt-branch" className="block text-xs font-medium mb-1">Branch</label>
                  <select id="tt-branch" value={genBranchId} onChange={(e) => setGenBranchId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                    {branches.map((b) => <option key={b.id} value={b.id}>{b.branchCode} — {b.nameEn}</option>)}
                  </select>
                </div>
                <div>
                  <label htmlFor="tt-session" className="block text-xs font-medium mb-1">Session</label>
                  <select id="tt-session" value={genSessionId} onChange={(e) => setGenSessionId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                    {(acadOverview?.sessions ?? []).map((s) => <option key={s.id} value={s.id}>{s.code} — {s.nameEn}</option>)}
                  </select>
                </div>
                <div>
                  <label htmlFor="tt-shift" className="block text-xs font-medium mb-1">Shift</label>
                  <select id="tt-shift" value={genShiftId} onChange={(e) => setGenShiftId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                    {(acadOverview?.shifts ?? []).map((sh) => <option key={sh.id} value={sh.id}>{sh.code} — {sh.nameEn}</option>)}
                  </select>
                </div>
                <div>
                  <label htmlFor="tt-section" className="block text-xs font-medium mb-1">Section</label>
                  <select id="tt-section" value={genSectionId} onChange={(e) => setGenSectionId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                    {(acadOverview?.sections ?? []).map((sec) => <option key={sec.id} value={sec.id}>{sec.sessionCode} · {sec.classNameEn} · {sec.name}</option>)}
                  </select>
                </div>
                <div>
                  <label htmlFor="tt-subject" className="block text-xs font-medium mb-1">Subject</label>
                  <select id="tt-subject" value={genSubjectId} onChange={(e) => setGenSubjectId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                    {(acadOverview?.subjects ?? []).map((sub) => <option key={sub.id} value={sub.id}>{sub.code} — {sub.nameEn}</option>)}
                  </select>
                </div>
                <div>
                  <label htmlFor="tt-teacher" className="block text-xs font-medium mb-1">Teacher</label>
                  <select id="tt-teacher" value={genTeacherId} onChange={(e) => setGenTeacherId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                    {employees.map((emp) => <option key={emp.employeeId} value={emp.employeeId}>{emp.employeeCode} — {emp.nameEn}</option>)}
                  </select>
                </div>
                <div>
                  <label htmlFor="tt-room" className="block text-xs font-medium mb-1">Preferred Room</label>
                  <select id="tt-room" value={genRoomId} onChange={(e) => setGenRoomId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                    {(ttOverview?.classrooms ?? []).map((r) => <option key={r.roomId} value={r.roomId}>{r.roomCode} ({r.buildingName})</option>)}
                  </select>
                </div>
                <div>
                  <label htmlFor="tt-periods" className="block text-xs font-medium mb-1">Weekly Periods</label>
                  <input id="tt-periods" type="number" min={1} max={10} value={genPeriods} onChange={(e) => setGenPeriods(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                </div>
                <div className="sm:col-span-2 lg:col-span-4">
                  <label htmlFor="tt-summary" className="block text-xs font-medium mb-1">Revision Summary</label>
                  <input id="tt-summary" required value={genSummary} onChange={(e) => setGenSummary(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                </div>
              </div>
              <button
                type="submit"
                disabled={busy || !genSessionId || !genShiftId || !genSectionId || !genSubjectId || !genTeacherId || (ttOverview?.shiftPeriods.length ?? 0) === 0 || (ttOverview?.classrooms.length ?? 0) === 0}
                data-testid="auto-generate-tt-submit"
                className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white hover:bg-blue-800 disabled:opacity-50"
              >
                Auto-Generate Timetable
              </button>
            </form>
            )}

            {!ttOverview || ttOverview.slots.length === 0 ? (
              <p className="text-sm text-slate-600 dark:text-slate-300">
                No active timetable slots yet. Configure at least 1 shift period and 1 classroom under Periods, Rooms &amp; Holidays, then auto-generate above.
              </p>
            ) : (
              <div className="overflow-x-auto">
                <table className="w-full text-left text-sm">
                  <thead>
                    <tr className="border-b border-slate-200 dark:border-slate-800 text-xs text-slate-600 dark:text-slate-400">
                      <th className="py-2 pr-3">Day</th>
                      <th className="py-2 pr-3">Period</th>
                      <th className="py-2 pr-3">Section</th>
                      <th className="py-2 pr-3">Subject</th>
                      <th className="py-2 pr-3">Teacher</th>
                      <th className="py-2">Room</th>
                    </tr>
                  </thead>
                  <tbody>
                    {ttOverview.slots.map((slot) => (
                      <tr key={slot.slotId} data-testid="tt-slot-row" className="border-b border-slate-100 dark:border-slate-800/60">
                        <td className="py-2 pr-3">{DAY_NAMES[slot.dayOfWeek] ?? slot.dayOfWeek}</td>
                        <td className="py-2 pr-3">{slot.periodLabel} ({slot.startTime}–{slot.endTime})</td>
                        <td className="py-2 pr-3">{slot.classNameEn} · {slot.sectionName}</td>
                        <td className="py-2 pr-3 font-mono text-xs">{slot.subjectCode}</td>
                        <td className="py-2 pr-3">{slot.teacherNameEn}</td>
                        <td className="py-2 font-mono text-xs">{slot.roomCode}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </div>
        )}

        {activeTab === 'setup' && (
          <div className="space-y-6">
            <div className="grid grid-cols-1 lg:grid-cols-3 gap-4">
              <form
                data-testid="create-period-form"
                onSubmit={(e) => void handleCreatePeriod(e)}
                className="rounded-xl border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/50 p-4 space-y-3"
              >
                <h2 className="text-sm font-semibold">Add Shift Period</h2>
                <div>
                  <label htmlFor="sp-shift" className="block text-xs font-medium mb-1">Shift</label>
                  <select id="sp-shift" value={periodShiftId} onChange={(e) => setPeriodShiftId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                    {(acadOverview?.shifts ?? []).map((sh) => <option key={sh.id} value={sh.id}>{sh.code} — {sh.nameEn}</option>)}
                  </select>
                </div>
                <div className="grid grid-cols-2 gap-2">
                  <div>
                    <label htmlFor="sp-num" className="block text-xs font-medium mb-1">Period #</label>
                    <input id="sp-num" type="number" min={1} max={12} value={periodNumber} onChange={(e) => setPeriodNumber(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="sp-lbl" className="block text-xs font-medium mb-1">Label</label>
                    <input id="sp-lbl" required value={periodLabel} onChange={(e) => setPeriodLabel(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="sp-start" className="block text-xs font-medium mb-1">Start</label>
                    <input id="sp-start" type="time" required value={periodStart} onChange={(e) => setPeriodStart(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="sp-end" className="block text-xs font-medium mb-1">End</label>
                    <input id="sp-end" type="time" required value={periodEnd} onChange={(e) => setPeriodEnd(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                </div>
                <label className="inline-flex items-center gap-2 text-xs cursor-pointer">
                  <input type="checkbox" checked={periodBreak} onChange={(e) => setPeriodBreak(e.target.checked)} />
                  <span>Break / Tiffin Period</span>
                </label>
                <div>
                  <button type="submit" disabled={busy || !periodShiftId} data-testid="create-period-submit" className="rounded-lg bg-blue-700 px-3 py-1.5 text-xs font-semibold text-white disabled:opacity-50">
                    Save Period
                  </button>
                </div>
              </form>

              <form
                data-testid="create-room-form"
                onSubmit={(e) => void handleCreateRoom(e)}
                className="rounded-xl border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/50 p-4 space-y-3"
              >
                <h2 className="text-sm font-semibold">Add Classroom</h2>
                <div>
                  <label htmlFor="rm-branch" className="block text-xs font-medium mb-1">Branch</label>
                  <select id="rm-branch" value={roomBranchId} onChange={(e) => setRoomBranchId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                    {branches.map((b) => <option key={b.id} value={b.id}>{b.branchCode} — {b.nameEn}</option>)}
                  </select>
                </div>
                <div className="grid grid-cols-2 gap-2">
                  <div>
                    <label htmlFor="rm-bldg" className="block text-xs font-medium mb-1">Building</label>
                    <input id="rm-bldg" required value={buildingName} onChange={(e) => setBuildingName(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="rm-code" className="block text-xs font-medium mb-1">Room Code</label>
                    <input id="rm-code" required value={roomCode} onChange={(e) => setRoomCode(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="rm-type" className="block text-xs font-medium mb-1">Room Type</label>
                    <select id="rm-type" value={roomType} onChange={(e) => setRoomType(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                      <option value="Classroom">Classroom</option>
                      <option value="ScienceLab">ScienceLab</option>
                      <option value="ComputerLab">ComputerLab</option>
                      <option value="Hall">Hall</option>
                    </select>
                  </div>
                  <div>
                    <label htmlFor="rm-cap" className="block text-xs font-medium mb-1">Capacity</label>
                    <input id="rm-cap" type="number" min={1} value={roomCapacity} onChange={(e) => setRoomCapacity(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                </div>
                <button type="submit" disabled={busy || !roomBranchId} data-testid="create-room-submit" className="rounded-lg bg-blue-700 px-3 py-1.5 text-xs font-semibold text-white disabled:opacity-50">
                  Save Classroom
                </button>
              </form>

              <form
                data-testid="create-holiday-form"
                onSubmit={(e) => void handleCreateHoliday(e)}
                className="rounded-xl border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/50 p-4 space-y-3"
              >
                <h2 className="text-sm font-semibold">Add School Holiday</h2>
                <div>
                  <label htmlFor="hol-branch" className="block text-xs font-medium mb-1">Branch</label>
                  <select id="hol-branch" value={holBranchId} onChange={(e) => setHolBranchId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                    {branches.map((b) => <option key={b.id} value={b.id}>{b.branchCode} — {b.nameEn}</option>)}
                  </select>
                </div>
                <div>
                  <label htmlFor="hol-date" className="block text-xs font-medium mb-1">Holiday Date</label>
                  <input id="hol-date" type="date" required value={holDate} onChange={(e) => setHolDate(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                </div>
                <div>
                  <label htmlFor="hol-en" className="block text-xs font-medium mb-1">Title (EN)</label>
                  <input id="hol-en" required value={holTitleEn} onChange={(e) => setHolTitleEn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                </div>
                <div>
                  <label htmlFor="hol-bn" className="block text-xs font-medium mb-1">Title (BN)</label>
                  <input id="hol-bn" required value={holTitleBn} onChange={(e) => setHolTitleBn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                </div>
                <button type="submit" disabled={busy || !holBranchId} data-testid="create-holiday-submit" className="rounded-lg bg-blue-700 px-3 py-1.5 text-xs font-semibold text-white disabled:opacity-50">
                  Save Holiday
                </button>
              </form>
            </div>

            <div className="grid grid-cols-1 md:grid-cols-3 gap-4">
              <div className="space-y-2">
                <h3 className="text-xs font-semibold uppercase tracking-wide text-slate-600 dark:text-slate-400">Shift Periods</h3>
                {(ttOverview?.shiftPeriods ?? []).map((p) => (
                  <div key={p.periodId} data-testid="period-card" className="rounded-lg border border-slate-200 dark:border-slate-800 p-2.5 text-xs">
                    #{p.periodNumber} · {p.labelEn} ({p.startTime}–{p.endTime})
                  </div>
                ))}
              </div>
              <div className="space-y-2">
                <h3 className="text-xs font-semibold uppercase tracking-wide text-slate-600 dark:text-slate-400">Classrooms</h3>
                {(ttOverview?.classrooms ?? []).map((r) => (
                  <div key={r.roomId} data-testid="room-card" className="rounded-lg border border-slate-200 dark:border-slate-800 p-2.5 text-xs">
                    {r.roomCode} · {r.buildingName} ({r.roomType}, {r.capacity} seats)
                  </div>
                ))}
              </div>
              <div className="space-y-2">
                <h3 className="text-xs font-semibold uppercase tracking-wide text-slate-600 dark:text-slate-400">Holidays</h3>
                {(ttOverview?.holidays ?? []).map((h) => (
                  <div key={h.holidayId} data-testid="holiday-card" className="rounded-lg border border-slate-200 dark:border-slate-800 p-2.5 text-xs">
                    {h.holidayDate} · {language === 'bn' ? h.titleBn : h.titleEn}
                  </div>
                ))}
              </div>
            </div>
          </div>
        )}

        {activeTab === 'subs' && (
          <div className="space-y-6">
            <form
              data-testid="assign-sub-form"
              onSubmit={(e) => void handleAssignSubstitute(e)}
              className="rounded-xl border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/50 p-4 space-y-3"
            >
              <h2 className="text-sm font-semibold">Assign Substitute Teacher</h2>
              <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-3">
                <div className="sm:col-span-2">
                  <label htmlFor="sub-slot" className="block text-xs font-medium mb-1">Timetable Slot</label>
                  <select id="sub-slot" required value={subSlotId} onChange={(e) => setSubSlotId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                    <option value="">-- Select Slot --</option>
                    {(ttOverview?.slots ?? []).map((s) => (
                      <option key={s.slotId} value={s.slotId}>
                        {DAY_NAMES[s.dayOfWeek]} · {s.periodLabel} · {s.classNameEn} {s.sectionName} ({s.subjectCode})
                      </option>
                    ))}
                  </select>
                </div>
                <div>
                  <label htmlFor="sub-date" className="block text-xs font-medium mb-1">Date</label>
                  <input id="sub-date" type="date" required value={subDate} onChange={(e) => setSubDate(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                </div>
                <div>
                  <label htmlFor="sub-emp" className="block text-xs font-medium mb-1">Substitute Teacher</label>
                  <select id="sub-emp" required value={subEmpId} onChange={(e) => setSubEmpId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                    {employees.map((emp) => <option key={emp.employeeId} value={emp.employeeId}>{emp.employeeCode} — {emp.nameEn}</option>)}
                  </select>
                </div>
                <div className="sm:col-span-2 lg:col-span-4">
                  <label htmlFor="sub-reason" className="block text-xs font-medium mb-1">Reason</label>
                  <input id="sub-reason" required value={subReason} onChange={(e) => setSubReason(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                </div>
              </div>
              <button
                type="submit"
                disabled={busy || !subSlotId || !subEmpId}
                data-testid="assign-sub-submit"
                className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white disabled:opacity-50"
              >
                Assign Substitute
              </button>
            </form>

            <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
              {(ttOverview?.substitutes ?? []).map((sub) => (
                <div key={sub.substituteAssignmentId} data-testid="sub-row" className="rounded-lg border border-slate-200 dark:border-slate-800 p-3 text-sm">
                  <div className="font-semibold">{sub.substituteDate} · {sub.substituteNameEn}</div>
                  <div className="text-xs text-slate-600 dark:text-slate-300 mt-1">Reason: {sub.reason}</div>
                </div>
              ))}
            </div>
          </div>
        )}
      </section>
    </div>
  );
}
