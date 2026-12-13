import { useCallback, useEffect, useMemo, useState } from 'react';
import { Link } from 'react-router-dom';
import {
  Award,
  Bell,
  BookOpen,
  Bus,
  CalendarCheck2,
  CheckCircle2,
  Clock,
  CreditCard,
  FileBadge2,
  MessageSquare,
  TrendingUp,
  UserCheck,
} from 'lucide-react';
import {
  type ApiClientError,
  erpApi,
  formatCurrencyBdt,
  localizeDigits,
  type ParentPortalWorkspaceDto,
  type PayStudentFeeFromPortalResponse,
  type PortalTermResultDto,
} from '@sms/shared';
import { toApiError, useApp } from '../context/AppContext';
import { ErrorBanner } from './ErrorBanner';

type PortalTab = 'routine' | 'exams' | 'results' | 'fees' | 'notices' | 'homework' | 'messages';

function AcademicGrowthChart({
  termResults,
  isBn,
}: {
  termResults: PortalTermResultDto[];
  isBn: boolean;
}) {
  const [hoveredTermId, setHoveredTermId] = useState<string | null>(null);

  if (termResults.length === 0) {
    return (
      <p className="text-sm text-slate-600 dark:text-slate-300">
        {isBn ? 'গ্রোথ চার্ট দেখানোর মতো পর্যাপ্ত পরীক্ষার ফলাফল এখনো প্রকাশিত হয়নি।' : 'No published term results yet to plot academic growth.'}
      </p>
    );
  }

  const width = 620;
  const height = 210;
  const gridLeft = 48;
  const gridRight = width - 28;
  const padX = 112;
  const padYTop = 28;
  const padYBottom = 30;
  const plotW = width - padX * 2;
  const plotH = height - padYTop - padYBottom;

  const points = termResults.map((term, idx) => {
    const x =
      termResults.length === 1
        ? padX + plotW / 2
        : padX + (idx / (termResults.length - 1)) * plotW;
    const clampedGpa = Math.max(0, Math.min(5, term.gpa));
    const y = padYTop + plotH - (clampedGpa / 5) * plotH;
    const pct = term.maxTotalMarks > 0 ? Math.round((term.totalMarks / term.maxTotalMarks) * 100) : 0;
    return { x, y, term, pct };
  });

  const polylinePoints = points.map((p) => `${p.x.toFixed(1)},${p.y.toFixed(1)}`).join(' ');
  const activePoint = points.find((p) => p.term.termId === hoveredTermId) ?? points[points.length - 1];

  return (
    <div
      data-testid="academic-growth-chart"
      className="rounded-lg border border-slate-200 dark:border-slate-800 bg-slate-50/70 dark:bg-slate-950/60 p-4 space-y-3"
    >
      <div className="flex items-center justify-between gap-2">
        <div className="flex items-center gap-2 text-sm font-semibold text-slate-900 dark:text-slate-100">
          <TrendingUp className="h-4 w-4 text-teal-700 dark:text-teal-400" aria-hidden="true" />
          <span>{isBn ? 'টার্ম-ভিত্তিক জিপিএ অগ্রগতি চার্ট (৫.০০ স্কেল)' : 'Term-by-Term GPA Growth Chart (5.00 Scale)'}</span>
        </div>
        <span className="text-xs erp-num text-slate-600 dark:text-slate-300">
          {isBn ? `মোট টার্ম: ${localizeDigits(termResults.length, 'bn')}` : `${termResults.length} Term(s)`}
        </span>
      </div>

      <div className="overflow-x-auto">
        <svg
          viewBox={`0 0 ${width} ${height}`}
          role="img"
          aria-label={isBn ? 'একাডেমিক অগ্রগতি চার্ট' : 'Academic GPA growth chart'}
          className="w-full min-w-[340px] max-w-[620px] h-auto"
        >
          {[0, 1, 2, 3, 4, 5].map((gpaTick) => {
            const y = padYTop + plotH - (gpaTick / 5) * plotH;
            return (
              <g key={gpaTick}>
                <line
                  x1={gridLeft}
                  y1={y}
                  x2={gridRight}
                  y2={y}
                  stroke="currentColor"
                  className="text-slate-200 dark:text-slate-800"
                  strokeDasharray="3 3"
                />
                <text
                  x={gridLeft - 8}
                  y={y + 4}
                  textAnchor="end"
                  className="fill-slate-500 dark:fill-slate-400 text-[10px] font-mono"
                >
                  {gpaTick}.0
                </text>
              </g>
            );
          })}

          {points.length > 1 && (
            <polyline
              fill="none"
              stroke="#0f766e"
              strokeWidth="3"
              strokeLinecap="round"
              strokeLinejoin="round"
              points={polylinePoints}
            />
          )}

          {points.map((p) => {
            const isHovered = hoveredTermId === p.term.termId;
            return (
              <g
                key={p.term.termId}
                tabIndex={0}
                onMouseEnter={() => setHoveredTermId(p.term.termId)}
                onMouseLeave={() => setHoveredTermId(null)}
                onFocus={() => setHoveredTermId(p.term.termId)}
                onBlur={() => setHoveredTermId(null)}
                className="cursor-pointer outline-none"
              >
                {isHovered && <circle cx={p.x} cy={p.y} r="10" fill="#0f766e" fillOpacity="0.18" />}
                <circle
                  cx={p.x}
                  cy={p.y}
                  r={isHovered ? '7' : '6'}
                  fill="#0f766e"
                  stroke="#ffffff"
                  strokeWidth="2"
                />
                <text
                  x={p.x}
                  y={p.y - 11}
                  textAnchor="middle"
                  className="fill-slate-800 dark:fill-slate-100 text-[11px] font-bold font-mono"
                >
                  {p.term.gpa.toFixed(2)} ({p.pct}%)
                </text>
                <text
                  x={p.x}
                  y={height - 4}
                  textAnchor="middle"
                  className="fill-slate-600 dark:fill-slate-300 text-[10px] font-medium"
                >
                  {isBn ? p.term.termNameBn : p.term.termNameEn}
                </text>
              </g>
            );
          })}
        </svg>
      </div>
      {activePoint && (
        <div
          data-testid="academic-growth-tooltip"
          className="flex flex-wrap items-center justify-between gap-2 rounded-md border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 px-3 py-2 text-xs"
        >
          <span className="font-semibold text-slate-900 dark:text-slate-100">
            {isBn ? activePoint.term.termNameBn : activePoint.term.termNameEn}
          </span>
          <span className="erp-num text-slate-600 dark:text-slate-300">
            GPA {activePoint.term.gpa.toFixed(2)} · {activePoint.term.letterGrade} · {activePoint.term.totalMarks}/{activePoint.term.maxTotalMarks} ({activePoint.pct}%)
          </span>
        </div>
      )}
    </div>
  );
}

