import { expect, test } from '@playwright/test';
import {
  assertLayoutAndAccessibilityClean,
  STANDARD_VIEWPORTS,
} from './helpers/assertLayoutClean';

test.describe('P0 E2E Health, Bilingual Digits, and 16-Combo Layout/WCAG Matrix', () => {
  test('E2E_P0_WebConnectsToLiveBackendAndPasses16ViewportThemeLanguageChecks', async ({ page }) => {
    await page.goto('/');
    await expect(page.getByTestId('readiness-panel')).toBeVisible();
    await expect(page.getByTestId('sample-doc-number')).toHaveText('DHKU-000123');

    for (const vp of STANDARD_VIEWPORTS) {
      await page.setViewportSize({ width: vp.width, height: vp.height });

      // 1. English + Light
      await assertLayoutAndAccessibilityClean(page, `${vp.name}-en-light`);

      // 2. English + Dark
      await page.getByTestId('theme-toggle').click();
      await expect(page.locator('html')).toHaveClass(/dark/);
      await assertLayoutAndAccessibilityClean(page, `${vp.name}-en-dark`);

      // 3. Bangla + Dark
      await page.getByTestId('lang-toggle').click();
      await expect(page.getByTestId('sample-fee-amount')).toContainText('৳ ৫,০০০.০০');
      await expect(page.getByTestId('sample-doc-number')).toHaveText('DHKU-000123');
      await assertLayoutAndAccessibilityClean(page, `${vp.name}-bn-dark`);

      // 4. Bangla + Light
      await page.getByTestId('theme-toggle').click();
      await expect(page.locator('html')).not.toHaveClass(/dark/);
      await assertLayoutAndAccessibilityClean(page, `${vp.name}-bn-light`);

      // Reset back to English + Light for next viewport iteration
      await page.getByTestId('lang-toggle').click();
    }
  });
});
