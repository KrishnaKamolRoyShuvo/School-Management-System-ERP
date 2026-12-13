import { useCallback, useEffect, useMemo, useState } from 'react';
import { RefreshCw, Shield, UserPlus, Users } from 'lucide-react';
import {
  type ApiClientError,
  type EmployeeProfileDto,
  type GuardianLinkDto,
  type StudentProfileDto,
  erpApi,
} from '@sms/shared';
import { ErrorBanner } from '../../components/ErrorBanner';
import { toApiError, useApp } from '../../context/AppContext';

export function PeoplePage() {
  const { apiBase, language, t, activeBranchId, controlPlane } = useApp();
  const [activeTab, setActiveTab] = useState<'students' | 'employees'>('students');
  const [students, setStudents] = useState<StudentProfileDto[]>([]);
  const [employees, setEmployees] = useState<EmployeeProfileDto[]>([]);
  const [searchQuery, setSearchQuery] = useState('');
  const [error, setError] = useState<ApiClientError | null>(null);
  const [successMsg, setSuccessMsg] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const branches = useMemo(() => controlPlane?.branches ?? [], [controlPlane]);
  const wings = useMemo(() => controlPlane?.wings ?? [], [controlPlane]);

  // Create Student form
  const [showCreateStudent, setShowCreateStudent] = useState(false);
  const [stuBranchId, setStuBranchId] = useState('');
  const [stuWingId, setStuWingId] = useState('');
  const [studentCode, setStudentCode] = useState('');
  const [stuNameEn, setStuNameEn] = useState('');
  const [stuNameBn, setStuNameBn] = useState('');
  const [stuDob, setStuDob] = useState('2012-05-10');
  const [stuGender, setStuGender] = useState('Male');
  const [stuBlood, setStuBlood] = useState('O+');
  const [stuReligion, setStuReligion] = useState('Islam');
  const [stuPhone, setStuPhone] = useState('+8801711223344');
  const [stuAddressEn, setStuAddressEn] = useState('Dhanmondi, Dhaka');
  const [stuAddressBn, setStuAddressBn] = useState('ধানমন্ডি, ঢাকা');
  const [stuBirthReg, setStuBirthReg] = useState('');

  // Guardian Drawer / Panel
  const [selectedStudent, setSelectedStudent] = useState<StudentProfileDto | null>(null);
  const [flagReasons, setFlagReasons] = useState<Record<string, string>>({});
  const [flagDrafts, setFlagDrafts] = useState<Record<string, GuardianLinkDto>>({});
  const [gNameEn, setGNameEn] = useState('');
  const [gNameBn, setGNameBn] = useState('');
  const [gDob, setGDob] = useState('1982-03-15');
  const [gGender, setGGender] = useState('Male');
  const [gRel, setGRel] = useState('Father');
  const [gLegal, setGLegal] = useState(true);
  const [gPhone, setGPhone] = useState('+8801711998877');
  const [gAddrEn, setGAddrEn] = useState('Dhanmondi, Dhaka');
  const [gAddrBn, setGAddrBn] = useState('ধানমন্ডি, ঢাকা');
  const [gReplaceLinkId, setGReplaceLinkId] = useState('');

  // Create Employee form
  const [showCreateEmployee, setShowCreateEmployee] = useState(false);
  const [empBranchId, setEmpBranchId] = useState('');
  const [empCode, setEmpCode] = useState('');
  const [empNameEn, setEmpNameEn] = useState('');
  const [empNameBn, setEmpNameBn] = useState('');
  const [empDob, setEmpDob] = useState('1988-08-20');
  const [empGender, setEmpGender] = useState('Male');
  const [empPhone, setEmpPhone] = useState('+8801712345678');
  const [empAddrEn, setEmpAddrEn] = useState('Mirpur, Dhaka');
  const [empAddrBn, setEmpAddrBn] = useState('মিরপুর, ঢাকা');
  const [empCategory, setEmpCategory] = useState('Permanent');
  const [empDept, setEmpDept] = useState('Science');
  const [empDesig, setEmpDesig] = useState('Senior Teacher');

  useEffect(() => {
    const defaultBranch = activeBranchId ?? branches[0]?.id ?? '';
    if (!stuBranchId && defaultBranch) setStuBranchId(defaultBranch);
    if (!empBranchId && defaultBranch) setEmpBranchId(defaultBranch);
    if (!stuWingId && wings[0]?.id) setStuWingId(wings[0].id);
  }, [activeBranchId, branches, wings, stuBranchId, empBranchId, stuWingId]);

  const loadAll = useCallback(async () => {
    setError(null);
    try {
      const [stu, emp] = await Promise.all([
        erpApi.listStudents(apiBase),
        erpApi.listEmployees(activeBranchId ?? undefined, apiBase),
      ]);
      setStudents(stu);
      setEmployees(emp);
    } catch (err) {
      setError(toApiError(err));
    }
  }, [activeBranchId, apiBase]);

  useEffect(() => {
    void loadAll();
  }, [loadAll]);

  const openGuardianPanel = async (studentId: string) => {
    setError(null);
    setSuccessMsg(null);
    try {
      const full = await erpApi.getStudent(studentId, apiBase);
      setSelectedStudent(full);
      const drafts: Record<string, GuardianLinkDto> = {};
      for (const g of full.guardians ?? []) {
        drafts[g.linkId] = { ...g };
      }
      setFlagDrafts(drafts);
      setGReplaceLinkId('');
    } catch (err) {
      setError(toApiError(err));
    }
  };

  const handleCreateStudent = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!stuBranchId || !stuWingId) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      const created = await erpApi.createStudent(
        {
          branchId: stuBranchId,
          wingId: stuWingId,
          studentCode,
          nameEn: stuNameEn,
          nameBn: stuNameBn,
          dateOfBirth: stuDob,
          gender: stuGender,
          bloodGroup: stuBlood,
          religion: stuReligion,
          addressEn: stuAddressEn,
          addressBn: stuAddressBn,
          phoneE164: stuPhone,
          birthRegistrationNumber: stuBirthReg || null,
        },
        apiBase,
      );
      setSuccessMsg(`Registered student ${created.studentCode} (${created.nameEn}).`);
      setStudentCode('');
      setStuNameEn('');
      setStuNameBn('');
      setStuBirthReg('');
      setShowCreateStudent(false);
      await loadAll();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleLinkGuardian = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!selectedStudent) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      await erpApi.linkGuardian(
        selectedStudent.studentId,
        {
          nameEn: gNameEn,
          nameBn: gNameBn,
          dateOfBirth: gDob,
          gender: gGender,
          addressEn: gAddrEn,
          addressBn: gAddrBn,
          phoneE164: gPhone,
          relationship: gRel,
          isLegalGuardian: gLegal,
          replaceLinkId: gReplaceLinkId || null,
        },
        apiBase,
      );
      await openGuardianPanel(selectedStudent.studentId);
      setSuccessMsg(`Linked guardian ${gNameEn} (${gRel}).`);
      setGNameEn('');
      setGNameBn('');
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleSaveGuardianFlags = async (linkId: string) => {
    if (!selectedStudent) return;
    const draft = flagDrafts[linkId];
    if (!draft) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      await erpApi.updateGuardianFlags(
        selectedStudent.studentId,
        linkId,
        {
          seeResults: draft.seeResults,
          seeAttendance: draft.seeAttendance,
          seeFeesAndPay: draft.seeFeesAndPay,
          getSms: draft.getSms,
          pickUpChild: draft.pickUpChild,
          reason: flagReasons[linkId]?.trim() || 'Guardian flag update via admin portal',
        },
        apiBase,
      );
      await openGuardianPanel(selectedStudent.studentId);
      setSuccessMsg(`Updated guardian permissions for ${draft.nameEn}.`);
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const handleCreateEmployee = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!empBranchId) return;
    setError(null);
    setSuccessMsg(null);
    setBusy(true);
    try {
      const created = await erpApi.createEmployee(
        {
          branchId: empBranchId,
          employeeCode: empCode,
          nameEn: empNameEn,
          nameBn: empNameBn,
          dateOfBirth: empDob,
          gender: empGender,
          addressEn: empAddrEn,
          addressBn: empAddrBn,
          phoneE164: empPhone,
          employmentCategory: empCategory,
          departmentName: empDept,
          designationName: empDesig,
        },
        apiBase,
      );
      setSuccessMsg(`Added employee ${created.employeeCode} (${created.nameEn}).`);
      setEmpCode('');
      setEmpNameEn('');
      setEmpNameBn('');
      setShowCreateEmployee(false);
      await loadAll();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setBusy(false);
    }
  };

  const filteredStudents = students.filter((st) => {
    const q = searchQuery.trim().toLowerCase();
    if (!q) return true;
    return (
      st.studentCode.toLowerCase().includes(q) ||
      st.nameEn.toLowerCase().includes(q) ||
      st.nameBn.toLowerCase().includes(q)
    );
  });

  const activeGuardianCount = selectedStudent?.guardians?.length ?? 0;
  const guardianLimitBlocked = activeGuardianCount >= 2 && !gReplaceLinkId;

  return (
    <div className="space-y-6">
      <section className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div className="flex items-center gap-2">
            <Users className="h-5 w-5 text-blue-700 dark:text-blue-400" aria-hidden="true" />
            <h1 className="text-lg font-semibold">{t.navPeople}</h1>
          </div>
          <div className="flex flex-wrap items-center gap-2">
            <button
              type="button"
              data-testid="tab-students"
              onClick={() => setActiveTab('students')}
              className={`rounded-lg px-3 py-1.5 text-sm font-medium ${
                activeTab === 'students'
                  ? 'bg-blue-700 text-white'
                  : 'border border-slate-300 dark:border-slate-700 hover:bg-slate-100 dark:hover:bg-slate-800'
              }`}
            >
              {language === 'bn' ? 'শিক্ষার্থী ও অভিভাবক' : 'Students & Guardians'} ({students.length})
            </button>
            <button
              type="button"
              data-testid="tab-employees"
              onClick={() => setActiveTab('employees')}
              className={`rounded-lg px-3 py-1.5 text-sm font-medium ${
                activeTab === 'employees'
                  ? 'bg-blue-700 text-white'
                  : 'border border-slate-300 dark:border-slate-700 hover:bg-slate-100 dark:hover:bg-slate-800'
              }`}
            >
              {language === 'bn' ? 'শিক্ষক ও কর্মচারী' : 'Employees & Staff'} ({employees.length})
            </button>
            <button
              type="button"
              onClick={() => void loadAll()}
              className="inline-flex items-center gap-1.5 rounded-lg border border-slate-300 dark:border-slate-700 px-3 py-1.5 text-sm font-medium hover:bg-slate-100 dark:hover:bg-slate-800"
            >
              <RefreshCw className="h-4 w-4" aria-hidden="true" />
              <span>{language === 'bn' ? 'রিফ্রেশ' : 'Refresh'}</span>
            </button>
          </div>
        </div>

        <ErrorBanner error={error} onRetry={() => void loadAll()} />

        {successMsg && (
          <div
            data-testid="people-success"
            role="status"
            className="rounded-lg border border-emerald-300 dark:border-emerald-800 bg-emerald-50 dark:bg-emerald-950/40 p-3 text-sm text-emerald-900 dark:text-emerald-200"
          >
            {successMsg}
          </div>
        )}

        {activeTab === 'students' ? (
          <div data-testid="students-panel" className="space-y-4">
            <div className="flex flex-wrap items-center justify-between gap-3">
              <div className="flex-1 min-w-[200px] max-w-sm">
                <label htmlFor="student-search" className="sr-only">Search students</label>
                <input
                  id="student-search"
                  type="search"
                  placeholder={language === 'bn' ? 'নাম বা কোড দিয়ে খুঁজুন...' : 'Search by name or student code...'}
                  value={searchQuery}
                  onChange={(e) => setSearchQuery(e.target.value)}
                  className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm"
                />
              </div>
              <button
                type="button"
                data-testid="toggle-create-student"
                onClick={() => setShowCreateStudent((v) => !v)}
                className="inline-flex items-center gap-1.5 rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white hover:bg-blue-800"
              >
                <UserPlus className="h-4 w-4" aria-hidden="true" />
                <span>{language === 'bn' ? 'নতুন শিক্ষার্থী' : 'Register Student'}</span>
              </button>
            </div>

            {showCreateStudent && (
              <form
                data-testid="create-student-form"
                onSubmit={(e) => void handleCreateStudent(e)}
                className="rounded-xl border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/60 p-4 space-y-3"
              >
                <h2 className="text-sm font-semibold">New Student Registration</h2>
                <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-3">
                  <div>
                    <label htmlFor="stu-branch" className="block text-xs font-medium mb-1">Branch</label>
                    <select id="stu-branch" value={stuBranchId} onChange={(e) => setStuBranchId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                      {branches.map((b) => (
                        <option key={b.id} value={b.id}>{b.branchCode} — {b.nameEn}</option>
                      ))}
                    </select>
                  </div>
                  <div>
                    <label htmlFor="stu-wing" className="block text-xs font-medium mb-1">Wing</label>
                    <select id="stu-wing" value={stuWingId} onChange={(e) => setStuWingId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                      {wings.map((w) => (
                        <option key={w.id} value={w.id}>{w.code} — {w.nameEn}</option>
                      ))}
                    </select>
                  </div>
                  <div>
                    <label htmlFor="stu-code" className="block text-xs font-medium mb-1">Student Code</label>
                    <input id="stu-code" required placeholder="DHKA-2027-0101" value={studentCode} onChange={(e) => setStudentCode(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="stu-name-en" className="block text-xs font-medium mb-1">Full Name (EN)</label>
                    <input id="stu-name-en" required value={stuNameEn} onChange={(e) => setStuNameEn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="stu-name-bn" className="block text-xs font-medium mb-1">Full Name (BN)</label>
                    <input id="stu-name-bn" required value={stuNameBn} onChange={(e) => setStuNameBn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="stu-dob" className="block text-xs font-medium mb-1">Date of Birth</label>
                    <input id="stu-dob" type="date" required value={stuDob} onChange={(e) => setStuDob(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="stu-gender" className="block text-xs font-medium mb-1">Gender</label>
                    <select id="stu-gender" value={stuGender} onChange={(e) => setStuGender(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                      <option value="Male">Male</option>
                      <option value="Female">Female</option>
                      <option value="Other">Other</option>
                    </select>
                  </div>
                  <div>
                    <label htmlFor="stu-blood" className="block text-xs font-medium mb-1">Blood Group</label>
                    <select id="stu-blood" value={stuBlood} onChange={(e) => setStuBlood(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                      {['A+', 'A-', 'B+', 'B-', 'AB+', 'AB-', 'O+', 'O-', 'Unknown'].map((bg) => (
                        <option key={bg} value={bg}>{bg}</option>
                      ))}
                    </select>
                  </div>
                  <div>
                    <label htmlFor="stu-religion" className="block text-xs font-medium mb-1">Religion</label>
                    <input id="stu-religion" required value={stuReligion} onChange={(e) => setStuReligion(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="stu-phone" className="block text-xs font-medium mb-1">Phone (E.164)</label>
                    <input id="stu-phone" required value={stuPhone} onChange={(e) => setStuPhone(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="stu-addr-en" className="block text-xs font-medium mb-1">Address (EN)</label>
                    <input id="stu-addr-en" required value={stuAddressEn} onChange={(e) => setStuAddressEn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="stu-addr-bn" className="block text-xs font-medium mb-1">Address (BN)</label>
                    <input id="stu-addr-bn" required value={stuAddressBn} onChange={(e) => setStuAddressBn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="stu-brc" className="block text-xs font-medium mb-1">Birth Reg. No (Optional)</label>
                    <input id="stu-brc" value={stuBirthReg} onChange={(e) => setStuBirthReg(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                </div>
                <button
                  type="submit"
                  disabled={busy}
                  data-testid="create-student-submit"
                  className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white hover:bg-blue-800 disabled:opacity-50"
                >
                  Submit Registration
                </button>
              </form>
            )}

            {filteredStudents.length === 0 ? (
              <p className="text-sm text-slate-600 dark:text-slate-300">
                No students match your filter. Register a student above or seed sample data on the Dashboard.
              </p>
            ) : (
              <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
                {filteredStudents.map((st) => (
                  <div key={st.studentId} data-testid="student-card" className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 flex flex-wrap items-center justify-between gap-3">
                    <div>
                      <div className="font-mono text-xs text-blue-700 dark:text-blue-300">{st.studentCode}</div>
                      <div className="font-semibold">{language === 'bn' ? st.nameBn : st.nameEn}</div>
                      <div className="text-xs text-slate-600 dark:text-slate-300 mt-1">
                        {st.gender} · {st.bloodGroup} · {st.status}
                      </div>
                    </div>
                    <div className="flex flex-wrap items-center gap-2">
                      <a
                        href={erpApi.getStudentIdCardPdfUrl(st.studentId, apiBase)}
                        target="_blank"
                        rel="noreferrer"
                        data-testid={`student-id-card-pdf-${st.studentId}`}
                        className="inline-flex items-center gap-1 rounded-md border border-teal-700 px-2.5 py-1.5 text-xs font-semibold text-teal-700 dark:text-teal-300 dark:border-teal-400 hover:bg-teal-50 dark:hover:bg-teal-950/30"
                      >
                        ID Card PDF
                      </a>
                      <button
                        type="button"
                        data-testid="manage-guardians-btn"
                        onClick={() => void openGuardianPanel(st.studentId)}
                        className="inline-flex items-center gap-1.5 rounded-md border border-slate-300 dark:border-slate-700 px-3 py-1.5 text-xs font-medium hover:bg-slate-100 dark:hover:bg-slate-800"
                      >
                        <Shield className="h-3.5 w-3.5" aria-hidden="true" />
                        <span>Manage Guardians</span>
                      </button>
                    </div>
                  </div>
                ))}
              </div>
            )}
          </div>
        ) : (
          <div data-testid="employees-panel" className="space-y-4">
            <div className="flex justify-end">
              <button
                type="button"
                data-testid="toggle-create-employee"
                onClick={() => setShowCreateEmployee((v) => !v)}
                className="inline-flex items-center gap-1.5 rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white hover:bg-blue-800"
              >
                <UserPlus className="h-4 w-4" aria-hidden="true" />
                <span>{language === 'bn' ? 'নতুন কর্মচারী' : 'Add Employee'}</span>
              </button>
            </div>

            {showCreateEmployee && (
              <form
                data-testid="create-employee-form"
                onSubmit={(e) => void handleCreateEmployee(e)}
                className="rounded-xl border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/60 p-4 space-y-3"
              >
                <h2 className="text-sm font-semibold">Add Teacher / Staff Member</h2>
                <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-3">
                  <div>
                    <label htmlFor="emp-branch" className="block text-xs font-medium mb-1">Branch</label>
                    <select id="emp-branch" value={empBranchId} onChange={(e) => setEmpBranchId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                      {branches.map((b) => (
                        <option key={b.id} value={b.id}>{b.branchCode} — {b.nameEn}</option>
                      ))}
                    </select>
                  </div>
                  <div>
                    <label htmlFor="emp-code" className="block text-xs font-medium mb-1">Employee Code</label>
                    <input id="emp-code" required placeholder="EMP-W1-01" value={empCode} onChange={(e) => setEmpCode(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="emp-name-en" className="block text-xs font-medium mb-1">Full Name (EN)</label>
                    <input id="emp-name-en" required value={empNameEn} onChange={(e) => setEmpNameEn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="emp-name-bn" className="block text-xs font-medium mb-1">Full Name (BN)</label>
                    <input id="emp-name-bn" required value={empNameBn} onChange={(e) => setEmpNameBn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="emp-dob" className="block text-xs font-medium mb-1">Date of Birth</label>
                    <input id="emp-dob" type="date" required value={empDob} onChange={(e) => setEmpDob(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="emp-gender" className="block text-xs font-medium mb-1">Gender</label>
                    <select id="emp-gender" value={empGender} onChange={(e) => setEmpGender(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                      <option value="Male">Male</option>
                      <option value="Female">Female</option>
                      <option value="Other">Other</option>
                    </select>
                  </div>
                  <div>
                    <label htmlFor="emp-phone" className="block text-xs font-medium mb-1">Phone (E.164)</label>
                    <input id="emp-phone" required value={empPhone} onChange={(e) => setEmpPhone(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="emp-cat" className="block text-xs font-medium mb-1">Employment Category</label>
                    <select id="emp-cat" value={empCategory} onChange={(e) => setEmpCategory(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                      <option value="Permanent">Permanent</option>
                      <option value="MpoEnlisted">MpoEnlisted</option>
                      <option value="Probationary">Probationary</option>
                      <option value="PartTime">PartTime</option>
                      <option value="Contractual">Contractual</option>
                    </select>
                  </div>
                  <div>
                    <label htmlFor="emp-dept" className="block text-xs font-medium mb-1">Department</label>
                    <input id="emp-dept" required value={empDept} onChange={(e) => setEmpDept(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="emp-desig" className="block text-xs font-medium mb-1">Designation</label>
                    <input id="emp-desig" required value={empDesig} onChange={(e) => setEmpDesig(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="emp-addr-en" className="block text-xs font-medium mb-1">Address (EN)</label>
                    <input id="emp-addr-en" required value={empAddrEn} onChange={(e) => setEmpAddrEn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                  <div>
                    <label htmlFor="emp-addr-bn" className="block text-xs font-medium mb-1">Address (BN)</label>
                    <input id="emp-addr-bn" required value={empAddrBn} onChange={(e) => setEmpAddrBn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
                  </div>
                </div>
                <button
                  type="submit"
                  disabled={busy}
                  data-testid="create-employee-submit"
                  className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white hover:bg-blue-800 disabled:opacity-50"
                >
                  Save Employee
                </button>
              </form>
            )}

            {employees.length === 0 ? (
              <p className="text-sm text-slate-600 dark:text-slate-300">No employees recorded yet.</p>
            ) : (
              <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
                {employees.map((emp) => (
                  <div key={emp.employeeId} data-testid="employee-card" className="rounded-lg border border-slate-200 dark:border-slate-800 p-4">
                    <div className="font-mono text-xs text-blue-700 dark:text-blue-300">{emp.employeeCode}</div>
                    <div className="font-semibold">{language === 'bn' ? emp.nameBn : emp.nameEn}</div>
                    <div className="text-xs text-slate-600 dark:text-slate-300 mt-1">
                      {emp.designationName} · {emp.departmentName} · {emp.employmentCategory}
                    </div>
                  </div>
                ))}
              </div>
            )}
          </div>
        )}
      </section>

      {/* Guardian Management Panel */}
      {selectedStudent && (
        <section
          data-testid="guardian-panel"
          className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-4"
        >
          <div className="flex flex-wrap items-center justify-between gap-2">
            <div>
              <h2 className="text-base font-semibold">
                Guardians for {language === 'bn' ? selectedStudent.nameBn : selectedStudent.nameEn} ({selectedStudent.studentCode})
              </h2>
              <p className="text-xs text-slate-600 dark:text-slate-300">
                Maximum 2 active guardians per student (enforced by PostgreSQL trigger).
              </p>
            </div>
            <button
              type="button"
              onClick={() => setSelectedStudent(null)}
              className="rounded-lg border border-slate-300 dark:border-slate-700 px-3 py-1.5 text-xs font-medium"
            >
              Close
            </button>
          </div>

          {(selectedStudent.guardians ?? []).length === 0 ? (
            <p className="text-sm text-slate-600 dark:text-slate-300">No guardians linked yet.</p>
          ) : (
            <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
              {(selectedStudent.guardians ?? []).map((g) => {
                const draft = flagDrafts[g.linkId] ?? g;
                return (
                  <div key={g.linkId} data-testid="guardian-card" className="rounded-lg border border-slate-200 dark:border-slate-800 p-4 space-y-3">
                    <div className="flex items-center justify-between gap-2">
                      <div>
                        <div className="font-semibold">{language === 'bn' ? g.nameBn : g.nameEn}</div>
                        <div className="text-xs text-slate-600 dark:text-slate-300">
                          {g.relationship} · {g.phoneE164} {g.isLegalGuardian ? '· Legal Guardian' : ''}
                        </div>
                      </div>
                    </div>
                    <div className="grid grid-cols-2 gap-2 text-xs">
                      {(
                        [
                          ['seeResults', 'See Results'],
                          ['seeAttendance', 'See Attendance'],
                          ['seeFeesAndPay', 'See Fees & Pay'],
                          ['getSms', 'Receive SMS'],
                          ['pickUpChild', 'Pick Up Child'],
                        ] as const
                      ).map(([key, label]) => (
                        <label key={key} className="inline-flex items-center gap-1.5 cursor-pointer">
                          <input
                            type="checkbox"
                            checked={draft[key]}
                            onChange={(e) =>
                              setFlagDrafts((prev) => ({
                                ...prev,
                                [g.linkId]: { ...draft, [key]: e.target.checked },
                              }))
                            }
                          />
                          <span>{label}</span>
                        </label>
                      ))}
                    </div>
                    <div>
                      <label htmlFor={`reason-${g.linkId}`} className="block text-xs font-medium mb-1">Audit Reason</label>
                      <input
                        id={`reason-${g.linkId}`}
                        placeholder="Reason for permission update"
                        value={flagReasons[g.linkId] ?? ''}
                        onChange={(e) =>
                          setFlagReasons((prev) => ({ ...prev, [g.linkId]: e.target.value }))
                        }
                        className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-2.5 py-1.5 text-xs"
                      />
                    </div>
                    <button
                      type="button"
                      disabled={busy}
                      data-testid="save-guardian-flags-btn"
                      onClick={() => void handleSaveGuardianFlags(g.linkId)}
                      className="rounded-lg bg-blue-700 px-3 py-1.5 text-xs font-semibold text-white hover:bg-blue-800 disabled:opacity-50"
                    >
                      Save Flags
                    </button>
                  </div>
                );
              })}
            </div>
          )}

          <form
            data-testid="link-guardian-form"
            onSubmit={(e) => void handleLinkGuardian(e)}
            className="rounded-lg border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/60 p-4 space-y-3"
          >
            <h3 className="text-sm font-semibold">Link New Guardian</h3>
            <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-3">
              <div>
                <label htmlFor="g-name-en" className="block text-xs font-medium mb-1">Guardian Name (EN)</label>
                <input id="g-name-en" required value={gNameEn} onChange={(e) => setGNameEn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
              </div>
              <div>
                <label htmlFor="g-name-bn" className="block text-xs font-medium mb-1">Guardian Name (BN)</label>
                <input id="g-name-bn" required value={gNameBn} onChange={(e) => setGNameBn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
              </div>
              <div>
                <label htmlFor="g-rel" className="block text-xs font-medium mb-1">Relationship</label>
                <select id="g-rel" value={gRel} onChange={(e) => setGRel(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                  <option value="Father">Father</option>
                  <option value="Mother">Mother</option>
                  <option value="LegalGuardian">LegalGuardian</option>
                </select>
              </div>
              <div>
                <label htmlFor="g-dob" className="block text-xs font-medium mb-1">Date of Birth</label>
                <input id="g-dob" type="date" required value={gDob} onChange={(e) => setGDob(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
              </div>
              <div>
                <label htmlFor="g-gender" className="block text-xs font-medium mb-1">Gender</label>
                <select id="g-gender" value={gGender} onChange={(e) => setGGender(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                  <option value="Male">Male</option>
                  <option value="Female">Female</option>
                  <option value="Other">Other</option>
                </select>
              </div>
              <div>
                <label htmlFor="g-phone" className="block text-xs font-medium mb-1">Phone (E.164)</label>
                <input id="g-phone" required value={gPhone} onChange={(e) => setGPhone(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
              </div>
              <div>
                <label htmlFor="g-addr-en" className="block text-xs font-medium mb-1">Address (EN)</label>
                <input id="g-addr-en" required value={gAddrEn} onChange={(e) => setGAddrEn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
              </div>
              <div>
                <label htmlFor="g-addr-bn" className="block text-xs font-medium mb-1">Address (BN)</label>
                <input id="g-addr-bn" required value={gAddrBn} onChange={(e) => setGAddrBn(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm" />
              </div>
              {activeGuardianCount >= 2 && (
                <div>
                  <label htmlFor="g-replace" className="block text-xs font-medium mb-1">Replace Existing Guardian</label>
                  <select id="g-replace" value={gReplaceLinkId} onChange={(e) => setGReplaceLinkId(e.target.value)} className="w-full rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 px-3 py-2 text-sm">
                    <option value="">-- Select to replace --</option>
                    {(selectedStudent.guardians ?? []).map((g) => (
                      <option key={g.linkId} value={g.linkId}>
                        {g.nameEn} ({g.relationship})
                      </option>
                    ))}
                  </select>
                </div>
              )}
            </div>
            <label className="inline-flex items-center gap-2 text-xs cursor-pointer">
              <input type="checkbox" checked={gLegal} onChange={(e) => setGLegal(e.target.checked)} />
              <span>Legal Guardian</span>
            </label>
            <div className="flex flex-wrap items-center gap-3">
              <button
                type="submit"
                disabled={busy || guardianLimitBlocked}
                data-testid="link-guardian-submit"
                className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white hover:bg-blue-800 disabled:opacity-50"
              >
                Link Guardian
              </button>
              {guardianLimitBlocked && (
                <span className="text-xs text-amber-700 dark:text-amber-300">
                  2 active guardians already linked. Select an existing guardian to replace above.
                </span>
              )}
            </div>
          </form>
        </section>
      )}
    </div>
  );
}
