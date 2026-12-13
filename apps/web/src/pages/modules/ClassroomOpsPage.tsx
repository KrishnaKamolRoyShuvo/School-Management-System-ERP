import { useCallback, useEffect, useState } from 'react';
import {
  BookOpenCheck,
  CalendarOff,
  CheckCircle2,
  ClipboardList,
  MessageSquareHeart,
  RefreshCw,
} from 'lucide-react';
import {
  type AcademicOverviewDto,
  type ApiClientError,
  erpApi,
  type LeaveRequestListItemDto,
  type SchoolOperationsOverviewDto,
  type StudentProfileDto,
} from '@sms/shared';
import { toApiError, useApp } from '../../context/AppContext';
import { ErrorBanner } from '../../components/ErrorBanner';

type ClassroomTab = 'homework' | 'lessons' | 'remarks' | 'leaves' | 'my-leave';

export function ClassroomOpsPage() {
  const { apiBase, language, activeBranchId, hasPermission } = useApp();
  const isBn = language === 'bn';

  const canAcademicOps =
    hasPermission('attendance.mark') ||
    hasPermission('exams.manage') ||
    hasPermission('timetable.manage') ||
    hasPermission('academics.structure.manage');

  const [tab, setTab] = useState<ClassroomTab>('homework');
  const [overview, setOverview] = useState<SchoolOperationsOverviewDto | null>(null);
  const [academics, setAcademics] = useState<AcademicOverviewDto | null>(null);
  const [students, setStudents] = useState<StudentProfileDto[]>([]);
  const [myLeaves, setMyLeaves] = useState<LeaveRequestListItemDto[]>([]);
  const [leaveTypeId, setLeaveTypeId] = useState('');
  const [leaveTypes, setLeaveTypes] = useState<Array<{ id: string; nameEn: string; nameBn: string }>>([]);
  const [error, setError] = useState<ApiClientError | null>(null);
  const [busy, setBusy] = useState(false);

  // Homework form
  const [hwSectionId, setHwSectionId] = useState('');
  const [hwSubjectId, setHwSubjectId] = useState('');
  const [hwTitleEn, setHwTitleEn] = useState('');
  const [hwTitleBn, setHwTitleBn] = useState('');
  const [hwInstructions, setHwInstructions] = useState('');
  const [hwDueDate, setHwDueDate] = useState(() => new Date(Date.now() + 2 * 86400000).toISOString().slice(0, 10));

  // Lesson plan form
  const [lpSectionId, setLpSectionId] = useState('');
  const [lpSubjectId, setLpSubjectId] = useState('');
  const [lpTopic, setLpTopic] = useState('');
  const [lpDate, setLpDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [lpPercent, setLpPercent] = useState(25);
  const [lpNotes, setLpNotes] = useState('');

  // Behavior remark form
  const [remStudentId, setRemStudentId] = useState('');
  const [remCategory, setRemCategory] = useState<'Merit' | 'Guidance' | 'Disciplinary'>('Merit');
  const [remText, setRemText] = useState('');

  // My leave form
  const [myFrom, setMyFrom] = useState(() => new Date(Date.now() + 86400000).toISOString().slice(0, 10));
  const [myTo, setMyTo] = useState(() => new Date(Date.now() + 86400000).toISOString().slice(0, 10));
  const [myReason, setMyReason] = useState('');

  const load = useCallback(async () => {
    setError(null);
    try {
      const [opsData, acadData, stuData, myLeaveData] = await Promise.all([
        canAcademicOps ? erpApi.getOperationsOverview(activeBranchId ?? undefined, apiBase) : Promise.resolve(null),
        canAcademicOps ? erpApi.getAcademicOverview(activeBranchId ?? undefined, apiBase) : Promise.resolve(null),
        canAcademicOps ? erpApi.listStudents(apiBase) : Promise.resolve([]),
        erpApi.getMyLeaves(apiBase).catch(() => []),
      ]);
      setOverview(opsData);
      setAcademics(acadData);
      setStudents(stuData);
      setMyLeaves(myLeaveData);
      if (acadData && acadData.sections.length > 0) {
        setHwSectionId((prev) => prev || acadData.sections[0].id);
        setLpSectionId((prev) => prev || acadData.sections[0].id);
      }
      if (acadData && acadData.subjects.length > 0) {
        setHwSubjectId((prev) => prev || acadData.subjects[0].id);
        setLpSubjectId((prev) => prev || acadData.subjects[0].id);
      }
      if (stuData.length > 0) {
        setRemStudentId((prev) => prev || stuData[0].studentId);
      }
      try {
        const hr = await erpApi.getHrOverview(activeBranchId ?? undefined, apiBase);
        setLeaveTypes(hr.leaveTypes);
        if (hr.leaveTypes.length > 0) {
          setLeaveTypeId((prev) => prev || hr.leaveTypes[0].id);
        }
      } catch {
        // Teacher may not have HR overview permission; self-service list still works
      }
    } catch (err) {
      setError(toApiError(err));
    }
  }, [activeBranchId, apiBase, canAcademicOps]);

  useEffect(() => {
    void load();
  }, [load]);

  const effectiveBranchId = activeBranchId ?? academics?.sections?.[0]?.branchId ?? '';

  const handleCreateHomework = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!effectiveBranchId || !hwSectionId) return;
    setBusy(true);
    setError(null);
    try {
      await erpApi.createHomework(
        {
          branchId: effectiveBranchId,
          sectionId: hwSectionId,
          subjectId: hwSubjectId || null,
          titleEn: hwTitleEn,
          titleBn: hwTitleBn || hwTitleEn,
          instructions: hwInstructions,
          dueDate: hwDueDate,
        },
        apiBase,
      );
      setHwTitleEn('');
      setHwTitleBn('');
      setHwInstructions('');
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleCreateLessonPlan = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!effectiveBranchId || !lpSectionId) return;
    setBusy(true);
    setError(null);
    try {
      await erpApi.createLessonPlan(
        {
          branchId: effectiveBranchId,
          sectionId: lpSectionId,
          subjectId: lpSubjectId || null,
          topicTitle: lpTopic,
          plannedDate: lpDate,
          completionPercent: lpPercent,
          notes: lpNotes || null,
        },
        apiBase,
      );
      setLpTopic('');
      setLpNotes('');
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleUpdateLessonProgress = async (id: string, nextPct: number) => {
    setBusy(true);
    setError(null);
    try {
      await erpApi.updateLessonPlanProgress(id, { completionPercent: nextPct }, apiBase);
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleCreateRemark = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!effectiveBranchId || !remStudentId) return;
    setBusy(true);
    setError(null);
    try {
      await erpApi.createBehaviorRemark(
        {
          branchId: effectiveBranchId,
          studentId: remStudentId,
          category: remCategory,
          remarkText: remText,
        },
        apiBase,
      );
      setRemText('');
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleDecideLeave = async (leaveId: string, decision: 'Approved' | 'Rejected') => {
    setBusy(true);
    setError(null);
    try {
      await erpApi.decideStudentLeave(leaveId, decision, apiBase);
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleSubmitMyLeave = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!leaveTypeId) return;
    setBusy(true);
    setError(null);
    try {
      await erpApi.submitMyLeave(
        { leaveTypeId, fromDate: myFrom, toDate: myTo, reason: myReason },
        apiBase,
      );
      setMyReason('');
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const tabs: Array<{ id: ClassroomTab; labelEn: string; labelBn: string; icon: typeof BookOpenCheck }> = [
    { id: 'homework', labelEn: 'Homework & Submissions', labelBn: 'বাড়ির কাজ ও জমা', icon: BookOpenCheck },
    { id: 'lessons', labelEn: 'Lesson Plans & Syllabus', labelBn: 'পাঠ পরিকল্পনা ও সিলেবাস', icon: ClipboardList },
    { id: 'remarks', labelEn: 'Behavior & Remarks', labelBn: 'আচরণ ও মন্তব্য', icon: MessageSquareHeart },
    { id: 'leaves', labelEn: 'Child Leave Approvals', labelBn: 'শিক্ষার্থী ছুটির অনুমোদন', icon: CheckCircle2 },
    { id: 'my-leave', labelEn: 'My Leave Request', labelBn: 'আমার ছুটির আবেদন', icon: CalendarOff },
  ];

  return (
    <div data-testid="classroom-ops-page" className="space-y-5">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-xl font-bold tracking-tight text-slate-900 dark:text-slate-100">
            {isBn ? 'শ্রেণিকক্ষ ও শিক্ষক কার্যক্রম' : 'Classroom & Teacher Operations'}
          </h1>
          <p className="text-xs sm:text-sm text-slate-600 dark:text-slate-300">
            {isBn
              ? 'বাড়ির কাজ, পাঠ পরিকল্পনা, শিক্ষার্থী মূল্যায়ন, ছুটির অনুমোদন ও নিজস্ব ছুটি।'
              : 'Homework assignments, syllabus tracking, behavior remarks, child leave approvals & self-service leave.'}
          </p>
        </div>
        <button type="button" onClick={() => void load()} className="erp-btn-secondary text-xs">
          <RefreshCw className="h-3.5 w-3.5" aria-hidden="true" />
          <span>{isBn ? 'রিফ্রেশ' : 'Refresh'}</span>
        </button>
      </div>

      <ErrorBanner error={error} onRetry={() => void load()} />

      <div className="flex flex-wrap gap-1.5 border-b border-slate-200 dark:border-slate-800 pb-2" role="tablist">
        {tabs.map((t) => {
          const Icon = t.icon;
          const active = tab === t.id;
          return (
            <button
              key={t.id}
              type="button"
              role="tab"
              aria-selected={active}
              data-testid={`tab-classroom-${t.id}`}
              onClick={() => setTab(t.id)}
              className={`inline-flex items-center gap-1.5 rounded-md px-3 py-2 text-xs sm:text-sm font-semibold transition-colors ${
                active
                  ? 'bg-teal-700 text-white'
                  : 'bg-white dark:bg-[#12151c] border border-slate-200 dark:border-slate-800 text-slate-700 dark:text-slate-200 hover:bg-slate-100 dark:hover:bg-slate-800'
              }`}
            >
              <Icon className="h-4 w-4" aria-hidden="true" />
              <span>{isBn ? t.labelBn : t.labelEn}</span>
            </button>
          );
        })}
      </div>

      {tab === 'homework' && (
        <div className="grid grid-cols-1 lg:grid-cols-12 gap-5">
          <form onSubmit={(e) => void handleCreateHomework(e)} className="lg:col-span-5 erp-card p-5 space-y-3" data-testid="create-homework-form">
            <h2 className="text-sm font-bold">{isBn ? 'নতুন বাড়ির কাজ দিন' : 'Post Homework Assignment'}</h2>
            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
              <div>
                <label htmlFor="hw-sec" className="block text-xs font-medium mb-1">{isBn ? 'শাখা' : 'Section'}</label>
                <select id="hw-sec" value={hwSectionId} onChange={(e) => setHwSectionId(e.target.value)} className="erp-input">
                  {(academics?.sections ?? []).map((s) => (
                    <option key={s.id} value={s.id}>{s.classNameEn} — {s.name}</option>
                  ))}
                </select>
              </div>
              <div>
                <label htmlFor="hw-sub" className="block text-xs font-medium mb-1">{isBn ? 'বিষয়' : 'Subject'}</label>
                <select id="hw-sub" value={hwSubjectId} onChange={(e) => setHwSubjectId(e.target.value)} className="erp-input">
                  {(academics?.subjects ?? []).map((s) => (
                    <option key={s.id} value={s.id}>{s.nameEn}</option>
                  ))}
                </select>
              </div>
            </div>
            <div>
              <label htmlFor="hw-title" className="block text-xs font-medium mb-1">{isBn ? 'শিরোনাম (ইংরেজি)' : 'Title (English)'}</label>
              <input id="hw-title" required value={hwTitleEn} onChange={(e) => setHwTitleEn(e.target.value)} placeholder="e.g. Algebra Practice Set 3" className="erp-input" />
            </div>
            <div>
              <label htmlFor="hw-title-bn" className="block text-xs font-medium mb-1">{isBn ? 'শিরোনাম (বাংলা)' : 'Title (Bangla)'}</label>
              <input id="hw-title-bn" value={hwTitleBn} onChange={(e) => setHwTitleBn(e.target.value)} placeholder="যেমন: বীজগণিত অনুশীলনী ৩" className="erp-input" />
            </div>
            <div>
              <label htmlFor="hw-due" className="block text-xs font-medium mb-1">{isBn ? 'জমাদানের শেষ তারিখ' : 'Due Date'}</label>
              <input id="hw-due" type="date" required value={hwDueDate} onChange={(e) => setHwDueDate(e.target.value)} className="erp-input" />
            </div>
            <div>
              <label htmlFor="hw-instr" className="block text-xs font-medium mb-1">{isBn ? 'নির্দেশনা' : 'Instructions'}</label>
              <textarea id="hw-instr" required rows={3} value={hwInstructions} onChange={(e) => setHwInstructions(e.target.value)} className="erp-input" />
            </div>
            <button type="submit" disabled={busy || !effectiveBranchId} className="erp-btn-primary w-full">
              {isBn ? 'বাড়ির কাজ প্রকাশ করুন' : 'Publish Homework'}
            </button>
          </form>

          <div className="lg:col-span-7 erp-card p-5 space-y-3">
            <h2 className="text-sm font-bold">{isBn ? 'প্রকাশিত বাড়ির কাজ' : 'Published Homework'}</h2>
            {(overview?.homeworkAssignments ?? []).length === 0 ? (
              <p className="text-xs text-slate-600 dark:text-slate-400">{isBn ? 'এখনো কোনো বাড়ির কাজ নেই।' : 'No homework assignments posted yet.'}</p>
            ) : (
              <div className="space-y-2.5">
                {(overview?.homeworkAssignments ?? []).map((hw) => (
                  <div key={hw.id} className="rounded-md border border-slate-200 dark:border-slate-800 p-3 flex flex-wrap items-start justify-between gap-2">
                    <div>
                      <div className="font-semibold text-sm">{isBn ? hw.titleBn : hw.titleEn}</div>
                      <div className="text-xs text-slate-600 dark:text-slate-300">
                        {hw.classNameEn} ({hw.sectionName}) · {hw.subjectNameEn} · Due {hw.dueDate}
                      </div>
                      <p className="text-xs text-slate-600 dark:text-slate-400 mt-1">{hw.instructions}</p>
                    </div>
                    <span className="erp-badge bg-teal-50 dark:bg-teal-950/50 text-teal-800 dark:text-teal-200 erp-num">
                      {hw.submissionCount} {isBn ? 'জমা' : 'submitted'}
                    </span>
                  </div>
                ))}
              </div>
            )}
          </div>
        </div>
      )}

      {tab === 'lessons' && (
        <div className="grid grid-cols-1 lg:grid-cols-12 gap-5">
          <form onSubmit={(e) => void handleCreateLessonPlan(e)} className="lg:col-span-5 erp-card p-5 space-y-3">
            <h2 className="text-sm font-bold">{isBn ? 'পাঠ পরিকল্পনা যোগ করুন' : 'Add Lesson Plan'}</h2>
            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
              <div>
                <label htmlFor="lp-sec" className="block text-xs font-medium mb-1">{isBn ? 'শাখা' : 'Section'}</label>
                <select id="lp-sec" value={lpSectionId} onChange={(e) => setLpSectionId(e.target.value)} className="erp-input">
                  {(academics?.sections ?? []).map((s) => (
                    <option key={s.id} value={s.id}>{s.classNameEn} — {s.name}</option>
                  ))}
                </select>
              </div>
              <div>
                <label htmlFor="lp-sub" className="block text-xs font-medium mb-1">{isBn ? 'বিষয়' : 'Subject'}</label>
                <select id="lp-sub" value={lpSubjectId} onChange={(e) => setLpSubjectId(e.target.value)} className="erp-input">
                  {(academics?.subjects ?? []).map((s) => (
                    <option key={s.id} value={s.id}>{s.nameEn}</option>
                  ))}
                </select>
              </div>
            </div>
            <div>
              <label htmlFor="lp-topic" className="block text-xs font-medium mb-1">{isBn ? 'অধ্যায় / টপিক' : 'Topic Title'}</label>
              <input id="lp-topic" required value={lpTopic} onChange={(e) => setLpTopic(e.target.value)} className="erp-input" />
            </div>
            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
              <div>
                <label htmlFor="lp-date" className="block text-xs font-medium mb-1">{isBn ? 'তারিখ' : 'Planned Date'}</label>
                <input id="lp-date" type="date" required value={lpDate} onChange={(e) => setLpDate(e.target.value)} className="erp-input" />
              </div>
              <div>
                <label htmlFor="lp-pct" className="block text-xs font-medium mb-1">{isBn ? 'অগ্রগতি (%)' : 'Completion (%)'}</label>
                <input id="lp-pct" type="number" min={0} max={100} value={lpPercent} onChange={(e) => setLpPercent(Number(e.target.value))} className="erp-input" />
              </div>
            </div>
            <div>
              <label htmlFor="lp-notes" className="block text-xs font-medium mb-1">{isBn ? 'নোট' : 'Notes'}</label>
              <input id="lp-notes" value={lpNotes} onChange={(e) => setLpNotes(e.target.value)} className="erp-input" />
            </div>
            <button type="submit" disabled={busy || !effectiveBranchId} className="erp-btn-primary w-full">
              {isBn ? 'পাঠ পরিকল্পনা সংরক্ষণ করুন' : 'Save Lesson Plan'}
            </button>
          </form>

          <div className="lg:col-span-7 erp-card p-5 space-y-3">
            <h2 className="text-sm font-bold">{isBn ? 'সিলেবাস অগ্রগতি' : 'Syllabus & Lesson Tracker'}</h2>
            {(overview?.lessonPlans ?? []).length === 0 ? (
              <p className="text-xs text-slate-600 dark:text-slate-400">{isBn ? 'কোনো পাঠ পরিকল্পনা নেই।' : 'No lesson plans recorded yet.'}</p>
            ) : (
              <div className="space-y-2.5">
                {(overview?.lessonPlans ?? []).map((lp) => (
                  <div key={lp.id} className="rounded-md border border-slate-200 dark:border-slate-800 p-3 space-y-2">
                    <div className="flex flex-wrap items-center justify-between gap-2">
                      <div>
                        <div className="font-semibold text-sm">{lp.topicTitle}</div>
                        <div className="text-xs text-slate-600 dark:text-slate-400">
                          {lp.classNameEn} ({lp.sectionName}) · {lp.subjectNameEn} · {lp.plannedDate}
                        </div>
                      </div>
                      <div className="flex items-center gap-2">
                        <span className="erp-badge bg-slate-100 dark:bg-slate-800 erp-num">{lp.completionPercent}%</span>
                        {lp.completionPercent < 100 && (
                          <button
                            type="button"
                            disabled={busy}
                            onClick={() => void handleUpdateLessonProgress(lp.id, 100)}
                            className="erp-btn-secondary text-xs py-1 px-2.5 min-h-[32px]"
                          >
                            {isBn ? '১০০% সম্পন্ন' : 'Mark 100%'}
                          </button>
                        )}
                      </div>
                    </div>
                  </div>
                ))}
              </div>
            )}
          </div>
        </div>
      )}

      {tab === 'remarks' && (
        <div className="grid grid-cols-1 lg:grid-cols-12 gap-5">
          <form onSubmit={(e) => void handleCreateRemark(e)} className="lg:col-span-5 erp-card p-5 space-y-3">
            <h2 className="text-sm font-bold">{isBn ? 'আচরণ ও মন্তব্য লিখুন' : 'Record Behavior / Merit Remark'}</h2>
            <div>
              <label htmlFor="rem-stu" className="block text-xs font-medium mb-1">{isBn ? 'শিক্ষার্থী' : 'Student'}</label>
              <select id="rem-stu" value={remStudentId} onChange={(e) => setRemStudentId(e.target.value)} className="erp-input">
                {students.map((s) => (
                  <option key={s.studentId} value={s.studentId}>{s.studentCode} — {s.nameEn}</option>
                ))}
              </select>
            </div>
            <div>
              <label htmlFor="rem-cat" className="block text-xs font-medium mb-1">{isBn ? 'ধরন' : 'Category'}</label>
              <select id="rem-cat" value={remCategory} onChange={(e) => setRemCategory(e.target.value as 'Merit' | 'Guidance' | 'Disciplinary')} className="erp-input">
                <option value="Merit">Merit / প্রশংসা</option>
                <option value="Guidance">Guidance / পরামর্শ</option>
                <option value="Disciplinary">Disciplinary / শৃঙ্খলা</option>
              </select>
            </div>
            <div>
              <label htmlFor="rem-txt" className="block text-xs font-medium mb-1">{isBn ? 'মন্তব্য' : 'Remark'}</label>
              <textarea id="rem-txt" required rows={3} value={remText} onChange={(e) => setRemText(e.target.value)} className="erp-input" />
            </div>
            <button type="submit" disabled={busy || !effectiveBranchId} className="erp-btn-primary w-full">
              {isBn ? 'মন্তব্য সংরক্ষণ করুন' : 'Save Remark'}
            </button>
          </form>

          <div className="lg:col-span-7 erp-card p-5 space-y-3">
            <h2 className="text-sm font-bold">{isBn ? 'সাম্প্রতিক মন্তব্যসমূহ' : 'Recent Student Remarks'}</h2>
            {(overview?.behaviorRemarks ?? []).length === 0 ? (
              <p className="text-xs text-slate-600 dark:text-slate-400">{isBn ? 'কোনো মন্তব্য নেই।' : 'No student remarks recorded yet.'}</p>
            ) : (
              <div className="space-y-2">
                {(overview?.behaviorRemarks ?? []).map((r) => (
                  <div key={r.id} className="rounded-md border border-slate-200 dark:border-slate-800 p-3 flex items-start justify-between gap-2">
                    <div>
                      <div className="text-sm font-semibold">{r.studentCode} · {r.studentNameEn}</div>
                      <p className="text-xs text-slate-600 dark:text-slate-300 mt-0.5">{r.remarkText}</p>
                    </div>
                    <span className="erp-badge bg-amber-50 dark:bg-amber-950/50 text-amber-800 dark:text-amber-200">{r.category}</span>
                  </div>
                ))}
              </div>
            )}
          </div>
        </div>
      )}

      {tab === 'leaves' && (
        <div className="erp-card p-5 space-y-3">
          <h2 className="text-sm font-bold">{isBn ? 'অভিভাবকের পাঠানো ছুটির আবেদন' : 'Parent Child-Leave Applications'}</h2>
          {(overview?.studentLeaves ?? []).length === 0 ? (
            <p className="text-xs text-slate-600 dark:text-slate-400">{isBn ? 'কোনো ছুটির আবেদন নেই।' : 'No child leave applications submitted yet.'}</p>
          ) : (
            <div className="space-y-2.5">
              {(overview?.studentLeaves ?? []).map((lv) => (
                <div key={lv.id} className="rounded-md border border-slate-200 dark:border-slate-800 p-3 flex flex-wrap items-center justify-between gap-3">
                  <div>
                    <div className="text-sm font-semibold">{lv.studentCode} · {lv.studentNameEn}</div>
                    <div className="text-xs text-slate-600 dark:text-slate-300">
                      {lv.fromDate} → {lv.toDate} · {lv.reason}
                    </div>
                  </div>
                  <div className="flex items-center gap-2">
                    <span className="erp-badge bg-slate-100 dark:bg-slate-800">{lv.status}</span>
                    {lv.status === 'Pending' && (
                      <>
                        <button type="button" disabled={busy} onClick={() => void handleDecideLeave(lv.id, 'Approved')} className="erp-btn-primary text-xs py-1 px-2.5 min-h-[32px]">
                          {isBn ? 'অনুমোদন' : 'Approve'}
                        </button>
                        <button type="button" disabled={busy} onClick={() => void handleDecideLeave(lv.id, 'Rejected')} className="erp-btn-secondary text-xs py-1 px-2.5 min-h-[32px]">
                          {isBn ? 'বাতিল' : 'Reject'}
                        </button>
                      </>
                    )}
                  </div>
                </div>
              ))}
            </div>
          )}
        </div>
      )}

      {tab === 'my-leave' && (
        <div className="grid grid-cols-1 lg:grid-cols-12 gap-5">
          <form onSubmit={(e) => void handleSubmitMyLeave(e)} className="lg:col-span-5 erp-card p-5 space-y-3">
            <h2 className="text-sm font-bold">{isBn ? 'আমার ছুটির আবেদন' : 'Self-Service Leave Application'}</h2>
            <div>
              <label htmlFor="myleave-type" className="block text-xs font-medium mb-1">{isBn ? 'ছুটির ধরন' : 'Leave Type'}</label>
              <select id="myleave-type" value={leaveTypeId} onChange={(e) => setLeaveTypeId(e.target.value)} className="erp-input">
                {leaveTypes.map((lt) => (
                  <option key={lt.id} value={lt.id}>{isBn ? lt.nameBn : lt.nameEn}</option>
                ))}
              </select>
            </div>
            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
              <div>
                <label htmlFor="myleave-from" className="block text-xs font-medium mb-1">{isBn ? 'শুরুর তারিখ' : 'From Date'}</label>
                <input id="myleave-from" type="date" required value={myFrom} onChange={(e) => setMyFrom(e.target.value)} className="erp-input" />
              </div>
              <div>
                <label htmlFor="myleave-to" className="block text-xs font-medium mb-1">{isBn ? 'শেষ তারিখ' : 'To Date'}</label>
                <input id="myleave-to" type="date" required value={myTo} onChange={(e) => setMyTo(e.target.value)} className="erp-input" />
              </div>
            </div>
            <div>
              <label htmlFor="myleave-reason" className="block text-xs font-medium mb-1">{isBn ? 'কারণ' : 'Reason'}</label>
              <textarea id="myleave-reason" required rows={3} value={myReason} onChange={(e) => setMyReason(e.target.value)} className="erp-input" />
            </div>
            <button type="submit" disabled={busy || !leaveTypeId} className="erp-btn-primary w-full">
              {isBn ? 'ছুটির আবেদন পাঠান' : 'Submit Leave Request'}
            </button>
          </form>

          <div className="lg:col-span-7 erp-card p-5 space-y-3">
            <h2 className="text-sm font-bold">{isBn ? 'আমার আবেদনের ইতিহাস' : 'My Leave History'}</h2>
            {myLeaves.length === 0 ? (
              <p className="text-xs text-slate-600 dark:text-slate-400">{isBn ? 'কোনো ছুটির আবেদন পাওয়া যায়নি।' : 'No leave requests submitted yet.'}</p>
            ) : (
              <div className="space-y-2">
                {myLeaves.map((lv) => (
                  <div key={lv.id} className="rounded-md border border-slate-200 dark:border-slate-800 p-3 flex items-center justify-between gap-2">
                    <div>
                      <div className="text-sm font-semibold">{lv.leaveTypeNameEn} ({lv.totalDays}d)</div>
                      <div className="text-xs text-slate-600 dark:text-slate-400">{lv.fromDate} → {lv.toDate} · {lv.reason}</div>
                    </div>
                    <span className="erp-badge bg-slate-100 dark:bg-slate-800">{lv.status}</span>
                  </div>
                ))}
              </div>
            )}
          </div>
        </div>
      )}
    </div>
  );
}
