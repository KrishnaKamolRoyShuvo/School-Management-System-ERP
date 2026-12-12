import { useCallback, useEffect, useMemo, useState } from 'react';
import { CalendarCheck2, RefreshCw } from 'lucide-react';
import {
  type AcademicOverviewDto,
  type ApiClientError,
  type AttendanceOverviewDto,
  type EmployeeProfileDto,
  erpApi,
  localizeDigits,
} from '@sms/shared';
import { ErrorBanner } from '../../components/ErrorBanner';
import { toApiError, useApp } from '../../context/AppContext';

export function AttendancePage() {
  const { apiBase, language, activeBranchId, currentUser, hasPermission } = useApp();
  const [activeTab, setActiveTab] = useState<'students' | 'corrections' | 'staff'>('students');
  const [attOverview, setAttOverview] = useState<AttendanceOverviewDto | null>(null);
  const [acadOverview, setAcadOverview] = useState<AcademicOverviewDto | null>(null);
  const [employees, setEmployees] = useState<EmployeeProfileDto[]>([]);
  const [error, setError] = useState<ApiClientError | null>(null);
  const [successMsg, setSuccessMsg] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  // Student Roll Call form state
  const [selectedSectionId, setSelectedSectionId] = useState('');
  const [attDate, setAttDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [attMode, setAttMode] = useState<'Daily' | 'SubjectWise'>('Daily');
  const [attSubjectId, setAttSubjectId] = useState('');
  const [statusMap, setStatusMap] = useState<Record<string, string>>({});

  // Correction Request form state
  const [corrRecordId, setCorrRecordId] = useState('');
  const [corrStatus, setCorrStatus] = useState('Late');
  const [corrReason, setCorrReason] = useState('');
  const [reviewNotes, setReviewNotes] = useState<Record<string, string>>({});

  // Staff Attendance form state
  const [staffEmpId, setStaffEmpId] = useState('');
  const [staffDate, setStaffDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [staffStatus, setStaffStatus] = useState('Present');
  const [staffRemarks, setStaffRemarks] = useState('');

  const canMarkStudents = hasPermission('attendance.mark');
  const canManageStaff = hasPermission('attendance.staff.manage');
  const canApproveCorrection = hasPermission('attendance.approve_correction');

  useEffect(() => {
    if (!canMarkStudents && canManageStaff && activeTab !== 'staff') {
      setActiveTab('staff');
    } else if (canMarkStudents && !canManageStaff && activeTab === 'staff') {
      setActiveTab('students');
    }
  }, [activeTab, canManageStaff, canMarkStudents]);

  const load = useCallback(async () => {
    setError(null);
    try {
      const [att, acad, emps] = await Promise.all([
        erpApi.getAttendanceOverview(activeBranchId ?? undefined, apiBase),
        canMarkStudents ? erpApi.getAcademicOverview(activeBranchId ?? undefined, apiBase) : Promise.resolve(null),
        canManageStaff ? erpApi.listEmployees(activeBranchId ?? undefined, apiBase) : Promise.resolve([]),
      ]);
      setAttOverview(att);
      setAcadOverview(acad);
      setEmployees(emps);
    } catch (err) {
      setError(toApiError(err));
    }
  }, [activeBranchId, apiBase, canManageStaff, canMarkStudents]);

  useEffect(() => {
    void load();
  }, [load]);

  const sections = useMemo(() => acadOverview?.sections ?? [], [acadOverview]);
  const subjects = useMemo(() => acadOverview?.subjects ?? [], [acadOverview]);
  const enrollmentsInSection = useMemo(
    () =>
      (acadOverview?.enrollments ?? []).filter(
        (e) => e.sectionId === selectedSectionId && e.status === 'Active',
      ),
    [acadOverview, selectedSectionId],
  );

  useEffect(() => {
    if (!selectedSectionId && sections[0]?.id) {
      setSelectedSectionId(sections[0].id);
    }
  }, [sections, selectedSectionId]);

  useEffect(() => {
    if (!staffEmpId && employees[0]?.employeeId) {
      setStaffEmpId(employees[0].employeeId);
    }
  }, [employees, staffEmpId]);

  useEffect(() => {
    if (enrollmentsInSection.length > 0) {
      setStatusMap((prev) => {
        const next = { ...prev };
        for (const enr of enrollmentsInSection) {
          if (!next[enr.studentId]) next[enr.studentId] = 'Present';
        }
        return next;
      });
    }
  }, [enrollmentsInSection]);

  const handleMarkStudents = async (e: React.FormEvent) => {
    e.preventDefault();
    const sec = sections.find((s) => s.id === selectedSectionId);
    if (!sec || enrollmentsInSection.length === 0) return;

    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      await erpApi.markStudentAttendance(
        {
          branchId: sec.branchId,
          academicSessionId: sec.academicSessionId,
          sectionId: sec.id,
          subjectId: attMode === 'SubjectWise' && attSubjectId ? attSubjectId : null,
          attendanceDate: attDate,
          mode: attMode,
          isOfflineLanEntry: false,
          entries: enrollmentsInSection.map((enr) => ({
            studentId: enr.studentId,
            status: statusMap[enr.studentId] ?? 'Present',
            remarks: null,
          })),
        },
        apiBase,
      );
      setSuccessMsg(
        language === 'bn'
          ? 'শিক্ষার্থীদের উপস্থিতি সফলভাবে সংরক্ষিত হয়েছে।'
          : `Saved attendance for ${sec.classNameEn} · ${sec.name} (${attDate}).`,
      );
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleRequestCorrection = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!corrRecordId) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      await erpApi.requestAttendanceCorrection(
        {
          attendanceRecordId: corrRecordId,
          requestedStatus: corrStatus,
          reason: corrReason,
        },
        apiBase,
      );
      setSuccessMsg('Submitted attendance correction request for Maker-Checker review.');
      setCorrReason('');
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleReviewCorrection = async (correctionId: string, approve: boolean) => {
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      await erpApi.reviewAttendanceCorrection(
        correctionId,
        {
          approve,
          reviewNote: reviewNotes[correctionId]?.trim() || (approve ? 'Approved' : 'Rejected'),
        },
        apiBase,
      );
      setSuccessMsg(`Correction ${approve ? 'approved' : 'rejected'}.`);
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleMarkStaff = async (e: React.FormEvent) => {
    e.preventDefault();
    const emp = employees.find((item) => item.employeeId === staffEmpId);
    if (!emp) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      await erpApi.markStaffAttendance(
        {
          branchId: emp.branchId,
          employeeId: emp.employeeId,
          attendanceDate: staffDate,
          status: staffStatus,
          remarks: staffRemarks.trim() || null,
        },
        apiBase,
      );
      setSuccessMsg(`Recorded staff attendance for ${emp.employeeCode} (${staffDate}).`);
      setStaffRemarks('');
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  return (
    <div data-testid="attendance-panel" className="space-y-6">
      <section className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div className="flex items-center gap-2">
            <CalendarCheck2 className="h-5 w-5 text-blue-700 dark:text-blue-400" aria-hidden="true" />
            <div>
              <h1 className="text-lg font-semibold">
                {canMarkStudents && canManageStaff
                  ? (language === 'bn' ? 'উপস্থিতি ও সংশোধন ব্যবস্থাপনা' : 'Student & Staff Attendance')
                  : canManageStaff
                    ? (language === 'bn' ? 'স্টাফ ও শিক্ষক উপস্থিতি' : 'Staff Attendance')
                    : (language === 'bn' ? 'শিক্ষার্থী উপস্থিতি' : 'Student Attendance')}
              </h1>
              <p className="text-xs text-slate-600 dark:text-slate-300">
                {canMarkStudents && canManageStaff
                  ? 'Daily & subject-wise roll call, Maker-Checker corrections, and staff attendance logs.'
                  : canManageStaff
                    ? 'Daily employee & teacher attendance logs managed by HR.'
                    : 'Daily & subject-wise student roll call and Maker-Checker corrections.'}
              </p>
            </div>
          </div>
          <div className="flex flex-wrap items-center gap-2">
            {canMarkStudents && (
              <button
                type="button"
                data-testid="tab-att-students"
                onClick={() => setActiveTab('students')}
                className={`rounded-lg px-3 py-1.5 text-sm font-medium ${
                  activeTab === 'students'
                    ? 'bg-blue-700 text-white'
                    : 'border border-slate-300 dark:border-slate-700 hover:bg-slate-100 dark:hover:bg-slate-800'
                }`}
              >
                Student Roll Call
              </button>
            )}
            {canMarkStudents && (
              <button
                type="button"
                data-testid="tab-att-corrections"
                onClick={() => setActiveTab('corrections')}
                className={`rounded-lg px-3 py-1.5 text-sm font-medium ${
                  activeTab === 'corrections'
                    ? 'bg-blue-700 text-white'
                    : 'border border-slate-300 dark:border-slate-700 hover:bg-slate-100 dark:hover:bg-slate-800'
                }`}
              >
                Corrections ({attOverview?.corrections.length ?? 0})
              </button>
            )}
            {canManageStaff && (
              <button
                type="button"
                data-testid="tab-att-staff"
                onClick={() => setActiveTab('staff')}
                className={`rounded-lg px-3 py-1.5 text-sm font-medium ${
                  activeTab === 'staff'
                    ? 'bg-blue-700 text-white'
                    : 'border border-slate-300 dark:border-slate-700 hover:bg-slate-100 dark:hover:bg-slate-800'
                }`}
              >
                Staff Attendance
              </button>
            )}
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
            data-testid="attendance-success"
            role="status"
            className="rounded-lg border border-emerald-300 dark:border-emerald-800 bg-emerald-50 dark:bg-emerald-950/40 p-3 text-sm text-emerald-900 dark:text-emerald-200"
          >
            {successMsg}
          </div>
        )}

        {activeTab === 'students' && canMarkStudents && (
          <div className="space-y-6">
            <form
              data-testid="mark-attendance-form"
              onSubmit={(e) => void handleMarkStudents(e)}
              className="rounded-xl border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/50 p-4 space-y-4"
            >
              <h2 className="text-sm font-semibold">Mark Section Attendance</h2>
              <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-3">
                <div>
                  <label htmlFor="att-section" className="block text-xs font-medium mb-1">Section</label>
                  <select
                    id="att-section"
                    value={selectedSectionId}
                    onChange={(e) => setSelectedSectionId(e.target.value)}
                    className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm"
                  >
                    {sections.map((s) => (
                      <option key={s.id} value={s.id}>
                        {s.sessionCode} · {s.classNameEn} · {s.name}
                      </option>
                    ))}
                  </select>
                </div>
                <div>
                  <label htmlFor="att-date" className="block text-xs font-medium mb-1">Date</label>
                  <input
                    id="att-date"
                    type="date"
                    required
                    value={attDate}
                    onChange={(e) => setAttDate(e.target.value)}
                    className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm"
                  />
                </div>
                <div>
                  <label htmlFor="att-mode" className="block text-xs font-medium mb-1">Mode</label>
                  <select
                    id="att-mode"
                    value={attMode}
                    onChange={(e) => setAttMode(e.target.value as 'Daily' | 'SubjectWise')}
                    className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm"
                  >
                    <option value="Daily">Daily</option>
                    <option value="SubjectWise">SubjectWise</option>
                  </select>
                </div>
                {attMode === 'SubjectWise' && (
                  <div>
                    <label htmlFor="att-subject" className="block text-xs font-medium mb-1">Subject</label>
                    <select
                      id="att-subject"
                      required
                      value={attSubjectId}
                      onChange={(e) => setAttSubjectId(e.target.value)}
                      className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm"
                    >
                      <option value="">-- Select Subject --</option>
                      {subjects.map((sub) => (
                        <option key={sub.id} value={sub.id}>
                          {sub.code} — {sub.nameEn}
                        </option>
                      ))}
                    </select>
                  </div>
                )}
              </div>

              {enrollmentsInSection.length === 0 ? (
                <p className="text-sm text-slate-600 dark:text-slate-300">
                  No active enrollments in this section yet. Enroll students under Academics first.
                </p>
              ) : (
                <div className="space-y-2">
                  {enrollmentsInSection.map((enr) => (
                    <div
                      key={enr.enrollmentId}
                      data-testid="att-student-row"
                      className="flex flex-wrap items-center justify-between gap-2 rounded-lg border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 px-3 py-2"
                    >
                      <div className="text-sm">
                        <span className="font-mono text-xs text-blue-700 dark:text-blue-300 mr-2">
                          Roll {localizeDigits(String(enr.rollNumber), language)}
                        </span>
                        <span className="font-medium">
                          {language === 'bn' ? enr.studentNameBn : enr.studentNameEn}
                        </span>
                        <span className="text-xs text-slate-600 dark:text-slate-400 ml-2">({enr.studentCode})</span>
                      </div>
                      <div>
                        <label htmlFor={`att-st-${enr.studentId}`} className="sr-only">
                          Attendance status for {enr.studentNameEn}
                        </label>
                        <select
                          id={`att-st-${enr.studentId}`}
                          value={statusMap[enr.studentId] ?? 'Present'}
                          onChange={(e) =>
                            setStatusMap((prev) => ({ ...prev, [enr.studentId]: e.target.value }))
                          }
                          className="rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-2.5 py-1 text-xs font-medium"
                        >
                          <option value="Present">Present</option>
                          <option value="Late">Late</option>
                          <option value="Absent">Absent</option>
                          <option value="Excused">Excused</option>
                        </select>
                      </div>
                    </div>
                  ))}
                </div>
              )}

              <button
                type="submit"
                disabled={busy || enrollmentsInSection.length === 0}
                data-testid="mark-attendance-submit"
                className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white hover:bg-blue-800 disabled:opacity-50"
              >
                Submit Roll Call
              </button>
            </form>

            <div className="space-y-2">
              <h2 className="text-sm font-semibold">Recent Attendance Sessions</h2>
              {!attOverview || attOverview.recentSessions.length === 0 ? (
                <p className="text-sm text-slate-600 dark:text-slate-300">No attendance sessions recorded yet.</p>
              ) : (
                <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
                  {attOverview.recentSessions.map((sess) => (
                    <div key={sess.sessionId} data-testid="att-session-row" className="rounded-lg border border-slate-200 dark:border-slate-800 p-3 text-sm">
                      <div className="flex items-center justify-between gap-2">
                        <span className="font-semibold">
                          {sess.classNameEn} · {sess.sectionName}
                        </span>
                        <span className="font-mono text-xs text-slate-600 dark:text-slate-400">{sess.attendanceDate}</span>
                      </div>
                      <div className="text-xs text-slate-600 dark:text-slate-300 mt-1">
                        {sess.mode} {sess.subjectCode ? `(${sess.subjectCode})` : ''} · P: {sess.presentCount} · L: {sess.lateCount} · A: {sess.absentCount}
                      </div>
                    </div>
                  ))}
                </div>
              )}
            </div>
          </div>
        )}

        {activeTab === 'corrections' && canMarkStudents && (
          <div className="space-y-6">
            <form
              data-testid="request-correction-form"
              onSubmit={(e) => void handleRequestCorrection(e)}
              className="rounded-xl border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/50 p-4 space-y-3"
            >
              <h2 className="text-sm font-semibold">Request Attendance Correction</h2>
              <div className="grid grid-cols-1 sm:grid-cols-3 gap-3">
                <div className="sm:col-span-2">
                  <label htmlFor="corr-record" className="block text-xs font-medium mb-1">Attendance Record</label>
                  <select
                    id="corr-record"
                    required
                    value={corrRecordId}
                    onChange={(e) => setCorrRecordId(e.target.value)}
                    className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm"
                  >
                    <option value="">-- Select Student Attendance Record --</option>
                    {(attOverview?.recentRecords ?? []).map((r) => (
                      <option key={r.recordId} value={r.recordId}>
                        {r.studentCode} · {r.studentNameEn} · {r.attendanceDate} ({r.status})
                      </option>
                    ))}
                  </select>
                </div>
                <div>
                  <label htmlFor="corr-status" className="block text-xs font-medium mb-1">Requested Status</label>
                  <select
                    id="corr-status"
                    value={corrStatus}
                    onChange={(e) => setCorrStatus(e.target.value)}
                    className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm"
                  >
                    <option value="Present">Present</option>
                    <option value="Late">Late</option>
                    <option value="Absent">Absent</option>
                    <option value="Excused">Excused</option>
                  </select>
                </div>
                <div className="sm:col-span-3">
                  <label htmlFor="corr-reason" className="block text-xs font-medium mb-1">Reason</label>
                  <input
                    id="corr-reason"
                    required
                    placeholder="Medical certificate / traffic delay"
                    value={corrReason}
                    onChange={(e) => setCorrReason(e.target.value)}
                    className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm"
                  />
                </div>
              </div>
              <button
                type="submit"
                disabled={busy || !corrRecordId}
                data-testid="request-correction-submit"
                className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white hover:bg-blue-800 disabled:opacity-50"
              >
                Submit Correction Request
              </button>
            </form>

            <div className="space-y-3">
              {(attOverview?.corrections ?? []).map((c) => {
                const isSelf = c.requestedByUserId === currentUser?.userId;
                const canReview = canApproveCorrection && c.status === 'Pending' && !isSelf;
                return (
                  <div key={c.correctionId} data-testid="correction-row" className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-2">
                    <div className="flex flex-wrap items-center justify-between gap-2">
                      <div className="text-sm font-semibold">
                        {c.studentCode} · {c.studentNameEn}: {c.originalStatus} → {c.requestedStatus}
                      </div>
                      <span className="rounded-full bg-slate-100 dark:bg-slate-800 px-2.5 py-0.5 text-xs font-medium">
                        {c.status}
                      </span>
                    </div>
                    <p className="text-xs text-slate-600 dark:text-slate-300">Reason: {c.reason}</p>
                    {c.status === 'Pending' && (
                      <div className="flex flex-wrap items-center gap-2 pt-1">
                        <input
                          aria-label={`Review note for ${c.studentNameEn}`}
                          placeholder="Review note"
                          value={reviewNotes[c.correctionId] ?? ''}
                          onChange={(e) => setReviewNotes((prev) => ({ ...prev, [c.correctionId]: e.target.value }))}
                          className="rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-2.5 py-1 text-xs"
                        />
                        <button
                          type="button"
                          disabled={busy || !canReview}
                          data-testid="approve-correction-btn"
                          onClick={() => void handleReviewCorrection(c.correctionId, true)}
                          className="rounded-lg bg-emerald-700 px-3 py-1 text-xs font-semibold text-white disabled:opacity-40"
                        >
                          Approve
                        </button>
                        <button
                          type="button"
                          disabled={busy || !canReview}
                          data-testid="reject-correction-btn"
                          onClick={() => void handleReviewCorrection(c.correctionId, false)}
                          className="rounded-lg bg-rose-700 px-3 py-1 text-xs font-semibold text-white disabled:opacity-40"
                        >
                          Reject
                        </button>
                        {isSelf && (
                          <span className="text-xs text-amber-700 dark:text-amber-300">
                            Maker-Checker: a different reviewer must approve or reject your request.
                          </span>
                        )}
                      </div>
                    )}
                  </div>
                );
              })}
            </div>
          </div>
        )}

        {activeTab === 'staff' && canManageStaff && (
          <div className="space-y-6">
            <form
              data-testid="mark-staff-att-form"
              onSubmit={(e) => void handleMarkStaff(e)}
              className="rounded-xl border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/50 p-4 space-y-3"
            >
              <h2 className="text-sm font-semibold">Mark Staff Attendance</h2>
              <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-3">
                <div>
                  <label htmlFor="staff-emp" className="block text-xs font-medium mb-1">Employee</label>
                  <select
                    id="staff-emp"
                    required
                    value={staffEmpId}
                    onChange={(e) => setStaffEmpId(e.target.value)}
                    className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm"
                  >
                    <option value="">-- Select Employee --</option>
                    {employees.map((emp) => (
                      <option key={emp.employeeId} value={emp.employeeId}>
                        {emp.employeeCode} — {emp.nameEn}
                      </option>
                    ))}
                  </select>
                </div>
                <div>
                  <label htmlFor="staff-date" className="block text-xs font-medium mb-1">Date</label>
                  <input
                    id="staff-date"
                    type="date"
                    required
                    value={staffDate}
                    onChange={(e) => setStaffDate(e.target.value)}
                    className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm"
                  />
                </div>
                <div>
                  <label htmlFor="staff-status" className="block text-xs font-medium mb-1">Status</label>
                  <select
                    id="staff-status"
                    value={staffStatus}
                    onChange={(e) => setStaffStatus(e.target.value)}
                    className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm"
                  >
                    <option value="Present">Present</option>
                    <option value="Late">Late</option>
                    <option value="HalfDay">HalfDay</option>
                    <option value="OnLeave">OnLeave</option>
                    <option value="Absent">Absent</option>
                  </select>
                </div>
                <div>
                  <label htmlFor="staff-remarks" className="block text-xs font-medium mb-1">Remarks (Optional)</label>
                  <input
                    id="staff-remarks"
                    value={staffRemarks}
                    onChange={(e) => setStaffRemarks(e.target.value)}
                    className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm"
                  />
                </div>
              </div>
              <button
                type="submit"
                disabled={busy || !staffEmpId}
                data-testid="mark-staff-att-submit"
                className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white hover:bg-blue-800 disabled:opacity-50"
              >
                Save Staff Attendance
              </button>
            </form>

            <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
              {(attOverview?.staffRecords ?? []).map((sr) => (
                <div key={sr.recordId} data-testid="staff-att-row" className="rounded-lg border border-slate-200 dark:border-slate-800 p-3 text-sm">
                  <div className="flex items-center justify-between gap-2">
                    <span className="font-semibold">{sr.employeeCode} · {sr.employeeNameEn}</span>
                    <span className="rounded-full bg-slate-100 dark:bg-slate-800 px-2 py-0.5 text-xs">{sr.status}</span>
                  </div>
                  <div className="text-xs text-slate-600 dark:text-slate-400 mt-1">{sr.attendanceDate} {sr.remarks ? `· ${sr.remarks}` : ''}</div>
                </div>
              ))}
            </div>
          </div>
        )}
      </section>
    </div>
  );
}
