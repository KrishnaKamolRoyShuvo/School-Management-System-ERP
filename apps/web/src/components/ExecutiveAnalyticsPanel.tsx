import { useState } from 'react';
import { Link } from 'react-router-dom';
import { ArrowUpRight, BarChart3, CalendarCheck2, CreditCard, Landmark, Users } from 'lucide-react';
import {
  formatCurrencyBdt,
  localizeDigits,
  type ExecutiveDashboardDto,
  type Language,
} from '@sms/shared';

interface ExecutiveAnalyticsPanelProps {
  dashboard: ExecutiveDashboardDto;
  language: Language;
  primaryRole: string;
  hasPermission: (perm?: string) => boolean;
  hasFeature: (code?: string) => boolean;
}

export function ExecutiveAnalyticsPanel({
  dashboard,
  language,
  primaryRole,
  hasPermission,
  hasFeature,
}: ExecutiveAnalyticsPanelProps) {
  const isBn = language === 'bn';
  const role = primaryRole.toUpperCase();
  const [hoveredCashBar, setHoveredCashBar] = useState<'income' | 'expense' | 'surplus' | null>(null);
  const [hoveredAtt, setHoveredAtt] = useState<'present' | 'late' | 'absent' | null>(null);

  const canSeeFees =
    role === 'ACCOUNTANT'
      ? hasFeature('accountant.fees_collect') || hasFeature('accountant.trial_balance')
      : role === 'BRANCH_ADMIN'
        ? hasFeature('branch_admin.finance')
        : role === 'INSTITUTION_ADMIN'
          ? hasFeature('inst_admin.finance')
          : true;

  const canSeeCashflow =
    role === 'ACCOUNTANT'
      ? hasFeature('accountant.coa_journals') || hasFeature('accountant.trial_balance')
      : role === 'OWNER'
        ? hasFeature('owner.finance_reports')
        : role === 'BRANCH_ADMIN'
          ? hasFeature('branch_admin.finance')
          : role === 'INSTITUTION_ADMIN'
            ? hasFeature('inst_admin.finance')
            : true;

  const canSeeAttendance =
    role === 'HR_MANAGER'
      ? hasFeature('hr.staff_attendance')
      : role === 'BRANCH_ADMIN'
        ? hasFeature('branch_admin.attendance_approve')
        : true;

  const canSeeOccupancy =
    role === 'BRANCH_ADMIN'
      ? hasFeature('branch_admin.academics') || hasFeature('branch_admin.admissions')
      : role === 'INSTITUTION_ADMIN'
        ? hasFeature('inst_admin.academics') || hasFeature('inst_admin.admissions')
        : role === 'OWNER'
          ? hasFeature('owner.academics')
          : true;

  const collectionRate = Math.max(0, Math.min(100, dashboard.collection.collectionRatePercent));
  const donutRadius = 38;
  const donutCirc = 2 * Math.PI * donutRadius;
  const donutOffset = donutCirc - (collectionRate / 100) * donutCirc;

  const maxCash = Math.max(
    1,
    dashboard.incomeExpense.totalIncome,
    dashboard.incomeExpense.totalExpense,
    Math.abs(dashboard.incomeExpense.netSurplus),
  );

  const totalAtt = Math.max(
    1,
    dashboard.attendance.presentCount + dashboard.attendance.lateCount + dashboard.attendance.absentCount,
  );
  const presentPct = (dashboard.attendance.presentCount / totalAtt) * 100;
  const latePct = (dashboard.attendance.lateCount / totalAtt) * 100;
  const absentPct = (dashboard.attendance.absentCount / totalAtt) * 100;

  const occPct = Math.max(0, Math.min(100, dashboard.occupancy.occupancyPercent));

  if (!canSeeFees && !canSeeCashflow && !canSeeAttendance && !canSeeOccupancy) {
    return null;
  }

  return (
    <section
      data-testid="executive-analytics-panel"
      aria-label={isBn ? 'লাইভ বিশ্লেষণ ও চার্ট' : 'Live interactive analytics'}
      className="grid grid-cols-1 lg:grid-cols-2 gap-4"
    >
      {canSeeFees && (
        <div className="erp-card p-5 space-y-4">
          <div className="flex items-center justify-between gap-2">
            <div className="flex items-center gap-2">
              <span className="flex h-7 w-7 items-center justify-center rounded bg-teal-50 dark:bg-teal-950/50 text-teal-700 dark:text-teal-300">
                <CreditCard className="h-4 w-4" aria-hidden="true" />
              </span>
              <div>
                <h2 className="text-sm font-semibold text-slate-900 dark:text-slate-100">
                  {isBn ? 'ফি আদায় ও বকেয়া বিশ্লেষণ' : 'Fee Collection vs. Dues'}
                </h2>
                <p className="text-[11px] text-slate-500 dark:text-slate-400">
                  {isBn ? 'লাইভ পোর্টাল ও কাউন্টার সমন্বয়' : 'Live portal & counter ledger sync'}
                </p>
              </div>
            </div>
            {hasPermission('finance.ledger.post') && (
              <Link
                to="/fees"
                className="inline-flex items-center gap-1 rounded-md border border-slate-300 dark:border-slate-700 px-2.5 py-1 text-xs font-semibold text-teal-700 dark:text-teal-300 hover:bg-slate-100 dark:hover:bg-slate-800"
              >
                <span>{isBn ? 'ফি আদায়' : 'Collect Fees'}</span>
                <ArrowUpRight className="h-3.5 w-3.5" aria-hidden="true" />
              </Link>
            )}
          </div>

          <div className="flex flex-wrap items-center gap-5">
            <svg viewBox="0 0 100 100" className="w-24 h-24 shrink-0" role="img" aria-label="Fee collection progress ring">
              <circle
                cx="50"
                cy="50"
                r={donutRadius}
                fill="none"
                stroke="currentColor"
                strokeWidth="10"
                className="text-slate-200 dark:text-slate-800"
              />
              <circle
                cx="50"
                cy="50"
                r={donutRadius}
                fill="none"
                stroke="#0f766e"
                strokeWidth="10"
                strokeLinecap="butt"
                strokeDasharray={donutCirc}
                strokeDashoffset={donutOffset}
                transform="rotate(-90 50 50)"
              />
              <text
                x="50"
                y="54"
                textAnchor="middle"
                className="fill-slate-900 dark:fill-slate-100 text-[15px] font-bold font-mono"
              >
                {collectionRate.toFixed(0)}%
              </text>
            </svg>

            <div className="flex-1 min-w-[180px] space-y-2 text-xs">
              <div className="flex items-center justify-between border-b border-slate-100 dark:border-slate-800 pb-1.5">
                <span className="text-slate-600 dark:text-slate-400">{isBn ? 'মোট আদায়' : 'Collected'}</span>
                <span className="font-mono font-semibold erp-num text-emerald-700 dark:text-emerald-300">
                  {formatCurrencyBdt(dashboard.collection.totalCollected, language)}
                </span>
              </div>
              <div className="flex items-center justify-between border-b border-slate-100 dark:border-slate-800 pb-1.5">
                <span className="text-slate-600 dark:text-slate-400">{isBn ? 'মোট বকেয়া' : 'Outstanding Dues'}</span>
                <span className="font-mono font-semibold erp-num text-amber-700 dark:text-amber-300">
                  {formatCurrencyBdt(dashboard.collection.totalDue, language)}
                </span>
              </div>
              <div className="flex items-center justify-between">
                <span className="text-slate-600 dark:text-slate-400">{isBn ? 'মোট নির্ধারিত' : 'Total Billed'}</span>
                <span className="font-mono font-semibold erp-num text-slate-900 dark:text-slate-100">
                  {formatCurrencyBdt(dashboard.collection.totalCollected + dashboard.collection.totalDue, language)}
                </span>
              </div>
            </div>
          </div>
        </div>
      )}

      {canSeeCashflow && (
        <div className="erp-card p-5 space-y-4">
          <div className="flex items-center justify-between gap-2">
            <div className="flex items-center gap-2">
              <span className="flex h-7 w-7 items-center justify-center rounded bg-slate-100 dark:bg-slate-800 text-slate-700 dark:text-slate-200">
                <Landmark className="h-4 w-4" aria-hidden="true" />
              </span>
              <div>
                <h2 className="text-sm font-semibold text-slate-900 dark:text-slate-100">
                  {isBn ? 'আয়, ব্যয় ও নিট উদ্বৃত্ত' : 'Income, Expense & Net Surplus'}
                </h2>
                <p className="text-[11px] text-slate-500 dark:text-slate-400">
                  {hoveredCashBar
                    ? `${hoveredCashBar.toUpperCase()}: ${formatCurrencyBdt(
                        hoveredCashBar === 'income'
                          ? dashboard.incomeExpense.totalIncome
                          : hoveredCashBar === 'expense'
                            ? dashboard.incomeExpense.totalExpense
                            : dashboard.incomeExpense.netSurplus,
                        language,
                      )}`
                    : isBn ? 'বিস্তারিত দেখতে বারে মাউস নিন' : 'Hover any bar for exact ledger totals'}
                </p>
              </div>
            </div>
            {hasPermission('finance.ledger.post') && (
              <Link
                to="/accounting"
                className="inline-flex items-center gap-1 rounded-md border border-slate-300 dark:border-slate-700 px-2.5 py-1 text-xs font-semibold text-teal-700 dark:text-teal-300 hover:bg-slate-100 dark:hover:bg-slate-800"
              >
                <span>{isBn ? 'লেজার' : 'Open Ledger'}</span>
                <ArrowUpRight className="h-3.5 w-3.5" aria-hidden="true" />
              </Link>
            )}
          </div>

          <div className="space-y-2.5 text-xs">
            {[
              {
                key: 'income' as const,
                label: isBn ? 'মোট আয়' : 'Total Income',
                val: dashboard.incomeExpense.totalIncome,
                barClass: 'bg-emerald-700 dark:bg-emerald-500',
              },
              {
                key: 'expense' as const,
                label: isBn ? 'মোট ব্যয়' : 'Total Expense',
                val: dashboard.incomeExpense.totalExpense,
                barClass: 'bg-rose-700 dark:bg-rose-500',
              },
              {
                key: 'surplus' as const,
                label: isBn ? 'নিট উদ্বৃত্ত' : 'Net Surplus',
                val: dashboard.incomeExpense.netSurplus,
                barClass: 'bg-teal-700 dark:bg-teal-500',
              },
            ].map((row) => {
              const pct = Math.max(4, Math.min(100, (Math.max(0, row.val) / maxCash) * 100));
              return (
                <div
                  key={row.key}
                  onMouseEnter={() => setHoveredCashBar(row.key)}
                  onMouseLeave={() => setHoveredCashBar(null)}
                  className="space-y-1 cursor-default"
                >
                  <div className="flex items-center justify-between">
                    <span className="font-medium text-slate-700 dark:text-slate-300">{row.label}</span>
                    <span className="font-mono font-semibold erp-num">{formatCurrencyBdt(row.val, language)}</span>
                  </div>
                  <div className="h-2.5 w-full rounded bg-slate-100 dark:bg-slate-800 overflow-hidden">
                    <div
                      className={`h-full rounded transition-all duration-200 ${row.barClass}`}
                      style={{ width: `${row.val === 0 ? 0 : pct}%` }}
                    />
                  </div>
                </div>
              );
            })}
          </div>
        </div>
      )}

      {canSeeAttendance && (
        <div className="erp-card p-5 space-y-4">
          <div className="flex items-center justify-between gap-2">
            <div className="flex items-center gap-2">
              <span className="flex h-7 w-7 items-center justify-center rounded bg-emerald-50 dark:bg-emerald-950/50 text-emerald-700 dark:text-emerald-300">
                <CalendarCheck2 className="h-4 w-4" aria-hidden="true" />
              </span>
              <div>
                <h2 className="text-sm font-semibold text-slate-900 dark:text-slate-100">
                  {isBn ? 'দৈনিক উপস্থিতির পালস' : 'Daily Attendance Pulse'}
                </h2>
                <p className="text-[11px] text-slate-500 dark:text-slate-400">
                  {hoveredAtt
                    ? `${hoveredAtt.toUpperCase()}: ${localizeDigits(
                        hoveredAtt === 'present'
                          ? dashboard.attendance.presentCount
                          : hoveredAtt === 'late'
                            ? dashboard.attendance.lateCount
                            : dashboard.attendance.absentCount,
                        language,
                      )}`
                    : isBn
                      ? `সামগ্রিক হার: ${localizeDigits(dashboard.attendance.attendanceRatePercent.toFixed(1), language)}%`
                      : `Overall Rate: ${dashboard.attendance.attendanceRatePercent.toFixed(1)}%`}
                </p>
              </div>
            </div>
            {(hasPermission('attendance.mark') || hasPermission('attendance.staff.manage')) && (
              <Link
                to="/attendance"
                className="inline-flex items-center gap-1 rounded-md border border-slate-300 dark:border-slate-700 px-2.5 py-1 text-xs font-semibold text-teal-700 dark:text-teal-300 hover:bg-slate-100 dark:hover:bg-slate-800"
              >
                <span>{isBn ? 'উপস্থিতি' : 'Attendance'}</span>
                <ArrowUpRight className="h-3.5 w-3.5" aria-hidden="true" />
              </Link>
            )}
          </div>

          <div className="space-y-3">
            <div className="flex h-3.5 w-full rounded overflow-hidden bg-slate-100 dark:bg-slate-800">
              <div
                onMouseEnter={() => setHoveredAtt('present')}
                onMouseLeave={() => setHoveredAtt(null)}
                style={{ width: `${presentPct}%` }}
                className="bg-emerald-700 dark:bg-emerald-500 transition-all"
              />
              <div
                onMouseEnter={() => setHoveredAtt('late')}
                onMouseLeave={() => setHoveredAtt(null)}
                style={{ width: `${latePct}%` }}
                className="bg-amber-600 dark:bg-amber-400 transition-all"
              />
              <div
                onMouseEnter={() => setHoveredAtt('absent')}
                onMouseLeave={() => setHoveredAtt(null)}
                style={{ width: `${absentPct}%` }}
                className="bg-rose-700 dark:bg-rose-500 transition-all"
              />
            </div>

            <div className="grid grid-cols-3 gap-2 text-xs">
              <div className="rounded border border-slate-200 dark:border-slate-800 px-2.5 py-2">
                <div className="text-[11px] text-slate-500 dark:text-slate-400">{isBn ? 'উপস্থিত' : 'Present'}</div>
                <div className="font-mono font-bold erp-num text-emerald-700 dark:text-emerald-300">
                  {localizeDigits(dashboard.attendance.presentCount, language)}
                </div>
              </div>
              <div className="rounded border border-slate-200 dark:border-slate-800 px-2.5 py-2">
                <div className="text-[11px] text-slate-500 dark:text-slate-400">{isBn ? 'দেরি' : 'Late'}</div>
                <div className="font-mono font-bold erp-num text-amber-700 dark:text-amber-300">
                  {localizeDigits(dashboard.attendance.lateCount, language)}
                </div>
              </div>
              <div className="rounded border border-slate-200 dark:border-slate-800 px-2.5 py-2">
                <div className="text-[11px] text-slate-500 dark:text-slate-400">{isBn ? 'অনুপস্থিত' : 'Absent'}</div>
                <div className="font-mono font-bold erp-num text-rose-700 dark:text-rose-300">
                  {localizeDigits(dashboard.attendance.absentCount, language)}
                </div>
              </div>
            </div>
          </div>
        </div>
      )}

      {canSeeOccupancy && (
        <div className="erp-card p-5 space-y-4">
          <div className="flex items-center justify-between gap-2">
            <div className="flex items-center gap-2">
              <span className="flex h-7 w-7 items-center justify-center rounded bg-slate-100 dark:bg-slate-800 text-slate-700 dark:text-slate-200">
                <Users className="h-4 w-4" aria-hidden="true" />
              </span>
              <div>
                <h2 className="text-sm font-semibold text-slate-900 dark:text-slate-100">
                  {isBn ? 'আসন ধারণক্ষমতা ও ভর্তি' : 'Seat Occupancy & Capacity'}
                </h2>
                <p className="text-[11px] text-slate-500 dark:text-slate-400">
                  {isBn ? 'শাখাভিত্তিক সক্রিয় শিক্ষার্থী' : 'Active enrolled vs. section capacity'}
                </p>
              </div>
            </div>
            {hasPermission('admission.manage') && (
              <Link
                to="/admissions"
                className="inline-flex items-center gap-1 rounded-md border border-slate-300 dark:border-slate-700 px-2.5 py-1 text-xs font-semibold text-teal-700 dark:text-teal-300 hover:bg-slate-100 dark:hover:bg-slate-800"
              >
                <span>{isBn ? 'ভর্তি' : 'Admissions'}</span>
                <ArrowUpRight className="h-3.5 w-3.5" aria-hidden="true" />
              </Link>
            )}
          </div>

          <div className="space-y-2.5 text-xs">
            <div className="flex items-center justify-between">
              <span className="font-medium text-slate-700 dark:text-slate-300 flex items-center gap-1.5">
                <BarChart3 className="h-3.5 w-3.5 text-teal-700 dark:text-teal-400" aria-hidden="true" />
                <span>{occPct.toFixed(1)}% {isBn ? 'পূর্ণ' : 'Occupied'}</span>
              </span>
              <span className="font-mono font-semibold erp-num">
                {localizeDigits(dashboard.occupancy.activeEnrolled, language)} / {localizeDigits(dashboard.occupancy.totalCapacity, language)}
              </span>
            </div>
            <div
              role="progressbar"
              aria-label={isBn ? 'আসন ব্যবহার' : 'Seat occupancy'}
              aria-valuemin={0}
              aria-valuemax={100}
              aria-valuenow={Math.round(occPct)}
              className="h-3 w-full rounded bg-slate-100 dark:bg-slate-800 overflow-hidden"
            >
              <div
                className="h-full rounded bg-teal-700 dark:bg-teal-500 transition-all duration-200"
                style={{ width: `${occPct}%` }}
              />
            </div>
            <p className="text-[11px] text-slate-500 dark:text-slate-400">
              {isBn
                ? `খালি আসন: ${localizeDigits(Math.max(0, dashboard.occupancy.totalCapacity - dashboard.occupancy.activeEnrolled), language)}`
                : `${Math.max(0, dashboard.occupancy.totalCapacity - dashboard.occupancy.activeEnrolled)} open seats available across active sections.`}
            </p>
          </div>
        </div>
      )}
    </section>
  );
}
