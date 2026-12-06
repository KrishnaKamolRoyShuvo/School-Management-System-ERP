import { useCallback, useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { Database, Sparkles } from 'lucide-react';
import {
  type ApiClientError,
  erpApi,
  formatCurrencyBdt,
  localizeDigits,
  type DevSeedResultDto,
  type ExecutiveDashboardDto,
  type PortalSnapshotDto,
} from '@sms/shared';
import { useApp, toApiError } from '../../context/AppContext';
import { ErrorBanner } from '../../components/ErrorBanner';
import { ParentStudentPortalView } from '../../components/ParentStudentPortalView';
import { TeacherPortalView } from '../../components/TeacherPortalView';
import { RoleExecutiveBanner } from '../../components/RoleExecutiveBanner';

export function DashboardPage() {
  const { apiBase, language, currentUser, activeBranchId, hasPermission } = useApp();
  const primaryRole = (currentUser?.roles?.[0] ?? '').toUpperCase();
  const isDedicatedPortal = primaryRole === 'GUARDIAN' || primaryRole === 'STUDENT' || primaryRole === 'TEACHER';
  const canViewReports = hasPermission('reports.view');
  const canSeed = hasPermission('academics.structure.manage');

  const [dashboard, setDashboard] = useState<ExecutiveDashboardDto | null>(null);
  const [portal, setPortal] = useState<PortalSnapshotDto | null>(null);
  const [seedInfo, setSeedInfo] = useState<DevSeedResultDto | null>(null);
  const [seeding, setSeeding] = useState(false);
  const [error, setError] = useState<ApiClientError | null>(null);

  const loadData = useCallback(async () => {
    if (isDedicatedPortal) return;
    setError(null);
    try {
      if (canViewReports) {
        const d = await erpApi.getExecutiveDashboard(activeBranchId, apiBase);
        setDashboard(d);
      } else {
        const p = await erpApi.getPortalMe(apiBase);
        setPortal(p);
      }
    } catch (err) {
      setError(toApiError(err));
    }
  }, [apiBase, activeBranchId, canViewReports, isDedicatedPortal]);

  useEffect(() => {
    void loadData();
  }, [loadData]);

  const handleSeed = async () => {
    setSeeding(true);
    setError(null);
    try {
      const res = await erpApi.seedSampleData(apiBase);
      setSeedInfo(res);
      await loadData();
    } catch (err) {
      setError(toApiError(err));
    } finally {
      setSeeding(false);
    }
  };

  return (
    <div data-testid="dashboard-page" className="space-y-6">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-xl font-bold">
            {language === 'bn' ? 'স্বাগতম, ' : 'Welcome, '}
            {currentUser?.fullNameEn ?? currentUser?.username}
          </h1>
          <p className="text-xs text-slate-600 dark:text-slate-300">
            {language === 'bn'
              ? 'প্রতিষ্ঠানের লাইভ সারসংক্ষেপ এবং দ্রুত নেভিগেশন'
              : 'Live institution overview and role-scoped workspace'}
          </p>
        </div>
      </div>

      <ErrorBanner error={error} onRetry={() => void loadData()} />

      {(primaryRole === 'GUARDIAN' || primaryRole === 'STUDENT') && (
        <ParentStudentPortalView role={primaryRole} />
      )}

      {primaryRole === 'TEACHER' && <TeacherPortalView />}

      {!isDedicatedPortal && <RoleExecutiveBanner primaryRole={primaryRole} />}

      {!isDedicatedPortal && canViewReports && dashboard && (
        <>
          {dashboard.occupancy.activeEnrolled === 0 && canSeed && (
            <section
              data-testid="dev-seed-card"
              className="rounded-xl border border-blue-300 dark:border-blue-800 bg-blue-50 dark:bg-blue-950/30 p-5 flex flex-wrap items-center justify-between gap-4"
            >
              <div className="space-y-1">
                <div className="font-semibold flex items-center gap-2 text-blue-900 dark:text-blue-200">
                  <Sparkles className="h-4 w-4" aria-hidden="true" />
                  <span>
                    {language === 'bn'
                      ? 'এখনো কোনো শিক্ষার্থী বা লেনদেন নেই — নমুনা স্কুল ডাটা যোগ করবেন?'
                      : 'Your school database is empty — load realistic sample school data?'}
                  </span>
                </div>
                <p className="text-xs text-blue-800 dark:text-blue-300">
                  Creates Classes 9–10, 6 students, attendance, fee schedules, balanced accounting journals, and notices.
                </p>
              </div>
              <button
                type="button"
                data-testid="dev-seed-btn"
                disabled={seeding}
                onClick={() => void handleSeed()}
                className="inline-flex items-center gap-2 rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white hover:bg-blue-800 disabled:opacity-50"
              >
                <Database className="h-4 w-4" aria-hidden="true" />
                <span>{seeding ? 'Seeding...' : 'Seed Sample School Data'}</span>
              </button>
            </section>
          )}

          {seedInfo && (
            <div data-testid="dev-seed-success" className="rounded-lg border border-emerald-400 bg-emerald-50 dark:bg-emerald-950/40 p-3 text-xs text-emerald-900 dark:text-emerald-200">
              Loaded {seedInfo.studentsSeeded} students, {seedInfo.sectionsSeeded} sections, {seedInfo.feeSchedulesSeeded} fee schedules, and {seedInfo.noticesSeeded} notices.
            </div>
          )}

          <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4">
            <div className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-4 space-y-1">
              <div className="text-xs text-slate-600 dark:text-slate-300">
                {language === 'bn' ? 'সক্রিয় শিক্ষার্থী / আসন' : 'Active Students / Capacity'}
              </div>
              <div className="text-xl font-bold" data-testid="kpi-active-students">
                {localizeDigits(String(dashboard.occupancy.activeEnrolled), language)} /{' '}
                {localizeDigits(String(dashboard.occupancy.totalCapacity), language)}
              </div>
              <div className="text-xs font-medium text-blue-700 dark:text-blue-300">
                {dashboard.occupancy.occupancyPercent.toFixed(1)}% occupied
              </div>
            </div>

            <div className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-4 space-y-1">
              <div className="text-xs text-slate-600 dark:text-slate-300">
                {language === 'bn' ? 'উপস্থিতির হার' : 'Attendance Rate'}
              </div>
              <div className="text-xl font-bold" data-testid="kpi-attendance">
                {localizeDigits(dashboard.attendance.attendanceRatePercent.toFixed(1), language)}%
              </div>
              <div className="text-xs text-slate-600 dark:text-slate-300">
                {dashboard.attendance.presentCount} present · {dashboard.attendance.lateCount} late
              </div>
            </div>

            <div className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-4 space-y-1">
              <div className="text-xs text-slate-600 dark:text-slate-300">
                {language === 'bn' ? 'ফি আদায়' : 'Fee Collected'}
              </div>
              <div className="text-xl font-bold" data-testid="kpi-collected">
                {formatCurrencyBdt(dashboard.collection.totalCollected, language)}
              </div>
              <div className="text-xs text-slate-600 dark:text-slate-300">
                Due: {formatCurrencyBdt(dashboard.collection.totalDue, language)}
              </div>
            </div>

            <div className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-4 space-y-1">
              <div className="text-xs text-slate-600 dark:text-slate-300">
                {language === 'bn' ? 'নিট উদ্বৃত্ত' : 'Net Surplus'}
              </div>
              <div className="text-xl font-bold" data-testid="kpi-surplus">
                {formatCurrencyBdt(dashboard.incomeExpense.netSurplus, language)}
              </div>
              <div className="text-xs text-slate-600 dark:text-slate-300">
                Income {formatCurrencyBdt(dashboard.incomeExpense.totalIncome, language)}
              </div>
            </div>
          </div>

          <div className="flex flex-wrap gap-2 text-xs">
            {canSeed ? (
              <>
                <Link to="/students" className="rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-900 px-3 py-2 font-semibold hover:bg-slate-100 dark:hover:bg-slate-800">
                  View Students
                </Link>
                <Link to="/reports" className="rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-900 px-3 py-2 font-semibold hover:bg-slate-100 dark:hover:bg-slate-800">
                  Executive Reports &amp; Exports
                </Link>
                <Link to="/accounting" className="rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-900 px-3 py-2 font-semibold hover:bg-slate-100 dark:hover:bg-slate-800">
                  Trial Balance
                </Link>
              </>
            ) : (
              <>
                <Link to="/reports" className="rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-900 px-3 py-2 font-semibold hover:bg-slate-100 dark:hover:bg-slate-800">
                  {language === 'bn' ? 'অডিট রিপোর্ট ও এক্সপোর্ট' : 'Audit Reports & Exports'}
                </Link>
                <Link to="/ops" className="rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-900 px-3 py-2 font-semibold hover:bg-slate-100 dark:hover:bg-slate-800">
                  {language === 'bn' ? 'অপারেশনস ও ডিআর' : 'Ops & DR Health'}
                </Link>
                <Link to="/comms" className="rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-900 px-3 py-2 font-semibold hover:bg-slate-100 dark:hover:bg-slate-800">
                  {language === 'bn' ? 'নোটিশ ও সহায়িকা' : 'Notices & Assistant'}
                </Link>
                <Link to="/help" className="rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-900 px-3 py-2 font-semibold hover:bg-slate-100 dark:hover:bg-slate-800">
                  {language === 'bn' ? 'ব্যবহার নির্দেশিকা' : 'User Guide'}
                </Link>
              </>
            )}
          </div>
        </>
      )}

      {!isDedicatedPortal && !canViewReports && portal && (
        <section
          data-testid="role-portal-dashboard"
          className="rounded-xl border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-6 space-y-5"
        >
          <div className="flex flex-wrap items-center justify-between gap-2">
            <div>
              <h2 className="text-base font-semibold">
                {portal.primaryRole === 'TEACHER' && (language === 'bn' ? 'শিক্ষক ওয়ার্কস্পেস' : 'Teacher Workspace')}
                {portal.primaryRole === 'STUDENT' && (language === 'bn' ? 'শিক্ষার্থী পোর্টাল' : 'Student Portal')}
                {portal.primaryRole === 'GUARDIAN' && (language === 'bn' ? 'অভিভাবক পোর্টাল' : 'Guardian Portal')}
                {portal.primaryRole === 'STAFF' && (language === 'bn' ? 'স্টাফ পোর্টাল' : 'Staff Portal')}
                {!['TEACHER', 'STUDENT', 'GUARDIAN', 'STAFF'].includes(portal.primaryRole) &&
                  `${portal.username} (${portal.primaryRole})`}
              </h2>
              <p className="text-xs text-slate-600 dark:text-slate-300">
                {portal.username} · {language === 'bn' ? 'দৃশ্যমান নোটিশ:' : 'Visible Notices:'} {portal.visibleNotices.length}
              </p>
            </div>
            <span className="rounded-lg bg-blue-50 dark:bg-blue-950/50 border border-blue-200 dark:border-blue-800 px-3 py-1 text-xs font-mono font-semibold text-blue-800 dark:text-blue-200">
              {portal.primaryRole}
            </span>
          </div>

          <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-3 text-xs">
            {portal.primaryRole === 'TEACHER' && (
              <>
                <Link to="/attendance" className="rounded-lg border border-slate-200 dark:border-slate-800 p-3 font-semibold hover:bg-slate-50 dark:hover:bg-slate-800">
                  {language === 'bn' ? 'দৈনিক উপস্থিতি নিন' : 'Mark Class Attendance'}
                </Link>
                <Link to="/exams" className="rounded-lg border border-slate-200 dark:border-slate-800 p-3 font-semibold hover:bg-slate-50 dark:hover:bg-slate-800">
                  {language === 'bn' ? 'পরীক্ষা ও নম্বর এন্ট্রি' : 'Exams & Marks Entry'}
                </Link>
                <Link to="/timetable" className="rounded-lg border border-slate-200 dark:border-slate-800 p-3 font-semibold hover:bg-slate-50 dark:hover:bg-slate-800">
                  {language === 'bn' ? 'ক্লাস রুটিন দেখুন' : 'Class Timetable'}
                </Link>
                <Link to="/comms" className="rounded-lg border border-slate-200 dark:border-slate-800 p-3 font-semibold hover:bg-slate-50 dark:hover:bg-slate-800">
                  {language === 'bn' ? 'নোটিশ ও জিরো-লিক অ্যাসিস্ট্যান্ট' : 'Notices & Assistant'}
                </Link>
              </>
            )}

            {portal.primaryRole === 'STUDENT' && (
              <>
                <Link to="/comms" className="rounded-lg border border-slate-200 dark:border-slate-800 p-3 font-semibold hover:bg-slate-50 dark:hover:bg-slate-800">
                  {language === 'bn' ? 'স্কুল নোটিশ ও সহায়তা' : 'School Notices & Assistant'}
                </Link>
                <Link to="/help" className="rounded-lg border border-slate-200 dark:border-slate-800 p-3 font-semibold hover:bg-slate-50 dark:hover:bg-slate-800">
                  {language === 'bn' ? 'ব্যবহার নির্দেশিকা' : 'Student User Guide'}
                </Link>
              </>
            )}

            {portal.primaryRole === 'GUARDIAN' && (
              <>
                <Link to="/comms" className="rounded-lg border border-slate-200 dark:border-slate-800 p-3 font-semibold hover:bg-slate-50 dark:hover:bg-slate-800">
                  {language === 'bn' ? 'নোটিশ ও সহায়তা' : 'Notices & Assistant'}
                </Link>
                <Link to="/public/admissions" className="rounded-lg border border-slate-200 dark:border-slate-800 p-3 font-semibold hover:bg-slate-50 dark:hover:bg-slate-800">
                  {language === 'bn' ? 'অনলাইন ভর্তি আবেদন' : 'Online Admissions'}
                </Link>
                <Link to="/help" className="rounded-lg border border-slate-200 dark:border-slate-800 p-3 font-semibold hover:bg-slate-50 dark:hover:bg-slate-800">
                  {language === 'bn' ? 'অভিভাবক সহায়িকা' : 'Guardian Guide'}
                </Link>
              </>
            )}

            {portal.primaryRole === 'STAFF' && (
              <>
                <Link to="/comms" className="rounded-lg border border-slate-200 dark:border-slate-800 p-3 font-semibold hover:bg-slate-50 dark:hover:bg-slate-800">
                  {language === 'bn' ? 'অফিস নোটিশ ও অ্যাসিস্ট্যান্ট' : 'Staff Notices & Assistant'}
                </Link>
                <Link to="/help" className="rounded-lg border border-slate-200 dark:border-slate-800 p-3 font-semibold hover:bg-slate-50 dark:hover:bg-slate-800">
                  {language === 'bn' ? 'ব্যবহার নির্দেশিকা' : 'User Guide'}
                </Link>
              </>
            )}
          </div>

          <div className="space-y-2">
            <div className="text-xs font-semibold uppercase tracking-wider text-slate-500 dark:text-slate-400">
              {language === 'bn' ? 'প্রকাশিত নোটিশসমূহ' : 'Visible Notices'}
            </div>
            {portal.visibleNotices.length === 0 ? (
              <p className="text-xs text-slate-600 dark:text-slate-300">
                {language === 'bn' ? 'কোনো সক্রিয় নোটিশ নেই।' : 'No active notices for your role right now.'}
              </p>
            ) : (
              portal.visibleNotices.map((n) => (
                <div key={n.id} className="rounded-lg border border-slate-200 dark:border-slate-800 p-3 text-sm">
                  <div className="font-semibold">{language === 'bn' ? n.titleBn : n.titleEn}</div>
                  <div className="text-xs text-slate-600 dark:text-slate-300 mt-1">
                    {language === 'bn' ? n.bodyBn : n.bodyEn}
                  </div>
                </div>
              ))
            )}
          </div>

          {portal.recentNotifications && portal.recentNotifications.length > 0 && (
            <div className="space-y-2">
              <div className="text-xs font-semibold uppercase tracking-wider text-slate-500 dark:text-slate-400">
                {language === 'bn' ? 'সাম্প্রতিক বার্তা' : 'Recent Alerts'}
              </div>
              {portal.recentNotifications.slice(0, 5).map((m) => (
                <div key={m.id} className="rounded-lg border border-slate-200 dark:border-slate-800 p-2.5 text-xs flex items-center justify-between">
                  <span>{m.channel} · {m.recipientAddress}</span>
                  <span className="font-mono text-emerald-700 dark:text-emerald-300">{m.status}</span>
                </div>
              ))}
            </div>
          )}
        </section>
      )}
    </div>
  );
}