export function ParentStudentPortalView({ role }: { role: 'GUARDIAN' | 'STUDENT' }) {
  const { apiBase, language, hasFeature } = useApp();
  const isBn = language === 'bn';
  const isGuardian = role === 'GUARDIAN';

  const [portal, setPortal] = useState<ParentPortalWorkspaceDto | null>(null);
  const [selectedStudentId, setSelectedStudentId] = useState<string>('');
  const [activeTab, setActiveTab] = useState<PortalTab>('routine');
  const [paymentMethod, setPaymentMethod] = useState<string>('bKash');
  const [payingId, setPayingId] = useState<string | null>(null);
  const [receipt, setReceipt] = useState<PayStudentFeeFromPortalResponse | null>(null);
  const [error, setError] = useState<ApiClientError | null>(null);
  const [leaveFrom, setLeaveFrom] = useState(() => new Date(Date.now() + 86400000).toISOString().slice(0, 10));
  const [leaveTo, setLeaveTo] = useState(() => new Date(Date.now() + 86400000).toISOString().slice(0, 10));
  const [leaveReason, setLeaveReason] = useState('');
  const [msgBody, setMsgBody] = useState('');
  const [opsBusy, setOpsBusy] = useState(false);

  const loadPortal = useCallback(async () => {
    setError(null);
    try {
      const data = isGuardian
        ? await erpApi.getParentPortal(apiBase)
        : await erpApi.getStudentPortal(apiBase);
      setPortal(data);
      setSelectedStudentId((prev) =>
        prev && data.children.some((c) => c.studentId === prev)
          ? prev
          : (data.children[0]?.studentId ?? ''),
      );
    } catch (err) {
      setError(toApiError(err));
    }
  }, [apiBase, isGuardian]);

  useEffect(() => {
    void loadPortal();
  }, [loadPortal]);

  const activeChild =
    portal?.children.find((c) => c.studentId === selectedStudentId) ?? portal?.children[0] ?? null;

  const canSeeAttendance = hasFeature(isGuardian ? 'guardian.attendance' : 'student.attendance');
  const canSeeClassRoutine = hasFeature(isGuardian ? 'guardian.class_routine' : 'student.class_routine');
  const canSeeExamRoutine = hasFeature(isGuardian ? 'guardian.exam_routine' : 'student.exam_routine');
  const canSeeResults =
    !portal?.resultsLocked &&
    hasFeature(isGuardian ? 'guardian.results' : 'student.results');
  const canSeeGrowth =
    canSeeResults &&
    hasFeature(isGuardian ? 'guardian.growth_chart' : 'student.growth_chart');
  const canSeeFees = hasFeature(isGuardian ? 'guardian.fees_view' : 'student.fees_view');
  const canPayFees =
    isGuardian &&
    canSeeFees &&
    !portal?.feesPayLocked &&
    hasFeature('guardian.fees_pay');
  const canSeeNotices = hasFeature(isGuardian ? 'guardian.notices' : 'student.notices');
  const canSeeChatbot = hasFeature(isGuardian ? 'guardian.chatbot' : 'student.chatbot');

  const handlePayFee = async (scheduleId: string, remainingDue: number) => {
    if (!canPayFees || remainingDue <= 0) return;
    setPayingId(scheduleId);
    setError(null);
    try {
      const res = await erpApi.payFeeFromParentPortal(
        { feeScheduleId: scheduleId, amount: remainingDue, paymentMethod },
        apiBase,
      );
      setReceipt(res);
      await loadPortal();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setPayingId(null);
    }
  };

  const handleSubmitHomework = async (assignmentId: string) => {
    if (!activeChild) return;
    setOpsBusy(true);
    setError(null);
    try {
      await erpApi.submitHomework(assignmentId, { studentId: activeChild.studentId, submissionNote: 'Completed' }, apiBase);
      await loadPortal();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setOpsBusy(false);
    }
  };

  const handleApplyChildLeave = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!activeChild || !leaveReason.trim()) return;
    setOpsBusy(true);
    setError(null);
    try {
      await erpApi.createStudentLeave(
        { studentId: activeChild.studentId, fromDate: leaveFrom, toDate: leaveTo, reason: leaveReason },
        apiBase,
      );
      setLeaveReason('');
      await loadPortal();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setOpsBusy(false);
    }
  };

  const handleSendDirectMessage = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!activeChild || !msgBody.trim()) return;
    setOpsBusy(true);
    setError(null);
    try {
      await erpApi.sendDirectMessage({ studentId: activeChild.studentId, messageBody: msgBody }, apiBase);
      setMsgBody('');
      await loadPortal();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setOpsBusy(false);
    }
  };

  const totalPaid = activeChild?.feeSchedules.reduce((s, f) => s + f.paidAmount, 0) ?? 0;
  const totalDue = activeChild?.feeSchedules.reduce((s, f) => s + f.remainingDue, 0) ?? 0;
  const latestResult =
    activeChild && activeChild.termResults.length > 0
      ? activeChild.termResults[activeChild.termResults.length - 1]
      : null;

  const tabs = useMemo<Array<{ id: PortalTab; labelEn: string; labelBn: string }>>(
    () => [
      ...(canSeeClassRoutine ? [{ id: 'routine' as const, labelEn: 'Class Routine', labelBn: 'ক্লাস রুটিন' }] : []),
      ...(canSeeExamRoutine ? [{ id: 'exams' as const, labelEn: 'Exam Routine', labelBn: 'পরীক্ষার রুটিন' }] : []),
      ...(canSeeResults
        ? [{
            id: 'results' as const,
            labelEn: canSeeGrowth ? 'Results & Growth' : 'Results',
            labelBn: canSeeGrowth ? 'ফলাফল ও গ্রোথ' : 'ফলাফল',
          }]
        : []),
      ...(canSeeFees
        ? [{
            id: 'fees' as const,
            labelEn: canPayFees ? 'Fees & Pay' : 'Fees',
            labelBn: canPayFees ? 'ফি ও পরিশোধ' : 'ফি অবস্থা',
          }]
        : []),
      ...(canSeeNotices ? [{ id: 'notices' as const, labelEn: 'Notices', labelBn: 'নোটিশসমূহ' }] : []),
      ...(canSeeClassRoutine || canSeeAttendance
        ? [{ id: 'homework' as const, labelEn: 'Homework & Leave', labelBn: 'বাড়ির কাজ ও ছুটি' }]
        : []),
      ...(canSeeNotices ? [{ id: 'messages' as const, labelEn: 'Messages', labelBn: 'বার্তা' }] : []),
    ],
    [canPayFees, canSeeAttendance, canSeeClassRoutine, canSeeExamRoutine, canSeeFees, canSeeGrowth, canSeeNotices, canSeeResults],
  );

  useEffect(() => {
    if (tabs.length > 0 && !tabs.some((tab) => tab.id === activeTab)) {
      setActiveTab(tabs[0].id);
    }
  }, [activeTab, tabs]);

  const kpiGridColsClass = (() => {
    const count = 1 + (canSeeAttendance ? 1 : 0) + (canSeeResults ? 1 : 0) + (canSeeFees ? 1 : 0);
    if (count === 1) return 'grid-cols-1';
    if (count === 2) return 'grid-cols-1 sm:grid-cols-2';
    if (count === 3) return 'grid-cols-1 sm:grid-cols-2 lg:grid-cols-3';
    return 'grid-cols-1 sm:grid-cols-2 lg:grid-cols-4';
  })();

  return (
    <div data-testid="parent-student-portal" className="space-y-5">
      <div data-testid="role-portal-dashboard" className="space-y-5">
        <ErrorBanner error={error} onRetry={() => void loadPortal()} />

        {portal && isGuardian && portal.children.length > 1 && hasFeature('guardian.child_switcher') && (
          <div className="flex flex-wrap items-center gap-2 rounded-lg border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-3">
            <span className="text-xs font-semibold text-slate-600 dark:text-slate-300 px-1">
              {isBn ? 'সন্তান নির্বাচন করুন:' : 'Select Child:'}
            </span>
            {portal.children.map((child) => (
              <button
                key={child.studentId}
                type="button"
                data-testid={`child-switcher-${child.studentCode}`}
                onClick={() => setSelectedStudentId(child.studentId)}
                className={`erp-btn-tap rounded-md px-3 py-1.5 text-xs sm:text-sm font-semibold transition-colors ${
                  activeChild?.studentId === child.studentId
                    ? 'bg-teal-700 text-white'
                    : 'bg-slate-100 dark:bg-slate-800 text-slate-700 dark:text-slate-200 hover:bg-slate-200 dark:hover:bg-slate-700'
                }`}
              >
                {isBn ? child.nameBn : child.nameEn} ({child.classNameEn})
              </button>
            ))}
          </div>
        )}

        {activeChild ? (
          <>
            <div className={`grid ${kpiGridColsClass} gap-4`}>
              <div className="erp-card p-5 space-y-1.5">
                <div className="flex items-center gap-2 text-xs font-medium text-slate-600 dark:text-slate-300">
                  <span className="flex h-7 w-7 items-center justify-center rounded-md bg-teal-50 dark:bg-teal-950/60 text-teal-700 dark:text-teal-300">
                    <UserCheck className="h-4 w-4" aria-hidden="true" />
                  </span>
                  <span>{isBn ? 'শিক্ষার্থীর তথ্য' : 'Student Profile'}</span>
                </div>
                <div className="text-base font-bold text-slate-900 dark:text-slate-100">
                  {isBn ? activeChild.nameBn : activeChild.nameEn}
                </div>
                <div className="text-xs text-slate-600 dark:text-slate-300">
                  {isBn ? activeChild.classNameBn : activeChild.classNameEn} · {activeChild.sectionName} ·{' '}
                  {isBn ? `রোল ${localizeDigits(activeChild.rollNumber, 'bn')}` : `Roll ${activeChild.rollNumber}`}
                </div>
                <a
                  href={erpApi.getStudentIdCardPdfUrl(activeChild.studentId, apiBase)}
                  target="_blank"
                  rel="noreferrer"
                  data-testid="download-student-id-card-btn"
                  className="inline-flex items-center gap-1 text-xs font-semibold text-teal-700 dark:text-teal-300 hover:underline pt-1"
                >
                  <FileBadge2 className="h-3.5 w-3.5" aria-hidden="true" />
                  <span>{isBn ? 'আইডি কার্ড PDF' : 'Student ID Card PDF'}</span>
                </a>
              </div>

              {canSeeAttendance && (() => {
                const clampedPct = Math.max(0, Math.min(100, activeChild.attendancePercent));
                const r = 14;
                const circ = 2 * Math.PI * r;
                const dashOffset = circ - (clampedPct / 100) * circ;
                return (
                  <div data-testid="kpi-portal-attendance" className="erp-card p-5 space-y-1.5">
                    <div className="flex items-center justify-between gap-2">
                      <div className="flex items-center gap-2 text-xs font-medium text-slate-600 dark:text-slate-300">
                        <span className="flex h-7 w-7 items-center justify-center rounded-md bg-emerald-50 dark:bg-emerald-950/60 text-emerald-700 dark:text-emerald-300">
                          <CalendarCheck2 className="h-4 w-4" aria-hidden="true" />
                        </span>
                        <span>{isBn ? 'উপস্থিতির হার' : 'Attendance Rate'}</span>
                      </div>
                      <svg width="36" height="36" viewBox="0 0 36 36" aria-hidden="true" className="shrink-0 -rotate-90">
                        <circle cx="18" cy="18" r={r} fill="none" stroke="currentColor" strokeWidth="4" className="text-slate-200 dark:text-slate-800" />
                        <circle
                          cx="18"
                          cy="18"
                          r={r}
                          fill="none"
                          stroke="#0f766e"
                          strokeWidth="4"
                          strokeDasharray={circ}
                          strokeDashoffset={dashOffset}
                          strokeLinecap="round"
                        />
                      </svg>
                    </div>
                    <div className="text-xl font-bold erp-num text-slate-900 dark:text-slate-100">
                      {localizeDigits(activeChild.attendancePercent.toFixed(1), language)}%
                    </div>
                    <div className="text-xs erp-num text-slate-600 dark:text-slate-300">
                      {isBn
                        ? `উপস্থিত ${localizeDigits(activeChild.presentDays, 'bn')} · দেরি ${localizeDigits(activeChild.lateDays, 'bn')} · অনুপস্থিত ${localizeDigits(activeChild.absentDays, 'bn')}`
                        : `${activeChild.presentDays} present · ${activeChild.lateDays} late · ${activeChild.absentDays} absent`}
                    </div>
                  </div>
                );
              })()}

              {canSeeResults && (
                <div data-testid="kpi-portal-gpa" className="erp-card p-5 space-y-1.5">
                  <div className="flex items-center gap-2 text-xs font-medium text-slate-600 dark:text-slate-300">
                    <span className="flex h-7 w-7 items-center justify-center rounded-md bg-amber-50 dark:bg-amber-950/60 text-amber-700 dark:text-amber-300">
                      <Award className="h-4 w-4" aria-hidden="true" />
                    </span>
                    <span>{isBn ? 'সর্বশেষ ফলাফল' : 'Latest Term GPA'}</span>
                  </div>
                  <div className="text-xl font-bold erp-num text-slate-900 dark:text-slate-100">
                    {latestResult ? `${latestResult.gpa.toFixed(2)} (${latestResult.letterGrade})` : '—'}
                  </div>
                  <div className="text-xs text-slate-600 dark:text-slate-300">
                    {latestResult ? (isBn ? latestResult.termNameBn : latestResult.termNameEn) : isBn ? 'ফলাফল অপেক্ষমাণ' : 'Awaiting publication'}
                  </div>
                </div>
              )}

              {canSeeFees && (
                <div data-testid="kpi-portal-fees" className="erp-card p-5 space-y-1.5">
                  <div className="flex items-center gap-2 text-xs font-medium text-slate-600 dark:text-slate-300">
                    <span className="flex h-7 w-7 items-center justify-center rounded-md bg-indigo-50 dark:bg-indigo-950/60 text-indigo-700 dark:text-indigo-300">
                      <CreditCard className="h-4 w-4" aria-hidden="true" />
                    </span>
                    <span>{isBn ? 'বকেয়া / পরিশোধিত ফি' : 'Fee Balance'}</span>
                  </div>
                  <div className="text-xl font-bold font-mono erp-num text-slate-900 dark:text-slate-100">
                    {formatCurrencyBdt(totalDue, language)}
                  </div>
                  <div className="text-xs text-emerald-700 dark:text-emerald-300 font-medium">
                    {isBn ? 'পরিশোধিত:' : 'Paid:'} {formatCurrencyBdt(totalPaid, language)}
                  </div>
                </div>
              )}
            </div>

            {activeChild.transportAssignment && (
              <div
                data-testid="portal-transport-card"
                className="flex flex-wrap items-center justify-between gap-3 rounded-lg border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 px-4 py-3 text-xs"
              >
                <div className="flex items-center gap-2.5">
                  <span className="flex h-7 w-7 items-center justify-center rounded-md bg-amber-50 dark:bg-amber-950/60 text-amber-700 dark:text-amber-300">
                    <Bus className="h-4 w-4" aria-hidden="true" />
                  </span>
                  <div>
                    <div className="font-bold text-slate-900 dark:text-slate-100">
                      {isBn ? 'স্কুল বাস রুট ও স্টপেজ' : 'Assigned School Bus & Stop'}
                    </div>
                    <div className="text-slate-600 dark:text-slate-300 erp-num">
                      {activeChild.transportAssignment.routeNameEn} · {activeChild.transportAssignment.stopNameEn} ({activeChild.transportAssignment.vehicleCode})
                    </div>
                  </div>
                </div>
                <div className="erp-num font-mono text-slate-700 dark:text-slate-200">
                  {isBn ? 'পিকআপ:' : 'Pickup:'} {activeChild.transportAssignment.pickupTime} · {isBn ? 'ড্রপ:' : 'Drop:'} {activeChild.transportAssignment.dropoffTime}
                </div>
              </div>
            )}

            {((canSeeClassRoutine && activeChild.classRoutine.length > 0) ||
              (canSeeExamRoutine && activeChild.examRoutine.length > 0)) && (
              <div
                data-testid="portal-next-up-strip"
                className="flex flex-wrap items-center gap-3 rounded-lg border border-teal-200 dark:border-teal-900/60 bg-teal-50/70 dark:bg-teal-950/20 px-4 py-2.5 text-xs"
              >
                <span className="font-bold uppercase tracking-wider text-teal-800 dark:text-teal-300">
                  {isBn ? 'পরবর্তী সূচি:' : 'Next Up:'}
                </span>
                {canSeeClassRoutine && activeChild.classRoutine[0] && (
                  <span className="text-slate-700 dark:text-slate-200 erp-num">
                    {isBn ? 'ক্লাস:' : 'Class:'}{' '}
                    <strong>{isBn ? activeChild.classRoutine[0].subjectNameBn : activeChild.classRoutine[0].subjectNameEn}</strong>{' '}
                    ({activeChild.classRoutine[0].dayOfWeek} · {activeChild.classRoutine[0].startTime}–{activeChild.classRoutine[0].endTime})
                  </span>
                )}
                {canSeeExamRoutine && activeChild.examRoutine[0] && (
                  <span className="text-slate-700 dark:text-slate-200 erp-num">
                    {isBn ? 'পরীক্ষা:' : 'Exam:'}{' '}
                    <strong>{isBn ? activeChild.examRoutine[0].subjectNameBn : activeChild.examRoutine[0].subjectNameEn}</strong>{' '}
                    ({activeChild.examRoutine[0].examDate} · {activeChild.examRoutine[0].startTime})
                  </span>
                )}
              </div>
            )}

            {tabs.length > 0 && (
              <div className="erp-card overflow-hidden">
              <div
                role="tablist"
                aria-label={isBn ? 'পোর্টাল সেকশন' : 'Portal sections'}
                className="flex flex-wrap gap-1.5 border-b border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/60 p-2.5"
              >
                {tabs.map((tab) => (
                  <button
                    key={tab.id}
                    type="button"
                    role="tab"
                    aria-selected={activeTab === tab.id}
                    data-testid={`tab-portal-${tab.id}`}
                    onClick={() => setActiveTab(tab.id)}
                    className={`erp-btn-tap min-h-[40px] rounded-md px-3.5 py-2 text-xs sm:text-sm font-semibold transition-colors ${
                      activeTab === tab.id
                        ? 'bg-teal-700 text-white shadow-card'
                        : 'text-slate-700 dark:text-slate-200 hover:bg-slate-200/70 dark:hover:bg-slate-800'
                    }`}
                  >
                    {isBn ? tab.labelBn : tab.labelEn}
                  </button>
                ))}
              </div>

              <div className="p-5 space-y-4">
                {activeTab === 'routine' && canSeeClassRoutine && (
                  <div className="space-y-3">
                    <div className="flex items-center gap-2 text-sm font-semibold">
                      <Clock className="h-4 w-4 text-teal-700 dark:text-teal-400" aria-hidden="true" />
                      <span>{isBn ? 'সাপ্তাহিক ক্লাস রুটিন' : 'Weekly Class Routine'}</span>
                    </div>
                    {activeChild.classRoutine.length === 0 ? (
                      <p className="text-sm text-slate-600 dark:text-slate-300">
                        {isBn ? 'ক্লাস রুটিন এখনো প্রকাশ করা হয়নি।' : 'No class routine slots published yet.'}
                      </p>
                    ) : (
                      <div className="overflow-x-auto">
                        <table className="w-full text-left text-xs sm:text-sm border-collapse">
                          <thead>
                            <tr className="border-b border-slate-200 dark:border-slate-800 text-slate-600 dark:text-slate-300">
                              <th className="py-2 pr-3">{isBn ? 'বার' : 'Day'}</th>
                              <th className="py-2 pr-3">{isBn ? 'পিরিয়ড' : 'Period'}</th>
                              <th className="py-2 pr-3">{isBn ? 'সময়' : 'Time'}</th>
                              <th className="py-2 pr-3">{isBn ? 'বিষয়' : 'Subject'}</th>
                              <th className="py-2 pr-3">{isBn ? 'কক্ষ' : 'Room'}</th>
                              <th className="py-2">{isBn ? 'শিক্ষক' : 'Teacher'}</th>
                            </tr>
                          </thead>
                          <tbody>
                            {activeChild.classRoutine.map((slot, i) => (
                              <tr key={`${slot.dayOfWeek}-${slot.periodNo}-${i}`} className="border-b border-slate-100 dark:border-slate-800/60">
                                <td className="py-2 pr-3 font-medium">{slot.dayOfWeek}</td>
                                <td className="py-2 pr-3 font-mono">{localizeDigits(slot.periodNo, language)}</td>
                                <td className="py-2 pr-3 font-mono whitespace-nowrap">{slot.startTime} – {slot.endTime}</td>
                                <td className="py-2 pr-3 font-semibold">{isBn ? slot.subjectNameBn : slot.subjectNameEn}</td>
                                <td className="py-2 pr-3 font-mono">{slot.classroomCode}</td>
                                <td className="py-2">{slot.teacherNameEn}</td>
                              </tr>
                            ))}
                          </tbody>
                        </table>
                      </div>
                    )}
                  </div>
                )}

                {activeTab === 'exams' && canSeeExamRoutine && (
                  <div className="space-y-3">
                    <div className="flex items-center gap-2 text-sm font-semibold">
                      <BookOpen className="h-4 w-4 text-blue-600 dark:text-blue-400" aria-hidden="true" />
                      <span>{isBn ? 'পরীক্ষার রুটিন' : 'Upcoming Exam Routine'}</span>
                    </div>
                    {activeChild.examRoutine.length === 0 ? (
                      <p className="text-sm text-slate-600 dark:text-slate-300">
                        {isBn ? 'পরীক্ষার রুটিন এখনো প্রকাশিত হয়নি।' : 'No exam routine entries published yet.'}
                      </p>
                    ) : (
                      <div className="overflow-x-auto">
                        <table className="w-full text-left text-xs sm:text-sm border-collapse">
                          <thead>
                            <tr className="border-b border-slate-200 dark:border-slate-800 text-slate-600 dark:text-slate-300">
                              <th className="py-2 pr-3">{isBn ? 'পরীক্ষা' : 'Term'}</th>
                              <th className="py-2 pr-3">{isBn ? 'বিষয়' : 'Subject'}</th>
                              <th className="py-2 pr-3">{isBn ? 'তারিখ' : 'Date'}</th>
                              <th className="py-2 pr-3">{isBn ? 'সময়' : 'Start Time'}</th>
                              <th className="py-2">{isBn ? 'হল / কক্ষ' : 'Room'}</th>
                            </tr>
                          </thead>
                          <tbody>
                            {activeChild.examRoutine.map((item, i) => (
                              <tr key={`${item.examDate}-${item.subjectNameEn}-${i}`} className="border-b border-slate-100 dark:border-slate-800/60">
                                <td className="py-2 pr-3 font-medium">{isBn ? item.termNameBn : item.termNameEn}</td>
                                <td className="py-2 pr-3 font-semibold">{isBn ? item.subjectNameBn : item.subjectNameEn}</td>
                                <td className="py-2 pr-3 font-mono">{item.examDate}</td>
                                <td className="py-2 pr-3 font-mono">{item.startTime}</td>
                                <td className="py-2 font-mono">{item.roomCode}</td>
                              </tr>
                            ))}
                          </tbody>
                        </table>
                      </div>
                    )}
                  </div>
                )}

                {activeTab === 'results' && canSeeResults && (
                  <div className="space-y-4">
                    {canSeeGrowth && (
                      <AcademicGrowthChart termResults={activeChild.termResults} isBn={isBn} />
                    )}
                    {activeChild.termResults.map((term) => (
                      <div
                        key={term.termId}
                        className="rounded-xl border border-slate-200 dark:border-slate-800 p-4 space-y-3"
                      >
                        <div className="flex flex-wrap items-center justify-between gap-2">
                          <h3 className="font-bold text-sm sm:text-base">
                            {isBn ? term.termNameBn : term.termNameEn}
                          </h3>
                          <div className="flex items-center gap-2 text-xs sm:text-sm font-mono">
                            <span className="rounded bg-blue-100 dark:bg-blue-950/60 px-2.5 py-1 font-semibold text-blue-800 dark:text-blue-200">
                              GPA {term.gpa.toFixed(2)} · {term.letterGrade}
                            </span>
                            <span className="text-slate-600 dark:text-slate-300">
                              {term.totalMarks}/{term.maxTotalMarks}
                            </span>
                          </div>
                        </div>
                        <div className="overflow-x-auto">
                          <table className="w-full text-left text-xs sm:text-sm border-collapse">
                            <thead>
                              <tr className="border-b border-slate-200 dark:border-slate-800 text-slate-600 dark:text-slate-300">
                                <th className="py-1.5 pr-3">{isBn ? 'কোড' : 'Code'}</th>
                                <th className="py-1.5 pr-3">{isBn ? 'বিষয়' : 'Subject'}</th>
                                <th className="py-1.5 pr-3">{isBn ? 'নম্বর' : 'Marks'}</th>
                                <th className="py-1.5 pr-3">{isBn ? 'গ্রেড' : 'Grade'}</th>
                                <th className="py-1.5">{isBn ? 'জিপি' : 'GP'}</th>
                              </tr>
                            </thead>
                            <tbody>
                              {term.subjects.map((sub) => (
                                <tr key={sub.subjectCode} className="border-b border-slate-100 dark:border-slate-800/60">
                                  <td className="py-1.5 pr-3 font-mono">{sub.subjectCode}</td>
                                  <td className="py-1.5 pr-3 font-medium">{isBn ? sub.subjectNameBn : sub.subjectNameEn}</td>
                                  <td className="py-1.5 pr-3 font-mono">{sub.marksObtained} / {sub.maxMarks}</td>
                                  <td className="py-1.5 pr-3 font-semibold">{sub.letterGrade}</td>
                                  <td className="py-1.5 font-mono">{sub.gradePoint.toFixed(2)}</td>
                                </tr>
                              ))}
                            </tbody>
                          </table>
                        </div>
                      </div>
                    ))}
                  </div>
                )}

                {activeTab === 'fees' && canSeeFees && (
                  <div className="space-y-4">
                    {receipt && canPayFees && (
                      <div
                        data-testid="parent-payment-receipt"
                        className="rounded-xl border border-emerald-400 bg-emerald-50 dark:bg-emerald-950/40 p-4 flex flex-wrap items-center justify-between gap-2 text-xs sm:text-sm text-emerald-950 dark:text-emerald-100"
                      >
                        <div className="flex items-center gap-2">
                          <CheckCircle2 className="h-5 w-5 text-emerald-700 dark:text-emerald-300" aria-hidden="true" />
                          <span>
                            {isBn
                              ? `পেমেন্ট সফল! রসিদ: ${receipt.receiptNumber} · পরিমাণ: ${formatCurrencyBdt(receipt.paidAmount, 'bn')}`
                              : `Payment recorded! Receipt ${receipt.receiptNumber} · Paid ${formatCurrencyBdt(receipt.paidAmount, 'en')} (live in Accounts ledger).`}
                          </span>
                        </div>
                        <span className="font-mono font-bold">{receipt.status}</span>
                      </div>
                    )}

                    {canPayFees && (
                      <div className="flex flex-wrap items-center gap-3 text-xs sm:text-sm">
                        <label htmlFor="portal-pay-method" className="font-semibold">
                          {isBn ? 'পেমেন্ট মাধ্যম:' : 'Payment Channel:'}
                        </label>
                        <select
                          id="portal-pay-method"
                          data-testid="portal-pay-method"
                          value={paymentMethod}
                          onChange={(e) => setPaymentMethod(e.target.value)}
                          className="rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-1.5 text-xs sm:text-sm"
                        >
                          <option value="bKash">bKash (Simulated)</option>
                          <option value="Nagad">Nagad (Simulated)</option>
                          <option value="Card">Visa / Mastercard</option>
                          <option value="Bank">Bank Transfer</option>
                        </select>
                      </div>
                    )}

                    <div className="overflow-x-auto">
                      <table className="w-full text-left text-xs sm:text-sm border-collapse">
                        <thead>
                          <tr className="border-b border-slate-200 dark:border-slate-800 text-slate-600 dark:text-slate-300">
                            <th className="py-2 pr-3">{isBn ? 'ফি বিবরণ' : 'Fee Type'}</th>
                            <th className="py-2 pr-3">{isBn ? 'মাস' : 'Period'}</th>
                            <th className="py-2 pr-3">{isBn ? 'মোট' : 'Net'}</th>
                            <th className="py-2 pr-3">{isBn ? 'বকেয়া' : 'Due'}</th>
                            <th className="py-2 pr-3">{isBn ? 'অবস্থা' : 'Status'}</th>
                            {canPayFees && <th className="py-2">{isBn ? 'অ্যাকশন' : 'Action'}</th>}
                          </tr>
                        </thead>
                        <tbody>
                          {activeChild.feeSchedules.map((fee) => (
                            <tr key={fee.scheduleId} className="border-b border-slate-100 dark:border-slate-800/60">
                              <td className="py-2.5 pr-3 font-semibold">
                                {(() => {
                                  const map: Record<string, [string, string]> = {
                                    MONTHLY_TUITION: ['Monthly Tuition', 'মাসিক বেতন'],
                                    BOARD_EXAM: ['Board Exam Fee', 'বোর্ড পরীক্ষার ফি'],
                                    EXAM_FEE: ['Exam Fee', 'পরীক্ষার ফি'],
                                    ADMISSION: ['Admission Fee', 'ভর্তি ফি'],
                                    TRANSPORT: ['Transport Fee', 'পরিবহন ফি'],
                                  };
                                  const entry = map[fee.feeType.toUpperCase()];
                                  return entry ? (isBn ? entry[1] : entry[0]) : fee.feeType.replace(/_/g, ' ');
                                })()}
                              </td>
                              <td className="py-2.5 pr-3 font-mono">{fee.billingYearMonth}</td>
                              <td className="py-2.5 pr-3 font-mono">{formatCurrencyBdt(fee.netAmount, language)}</td>
                              <td className="py-2.5 pr-3 font-mono font-semibold">{formatCurrencyBdt(fee.remainingDue, language)}</td>
                              <td className="py-2.5 pr-3">
                                <span
                                  className={`rounded-md px-2 py-0.5 text-[11px] font-semibold ${
                                    fee.remainingDue <= 0
                                      ? 'bg-emerald-100 text-emerald-900 dark:bg-emerald-950/60 dark:text-emerald-200'
                                      : 'bg-amber-100 text-amber-900 dark:bg-amber-950/60 dark:text-amber-200'
                                  }`}
                                >
                                  {fee.status}
                                </span>
                              </td>
                              {canPayFees && (
                                <td className="py-2.5">
                                  {fee.remainingDue > 0 ? (
                                    <button
                                      type="button"
                                      data-testid={`pay-fee-btn-${fee.scheduleId}`}
                                      disabled={payingId === fee.scheduleId}
                                      onClick={() => void handlePayFee(fee.scheduleId, fee.remainingDue)}
                                      className="rounded-lg bg-emerald-700 px-3 py-1.5 text-xs font-semibold text-white hover:bg-emerald-800 disabled:opacity-50 disabled:cursor-not-allowed"
                                    >
                                      {payingId === fee.scheduleId
                                        ? isBn ? 'প্রক্রিয়াকরণ...' : 'Processing...'
                                        : isBn ? 'এখনই পরিশোধ করুন' : 'Pay Fee Now'}
                                    </button>
                                  ) : (
                                    <span className="text-xs text-emerald-700 dark:text-emerald-300 font-medium">
                                      {isBn ? 'পরিশোধিত' : 'Settled'}
                                    </span>
                                  )}
                                </td>
                              )}
                            </tr>
                          ))}
                        </tbody>
                      </table>
                    </div>
                  </div>
                )}

                {activeTab === 'notices' && canSeeNotices && portal && (
                  <div className="space-y-4">
                    <div className="flex items-center justify-between gap-2">
                      <div className="flex items-center gap-2 text-sm font-semibold">
                        <Bell className="h-4 w-4 text-blue-600 dark:text-blue-400" aria-hidden="true" />
                        <span>{isBn ? 'প্রকাশিত নোটিশসমূহ' : 'Visible Notices'}</span>
                      </div>
                      <Link
                        to="/comms"
                        className="text-xs sm:text-sm font-semibold text-blue-700 dark:text-blue-300 hover:underline"
                      >
                        {canSeeChatbot
                          ? (isBn ? 'নোটিশ ও চ্যাটবট খুলুন' : 'Open Notices & Assistant')
                          : (isBn ? 'নোটিশ খুলুন' : 'Open Notices')}
                      </Link>
                    </div>
                    {portal.visibleNotices.length === 0 ? (
                      <p className="text-sm text-slate-600 dark:text-slate-300">
                        {isBn ? 'এই মুহূর্তে কোনো সক্রিয় নোটিশ নেই।' : 'No active notices for your role right now.'}
                      </p>
                    ) : (
                      <div className="space-y-2.5">
                        {portal.visibleNotices.map((n) => (
                          <div key={n.id} className="rounded-xl border border-slate-200 dark:border-slate-800 p-3.5 text-sm">
                            <div className="font-semibold">{isBn ? n.titleBn : n.titleEn}</div>
                            <div className="text-xs sm:text-sm text-slate-600 dark:text-slate-300 mt-1">
                              {isBn ? n.bodyBn : n.bodyEn}
                            </div>
                          </div>
                        ))}
                      </div>
                    )}
                  </div>
                )}

                {activeTab === 'homework' && (canSeeClassRoutine || canSeeAttendance) && (
                  <div className="grid grid-cols-1 lg:grid-cols-12 gap-5">
                    <div className="lg:col-span-6 space-y-3">
                      <div className="text-sm font-semibold">{isBn ? 'বাড়ির কাজসমূহ' : 'Assigned Homework'}</div>
                      {(activeChild.homework ?? []).length === 0 ? (
                        <p className="text-xs text-slate-600 dark:text-slate-400">{isBn ? 'কোনো বাড়ির কাজ নেই।' : 'No homework assigned yet.'}</p>
                      ) : (
                        <div className="space-y-2.5">
                          {(activeChild.homework ?? []).map((hw) => (
                            <div key={hw.assignmentId} className="rounded-md border border-slate-200 dark:border-slate-800 p-3 flex items-start justify-between gap-2">
                              <div>
                                <div className="text-sm font-semibold">{isBn ? hw.titleBn : hw.titleEn}</div>
                                <div className="text-xs text-slate-600 dark:text-slate-400">{hw.subjectNameEn} · Due {hw.dueDate}</div>
                                <p className="text-xs text-slate-600 dark:text-slate-300 mt-1">{hw.instructions}</p>
                              </div>
                              <div className="shrink-0">
                                {hw.submissionStatus === 'Submitted' ? (
                                  <span className="erp-badge bg-emerald-50 dark:bg-emerald-950/60 text-emerald-700 dark:text-emerald-300">
                                    {isBn ? 'জমা হয়েছে' : 'Submitted'}
                                  </span>
                                ) : (
                                  <button
                                    type="button"
                                    disabled={opsBusy}
                                    data-testid={`submit-homework-btn-${hw.assignmentId}`}
                                    onClick={() => void handleSubmitHomework(hw.assignmentId)}
                                    className="erp-btn-primary text-xs py-1 px-2.5 min-h-[32px]"
                                  >
                                    {isBn ? 'জমা দিন' : 'Mark Submitted'}
                                  </button>
                                )}
                              </div>
                            </div>
                          ))}
                        </div>
                      )}
                    </div>

                    <div className="lg:col-span-6 space-y-3">
                      <div className="text-sm font-semibold">{isBn ? 'ছুটির আবেদন' : 'Digital Child Leave Application'}</div>
                      <form onSubmit={(e) => void handleApplyChildLeave(e)} className="space-y-2.5" data-testid="child-leave-form">
                        <div className="grid grid-cols-2 gap-2.5">
                          <input type="date" aria-label="From date" required value={leaveFrom} onChange={(e) => setLeaveFrom(e.target.value)} className="erp-input" />
                          <input type="date" aria-label="To date" required value={leaveTo} onChange={(e) => setLeaveTo(e.target.value)} className="erp-input" />
                        </div>
                        <input
                          required
                          value={leaveReason}
                          onChange={(e) => setLeaveReason(e.target.value)}
                          placeholder={isBn ? 'ছুটির কারণ লিখুন' : 'Reason for leave'}
                          className="erp-input"
                        />
                        <button type="submit" disabled={opsBusy} className="erp-btn-primary text-xs">
                          {isBn ? 'ছুটির আবেদন পাঠান' : 'Submit Leave Application'}
                        </button>
                      </form>
                      <div className="space-y-1.5 pt-2">
                        {(activeChild.leaveApplications ?? []).map((lv) => (
                          <div key={lv.leaveId} className="rounded-md border border-slate-200 dark:border-slate-800 px-3 py-2 flex items-center justify-between text-xs">
                            <span>{lv.fromDate} → {lv.toDate} · {lv.reason}</span>
                            <span className="erp-badge bg-slate-100 dark:bg-slate-800">{lv.status}</span>
                          </div>
                        ))}
                      </div>
                    </div>
                  </div>
                )}

                {activeTab === 'messages' && canSeeNotices && (
                  <div className="space-y-4">
                    <div className="flex items-center gap-2 text-sm font-semibold">
                      <MessageSquare className="h-4 w-4 text-teal-700 dark:text-teal-300" aria-hidden="true" />
                      <span>{isBn ? 'শিক্ষক–অভিভাবক নিরাপদ বার্তা (জিরো-লিক)' : 'Teacher–Parent Direct Messages (Zero-Leak)'}</span>
                    </div>
                    <div className="space-y-2 max-h-60 overflow-y-auto">
                      {(activeChild.directMessages ?? []).length === 0 ? (
                        <p className="text-xs text-slate-600 dark:text-slate-400">{isBn ? 'এখনো কোনো বার্তা নেই।' : 'No messages yet.'}</p>
                      ) : (
                        (activeChild.directMessages ?? []).map((m) => (
                          <div key={m.messageId} className="rounded-md border border-slate-200 dark:border-slate-800 p-2.5 text-xs">
                            <div className="font-semibold text-slate-900 dark:text-slate-100">
                              {m.senderName} <span className="text-[11px] font-mono text-slate-600 dark:text-slate-400">({m.senderRole})</span>
                            </div>
                            <div className="text-slate-700 dark:text-slate-300 mt-0.5">{m.messageBody}</div>
                          </div>
                        ))
                      )}
                    </div>
                    <form onSubmit={(e) => void handleSendDirectMessage(e)} className="flex gap-2" data-testid="direct-message-form">
                      <input
                        required
                        value={msgBody}
                        onChange={(e) => setMsgBody(e.target.value)}
                        placeholder={isBn ? 'শিক্ষকের কাছে বার্তা লিখুন...' : 'Write a message to class teacher...'}
                        className="erp-input flex-1"
                      />
                      <button type="submit" disabled={opsBusy} className="erp-btn-primary text-xs">
                        {isBn ? 'পাঠান' : 'Send'}
                      </button>
                    </form>
                  </div>
                )}
              </div>
            </div>
            )}
          </>
        ) : (
          portal && (
            <div className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 text-sm text-slate-600 dark:text-slate-300">
              {isBn
                ? 'এই অ্যাকাউন্টের সাথে এখনো কোনো শিক্ষার্থী প্রোফাইল যুক্ত নেই। ডেমো তথ্য দেখতে ডেমো অভিভাবক/শিক্ষার্থী অ্যাকাউন্ট দিয়ে সাইন ইন করুন।'
                : 'No linked student profile was found for this account yet. Sign in with the role demo credentials or ask an Admin to link a student.'}
            </div>
          )
        )}
      </div>
    </div>
  );
}
