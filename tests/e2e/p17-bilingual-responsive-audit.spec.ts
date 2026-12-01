import { expect, test, type Page } from '@playwright/test';
import { assertLayoutAndAccessibilityClean } from './helpers/assertLayoutClean';

async function runBilingualViewportAudit(
  page: Page,
  vp: { name: string; width: number; height: number },
) {
  const serverErrors: string[] = [];
  const pageErrors: string[] = [];

  page.on('response', (res) => {
    if (res.status() >= 500) {
      serverErrors.push(`${res.status()} ${res.url()}`);
    }
  });
  page.on('pageerror', (err) => {
    pageErrors.push(err.message);
  });

  await page.goto('/');
  await expect(page.getByTestId('readiness-panel')).toBeVisible();
  await page.setViewportSize({ width: vp.width, height: vp.height });

  const panels: Array<{ testId: string | null; label: string }> = [
    { testId: null, label: 'diagnostics' },
    { testId: 'nav-help', label: 'help' },
    { testId: 'nav-admissions', label: 'admissions' },
    { testId: 'nav-reports', label: 'reports' },
    { testId: 'nav-ops', label: 'ops' },
    { testId: 'nav-comms', label: 'comms' },
    { testId: 'nav-admin', label: 'admin' },
  ];

  for (const lang of ['en', 'bn'] as const) {
    const toggleText = (await page.getByTestId('lang-toggle').innerText()).trim();
    const isCurrentlyBn = toggleText === 'English';
    if ((lang === 'bn' && !isCurrentlyBn) || (lang === 'en' && isCurrentlyBn)) {
      await page.getByTestId('lang-toggle').click();
    }

    for (const panel of panels) {
      if (panel.testId) {
        await page.getByTestId(panel.testId).click();
      } else {
        await page.getByRole('button', { name: /Diagnostics|সার্ভার স্ট্যাটাস/i }).click();
        await expect(page.getByTestId('sample-doc-number')).toHaveText(/^[A-Z]{4}-\d{6}$/);
        if (lang === 'bn') {
          await expect(page.getByTestId('sample-fee-amount')).toContainText(/[০-৯]/);
        }
      }

      await assertLayoutAndAccessibilityClean(page, `p17-${panel.label}-${vp.name}-${lang}-light`);
      await page.getByTestId('theme-toggle').click();
      await assertLayoutAndAccessibilityClean(page, `p17-${panel.label}-${vp.name}-${lang}-dark`);
      await page.getByTestId('theme-toggle').click();
    }
  }

  expect(serverErrors, `Unexpected HTTP 5xx: ${serverErrors.join(', ')}`).toEqual([]);
  expect(pageErrors, `Unexpected JS errors: ${pageErrors.join(', ')}`).toEqual([]);
}

test.describe('P17 Bilingual (EN/BN) Responsive Overflow, Dark-Mode & WCAG 2.1 AA Matrix', () => {
  test('E2E_P17_BilingualDesktopLightDarkZeroOverflowAndZero500s', async ({ page }) => {
    test.setTimeout(60_000);
    await runBilingualViewportAudit(page, { name: 'desktop', width: 1440, height: 900 });
  });

  test('E2E_P17_BilingualMobileLightDarkZeroOverflowAndZero500s', async ({ page }) => {
    test.setTimeout(60_000);
    await runBilingualViewportAudit(page, { name: 'mobile', width: 390, height: 844 });
  });
});
