import { useCallback, useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { Award, Bell, CalendarCheck2, Clock, Users } from 'lucide-react';
import {
  type ApiClientError,
  erpApi,
  localizeDigits,
  type PortalSnapshotDto,
  type TeacherPortalWorkspaceDto,
} from '@sms/shared';
import { toApiError, useApp } from '../context/AppContext';
import { ErrorBanner } from './ErrorBanner';

export function TeacherPortalView() {
  const { apiBase, language, currentUser, hasFeature } = useApp();
  const isBn = language === 'bn';

  const [teacherPortal, setTeacherPortal] = useState<TeacherPortalWorkspaceDto | null>(null);
  const [fallbackPortal, setFallbackPortal] = useState<PortalSnapshotDto | null>(null);
  const [error, setError] = useState<ApiClientError | null>(null);

  const load = useCallback(async () => {
    setError(null);
    try {
      const data = await erpApi.getTeacherPortal(apiBase);
      if (data && typeof data === 'object' && 'assignedSections' in data) {
        setTeacherPortal(data);
        setFallbackPortal(null);
        return;
      }
      const legacy = await erpApi.getPortalMe(apiBase);
      setFallbackPortal(legacy);
    } catch (err) {
      try {
        const legacy = await erpApi.getPortalMe(apiBase);
        setFallbackPortal(legacy);
      } catch {
        setError(toApiError(err));
      }
    }
  }, [apiBase]);

  useEffect(() => {
    void load();
  }, [load]);

  const notices = teacherPortal?.visibleNotices ?? fallbackPortal?.visibleNotices ?? [];
  const username = teacherPortal?.username ?? fallbackPortal?.username ?? currentUser?.username ?? '';
  const canAttendance = hasFeature('teacher.attendance_mark');
  const canExams = hasFeature('teacher.exams_marks');
  const canTimetable = hasFeature('teacher.timetable_view');
  const canNotices = hasFeature('teacher.notices');
  const canChatbot = hasFeature('teacher.chatbot');

  return (
    <section
      data-testid="role-portal-dashboard"
      className="erp-card p-6 space-y-6"
    >
      <ErrorBanner error={error} onRetry={() => void load()} />

      <div className="flex flex-wrap items-center justify-between gap-2">
        <div>
          <h2 className="text-lg font-bold text-slate-900 dark:text-slate-100">
            {isBn ? 'শিক্ষক ওয়ার্কস্পেস' : 'Teacher Workspace'}
          </h2>
          <p className="text-xs sm:text-sm text-slate-600 dark:text-slate-300">
            {username}
            {canNotices && (
              <>
                {' '}
                · {isBn ? 'দৃশ্যমান নোটিশ:' : 'Visible Notices:'}{' '}
                {localizeDigits(notices.length, language)}
              </>
            )}
          </p>
        </div>
        <span className="erp-badge bg-teal-50 dark:bg-teal-950/50 border border-teal-200 dark:border-teal-800 font-mono text-teal-800 dark:text-teal-200">
          TEACHER
        </span>
      </div>

      {(canAttendance || canExams || canTimetable || canNotices) && (
        <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-3 text-xs sm:text-sm">
          {canAttendance && (
            <Link
              to="/attendance"
              className="erp-card-interactive min-h-[46px] p-3.5 font-semibold flex items-center gap-2.5"
            >
              <span className="flex h-8 w-8 items-center justify-center rounded-md bg-emerald-50 dark:bg-emerald-950/60 text-emerald-700 dark:text-emerald-300 shrink-0">
                <CalendarCheck2 className="h-4 w-4" aria-hidden="true" />
              </span>
              <span>{isBn ? 'দৈনিক উপস্থিতি নিন' : 'Mark Class Attendance'}</span>
            </Link>
          )}
          {canExams && (
            <Link
              to="/exams"
              className="erp-card-interactive min-h-[46px] p-3.5 font-semibold flex items-center gap-2.5"
            >
              <span className="flex h-8 w-8 items-center justify-center rounded-md bg-amber-50 dark:bg-amber-950/60 text-amber-700 dark:text-amber-300 shrink-0">
                <Award className="h-4 w-4" aria-hidden="true" />
              </span>
              <span>{isBn ? 'পরীক্ষা ও নম্বর এন্ট্রি' : 'Exams & Marks Entry'}</span>
            </Link>
          )}
          {canTimetable && (
            <Link
              to="/timetable"
              className="erp-card-interactive min-h-[46px] p-3.5 font-semibold flex items-center gap-2.5"
            >
              <span className="flex h-8 w-8 items-center justify-center rounded-md bg-teal-50 dark:bg-teal-950/60 text-teal-700 dark:text-teal-300 shrink-0">
                <Clock className="h-4 w-4" aria-hidden="true" />
              </span>
              <span>{isBn ? 'ক্লাস রুটিন দেখুন' : 'Class Timetable'}</span>
            </Link>
          )}
          {canNotices && (
            <Link
              to="/comms"
              className="erp-card-interactive min-h-[46px] p-3.5 font-semibold flex items-center gap-2.5"
            >
              <span className="flex h-8 w-8 items-center justify-center rounded-md bg-indigo-50 dark:bg-indigo-950/60 text-indigo-700 dark:text-indigo-300 shrink-0">
                <Bell className="h-4 w-4" aria-hidden="true" />
              </span>
              <span>
                {canChatbot
                  ? (isBn ? 'নোটিশ ও জিরো-লিক অ্যাসিস্ট্যান্ট' : 'Notices & Assistant')
                  : (isBn ? 'নোটিশ' : 'Notices')}
              </span>
            </Link>
          )}
        </div>
      )}

      {teacherPortal && (
        <>
          {canTimetable && teacherPortal.myTimetable.length > 0 && (
            <div
              data-testid="teacher-next-class-card"
              className="flex flex-wrap items-center justify-between gap-3 rounded-lg border border-teal-200 dark:border-teal-900/60 bg-teal-50/70 dark:bg-teal-950/20 px-4 py-3 text-xs"
            >
              <div className="space-y-0.5">
                <div className="font-bold uppercase tracking-wider text-teal-800 dark:text-teal-300">
                  {isBn ? 'পরবর্তী নির্ধারিত ক্লাস' : 'Next Scheduled Class'}
                </div>
                <div className="text-slate-700 dark:text-slate-200 erp-num">
                  <strong>{isBn ? teacherPortal.myTimetable[0].subjectNameBn : teacherPortal.myTimetable[0].subjectNameEn}</strong>{' '}
                  · {isBn ? `কক্ষ ${teacherPortal.myTimetable[0].classroomCode}` : `Room ${teacherPortal.myTimetable[0].classroomCode}`} ·{' '}
                  {teacherPortal.myTimetable[0].dayOfWeek} {teacherPortal.myTimetable[0].startTime}–{teacherPortal.myTimetable[0].endTime}
                </div>
              </div>
              {canAttendance && (
                <Link
                  to="/attendance"
                  className="erp-btn-primary text-xs px-3 py-2"
                >
                  {isBn ? 'এখনই হাজিরা নিন' : 'Mark Attendance Now'}
                </Link>
              )}
            </div>
          )}

          {canAttendance && (
            <div data-testid="teacher-attendance-kpis" className="grid grid-cols-1 sm:grid-cols-3 gap-4">
              <div className="rounded-lg border border-slate-200 dark:border-slate-800 bg-slate-50/70 dark:bg-slate-950/60 p-4">
                <div className="text-xs text-slate-600 dark:text-slate-300">
                  {isBn ? 'আজকের উপস্থিত শিক্ষার্থী' : "Today's Present"}
                </div>
                <div className="text-xl font-bold erp-num mt-1" data-testid="teacher-today-present">
                  {localizeDigits(teacherPortal.todayPresentCount, language)}
                </div>
              </div>
              <div className="rounded-lg border border-slate-200 dark:border-slate-800 bg-slate-50/70 dark:bg-slate-950/60 p-4">
                <div className="text-xs text-slate-600 dark:text-slate-300">
                  {isBn ? 'বিলম্বে উপস্থিত (Late)' : "Today's Late"}
                </div>
                <div className="text-xl font-bold erp-num mt-1">
                  {localizeDigits(teacherPortal.todayLateCount, language)}
                </div>
              </div>
              <div className="rounded-lg border border-slate-200 dark:border-slate-800 bg-slate-50/70 dark:bg-slate-950/60 p-4">
                <div className="text-xs text-slate-600 dark:text-slate-300">
                  {isBn ? 'মোট হাজিরা গৃহীত' : 'Total Marked Today'}
                </div>
                <div className="text-xl font-bold erp-num mt-1">
                  {localizeDigits(teacherPortal.todayTotalMarked, language)}
                </div>
              </div>
            </div>
          )}

          {hasFeature('teacher.sections_roster') && teacherPortal.assignedSections.length > 0 && (
            <div className="space-y-2.5">
              <div className="flex items-center gap-2 text-xs font-semibold uppercase tracking-wider text-slate-500 dark:text-slate-400">
                <Users className="h-4 w-4" aria-hidden="true" />
                <span>{isBn ? 'নির্ধারিত শ্রেণি ও শাখাসমূহ' : 'Assigned Sections'}</span>
              </div>
              <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-3">
                {teacherPortal.assignedSections.map((sec) => (
                  <div
                    key={sec.sectionId}
                    className="rounded-xl border border-slate-200 dark:border-slate-800 p-3.5 flex items-center justify-between"
                  >
                    <div>
                      <div className="font-semibold text-sm">
                        {isBn ? sec.classNameBn : sec.classNameEn}
                      </div>
                      <div className="text-xs text-slate-600 dark:text-slate-300">
                        {isBn ? `শাখা: ${sec.sectionName}` : `Section ${sec.sectionName}`}
                      </div>
                    </div>
                    <span className="rounded-md bg-slate-100 dark:bg-slate-800 px-2.5 py-1 text-xs font-mono font-semibold">
                      {localizeDigits(sec.activeStudentsCount, language)}{' '}
                      {isBn ? 'জন' : 'students'}
                    </span>
                  </div>
                ))}
              </div>
            </div>
          )}

          {hasFeature('teacher.timetable_view') && teacherPortal.myTimetable.length > 0 && (
            <div className="space-y-2.5">
              <div className="text-xs font-semibold uppercase tracking-wider text-slate-500 dark:text-slate-400">
                {isBn ? 'আমার ক্লাস রুটিন' : 'My Class Timetable'}
              </div>
              <div className="overflow-x-auto">
                <table className="w-full text-left text-xs sm:text-sm border-collapse">
                  <thead>
                    <tr className="border-b border-slate-200 dark:border-slate-800 text-slate-600 dark:text-slate-300">
                      <th className="py-2 pr-3">{isBn ? 'বার' : 'Day'}</th>
                      <th className="py-2 pr-3">{isBn ? 'পিরিয়ড' : 'Period'}</th>
                      <th className="py-2 pr-3">{isBn ? 'সময়' : 'Time'}</th>
                      <th className="py-2 pr-3">{isBn ? 'বিষয়' : 'Subject'}</th>
                      <th className="py-2">{isBn ? 'কক্ষ' : 'Room'}</th>
                    </tr>
                  </thead>
                  <tbody>
                    {teacherPortal.myTimetable.map((slot, idx) => (
                      <tr key={`${slot.dayOfWeek}-${slot.periodNo}-${idx}`} className="border-b border-slate-100 dark:border-slate-800/60">
                        <td className="py-2 pr-3 font-medium">{slot.dayOfWeek}</td>
                        <td className="py-2 pr-3 font-mono">{localizeDigits(slot.periodNo, language)}</td>
                        <td className="py-2 pr-3 font-mono whitespace-nowrap">{slot.startTime} – {slot.endTime}</td>
                        <td className="py-2 pr-3 font-semibold">{isBn ? slot.subjectNameBn : slot.subjectNameEn}</td>
                        <td className="py-2 font-mono">{slot.classroomCode}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>
          )}

          {hasFeature('teacher.exams_routine') && teacherPortal.examRoutine.length > 0 && (
            <div className="space-y-2.5">
              <div className="text-xs font-semibold uppercase tracking-wider text-slate-500 dark:text-slate-400">
                {isBn ? 'আসন্ন পরীক্ষার রুটিন' : 'Upcoming Exam Routine'}
              </div>
              <div className="overflow-x-auto">
                <table className="w-full text-left text-xs sm:text-sm border-collapse">
                  <thead>
                    <tr className="border-b border-slate-200 dark:border-slate-800 text-slate-600 dark:text-slate-300">
                      <th className="py-2 pr-3">{isBn ? 'টার্ম' : 'Term'}</th>
                      <th className="py-2 pr-3">{isBn ? 'বিষয়' : 'Subject'}</th>
                      <th className="py-2 pr-3">{isBn ? 'তারিখ' : 'Date'}</th>
                      <th className="py-2">{isBn ? 'হল' : 'Room'}</th>
                    </tr>
                  </thead>
                  <tbody>
                    {teacherPortal.examRoutine.map((ex, idx) => (
                      <tr key={`${ex.examDate}-${ex.subjectNameEn}-${idx}`} className="border-b border-slate-100 dark:border-slate-800/60">
                        <td className="py-2 pr-3">{isBn ? ex.termNameBn : ex.termNameEn}</td>
                        <td className="py-2 pr-3 font-semibold">{isBn ? ex.subjectNameBn : ex.subjectNameEn}</td>
                        <td className="py-2 pr-3 font-mono">{ex.examDate} {ex.startTime}</td>
                        <td className="py-2 font-mono">{ex.roomCode}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>
          )}
        </>
      )}

      {hasFeature('teacher.notices') && (
        <div className="space-y-2">
          <div className="text-xs font-semibold uppercase tracking-wider text-slate-500 dark:text-slate-400">
            {isBn ? 'প্রকাশিত নোটিশসমূহ' : 'Visible Notices'}
          </div>
          {notices.length === 0 ? (
            <p className="text-xs sm:text-sm text-slate-600 dark:text-slate-300">
              {isBn ? 'কোনো সক্রিয় নোটিশ নেই।' : 'No active notices for your role right now.'}
            </p>
          ) : (
            notices.map((n) => (
              <div key={n.id} className="rounded-xl border border-slate-200 dark:border-slate-800 p-3 text-sm">
                <div className="font-semibold">{isBn ? n.titleBn : n.titleEn}</div>
                <div className="text-xs text-slate-600 dark:text-slate-300 mt-1">
                  {isBn ? n.bodyBn : n.bodyEn}
                </div>
              </div>
            ))
          )}
        </div>
      )}
    </section>
  );
}
