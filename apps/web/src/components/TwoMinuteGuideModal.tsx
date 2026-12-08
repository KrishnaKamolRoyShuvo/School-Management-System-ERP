import { useEffect, useState } from 'react';
import { BookOpen, CheckCircle2, Maximize2, X } from 'lucide-react';
import { useApp } from '../context/AppContext';
import { findRolePortalByCode, ROLE_PORTALS } from '../data/roleGuides';

export function TwoMinuteGuideBanner({
  roleCode,
  compact = false,
}: {
  roleCode?: string;
  compact?: boolean;
}) {
  const { language, openGuide, showGuideBanner, dismissGuideBanner } = useApp();
  const isBn = language === 'bn';

  if (!showGuideBanner) return null;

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
      <div className="flex items-center gap-2 shrink-0">
        <button
          type="button"
          data-testid="two-minute-guide-btn"
          onClick={() => openGuide(roleCode)}
          className="inline-flex items-center gap-1.5 rounded-lg bg-blue-700 px-3.5 py-2 text-sm font-semibold text-white hover:bg-blue-800"
        >
          <BookOpen className="h-4 w-4" aria-hidden="true" />
          <span>{isBn ? '২ মিনিটের গাইড' : '2-Minute Guide'}</span>
        </button>
        <button
          type="button"
          data-testid="two-minute-guide-banner-close"
          aria-label={isBn ? 'নির্দেশিকা ব্যানার বন্ধ করুন' : 'Close quick start banner'}
          onClick={dismissGuideBanner}
          className="rounded-lg border border-blue-200 dark:border-blue-800 bg-white dark:bg-slate-900 p-2 text-slate-600 dark:text-slate-300 hover:bg-slate-100 dark:hover:bg-slate-800"
        >
          <X className="h-4 w-4" aria-hidden="true" />
        </button>
      </div>
    </div>
  );
}

