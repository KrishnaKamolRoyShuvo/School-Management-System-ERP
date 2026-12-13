import { useCallback, useEffect, useMemo, useState } from 'react';
import { Award, RefreshCw } from 'lucide-react';
import {
  type AcademicOverviewDto,
  type ApiClientError,
  type ExamsOverviewDto,
  type GradingBandDto,
  type StudentProfileDto,
  erpApi,
  normalizeApiBaseUrl,
} from '@sms/shared';
import { ErrorBanner } from '../../components/ErrorBanner';
import { toApiError, useApp } from '../../context/AppContext';

const DEFAULT_NCTB_BANDS: GradingBandDto[] = [
  { letterGrade: 'A+', gradePoint: 5.0, minPercentage: 80, maxPercentage: 100, isFailing: false },
  { letterGrade: 'A', gradePoint: 4.0, minPercentage: 70, maxPercentage: 79.99, isFailing: false },
  { letterGrade: 'A-', gradePoint: 3.5, minPercentage: 60, maxPercentage: 69.99, isFailing: false },
  { letterGrade: 'B', gradePoint: 3.0, minPercentage: 50, maxPercentage: 59.99, isFailing: false },
  { letterGrade: 'C', gradePoint: 2.0, minPercentage: 40, maxPercentage: 49.99, isFailing: false },
  { letterGrade: 'D', gradePoint: 1.0, minPercentage: 33, maxPercentage: 39.99, isFailing: false },
  { letterGrade: 'F', gradePoint: 0.0, minPercentage: 0, maxPercentage: 32.99, isFailing: true },
];

function toTimeWithSeconds(t: string): string {
  return t.length === 5 ? `${t}:00` : t;
}

