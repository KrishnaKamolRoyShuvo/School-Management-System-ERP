import { expect, test } from '@playwright/test';
import {
  assertLayoutAndAccessibilityClean,
  STANDARD_VIEWPORTS,
} from './helpers/assertLayoutClean';

test.describe('P2 Public Help Center & Admissions WCAG Verification', () => {
  test('E2E_P2_PublicHelpAndAdmissionsRenderCleanlyInLightAndDarkModes', async ({ page }) => {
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

    await page.goto('/public/help');
    await expect(page.getByRole('searchbox')).toBeVisible();

    for (const vp of [STANDARD_VIEWPORTS[0], STANDARD_VIEWPORTS[3]]) {
      await page.setViewportSize({ width: vp.width, height: vp.height });
      await assertLayoutAndAccessibilityClean(page, `p2-public-help-${vp.name}-light`);

      await page.getByTestId('theme-toggle').click();
      await assertLayoutAndAccessibilityClean(page, `p2-public-help-${vp.name}-dark`);

      await page.getByTestId('theme-toggle').click();
    }

    await page.goto('/public/admissions');
    await expect(page.getByTestId('admissions-panel')).toBeVisible();
    for (const vp of [STANDARD_VIEWPORTS[0], STANDARD_VIEWPORTS[3]]) {
      await page.setViewportSize({ width: vp.width, height: vp.height });
      await assertLayoutAndAccessibilityClean(page, `p2-public-admissions-${vp.name}-light`);

      await page.getByTestId('theme-toggle').click();
      await assertLayoutAndAccessibilityClean(page, `p2-public-admissions-${vp.name}-dark`);

      await page.getByTestId('theme-toggle').click();
    }

    expect(serverErrors, `Unexpected HTTP 5xx: ${serverErrors.join(', ')}`).toEqual([]);
    expect(pageErrors, `Unexpected JS errors: ${pageErrors.join(', ')}`).toEqual([]);
  });
});
