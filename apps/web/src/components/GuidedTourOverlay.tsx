import { useState } from 'react';
import { BookOpen, ChevronLeft, ChevronRight, Sparkles, X } from 'lucide-react';
import { erpApi } from '@sms/shared';
import { useApp } from '../context/AppContext';
import { findRolePortalByCode } from '../data/roleGuides';

export function GuidedTourOverlay() {
  const { apiBase, language, currentUser, markOnboardingComplete, openGuide } = useApp();
  const [stepIdx, setStepIdx] = useState(0);
  const [saving, setSaving] = useState(false);

  if (!currentUser || currentUser.hasCompletedOnboardingTour) {
    return null;
  }

  const isBn = language === 'bn';
  const roleMeta = findRolePortalByCode(currentUser.roles[0]);
  const steps = roleMeta.tourSteps;
  const safeIdx = Math.min(stepIdx, Math.max(0, steps.length - 1));
  const currentStep = steps[safeIdx];
  const isLastStep = safeIdx >= steps.length - 1;

  const finishTour = async (alsoOpenGuide = false) => {
    setSaving(true);
    try {
      await erpApi.completeOnboardingTour(apiBase);
    } catch {
      // Ignore network hiccup; still dismiss locally so user is never blocked
    } finally {
      markOnboardingComplete();
      setSaving(false);
      if (alsoOpenGuide) {
        openGuide(roleMeta.roleCode);
      }
    }
  };

  return (
    <section
      data-testid="guided-tour-overlay"
      aria-labelledby="guided-tour-title"
      className="rounded-2xl border-2 border-blue-400 dark:border-blue-600 bg-blue-50/70 dark:bg-slate-900 shadow-sm p-4 sm:p-5 space-y-3"
    >
      <div className="flex items-start justify-between gap-3">
        <div className="flex items-center gap-2">
          <div className="flex h-8 w-8 items-center justify-center rounded-lg bg-blue-700 text-white">
            <Sparkles className="h-4 w-4" aria-hidden="true" />
          </div>
          <div>
            <div className="text-[11px] font-semibold uppercase tracking-wider text-blue-700 dark:text-blue-300">
              {isBn ? `প্রথম লগইন ট্যুর · ধাপ ${safeIdx + 1}/${steps.length}` : `First-Login Tour · Step ${safeIdx + 1} of ${steps.length}`}
            </div>
            <h2 id="guided-tour-title" className="text-sm sm:text-base font-bold text-slate-900 dark:text-slate-100">
              {isBn ? currentStep.titleBn : currentStep.titleEn}
            </h2>
          </div>
        </div>
        <button
          type="button"
          data-testid="guided-tour-skip"
          aria-label={isBn ? 'ট্যুর বাদ দিন' : 'Skip tour'}
          disabled={saving}
          onClick={() => void finishTour(false)}
          className="rounded-lg p-1.5 text-slate-500 hover:bg-slate-100 dark:text-slate-400 dark:hover:bg-slate-800"
        >
          <X className="h-4 w-4" aria-hidden="true" />
        </button>
      </div>

      <p className="text-sm text-slate-700 dark:text-slate-200 leading-relaxed">
        {isBn ? currentStep.bodyBn : currentStep.bodyEn}
      </p>

      {isLastStep && (
        <div className="rounded-lg border border-blue-200 dark:border-blue-800 bg-blue-50/70 dark:bg-blue-950/30 p-3 flex items-center justify-between gap-2 text-xs sm:text-sm">
          <span className="font-medium text-blue-900 dark:text-blue-200">
            {isBn ? 'উপরে থাকা ২ মিনিটের গাইড বাটনটি এখানে শেষ।' : 'The tour ends at the 2-Minute Guide button in the top header.'}
          </span>
          <button
            type="button"
            data-testid="guided-tour-open-guide"
            onClick={() => void finishTour(true)}
            className="inline-flex items-center gap-1 rounded-lg bg-blue-700 px-2.5 py-1.5 text-xs font-semibold text-white hover:bg-blue-800 shrink-0"
          >
            <BookOpen className="h-3.5 w-3.5" aria-hidden="true" />
            <span>{isBn ? 'গাইড খুলুন' : 'Open Guide'}</span>
          </button>
        </div>
      )}

      <div className="flex items-center justify-between gap-3 pt-1">
        <div className="flex items-center gap-1.5" aria-hidden="true">
          {steps.map((_, idx) => (
            <span
              key={idx}
              className={`h-2 rounded-full transition-all ${
                idx === safeIdx
                  ? 'w-5 bg-blue-700 dark:bg-blue-400'
                  : 'w-2 bg-blue-200 dark:bg-slate-700'
              }`}
            />
          ))}
        </div>

        <div className="flex items-center gap-2">
        <button
          type="button"
          data-testid="guided-tour-prev"
          disabled={safeIdx === 0 || saving}
          onClick={() => setStepIdx((i) => Math.max(0, i - 1))}
          className="inline-flex items-center gap-1 rounded-xl border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-800 px-3 py-1.5 text-xs font-medium text-slate-700 dark:text-slate-200 disabled:opacity-40"
        >
          <ChevronLeft className="h-3.5 w-3.5" aria-hidden="true" />
          <span>{isBn ? 'পূর্ববর্তী' : 'Back'}</span>
        </button>

        {!isLastStep ? (
          <button
            type="button"
            data-testid="guided-tour-next"
            onClick={() => setStepIdx((i) => Math.min(steps.length - 1, i + 1))}
            className="inline-flex items-center gap-1 rounded-xl bg-blue-700 px-3.5 py-1.5 text-xs font-semibold text-white hover:bg-blue-800"
          >
            <span>{isBn ? 'পরবর্তী' : 'Next'}</span>
            <ChevronRight className="h-3.5 w-3.5" aria-hidden="true" />
          </button>
        ) : (
          <button
            type="button"
            data-testid="guided-tour-finish"
            disabled={saving}
            onClick={() => void finishTour(false)}
            className="rounded-xl bg-emerald-700 px-3.5 py-1.5 text-xs font-semibold text-white hover:bg-emerald-800 disabled:opacity-50"
          >
            {isBn ? 'ট্যুর সম্পন্ন করুন' : 'Finish Tour'}
          </button>
        )}
        </div>
      </div>
    </section>
  );
}
