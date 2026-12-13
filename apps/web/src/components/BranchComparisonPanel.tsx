import { useEffect, useState } from 'react';
import { Building2 } from 'lucide-react';
import { type BranchComparisonItemDto, erpApi, formatCurrencyBdt } from '@sms/shared';
import { useApp } from '../context/AppContext';

export function BranchComparisonPanel() {
  const { apiBase, language, hasPermission } = useApp();
  const isBn = language === 'bn';
  const canView = hasPermission('reports.view');
  const [branches, setBranches] = useState<BranchComparisonItemDto[]>([]);

  useEffect(() => {
    if (!canView) return;
    let active = true;
    void erpApi
      .getBranchComparison(apiBase)
      .then((res) => {
        if (active) setBranches(res.branches);
      })
      .catch(() => {
        // Optional executive comparison panel
      });
    return () => {
      active = false;
    };
  }, [apiBase, canView]);

  if (!canView || branches.length === 0) return null;

  return (
    <section data-testid="branch-comparison-panel" className="erp-card p-5 space-y-3">
      <div className="flex items-center justify-between gap-2">
        <div className="flex items-center gap-2">
          <Building2 className="h-4 w-4 text-teal-700 dark:text-teal-300" aria-hidden="true" />
          <h2 className="text-sm font-semibold">
            {isBn ? 'মাল্টি-ব্রাঞ্চ তুলনামূলক ড্যাশবোর্ড' : 'Multi-Branch Performance Comparison'}
          </h2>
        </div>
        <span className="text-xs erp-num text-slate-600 dark:text-slate-400">{branches.length} Branch(es)</span>
      </div>

      <div className="overflow-x-auto">
        <table className="w-full text-left text-xs sm:text-sm border-collapse">
          <thead>
            <tr className="border-b border-slate-200 dark:border-slate-800 text-slate-600 dark:text-slate-300">
              <th className="py-2 pr-3">{isBn ? 'শাখা' : 'Branch'}</th>
              <th className="py-2 pr-3">{isBn ? 'শিক্ষার্থী / আসন' : 'Occupancy'}</th>
              <th className="py-2 pr-3">{isBn ? 'উপস্থিতি' : 'Attendance'}</th>
              <th className="py-2 pr-3">{isBn ? 'আদায়কৃত ফি' : 'Collected'}</th>
              <th className="py-2 pr-3">{isBn ? 'বকেয়া ফি' : 'Due'}</th>
              <th className="py-2 pr-3">{isBn ? 'গড় জিপিএ' : 'Avg GPA'}</th>
              <th className="py-2">{isBn ? 'নিট উদ্বৃত্ত' : 'Net Surplus'}</th>
            </tr>
          </thead>
          <tbody>
            {branches.map((b) => (
              <tr key={b.branchId} className="border-b border-slate-100 dark:border-slate-800/60">
                <td className="py-2 pr-3 font-semibold">
                  <span className="font-mono text-xs text-teal-700 dark:text-teal-300 mr-1.5">{b.branchCode}</span>
                  {isBn ? b.branchNameBn : b.branchNameEn}
                </td>
                <td className="py-2 pr-3 erp-num">
                  {b.activeStudents}/{b.seatCapacity} ({b.occupancyPercent.toFixed(1)}%)
                </td>
                <td className="py-2 pr-3 erp-num">{b.attendanceRatePercent.toFixed(1)}%</td>
                <td className="py-2 pr-3 font-mono erp-num">{formatCurrencyBdt(b.feeCollectedBdt, language)}</td>
                <td className="py-2 pr-3 font-mono erp-num">{formatCurrencyBdt(b.feeDueBdt, language)}</td>
                <td className="py-2 pr-3 font-mono erp-num">{b.averageGpa.toFixed(2)}</td>
                <td className="py-2 font-mono font-bold erp-num">{formatCurrencyBdt(b.netSurplusBdt, language)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </section>
  );
}