export function TwoMinuteGuideModal() {
  const { language, guideOpen, guideRoleCode, closeGuide } = useApp();
  const [selectedRoleCode, setSelectedRoleCode] = useState<string>(guideRoleCode ?? 'GUARDIAN');
  const [zoomOpen, setZoomOpen] = useState(false);
  const isBn = language === 'bn';

  useEffect(() => {
    if (guideOpen && guideRoleCode) {
      setSelectedRoleCode(guideRoleCode);
      setZoomOpen(false);
    }
  }, [guideOpen, guideRoleCode]);

  useEffect(() => {
    if (!guideOpen) return;
    const onKeyDown = (e: KeyboardEvent) => {
      if (e.key === 'Escape') {
        if (zoomOpen) {
          setZoomOpen(false);
        } else {
          closeGuide();
        }
      }
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [guideOpen, zoomOpen, closeGuide]);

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
              <div className="flex flex-wrap items-center gap-2">
                <h2 id="two-minute-guide-title" className="text-base sm:text-lg font-bold text-slate-900 dark:text-slate-100">
                  {isBn ? '২ মিনিটের ব্যবহার নির্দেশিকা' : '2-Minute System Guide'}
                </h2>
                <span className="erp-badge bg-blue-50 dark:bg-blue-950/60 text-blue-800 dark:text-blue-200 border border-blue-200 dark:border-blue-800">
                  {isBn ? 'সব ১০টি রোল · ~২ মিনিট' : 'All 10 Roles · ~2 min read'}
                </span>
              </div>
              <p className="text-xs sm:text-sm text-slate-600 dark:text-slate-300 mt-0.5">
                {isBn
                  ? 'সহজ ৪টি ধাপে লগইন থেকে সম্পূর্ণ কাজ শিখুন'
                  : 'Quick 4-step walkthrough with real screen previews'}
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
          <div className={`rounded-xl border border-t-4 bg-white dark:bg-slate-900 p-3.5 ${activeMeta.accentClass}`}>
            <div className="text-sm sm:text-base font-bold text-slate-900 dark:text-slate-100">
              {isBn ? activeMeta.labelBn : activeMeta.labelEn}
            </div>
            <p className="text-xs sm:text-sm text-slate-600 dark:text-slate-300 mt-0.5">
              {isBn ? activeMeta.taglineBn : activeMeta.taglineEn}
            </p>
          </div>

          <div className="grid grid-cols-1 md:grid-cols-12 gap-4 items-start">
            <ol className="md:col-span-7 space-y-2.5">
              {steps.map((step, idx) => (
                <li
                  key={idx}
                  className="flex items-start gap-3 rounded-xl border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/60 p-3"
                >
                  <span className="flex h-6 w-6 shrink-0 items-center justify-center rounded-full bg-blue-700 text-white text-xs font-bold mt-0.5">
                    {idx + 1}
                  </span>
                  <span className="text-xs sm:text-sm text-slate-800 dark:text-slate-100 leading-relaxed">
                    {step}
                  </span>
                </li>
              ))}
            </ol>

            <div className="md:col-span-5 rounded-xl border border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-slate-950/60 p-3 space-y-2.5">
              <div className="text-xs font-semibold text-slate-700 dark:text-slate-200">
                {isBn ? 'স্ক্রিন প্রিভিউ' : 'Screen Preview'}
              </div>
              <div className="overflow-hidden rounded-lg border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900">
                <img
                  src={activeMeta.previewImage}
                  alt={isBn ? activeMeta.previewCaptionBn : activeMeta.previewCaptionEn}
                  data-testid="guide-screenshot-preview"
                  className="w-full h-auto object-cover aspect-video"
                />
              </div>
              <p className="text-xs text-slate-600 dark:text-slate-300 leading-snug">
                {isBn ? activeMeta.previewCaptionBn : activeMeta.previewCaptionEn}
              </p>
              <button
                type="button"
                data-testid="guide-screenshot-zoom-btn"
                onClick={() => setZoomOpen(true)}
                className="w-full inline-flex items-center justify-center gap-1.5 rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-900 px-3 py-1.5 text-xs font-semibold text-slate-800 dark:text-slate-100 hover:bg-slate-100 dark:hover:bg-slate-800"
              >
                <Maximize2 className="h-3.5 w-3.5" aria-hidden="true" />
                <span>{isBn ? 'বড় করে দেখুন' : 'Zoom Preview'}</span>
              </button>
            </div>
          </div>

          <div className="rounded-xl border border-emerald-300 dark:border-emerald-800 bg-emerald-50 dark:bg-emerald-950/40 p-3 flex items-start gap-2.5 text-xs sm:text-sm text-emerald-950 dark:text-emerald-100">
            <CheckCircle2 className="h-4 w-4 shrink-0 mt-0.5 text-emerald-700 dark:text-emerald-300" aria-hidden="true" />
            <div>
              {isBn
                ? 'টিপস: ডেমো মোডে 2FA কোড হিসেবে 000000 ব্যবহার করতে পারবেন। অন্য রোল দেখতে Sign Out করুন।'
                : 'Quick Tip: In Demo Mode, enter 000000 for 2FA. Click Sign Out anytime to try another role.'}
            </div>
          </div>
        </div>

        <div className="px-5 py-3 border-t border-slate-200 dark:border-slate-800 flex justify-end">
          <button
            type="button"
            onClick={closeGuide}
            className="erp-btn-primary px-4 text-xs sm:text-sm"
          >
            {isBn ? 'বুঝেছি, বন্ধ করুন' : 'Got It, Close'}
          </button>
        </div>
      </div>

      {zoomOpen && (
        <div
          role="dialog"
          aria-modal="true"
          aria-label={isBn ? 'বড় স্ক্রিন প্রিভিউ' : 'Enlarged screen preview'}
          data-testid="guide-screenshot-lightbox"
          className="fixed inset-0 z-[60] flex items-center justify-center p-4 bg-slate-950/85"
        >
          <div className="relative w-full max-w-5xl rounded-2xl border border-slate-700 bg-slate-900 p-3 space-y-2">
            <div className="flex items-center justify-between gap-2 px-1">
              <span className="text-xs sm:text-sm font-medium text-slate-200">
                {isBn ? activeMeta.previewCaptionBn : activeMeta.previewCaptionEn}
              </span>
              <button
                type="button"
                data-testid="guide-screenshot-zoom-close"
                aria-label={isBn ? 'প্রিভিউ বন্ধ করুন' : 'Close zoom preview'}
                onClick={() => setZoomOpen(false)}
                className="rounded-lg border border-slate-700 bg-slate-800 p-1.5 text-slate-200 hover:bg-slate-700"
              >
                <X className="h-4 w-4" aria-hidden="true" />
              </button>
            </div>
            <img
              src={activeMeta.previewImage}
              alt={isBn ? activeMeta.previewCaptionBn : activeMeta.previewCaptionEn}
              className="w-full h-auto rounded-xl border border-slate-700"
            />
          </div>
        </div>
      )}
    </div>
  );
}
