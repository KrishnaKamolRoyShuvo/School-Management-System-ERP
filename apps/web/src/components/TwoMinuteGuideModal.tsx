import { useEffect, useState } from 'react';
import { BookOpen, CheckCircle2, X } from 'lucide-react';
import { useApp } from '../context/AppContext';
import { findRolePortalByCode, ROLE_PORTALS } from '../data/roleGuides';

export function TwoMinuteGuideBanner({
  roleCode,
  compact = false,
}: {
  roleCode?: string;
  compact?: boolean;
}) {
  const { language, openGuide } = useApp();
  const isBn = language === 'bn';

  return (
    <div
      data-testid="two-minute-guide-banner"
      className={`rounded-xl border border-blue-200 dark:border-blue-800 bg-blue-50/80 dark:bg-blue-950/30 ${
        compact ? 'px-4 py-3' : 'px-5 py-3.5'
      } flex flex-wrap items-center justify-between gap-3`}
    >
      <div className="flex items-start gap-2.5 min-w-0 flex-1">
        <BookOpen className="h-5 w-5 shrink-0 text-blue-700 dark:text-blue-300 mt-0.5" aria-hidden="true" />
        <div className="text-sm text-slate-800 dark:text-slate-100 leading-relaxed">
          <span className="font-semibold">
            {isBn ? 'সহজ নির্দেশিকা:' : 'Quick Start:'}
          </span>{' '}
          {isBn
            ? 'সিস্টেমটি সহজে বুঝতে এবং কীভাবে ব্যবহার করবেন তা জানতে অনুগ্রহ করে ২ মিনিটের গাইড দেখুন।'
            : 'To understand and learn how to use the system, please check the 2-Minute Guide.'}
        </div>
      </div>
      <button
        type="button"
        data-testid="two-minute-guide-banner-btn"
        onClick={() => openGuide(roleCode)}
        className="inline-flex items-center gap-1.5 rounded-lg bg-blue-700 px-3.5 py-2 text-sm font-semibold text-white hover:bg-blue-800 shrink-0"
      >
        <BookOpen className="h-4 w-4" aria-hidden="true" />
        <span>{isBn ? '২ মিনিটের গাইড' : '2-Minute Guide'}</span>
      </button>
    </div>
  );
}