export function ExamsPage() {
  const { apiBase, language, activeBranchId, controlPlane, currentUser, hasPermission } = useApp();
  const [activeTab, setActiveTab] = useState<'terms' | 'marks' | 'scales'>('terms');
  const [examsOverview, setExamsOverview] = useState<ExamsOverviewDto | null>(null);
  const [acadOverview, setAcadOverview] = useState<AcademicOverviewDto | null>(null);
  const [students, setStudents] = useState<StudentProfileDto[]>([]);
  const [error, setError] = useState<ApiClientError | null>(null);
  const [successMsg, setSuccessMsg] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const branches = useMemo(() => controlPlane?.branches ?? [], [controlPlane]);
  const wings = useMemo(() => controlPlane?.wings ?? [], [controlPlane]);

  // Grading scale state
  const [scaleWingId, setScaleWingId] = useState('');
  const [scaleNameEn, setScaleNameEn] = useState('NCTB 5.0 Scale');
  const [scaleNameBn, setScaleNameBn] = useState('এনসিটিবি ৫.০ স্কেল');
  const [maxGpa, setMaxGpa] = useState(5);
  const [bonusThreshold, setBonusThreshold] = useState(2);

  // Exam term state
  const [termBranchId, setTermBranchId] = useState('');
  const [termWingId, setTermWingId] = useState('');
  const [termSessionId, setTermSessionId] = useState('');
  const [termClassId, setTermClassId] = useState('');
  const [termCode, setTermCode] = useState('HALF-2027');
  const [termNameEn, setTermNameEn] = useState('Half-Yearly Exam 2027');
  const [termNameBn, setTermNameBn] = useState('অর্ধবার্ষিক পরীক্ষা ২০২৭');

  // Active term for Marks & Routine
  const [selectedTermId, setSelectedTermId] = useState('');

  // Configure exam subject state
  const [cfgSubjectId, setCfgSubjectId] = useState('');
  const [cqMax, setCqMax] = useState(70);
  const [cqPass, setCqPass] = useState(23);
  const [mcqMax, setMcqMax] = useState(30);
  const [mcqPass, setMcqPass] = useState(10);
  const [practicalMax, setPracticalMax] = useState(0);
  const [practicalPass, setPracticalPass] = useState(0);
  const [gapDays, setGapDays] = useState(1);

  // Suggest routine state
  const [routineStartDate, setRoutineStartDate] = useState('2027-06-01');
  const [routineStartTime, setRoutineStartTime] = useState('10:00');
  const [routineEndTime, setRoutineEndTime] = useState('13:00');

  // Enter marks state
  const [markStudentId, setMarkStudentId] = useState('');
  const [markSubjectId, setMarkSubjectId] = useState('');
  const [cqObtained, setCqObtained] = useState(60);
  const [mcqObtained, setMcqObtained] = useState(25);
  const [practicalObtained, setPracticalObtained] = useState(0);
  const [isAbsent, setIsAbsent] = useState(false);

  const load = useCallback(async () => {
    setError(null);
    try {
      const [ex, ac, stu] = await Promise.all([
        erpApi.getExamsOverview(activeBranchId ?? undefined, apiBase),
        erpApi.getAcademicOverview(activeBranchId ?? undefined, apiBase),
        erpApi.listStudents(apiBase),
      ]);
      setExamsOverview(ex);
      setAcadOverview(ac);
      setStudents(stu);
    } catch (err) {
      setError(toApiError(err));
    }
  }, [activeBranchId, apiBase]);

  useEffect(() => {
    void load();
  }, [load]);

  useEffect(() => {
    const b = activeBranchId ?? branches[0]?.id ?? '';
    const w = wings[0]?.id ?? '';
    if (!termBranchId && b) setTermBranchId(b);
    if (!termWingId && w) setTermWingId(w);
    if (!scaleWingId && w) setScaleWingId(w);
  }, [activeBranchId, branches, wings, termBranchId, termWingId, scaleWingId]);

  useEffect(() => {
    if (!termSessionId && acadOverview?.sessions[0]?.id) setTermSessionId(acadOverview.sessions[0].id);
    if (!termClassId && acadOverview?.classes[0]?.id) setTermClassId(acadOverview.classes[0].id);
    if (!cfgSubjectId && acadOverview?.subjects[0]?.id) setCfgSubjectId(acadOverview.subjects[0].id);
    if (!markSubjectId && acadOverview?.subjects[0]?.id) setMarkSubjectId(acadOverview.subjects[0].id);
  }, [acadOverview, termSessionId, termClassId, cfgSubjectId, markSubjectId]);

  useEffect(() => {
    if (!selectedTermId && examsOverview?.terms[0]?.examTermId) {
      setSelectedTermId(examsOverview.terms[0].examTermId);
    }
  }, [examsOverview, selectedTermId]);

  useEffect(() => {
    if (!markStudentId && students[0]?.studentId) {
      setMarkStudentId(students[0].studentId);
    }
  }, [students, markStudentId]);

  const handleCreateScale = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!scaleWingId) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      const created = await erpApi.createGradingScale(
        {
          wingId: scaleWingId,
          nameEn: scaleNameEn,
          nameBn: scaleNameBn,
          maxGpa: Number(maxGpa),
          fourthSubjectBonusThreshold: Number(bonusThreshold),
          bands: DEFAULT_NCTB_BANDS,
        },
        apiBase,
      );
      setSuccessMsg(`Saved grading scale "${created.nameEn}".`);
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleCreateTerm = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!termBranchId || !termWingId || !termSessionId || !termClassId) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      const created = await erpApi.createExamTerm(
        {
          branchId: termBranchId,
          wingId: termWingId,
          academicSessionId: termSessionId,
          classId: termClassId,
          code: termCode,
          nameEn: termNameEn,
          nameBn: termNameBn,
        },
        apiBase,
      );
      setSelectedTermId(created.examTermId);
      setSuccessMsg(`Created exam term ${created.code}.`);
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleConfigureSubject = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!selectedTermId || !cfgSubjectId) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      await erpApi.configureExamSubject(
        selectedTermId,
        {
          subjectId: cfgSubjectId,
          pairGroupCode: null,
          isFourthOptional: false,
          cqMax: Number(cqMax),
          cqPass: Number(cqPass),
          mcqMax: Number(mcqMax),
          mcqPass: Number(mcqPass),
          practicalMax: Number(practicalMax),
          practicalPass: Number(practicalPass),
          requiredStudyGapDays: Number(gapDays),
        },
        apiBase,
      );
      setSuccessMsg('Configured exam subject rules.');
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleSuggestRoutine = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!selectedTermId) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      const entries = await erpApi.suggestExamRoutine(
        selectedTermId,
        {
          startDate: routineStartDate,
          weeklyOffDays: ['Friday', 'Saturday'],
          holidayDates: [],
          startTime: toTimeWithSeconds(routineStartTime),
          endTime: toTimeWithSeconds(routineEndTime),
        },
        apiBase,
      );
      setSuccessMsg(`Generated ${entries.length} exam routine slot(s).`);
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleEnterMarks = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!selectedTermId || !markStudentId || !markSubjectId) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      await erpApi.enterStudentMarks(
        selectedTermId,
        {
          studentId: markStudentId,
          subjectId: markSubjectId,
          isAbsent,
          cqObtained: Number(cqObtained),
          mcqObtained: Number(mcqObtained),
          practicalObtained: Number(practicalObtained),
        },
        apiBase,
      );
      setSuccessMsg('Saved student marks.');
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleWorkflowAction = async (termId: string, action: 'verify' | 'approve' | 'publish') => {
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      if (action === 'verify') await erpApi.verifyExamTerm(termId, apiBase);
      else if (action === 'approve') await erpApi.approveExamTerm(termId, apiBase);
      else await erpApi.publishExamTerm(termId, apiBase);
      setSuccessMsg(`Exam term action "${action}" completed.`);
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const canConfigureExams = hasPermission('academics.structure.manage') || hasPermission('exams.approve_publish');
  const canVerify = hasPermission('exams.verify');
  const canApprovePublish = hasPermission('exams.approve_publish');

  useEffect(() => {
    if (!canConfigureExams && activeTab === 'scales') {
      setActiveTab('marks');
    }
  }, [activeTab, canConfigureExams]);
  const base = normalizeApiBaseUrl(apiBase);

  return (
    <div data-testid="exams-panel" className="space-y-6">
      <section className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div className="flex items-center gap-2">
            <Award className="h-5 w-5 text-blue-700 dark:text-blue-400" aria-hidden="true" />
            <div>
              <h1 className="text-lg font-semibold">
                {language === 'bn' ? 'পরীক্ষা, নম্বর ও ফলাফল' : 'Exams, Marks, Routine & Results'}
              </h1>
              <p className="text-xs text-slate-600 dark:text-slate-300">
                NCTB grading scales, CQ/MCQ/Practical rules, routine generator, and Verify → Approve → Publish workflow.
              </p>
            </div>
          </div>
          <div className="flex flex-wrap items-center gap-2">
            <button
              type="button"
              data-testid="tab-exam-terms"
              onClick={() => setActiveTab('terms')}
              className={`rounded-lg px-3 py-1.5 text-sm font-medium ${
                activeTab === 'terms'
                  ? 'bg-blue-700 text-white'
                  : 'border border-slate-300 dark:border-slate-700 hover:bg-slate-100 dark:hover:bg-slate-800'
              }`}
            >
              Exam Terms ({examsOverview?.terms.length ?? 0})
            </button>
            <button
              type="button"
              data-testid="tab-exam-marks"
              onClick={() => setActiveTab('marks')}
              className={`rounded-lg px-3 py-1.5 text-sm font-medium ${
                activeTab === 'marks'
                  ? 'bg-blue-700 text-white'
                  : 'border border-slate-300 dark:border-slate-700 hover:bg-slate-100 dark:hover:bg-slate-800'
              }`}
            >
              Marks &amp; Routine
            </button>
            {canConfigureExams && (
              <button
                type="button"
                data-testid="tab-exam-scales"
                onClick={() => setActiveTab('scales')}
                className={`rounded-lg px-3 py-1.5 text-sm font-medium ${
                  activeTab === 'scales'
                    ? 'bg-blue-700 text-white'
                    : 'border border-slate-300 dark:border-slate-700 hover:bg-slate-100 dark:hover:bg-slate-800'
                }`}
              >
                Grading Scales ({examsOverview?.gradingScales.length ?? 0})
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
            data-testid="exams-success"
            role="status"
            className="rounded-lg border border-emerald-300 dark:border-emerald-800 bg-emerald-50 dark:bg-emerald-950/40 p-3 text-sm text-emerald-900 dark:text-emerald-200"
          >
            {successMsg}
          </div>
        )}

        {activeTab === 'terms' && (
          <div className="space-y-6">
            {canConfigureExams && (
              <form
                data-testid="create-term-form"
                onSubmit={(e) => void handleCreateTerm(e)}
                className="rounded-xl border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/50 p-4 space-y-3"
              >
              <h2 className="text-sm font-semibold">Create Exam Term</h2>
              <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-3">
                <div>
                  <label htmlFor="term-branch" className="block text-xs font-medium mb-1">Branch</label>
                  <select id="term-branch" value={termBranchId} onChange={(e) => setTermBranchId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                    {branches.map((b) => <option key={b.id} value={b.id}>{b.branchCode} — {b.nameEn}</option>)}
                  </select>
                </div>
                <div>
                  <label htmlFor="term-wing" className="block text-xs font-medium mb-1">Wing</label>
                  <select id="term-wing" value={termWingId} onChange={(e) => setTermWingId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                    {wings.map((w) => <option key={w.id} value={w.id}>{w.code} — {w.nameEn}</option>)}
                  </select>
                </div>
                <div>
                  <label htmlFor="term-session" className="block text-xs font-medium mb-1">Session</label>
                  <select id="term-session" value={termSessionId} onChange={(e) => setTermSessionId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                    {(acadOverview?.sessions ?? []).map((s) => <option key={s.id} value={s.id}>{s.code} — {s.nameEn}</option>)}
                  </select>
                </div>
                <div>
                  <label htmlFor="term-class" className="block text-xs font-medium mb-1">Class</label>
                  <select id="term-class" value={termClassId} onChange={(e) => setTermClassId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                    {(acadOverview?.classes ?? []).map((c) => <option key={c.id} value={c.id}>{c.code} — {c.nameEn}</option>)}
                  </select>
                </div>
                <div>
                  <label htmlFor="term-code" className="block text-xs font-medium mb-1">Term Code</label>
                  <input id="term-code" required value={termCode} onChange={(e) => setTermCode(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                </div>
                <div>
                  <label htmlFor="term-en" className="block text-xs font-medium mb-1">Name (EN)</label>
                  <input id="term-en" required value={termNameEn} onChange={(e) => setTermNameEn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                </div>
                <div className="sm:col-span-2">
                  <label htmlFor="term-bn" className="block text-xs font-medium mb-1">Name (BN)</label>
                  <input id="term-bn" required value={termNameBn} onChange={(e) => setTermNameBn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                </div>
              </div>
              <button
                type="submit"
                disabled={busy || !termSessionId || !termClassId}
                data-testid="create-term-submit"
                className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white hover:bg-blue-800 disabled:opacity-50"
              >
                Create Exam Term
              </button>
            </form>
            )}

            <div className="space-y-3">
              {(examsOverview?.terms ?? []).map((term) => {
                const selfVerified = term.verifiedByUserId === currentUser?.userId;
                const approveEnabled = canApprovePublish && term.status === 'Verified' && !selfVerified;
                return (
                  <div key={term.examTermId} data-testid="exam-term-card" className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-2">
                    <div className="flex flex-wrap items-center justify-between gap-2">
                      <div>
                        <span className="font-mono text-xs text-blue-700 dark:text-blue-300 mr-2">{term.code}</span>
                        <span className="font-semibold">{language === 'bn' ? term.nameBn : term.nameEn}</span>
                        <span className="text-xs text-slate-600 dark:text-slate-400 ml-2">({term.sessionCode} · {term.classNameEn})</span>
                      </div>
                      <span className="rounded-full bg-slate-100 dark:bg-slate-800 px-2.5 py-0.5 text-xs font-medium">
                        {term.status}
                      </span>
                    </div>
                    <div className="text-xs text-slate-600 dark:text-slate-300">
                      Subjects: {term.configuredSubjectsCount} · Marks Entered: {term.marksEnteredCount} · Published: {term.publishedResultsCount}
                    </div>
                    <div className="flex flex-wrap items-center gap-2 pt-1">
                      <button
                        type="button"
                        disabled={busy || !canVerify || term.status !== 'Draft'}
                        data-testid="verify-term-btn"
                        onClick={() => void handleWorkflowAction(term.examTermId, 'verify')}
                        className="rounded-lg border border-blue-700 px-3 py-1 text-xs font-semibold text-blue-700 dark:text-blue-300 dark:border-blue-400 disabled:opacity-40"
                      >
                        Verify
                      </button>
                      <button
                        type="button"
                        disabled={busy || !approveEnabled}
                        data-testid="approve-term-btn"
                        onClick={() => void handleWorkflowAction(term.examTermId, 'approve')}
                        className="rounded-lg bg-blue-700 px-3 py-1 text-xs font-semibold text-white disabled:opacity-40"
                      >
                        Approve
                      </button>
                      <button
                        type="button"
                        disabled={busy || !canApprovePublish || term.status !== 'Approved'}
                        data-testid="publish-term-btn"
                        onClick={() => void handleWorkflowAction(term.examTermId, 'publish')}
                        className="rounded-lg bg-emerald-700 px-3 py-1 text-xs font-semibold text-white disabled:opacity-40"
                      >
                        Publish Results
                      </button>
                      <a
                        href={erpApi.getExamTabulationPdfUrl(term.examTermId, apiBase)}
                        target="_blank"
                        rel="noreferrer"
                        data-testid={`tabulation-pdf-${term.examTermId}`}
                        className="rounded-md border border-teal-700 px-2.5 py-1 text-xs font-semibold text-teal-700 dark:text-teal-300 dark:border-teal-400 hover:bg-teal-50 dark:hover:bg-teal-950/30"
                      >
                        Tabulation / Merit Sheet PDF
                      </a>
                      {term.status === 'Verified' && selfVerified && (
                        <span className="text-xs text-amber-700 dark:text-amber-300">
                          Maker-Checker: a different approver must approve a term you verified.
                        </span>
                      )}
                    </div>
                  </div>
                );
              })}
            </div>

            {examsOverview && examsOverview.publishedResults.length > 0 && (
              <div className="space-y-2">
                <h2 className="text-sm font-semibold">Published Results &amp; PDFs</h2>
                <div className="overflow-x-auto">
                  <table className="w-full text-left text-sm">
                    <thead>
                      <tr className="border-b border-slate-200 dark:border-slate-800 text-xs text-slate-600 dark:text-slate-400">
                        <th className="py-2 pr-3">Student</th>
                        <th className="py-2 pr-3">Marks</th>
                        <th className="py-2 pr-3">GPA / Grade</th>
                        <th className="py-2">Downloads</th>
                      </tr>
                    </thead>
                    <tbody>
                      {examsOverview.publishedResults.map((pr) => (
                        <tr key={`${pr.examTermId}-${pr.studentId}`} data-testid="published-result-row" className="border-b border-slate-100 dark:border-slate-800/60">
                          <td className="py-2 pr-3">{pr.studentCode} · {language === 'bn' ? pr.studentNameBn : pr.studentNameEn}</td>
                          <td className="py-2 pr-3">{pr.totalObtained} / {pr.totalMax}</td>
                          <td className="py-2 pr-3">{pr.gpa} ({pr.letterGrade})</td>
                          <td className="py-2 space-x-2">
                            <a href={`${base}/api/v1/exams/terms/${pr.examTermId}/results/${pr.studentId}/report-card.pdf`} target="_blank" rel="noreferrer" className="text-xs text-blue-700 dark:text-blue-400 underline">
                              Report Card PDF
                            </a>
                            <a href={`${base}/api/v1/exams/terms/${pr.examTermId}/admit-card/${pr.studentId}.pdf`} target="_blank" rel="noreferrer" className="text-xs text-blue-700 dark:text-blue-400 underline">
                              Admit Card PDF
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

        {activeTab === 'marks' && (
          <div className="space-y-6">
            <div>
              <label htmlFor="exam-active-term" className="block text-xs font-medium mb-1">Active Exam Term</label>
              <select
                id="exam-active-term"
                value={selectedTermId}
                onChange={(e) => setSelectedTermId(e.target.value)}
                className="w-full sm:w-96 rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm"
              >
                <option value="">-- Select Exam Term --</option>
                {(examsOverview?.terms ?? []).map((tItem) => (
                  <option key={tItem.examTermId} value={tItem.examTermId}>
                    {tItem.code} — {tItem.nameEn} ({tItem.status})
                  </option>
                ))}
              </select>
            </div>

            <div className={`grid grid-cols-1 ${canConfigureExams ? 'lg:grid-cols-2' : ''} gap-6`}>
              {canConfigureExams && (
              <form
                data-testid="configure-exam-subject-form"
                onSubmit={(e) => void handleConfigureSubject(e)}
                className="rounded-xl border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/50 p-4 space-y-3"
              >
                <h2 className="text-sm font-semibold">Configure Exam Subject Rules</h2>
                <div className="grid grid-cols-2 gap-3">
                  <div className="col-span-2">
                    <label htmlFor="cfg-sub" className="block text-xs font-medium mb-1">Subject</label>
                    <select id="cfg-sub" value={cfgSubjectId} onChange={(e) => setCfgSubjectId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                      {(acadOverview?.subjects ?? []).map((s) => <option key={s.id} value={s.id}>{s.code} — {s.nameEn}</option>)}
                    </select>
                  </div>
                  <div>
                    <label htmlFor="cfg-cq-max" className="block text-xs font-medium mb-1">CQ Max</label>
                    <input id="cfg-cq-max" type="number" value={cqMax} onChange={(e) => setCqMax(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="cfg-cq-pass" className="block text-xs font-medium mb-1">CQ Pass</label>
                    <input id="cfg-cq-pass" type="number" value={cqPass} onChange={(e) => setCqPass(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="cfg-mcq-max" className="block text-xs font-medium mb-1">MCQ Max</label>
                    <input id="cfg-mcq-max" type="number" value={mcqMax} onChange={(e) => setMcqMax(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="cfg-mcq-pass" className="block text-xs font-medium mb-1">MCQ Pass</label>
                    <input id="cfg-mcq-pass" type="number" value={mcqPass} onChange={(e) => setMcqPass(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="cfg-pr-max" className="block text-xs font-medium mb-1">Practical Max</label>
                    <input id="cfg-pr-max" type="number" value={practicalMax} onChange={(e) => setPracticalMax(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="cfg-pr-pass" className="block text-xs font-medium mb-1">Practical Pass</label>
                    <input id="cfg-pr-pass" type="number" value={practicalPass} onChange={(e) => setPracticalPass(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div className="col-span-2">
                    <label htmlFor="cfg-gap" className="block text-xs font-medium mb-1">Study Gap Days</label>
                    <input id="cfg-gap" type="number" min={0} max={14} value={gapDays} onChange={(e) => setGapDays(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                </div>
                <button
                  type="submit"
                  disabled={busy || !selectedTermId || !cfgSubjectId}
                  data-testid="configure-subject-submit"
                  className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white disabled:opacity-50"
                >
                  Save Subject Rule
                </button>
              </form>
              )}

              <form
                data-testid="enter-marks-form"
                onSubmit={(e) => void handleEnterMarks(e)}
                className="rounded-xl border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/50 p-4 space-y-3"
              >
                <h2 className="text-sm font-semibold">Enter Student Marks</h2>
                <div className="grid grid-cols-2 gap-3">
                  <div className="col-span-2">
                    <label htmlFor="mark-stu" className="block text-xs font-medium mb-1">Student</label>
                    <select id="mark-stu" value={markStudentId} onChange={(e) => setMarkStudentId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                      {students.map((st) => <option key={st.studentId} value={st.studentId}>{st.studentCode} — {st.nameEn}</option>)}
                    </select>
                  </div>
                  <div className="col-span-2">
                    <label htmlFor="mark-sub" className="block text-xs font-medium mb-1">Subject</label>
                    <select id="mark-sub" value={markSubjectId} onChange={(e) => setMarkSubjectId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                      {(acadOverview?.subjects ?? []).map((s) => <option key={s.id} value={s.id}>{s.code} — {s.nameEn}</option>)}
                    </select>
                  </div>
                  <div>
                    <label htmlFor="mark-cq" className="block text-xs font-medium mb-1">CQ Obtained</label>
                    <input id="mark-cq" type="number" value={cqObtained} onChange={(e) => setCqObtained(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="mark-mcq" className="block text-xs font-medium mb-1">MCQ Obtained</label>
                    <input id="mark-mcq" type="number" value={mcqObtained} onChange={(e) => setMcqObtained(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="mark-pr" className="block text-xs font-medium mb-1">Practical Obtained</label>
                    <input id="mark-pr" type="number" value={practicalObtained} onChange={(e) => setPracticalObtained(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div className="flex items-end pb-2">
                    <label className="inline-flex items-center gap-2 text-xs cursor-pointer">
                      <input type="checkbox" checked={isAbsent} onChange={(e) => setIsAbsent(e.target.checked)} />
                      <span>Mark Absent</span>
                    </label>
                  </div>
                </div>
                <button
                  type="submit"
                  disabled={busy || !selectedTermId || !markStudentId || !markSubjectId}
                  data-testid="enter-marks-submit"
                  className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white disabled:opacity-50"
                >
                  Save Marks
                </button>
              </form>
            </div>

            {canConfigureExams && (
            <form
              data-testid="suggest-routine-form"
              onSubmit={(e) => void handleSuggestRoutine(e)}
              className="rounded-xl border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/50 p-4 space-y-3"
            >
              <h2 className="text-sm font-semibold">Suggest Exam Routine</h2>
              <div className="grid grid-cols-1 sm:grid-cols-3 gap-3">
                <div>
                  <label htmlFor="rt-date" className="block text-xs font-medium mb-1">Start Date</label>
                  <input id="rt-date" type="date" required value={routineStartDate} onChange={(e) => setRoutineStartDate(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                </div>
                <div>
                  <label htmlFor="rt-start" className="block text-xs font-medium mb-1">Start Time</label>
                  <input id="rt-start" type="time" required value={routineStartTime} onChange={(e) => setRoutineStartTime(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                </div>
                <div>
                  <label htmlFor="rt-end" className="block text-xs font-medium mb-1">End Time</label>
                  <input id="rt-end" type="time" required value={routineEndTime} onChange={(e) => setRoutineEndTime(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                </div>
              </div>
              <button
                type="submit"
                disabled={busy || !selectedTermId}
                data-testid="suggest-routine-submit"
                className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white disabled:opacity-50"
              >
                Suggest &amp; Save Routine
              </button>
            </form>
            )}

            {(examsOverview?.routineEntries ?? []).filter((r) => r.examTermId === selectedTermId).length > 0 && (
              <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
                {(examsOverview?.routineEntries ?? [])
                  .filter((r) => r.examTermId === selectedTermId)
                  .map((r) => (
                    <div key={`${r.examTermId}-${r.subjectId}`} data-testid="routine-row" className="rounded-lg border border-slate-200 dark:border-slate-800 p-3 text-sm">
                      <div className="font-semibold">{r.subjectCode} · {r.subjectNameEn}</div>
                      <div className="text-xs text-slate-600 dark:text-slate-400 mt-1">{r.examDate} · {r.startTime} – {r.endTime}</div>
                    </div>
                  ))}
              </div>
            )}
          </div>
        )}

        {activeTab === 'scales' && (
          <div className="space-y-6">
            <form
              data-testid="create-scale-form"
              onSubmit={(e) => void handleCreateScale(e)}
              className="rounded-xl border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/50 p-4 space-y-3"
            >
              <h2 className="text-sm font-semibold">Create NCTB Grading Scale (7 Standard Bands)</h2>
              <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-5 gap-3">
                <div>
                  <label htmlFor="sc-wing" className="block text-xs font-medium mb-1">Wing</label>
                  <select id="sc-wing" value={scaleWingId} onChange={(e) => setScaleWingId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                    {wings.map((w) => <option key={w.id} value={w.id}>{w.code} — {w.nameEn}</option>)}
                  </select>
                </div>
                <div>
                  <label htmlFor="sc-en" className="block text-xs font-medium mb-1">Name (EN)</label>
                  <input id="sc-en" required value={scaleNameEn} onChange={(e) => setScaleNameEn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                </div>
                <div>
                  <label htmlFor="sc-bn" className="block text-xs font-medium mb-1">Name (BN)</label>
                  <input id="sc-bn" required value={scaleNameBn} onChange={(e) => setScaleNameBn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                </div>
                <div>
                  <label htmlFor="sc-gpa" className="block text-xs font-medium mb-1">Max GPA</label>
                  <input id="sc-gpa" type="number" step="0.1" value={maxGpa} onChange={(e) => setMaxGpa(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                </div>
                <div>
                  <label htmlFor="sc-bonus" className="block text-xs font-medium mb-1">4th Sub Bonus</label>
                  <input id="sc-bonus" type="number" step="0.1" value={bonusThreshold} onChange={(e) => setBonusThreshold(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                </div>
              </div>
              <button
                type="submit"
                disabled={busy || !scaleWingId}
                data-testid="create-scale-submit"
                className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white disabled:opacity-50"
              >
                Save Grading Scale
              </button>
            </form>

            <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
              {(examsOverview?.gradingScales ?? []).map((sc) => (
                <div key={sc.scaleId} data-testid="grading-scale-card" className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-1">
                  <div className="font-semibold">{language === 'bn' ? sc.nameBn : sc.nameEn}</div>
                  <div className="text-xs text-slate-600 dark:text-slate-300">
                    Max GPA: {sc.maxGpa} · Bands: {sc.bands.map((b) => b.letterGrade).join(', ')}
                  </div>
                </div>
              ))}
            </div>
          </div>
        )}
      </section>
    </div>
  );
}
