import { useCallback, useEffect, useMemo, useState } from 'react';
import { BookOpen, RefreshCw } from 'lucide-react';
import {
  type AcademicOverviewDto,
  type ApiClientError,
  type StudentProfileDto,
  erpApi,
  localizeDigits,
} from '@sms/shared';
import { ErrorBanner } from '../../components/ErrorBanner';
import { toApiError, useApp } from '../../context/AppContext';

export function AcademicsPage() {
  const { apiBase, language, activeBranchId, controlPlane } = useApp();
  const [overview, setOverview] = useState<AcademicOverviewDto | null>(null);
  const [students, setStudents] = useState<StudentProfileDto[]>([]);
  const [error, setError] = useState<ApiClientError | null>(null);
  const [successMsg, setSuccessMsg] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const branches = useMemo(() => controlPlane?.branches ?? [], [controlPlane]);
  const wings = useMemo(() => controlPlane?.wings ?? [], [controlPlane]);

  // Academic Setup form state
  const [setupBranchId, setSetupBranchId] = useState('');
  const [setupWingId, setSetupWingId] = useState('');
  const [sessionCode, setSessionCode] = useState('2027');
  const [sessionNameEn, setSessionNameEn] = useState('Academic Year 2027');
  const [sessionNameBn, setSessionNameBn] = useState('শিক্ষাবর্ষ ২০২৭');
  const [sessionStartDate, setSessionStartDate] = useState('2027-01-01');
  const [sessionEndDate, setSessionEndDate] = useState('2027-12-31');
  const [classCode, setClassCode] = useState('CLS08');
  const [classNameEn, setClassNameEn] = useState('Class 8');
  const [classNameBn, setClassNameBn] = useState('অষ্টম শ্রেণি');
  const [sortOrder, setSortOrder] = useState(8);
  const [shiftCode, setShiftCode] = useState('DAY');
  const [shiftNameEn, setShiftNameEn] = useState('Day Shift');
  const [shiftNameBn, setShiftNameBn] = useState('দিবা শাখা');
  const [sectionName, setSectionName] = useState('Section C');
  const [sectionCapacity, setSectionCapacity] = useState(35);
  const [genderPolicy, setGenderPolicy] = useState('CoEducation');

  // Subject form state
  const [subCode, setSubCode] = useState('');
  const [subNameEn, setSubNameEn] = useState('');
  const [subNameBn, setSubNameBn] = useState('');
  const [paperType, setPaperType] = useState('SinglePaper');
  const [evaluationMode, setEvaluationMode] = useState('NumericMarks');

  // Subject Group form state
  const [grpCode, setGrpCode] = useState('');
  const [grpNameEn, setGrpNameEn] = useState('');
  const [grpNameBn, setGrpNameBn] = useState('');

  // Enrollment form state
  const [enrStudentId, setEnrStudentId] = useState('');
  const [enrSectionId, setEnrSectionId] = useState('');
  const [enrGroupId, setEnrGroupId] = useState('');
  const [enrRoll, setEnrRoll] = useState(1);
  const [enrSubjectIds, setEnrSubjectIds] = useState<string[]>([]);

  useEffect(() => {
    if (!setupBranchId && (activeBranchId || branches[0]?.id)) {
      setSetupBranchId(activeBranchId ?? branches[0].id);
    }
    if (!setupWingId && wings[0]?.id) {
      setSetupWingId(wings[0].id);
    }
  }, [activeBranchId, branches, wings, setupBranchId, setupWingId]);

  const load = useCallback(async () => {
    setError(null);
    try {
      const [ov, stu] = await Promise.all([
        erpApi.getAcademicOverview(activeBranchId ?? undefined, apiBase),
        erpApi.listStudents(apiBase),
      ]);
      setOverview(ov);
      setStudents(stu);
    } catch (err) {
      setError(toApiError(err));
    }
  }, [activeBranchId, apiBase]);

  useEffect(() => {
    void load();
  }, [load]);

  const handleCreateSetup = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!setupBranchId || !setupWingId) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      await erpApi.createAcademicSetup(
        {
          branchId: setupBranchId,
          wingId: setupWingId,
          sessionCode,
          sessionNameEn,
          sessionNameBn,
          sessionStartDate,
          sessionEndDate,
          classCode,
          classNameEn,
          classNameBn,
          sortOrder: Number(sortOrder),
          shiftCode,
          shiftNameEn,
          shiftNameBn,
          sectionName,
          sectionCapacity: Number(sectionCapacity),
          genderPolicy,
        },
        apiBase,
      );
      setSuccessMsg(
        language === 'bn'
          ? 'একাডেমিক সেশন, শ্রেণি ও শাখা সংরক্ষিত হয়েছে।'
          : `Saved ${sessionCode} · ${classNameEn} · ${sectionName}.`,
      );
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleCreateSubject = async (e: React.FormEvent) => {
    e.preventDefault();
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      const created = await erpApi.createSubject(
        { code: subCode, nameEn: subNameEn, nameBn: subNameBn, paperType, evaluationMode },
        apiBase,
      );
      setSuccessMsg(
        language === 'bn'
          ? `বিষয় ${created.code} সংরক্ষিত হয়েছে।`
          : `Subject ${created.code} (${created.nameEn}) created.`,
      );
      setSubCode('');
      setSubNameEn('');
      setSubNameBn('');
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleCreateGroup = async (e: React.FormEvent) => {
    e.preventDefault();
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      await erpApi.ensureSubjectGroup(
        { code: grpCode, nameEn: grpNameEn, nameBn: grpNameBn },
        apiBase,
      );
      setSuccessMsg(
        language === 'bn'
          ? `বিভাগ ${grpNameBn} সংরক্ষিত হয়েছে।`
          : `Subject group ${grpCode.toUpperCase()} (${grpNameEn}) saved.`,
      );
      setGrpCode('');
      setGrpNameEn('');
      setGrpNameBn('');
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleEnroll = async (e: React.FormEvent) => {
    e.preventDefault();
    const sec = overview?.sections.find((s) => s.id === enrSectionId);
    if (!enrStudentId || !sec) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      await erpApi.createEnrollment(
        {
          studentId: enrStudentId,
          academicSessionId: sec.academicSessionId,
          classId: sec.classId,
          sectionId: sec.id,
          subjectGroupId: enrGroupId || null,
          rollNumber: Number(enrRoll),
          subjects: enrSubjectIds.map((subjectId) => ({ subjectId, subjectRole: 'Compulsory' })),
        },
        apiBase,
      );
      setSuccessMsg(
        language === 'bn'
          ? 'শিক্ষার্থী সফলভাবে ভর্তি/নথিভুক্ত হয়েছে।'
          : `Enrolled student in ${sec.classNameEn} · ${sec.name} (Roll ${enrRoll}).`,
      );
      setEnrRoll((r) => r + 1);
      await load();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const toggleSubjectSelection = (id: string) => {
    setEnrSubjectIds((prev) =>
      prev.includes(id) ? prev.filter((item) => item !== id) : [...prev, id],
    );
  };

  return (
    <div data-testid="academics-panel" className="space-y-6">
      <section className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <div className="flex items-center gap-2">
            <BookOpen className="h-5 w-5 text-blue-700 dark:text-blue-400" aria-hidden="true" />
            <div>
              <h1 className="text-lg font-semibold">
                {language === 'bn' ? 'একাডেমিক কাঠামো ও ভর্তি নথিভুক্তি' : 'Academics, Sections & Enrollments'}
              </h1>
              <p className="text-xs text-slate-600 dark:text-slate-300">
                {language === 'bn'
                  ? 'শিক্ষাবর্ষ, শ্রেণি, শিফট, শাখা, বিষয় এবং শিক্ষার্থী নথিভুক্তি পরিচালনা করুন।'
                  : 'Manage academic sessions, classes, shifts, sections, subjects, groups, and student enrollments.'}
              </p>
            </div>
          </div>
          <button
            type="button"
            onClick={() => void load()}
            className="inline-flex items-center gap-1.5 rounded-lg border border-slate-300 dark:border-slate-700 px-3 py-1.5 text-sm font-medium hover:bg-slate-100 dark:hover:bg-slate-800"
          >
            <RefreshCw className="h-4 w-4" aria-hidden="true" />
            <span>{language === 'bn' ? 'রিফ্রেশ' : 'Refresh'}</span>
          </button>
        </div>

        <ErrorBanner error={error} onRetry={() => void load()} />

        {successMsg && (
          <div
            data-testid="academics-success"
            role="status"
            className="rounded-lg border border-emerald-300 dark:border-emerald-800 bg-emerald-50 dark:bg-emerald-950/40 p-3 text-sm text-emerald-900 dark:text-emerald-200"
          >
            {successMsg}
          </div>
        )}

        {/* Live Sections */}
        <div className="space-y-2">
          <h2 className="text-sm font-semibold">
            {language === 'bn' ? 'সক্রিয় শাখাসমূহ' : 'Sections & Live Seat Capacity'}
          </h2>
          {!overview || overview.sections.length === 0 ? (
            <p className="text-sm text-slate-600 dark:text-slate-300">
              {language === 'bn'
                ? 'এখনো কোনো শাখা তৈরি হয়নি। নিচের ফর্ম ব্যবহার করে প্রথম কাঠামো তৈরি করুন।'
                : 'No sections created yet. Use the Academic Setup form below to create your first session, class, and section.'}
            </p>
          ) : (
            <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-3">
              {overview.sections.map((sec) => (
                <div
                  key={sec.id}
                  data-testid="section-card"
                  className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-1"
                >
                  <div className="flex items-center justify-between gap-2">
                    <span className="font-mono text-xs font-semibold text-blue-700 dark:text-blue-300">
                      {sec.sessionCode}
                    </span>
                    <span className="rounded-full bg-slate-100 dark:bg-slate-800 px-2 py-0.5 text-xs">
                      {sec.genderPolicy}
                    </span>
                  </div>
                  <div className="font-semibold">
                    {sec.classNameEn} · {sec.name}
                  </div>
                  <div className="text-xs text-slate-600 dark:text-slate-300">
                    {sec.shiftNameEn} · {localizeDigits(String(sec.activeEnrolled), language)} /{' '}
                    {localizeDigits(String(sec.capacity), language)} seats
                  </div>
                </div>
              ))}
            </div>
          )}
        </div>

        {/* Live Subjects & Groups */}
        {overview && (
          <div className="grid grid-cols-1 md:grid-cols-2 gap-4 pt-2">
            <div className="space-y-2">
              <h2 className="text-sm font-semibold">{language === 'bn' ? 'বিষয়সমূহ' : 'Subjects'}</h2>
              <div className="flex flex-wrap gap-2">
                {overview.subjects.length === 0 ? (
                  <span className="text-xs text-slate-600 dark:text-slate-300">No subjects yet.</span>
                ) : (
                  overview.subjects.map((sub) => (
                    <span
                      key={sub.id}
                      data-testid="subject-badge"
                      className="rounded-lg border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800 px-2.5 py-1 text-xs font-medium"
                    >
                      {sub.code} · {language === 'bn' ? sub.nameBn : sub.nameEn}
                    </span>
                  ))
                )}
              </div>
            </div>
            <div className="space-y-2">
              <h2 className="text-sm font-semibold">{language === 'bn' ? 'বিভাগসমূহ' : 'Subject Groups'}</h2>
              <div className="flex flex-wrap gap-2">
                {overview.subjectGroups.length === 0 ? (
                  <span className="text-xs text-slate-600 dark:text-slate-300">No subject groups yet.</span>
                ) : (
                  overview.subjectGroups.map((grp) => (
                    <span
                      key={grp.id}
                      data-testid="subject-group-badge"
                      className="rounded-lg border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800 px-2.5 py-1 text-xs font-medium"
                    >
                      {grp.code} · {language === 'bn' ? grp.nameBn : grp.nameEn}
                    </span>
                  ))
                )}
              </div>
            </div>
          </div>
        )}
      </section>

      {/* Forms Grid */}
      <div className="grid grid-cols-1 lg:grid-cols-2 gap-6">
        {/* 1. Academic Setup Form */}
        <form
          data-testid="academic-setup-form"
          onSubmit={(e) => void handleCreateSetup(e)}
          className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-3"
        >
          <h2 className="text-base font-semibold">
            {language === 'bn' ? 'সেশন, শ্রেণি ও শাখা সেটআপ' : 'Create Session, Class, Shift & Section'}
          </h2>
          <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
            <div>
              <label htmlFor="acad-branch" className="block text-xs font-medium mb-1">Branch</label>
              <select
                id="acad-branch"
                value={setupBranchId}
                onChange={(e) => setSetupBranchId(e.target.value)}
                className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm"
              >
                {branches.map((b) => (
                  <option key={b.id} value={b.id}>
                    {b.branchCode} — {language === 'bn' ? b.nameBn : b.nameEn}
                  </option>
                ))}
              </select>
            </div>
            <div>
              <label htmlFor="acad-wing" className="block text-xs font-medium mb-1">Academic Wing</label>
              <select
                id="acad-wing"
                value={setupWingId}
                onChange={(e) => setSetupWingId(e.target.value)}
                className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm"
              >
                {wings.map((w) => (
                  <option key={w.id} value={w.id}>
                    {w.code} — {language === 'bn' ? w.nameBn : w.nameEn}
                  </option>
                ))}
              </select>
            </div>
            <div>
              <label htmlFor="acad-sess-code" className="block text-xs font-medium mb-1">Session Code</label>
              <input id="acad-sess-code" required value={sessionCode} onChange={(e) => setSessionCode(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
            </div>
            <div>
              <label htmlFor="acad-sess-en" className="block text-xs font-medium mb-1">Session Name (EN)</label>
              <input id="acad-sess-en" required value={sessionNameEn} onChange={(e) => setSessionNameEn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
            </div>
            <div>
              <label htmlFor="acad-sess-bn" className="block text-xs font-medium mb-1">Session Name (BN)</label>
              <input id="acad-sess-bn" required value={sessionNameBn} onChange={(e) => setSessionNameBn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
            </div>
            <div className="grid grid-cols-2 gap-2">
              <div>
                <label htmlFor="acad-start" className="block text-xs font-medium mb-1">Start Date</label>
                <input id="acad-start" type="date" required value={sessionStartDate} onChange={(e) => setSessionStartDate(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-2 py-2 text-xs" />
              </div>
              <div>
                <label htmlFor="acad-end" className="block text-xs font-medium mb-1">End Date</label>
                <input id="acad-end" type="date" required value={sessionEndDate} onChange={(e) => setSessionEndDate(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-2 py-2 text-xs" />
              </div>
            </div>
            <div>
              <label htmlFor="acad-cls-code" className="block text-xs font-medium mb-1">Class Code</label>
              <input id="acad-cls-code" required value={classCode} onChange={(e) => setClassCode(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
            </div>
            <div>
              <label htmlFor="acad-cls-en" className="block text-xs font-medium mb-1">Class Name (EN)</label>
              <input id="acad-cls-en" required value={classNameEn} onChange={(e) => setClassNameEn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
            </div>
            <div>
              <label htmlFor="acad-cls-bn" className="block text-xs font-medium mb-1">Class Name (BN)</label>
              <input id="acad-cls-bn" required value={classNameBn} onChange={(e) => setClassNameBn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
            </div>
            <div>
              <label htmlFor="acad-sort" className="block text-xs font-medium mb-1">Class Level (0-12)</label>
              <input id="acad-sort" type="number" min={0} max={12} required value={sortOrder} onChange={(e) => setSortOrder(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
            </div>
            <div>
              <label htmlFor="acad-shift-code" className="block text-xs font-medium mb-1">Shift Code</label>
              <input id="acad-shift-code" required value={shiftCode} onChange={(e) => setShiftCode(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
            </div>
            <div>
              <label htmlFor="acad-shift-en" className="block text-xs font-medium mb-1">Shift Name (EN)</label>
              <input id="acad-shift-en" required value={shiftNameEn} onChange={(e) => setShiftNameEn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
            </div>
            <div>
              <label htmlFor="acad-shift-bn" className="block text-xs font-medium mb-1">Shift Name (BN)</label>
              <input id="acad-shift-bn" required value={shiftNameBn} onChange={(e) => setShiftNameBn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
            </div>
            <div>
              <label htmlFor="acad-sec-name" className="block text-xs font-medium mb-1">Section Name</label>
              <input id="acad-sec-name" required value={sectionName} onChange={(e) => setSectionName(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
            </div>
            <div>
              <label htmlFor="acad-sec-cap" className="block text-xs font-medium mb-1">Seat Capacity</label>
              <input id="acad-sec-cap" type="number" min={1} max={200} required value={sectionCapacity} onChange={(e) => setSectionCapacity(Number(e.target.value))} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
            </div>
            <div>
              <label htmlFor="acad-sec-gp" className="block text-xs font-medium mb-1">Gender Policy</label>
              <select id="acad-sec-gp" value={genderPolicy} onChange={(e) => setGenderPolicy(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                <option value="CoEducation">CoEducation</option>
                <option value="BoysOnly">BoysOnly</option>
                <option value="GirlsOnly">GirlsOnly</option>
              </select>
            </div>
          </div>
          <button
            type="submit"
            disabled={busy || !setupBranchId || !setupWingId}
            data-testid="academic-setup-submit"
            className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white hover:bg-blue-800 disabled:opacity-50"
          >
            {language === 'bn' ? 'কাঠামো সংরক্ষণ করুন' : 'Save Academic Setup'}
          </button>
        </form>

        {/* 2. Enroll Student Form */}
        <form
          data-testid="create-enrollment-form"
          onSubmit={(e) => void handleEnroll(e)}
          className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-3"
        >
          <h2 className="text-base font-semibold">
            {language === 'bn' ? 'শিক্ষার্থী নথিভুক্তি (রোল ও বিষয়)' : 'Enroll Student into Section'}
          </h2>
          <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
            <div className="sm:col-span-2">
              <label htmlFor="enr-student" className="block text-xs font-medium mb-1">Student</label>
              <select
                id="enr-student"
                required
                value={enrStudentId}
                onChange={(e) => setEnrStudentId(e.target.value)}
                className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm"
              >
                <option value="">-- Select Student --</option>
                {students.map((st) => (
                  <option key={st.studentId} value={st.studentId}>
                    {st.studentCode} — {language === 'bn' ? st.nameBn : st.nameEn}
                  </option>
                ))}
              </select>
            </div>
            <div className="sm:col-span-2">
              <label htmlFor="enr-section" className="block text-xs font-medium mb-1">Target Section</label>
              <select
                id="enr-section"
                required
                value={enrSectionId}
                onChange={(e) => setEnrSectionId(e.target.value)}
                className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm"
              >
                <option value="">-- Select Section --</option>
                {(overview?.sections ?? []).map((sec) => (
                  <option key={sec.id} value={sec.id}>
                    {sec.sessionCode} · {sec.classNameEn} · {sec.name} ({sec.activeEnrolled}/{sec.capacity})
                  </option>
                ))}
              </select>
            </div>
            <div>
              <label htmlFor="enr-group" className="block text-xs font-medium mb-1">Subject Group (Optional)</label>
              <select
                id="enr-group"
                value={enrGroupId}
                onChange={(e) => setEnrGroupId(e.target.value)}
                className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm"
              >
                <option value="">None / General</option>
                {(overview?.subjectGroups ?? []).map((g) => (
                  <option key={g.id} value={g.id}>
                    {g.code} — {language === 'bn' ? g.nameBn : g.nameEn}
                  </option>
                ))}
              </select>
            </div>
            <div>
              <label htmlFor="enr-roll" className="block text-xs font-medium mb-1">Roll Number</label>
              <input
                id="enr-roll"
                type="number"
                min={1}
                required
                value={enrRoll}
                onChange={(e) => setEnrRoll(Number(e.target.value))}
                className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm"
              />
            </div>
          </div>
          {overview && overview.subjects.length > 0 && (
            <div className="space-y-1.5">
              <div className="text-xs font-medium">Subjects</div>
              <div className="flex flex-wrap gap-2">
                {overview.subjects.map((sub) => (
                  <label
                    key={sub.id}
                    className="inline-flex items-center gap-1.5 rounded-lg border border-slate-200 dark:border-slate-700 px-2.5 py-1 text-xs cursor-pointer"
                  >
                    <input
                      type="checkbox"
                      checked={enrSubjectIds.includes(sub.id)}
                      onChange={() => toggleSubjectSelection(sub.id)}
                    />
                    <span>{sub.code}</span>
                  </label>
                ))}
              </div>
            </div>
          )}
          <button
            type="submit"
            disabled={busy || !enrStudentId || !enrSectionId}
            data-testid="create-enrollment-submit"
            className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white hover:bg-blue-800 disabled:opacity-50"
          >
            {language === 'bn' ? 'নথিভুক্ত করুন' : 'Enroll Student'}
          </button>
        </form>

        {/* 3. Add Subject Form */}
        <form
          data-testid="create-subject-form"
          onSubmit={(e) => void handleCreateSubject(e)}
          className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-3"
        >
          <h2 className="text-base font-semibold">{language === 'bn' ? 'নতুন বিষয় যোগ করুন' : 'Add Subject'}</h2>
          <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
            <div>
              <label htmlFor="sub-code" className="block text-xs font-medium mb-1">Subject Code</label>
              <input id="sub-code" required placeholder="ICT101" value={subCode} onChange={(e) => setSubCode(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
            </div>
            <div>
              <label htmlFor="sub-en" className="block text-xs font-medium mb-1">Name (EN)</label>
              <input id="sub-en" required placeholder="ICT" value={subNameEn} onChange={(e) => setSubNameEn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
            </div>
            <div>
              <label htmlFor="sub-bn" className="block text-xs font-medium mb-1">Name (BN)</label>
              <input id="sub-bn" required placeholder="তথ্য ও যোগাযোগ প্রযুক্তি" value={subNameBn} onChange={(e) => setSubNameBn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
            </div>
            <div>
              <label htmlFor="sub-paper" className="block text-xs font-medium mb-1">Paper Type</label>
              <select id="sub-paper" value={paperType} onChange={(e) => setPaperType(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                <option value="SinglePaper">SinglePaper</option>
                <option value="FirstPaper">FirstPaper</option>
                <option value="SecondPaper">SecondPaper</option>
              </select>
            </div>
            <div className="sm:col-span-2">
              <label htmlFor="sub-eval" className="block text-xs font-medium mb-1">Evaluation Mode</label>
              <select id="sub-eval" value={evaluationMode} onChange={(e) => setEvaluationMode(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                <option value="NumericMarks">NumericMarks</option>
                <option value="SymbolCompetency">SymbolCompetency</option>
              </select>
            </div>
          </div>
          <button
            type="submit"
            disabled={busy}
            data-testid="create-subject-submit"
            className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white hover:bg-blue-800 disabled:opacity-50"
          >
            {language === 'bn' ? 'বিষয় যোগ করুন' : 'Add Subject'}
          </button>
        </form>

        {/* 4. Add Subject Group Form */}
        <form
          data-testid="create-group-form"
          onSubmit={(e) => void handleCreateGroup(e)}
          className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-3"
        >
          <h2 className="text-base font-semibold">{language === 'bn' ? 'বিষয় বিভাগ যোগ করুন' : 'Add Subject Group'}</h2>
          <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
            <div>
              <label htmlFor="grp-code" className="block text-xs font-medium mb-1">Group Code</label>
              <input id="grp-code" required placeholder="BUS" value={grpCode} onChange={(e) => setGrpCode(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
            </div>
            <div>
              <label htmlFor="grp-en" className="block text-xs font-medium mb-1">Name (EN)</label>
              <input id="grp-en" required placeholder="Business Studies" value={grpNameEn} onChange={(e) => setGrpNameEn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
            </div>
            <div className="sm:col-span-2">
              <label htmlFor="grp-bn" className="block text-xs font-medium mb-1">Name (BN)</label>
              <input id="grp-bn" required placeholder="ব্যবসায় শিক্ষা" value={grpNameBn} onChange={(e) => setGrpNameBn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
            </div>
          </div>
          <button
            type="submit"
            disabled={busy}
            data-testid="create-group-submit"
            className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white hover:bg-blue-800 disabled:opacity-50"
          >
            {language === 'bn' ? 'বিভাগ সংরক্ষণ করুন' : 'Save Subject Group'}
          </button>
        </form>
      </div>

      {/* Active Enrollments List */}
      {overview && (
        <section className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-3">
          <h2 className="text-base font-semibold">
            {language === 'bn' ? 'সাম্প্রতিক নথিভুক্তি' : 'Active Enrollments'}
          </h2>
          {overview.enrollments.length === 0 ? (
            <p className="text-sm text-slate-600 dark:text-slate-300">No enrollments yet.</p>
          ) : (
            <div className="overflow-x-auto">
              <table className="w-full text-left text-sm">
                <thead>
                  <tr className="border-b border-slate-200 dark:border-slate-800 text-xs text-slate-600 dark:text-slate-300">
                    <th className="py-2 pr-3">Code</th>
                    <th className="py-2 pr-3">Student</th>
                    <th className="py-2 pr-3">Class &amp; Section</th>
                    <th className="py-2 pr-3">Roll</th>
                    <th className="py-2">Status</th>
                  </tr>
                </thead>
                <tbody>
                  {overview.enrollments.map((enr) => (
                    <tr key={enr.enrollmentId} data-testid="enrollment-row" className="border-b border-slate-100 dark:border-slate-800/60">
                      <td className="py-2 pr-3 font-mono text-xs">{enr.studentCode}</td>
                      <td className="py-2 pr-3">{language === 'bn' ? enr.studentNameBn : enr.studentNameEn}</td>
                      <td className="py-2 pr-3">
                        {enr.sessionCode} · {enr.classNameEn} · {enr.sectionName}
                      </td>
                      <td className="py-2 pr-3">{localizeDigits(String(enr.rollNumber), language)}</td>
                      <td className="py-2">{enr.status}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </section>
      )}
    </div>
  );
}