export function TwoMinuteGuideModal() {
  const { language, guideOpen, guideRoleCode, closeGuide } = useApp();
  const [selectedRoleCode, setSelectedRoleCode] = useState<string>(guideRoleCode ?? 'GUARDIAN');
  const isBn = language === 'bn';

  useEffect(() => {
    if (guideOpen && guideRoleCode) {
      setSelectedRoleCode(guideRoleCode);
    }
  }, [guideOpen, guideRoleCode]);

  useEffect(() => {
    if (!guideOpen) return;
    const onKeyDown = (e: KeyboardEvent) => {
      if (e.key === 'Escape') {
        closeGuide();
      }
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [guideOpen, closeGuide]);

  if (!guideOpen) return null;

  const activeMeta = findRolePortalByCode(selectedRoleCode);
  const steps = isBn ? activeMeta.guideStepsBn : activeMeta.guideStepsEn;

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-slate-950/65 backdrop-blur-xs">
      <div
        role="dialog"
        aria-modal="true"
        aria-labelledby="two-minute-guide-title"
        data-testid="two-minute-guide-modal"
        className="w-full max-w-3xl max-h-[90vh] flex flex-col rounded-2xl border border-slate-200 dark:border-slate-700 bg-white dark:bg-slate-900 shadow-2xl overflow-hidden"
      >
        <div className="flex items-center justify-between gap-3 px-5 py-4 border-b border-slate-200 dark:border-slate-800">
          <div className="flex items-center gap-2.5">
            <div className="flex h-9 w-9 items-center justify-center rounded-lg bg-blue-700 text-white">
              <BookOpen className="h-5 w-5" aria-hidden="true" />
            </div>
            <div>
              <h2 id="two-minute-guide-title" className="text-base sm:text-lg font-bold text-slate-900 dark:text-slate-100">
                {isBn ? '২ মিনিটের ব্যবহার নির্দেশিকা (সকল রোল)' : '2-Minute System Guide (All 10 Roles)'}
              </h2>
              <p className="text-xs sm:text-sm text-slate-600 dark:text-slate-300">
                {isBn
                  ? 'লগইন থেকে শুরু করে সম্পূর্ণ কাজের সহজ ধাপসমূহ'
                  : 'Simple, short steps from Login & 2FA to completing each role’s workflow'}
              </p>
            </div>
          </div>
          <button
            type="button"
            data-testid="two-minute-guide-close"
            aria-label={isBn ? 'গাইড বন্ধ করুন' : 'Close guide'}
            onClick={closeGuide}
            className="rounded-lg border border-slate-300 dark:border-slate-700 p-2 text-slate-700 dark:text-slate-200 hover:bg-slate-100 dark:hover:bg-slate-800"
          >
            <X className="h-4 w-4" aria-hidden="true" />
          </button>
        </div>

        <div className="px-5 py-3 border-b border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/60 overflow-x-auto">
          <div className="flex flex-wrap gap-1.5" role="tablist" aria-label={isBn ? 'রোল নির্বাচন' : 'Select Role Guide'}>
            {ROLE_PORTALS.map((role) => {
              const active = role.roleCode === activeMeta.roleCode;
              return (
                <button
                  key={role.roleCode}
                  type="button"
                  role="tab"
                  aria-selected={active}
                  onClick={() => setSelectedRoleCode(role.roleCode)}
                  className={`rounded-lg px-3 py-1.5 text-xs sm:text-sm font-medium transition-colors ${
                    active
                      ? 'bg-blue-700 text-white'
                      : 'bg-white dark:bg-slate-900 text-slate-700 dark:text-slate-200 border border-slate-300 dark:border-slate-700 hover:bg-slate-100 dark:hover:bg-slate-800'
                  }`}
                >
                  {isBn ? role.labelBn : role.labelEn}
                </button>
              );
            })}
          </div>
        </div>

        <div className="p-5 overflow-y-auto space-y-4">
          <div className={`rounded-xl border p-4 ${activeMeta.accentClass}`}>
            <div className="text-base font-bold text-slate-900 dark:text-slate-100">
              {isBn ? activeMeta.labelBn : activeMeta.labelEn}
            </div>
            <p className="text-sm text-slate-700 dark:text-slate-200 mt-1">
              {isBn ? activeMeta.taglineBn : activeMeta.taglineEn}
            </p>
          </div>

          <ol className="space-y-3">
            {steps.map((step, idx) => (
              <li
                key={idx}
                className="flex items-start gap-3 rounded-xl border border-slate-200 dark:border-slate-800 bg-slate-50/70 dark:bg-slate-950/40 p-3.5"
              >
                <span className="flex h-6 w-6 shrink-0 items-center justify-center rounded-full bg-blue-700 text-white text-xs font-bold mt-0.5">
                  {idx + 1}
                </span>
                <span className="text-sm sm:text-base text-slate-800 dark:text-slate-100 leading-relaxed">
                  {step}
                </span>
              </li>
            ))}
          </ol>

          <div className="rounded-xl border border-emerald-300 dark:border-emerald-800 bg-emerald-50/70 dark:bg-emerald-950/30 p-3.5 flex items-start gap-2.5 text-sm text-emerald-900 dark:text-emerald-200">
            <CheckCircle2 className="h-5 w-5 shrink-0 mt-0.5" aria-hidden="true" />
            <div>
              {isBn
                ? 'টিপস: ডেমো মোডে যেকোনো রোলে সাইন ইন করার সময় 2FA কোড হিসেবে আপনার অথেনটিকেটর কোড অথবা 000000 ব্যবহার করতে পারবেন। অন্য রোল দেখতে অবশ্যই Sign Out করুন।'
                : 'Tip: In Demo Mode, enter your Authenticator code OR 000000 for 2FA. Always click Sign Out to switch safely to another role.'}
            </div>
          </div>
        </div>

        <div className="px-5 py-3 border-t border-slate-200 dark:border-slate-800 flex justify-end">
          <button
            type="button"
            onClick={closeGuide}
            className="rounded-lg bg-blue-700 px-4 py-2 text-sm font-semibold text-white hover:bg-blue-800"
          >
            {isBn ? 'বুঝেছি, বন্ধ করুন' : 'Got It, Close'}
          </button>
        </div>
      </div>
    </div>
  );
}
