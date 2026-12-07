# School Management ERP — Design System & UX Guide

**Goal:** A calm, trustworthy, non-technical interface that parents, students, teachers, accountants, and administrators can use in English or বাংলা without training.

---

## 1. Color Palette (WCAG 2.1 AA Compliant)

| Token | Light Mode | Dark Mode | Usage |
| :--- | :--- | :--- | :--- |
| **Canvas (`--erp-bg`)** | `#F8FAFC` (`slate-50`) | `#020617` (`slate-950`) | Page background |
| **Surface (`--erp-surface`)** | `#FFFFFF` (`white`) | `#0F172A` (`slate-900`) | Cards, modals, tables |
| **Elevated Surface** | `#F1F5F9` (`slate-100`) | `#1E293B` (`slate-800`) | Tab bars, subtle wells |
| **Border (`--erp-border`)** | `#E2E8F0` (`slate-200`) | `#1E293B` (`slate-800`) | Card & table dividers |
| **Primary (`--erp-primary`)** | `#1D4ED8` (`blue-700`) | `#2563EB` (`blue-600`) | Primary actions, active tabs |
| **Success** | `#047857` (`emerald-700`) | `#10B981` (`emerald-500`) | Paid fees, present status, valid lock |
| **Warning** | `#B45309` (`amber-700`) | `#F59E0B` (`amber-500`) | Pending dues, Demo Helper notice |
| **Danger** | `#BE123C` (`rose-700`) | `#F43F5E` (`rose-500`) | Errors, disabled/overdue alerts |

- **Dark Mode Rule:** Always use solid `dark:bg-slate-900` on cards instead of translucent overlays so axe-core contrast stays >= `4.5:1`.

---

## 2. Typography

- **UI Sans:** `Plus Jakarta Sans` (English) paired with `Anek Bangla` (বাংলা) — clean geometric clarity with generous Bangla x-height.
- **Monospace:** `JetBrains Mono` — used strictly for receipt numbers (`DHKA-000042`), 2FA codes, workspace codes, and BDT amounts.
- **Scale & Readability:**
  - Page Title: `text-xl sm:text-2xl font-bold tracking-tight`
  - Section Title: `text-base sm:text-lg font-bold`
  - Body Copy: `text-sm leading-relaxed` (`14px`, line-height `1.6`)
  - Helper Text: `text-xs text-slate-600 dark:text-slate-300`

---

## 3. Spacing, Elevation & Touch Targets

- **8px Spacing Grid:** Cards use `p-5` or `p-6`, stacked sections use `space-y-5` or `space-y-6`.
- **Comfortable Touch Targets:** Primary/secondary buttons and form inputs enforce `min-h-[42px]` so mobile (`390×844`) and desktop users never miss a tap.
- **No Overlapping Overlays:** Onboarding tours render inline inside `<main>` so buttons underneath are never covered.

---

## 4. Non-Technical UX Copy Rules

1. **Plain Everyday Words:** Prefer *"Sign In"*, *"Pay Fee Now"*, *"Step 1 of 2"*, *"Unable to Reach Server"* over technical jargon.
2. **Short Scannable Steps:** Keep guide steps to 1 crisp sentence each (~4 steps per role) paired with a compact screenshot preview.
3. **Predictable Disabled States:** Never hide a restricted action abruptly (e.g., locked fee payment); keep the button visible in a `disabled` state with a clear reason.
