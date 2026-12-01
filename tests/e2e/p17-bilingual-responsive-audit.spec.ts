import { expect, test, type Page } from '@playwright/test';
import { assertLayoutAndAccessibilityClean } from './helpers/assertLayoutClean';

async function runPublicBilingualViewportAudit(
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

  await page.setViewportSize({ width: vp.width, height: vp.height });

  const routes = [
    { path: '/login', label: 'login', readyTestId: 'login-panel' },
    { path: '/public/help', label: 'public-help', readyTestId: null },
    { path: '/public/admissions', label: 'public-admissions', readyTestId: 'admissions-panel' },
  ];

  for (const lang of ['en', 'bn'] as const) {
    await page.goto('/login');
    await expect(
      page.getByTestId('login-panel').or(page.getByTestId('bootstrap-form')),
    ).toBeVisible();

    const toggleText = (await page.getByTestId('lang-toggle').innerText()).trim();
    const isCurrentlyBn = toggleText === 'English';
    if ((lang === 'bn' && !isCurrentlyBn) || (lang === 'en' && isCurrentlyBn)) {
      await page.getByTestId('lang-toggle').click();
    }

    for (const route of routes) {
      await page.goto(route.path);
      if (route.readyTestId === 'login-panel') {
        await expect(
          page.getByTestId('login-panel').or(page.getByTestId('bootstrap-form')),
        ).toBeVisible();
      } else if (route.readyTestId) {
        await expect(page.getByTestId(route.readyTestId)).toBeVisible();
      } else {
        await expect(page.getByRole('searchbox')).toBeVisible();
      }

      await assertLayoutAndAccessibilityClean(page, `p17-${route.label}-${vp.name}-${lang}-light`);
      await page.getByTestId('theme-toggle').click();
      await assertLayoutAndAccessibilityClean(page, `p17-${route.label}-${vp.name}-${lang}-dark`);
      await page.getByTestId('theme-toggle').click();
    }
  }

  expect(serverErrors, `Unexpected HTTP 5xx: ${serverErrors.join(', ')}`).toEqual([]);
  expect(pageErrors, `Unexpected JS errors: ${pageErrors.join(', ')}`).toEqual([]);
}

test.describe('P17 Bilingual (EN/BN) & Responsive Desktop/Mobile Audit', () => {
  test('E2E_P17_Desktop_1440x900_ZeroOverflowAndWcagAcrossEnBnLightDark', async ({ page }) => {
    test.setTimeout(60_000);
    await runPublicBilingualViewportAudit(page, { name: 'desktop', width: 1440, height: 900 });
  });

  test('E2E_P17_Mobile_390x844_ZeroOverflowAndWcagAcrossEnBnLightDark', async ({ page }) => {
    test.setTimeout(60_000);
    await runPublicBilingualViewportAudit(page, { name: 'mobile', width: 390, height: 844 });
  });
});
