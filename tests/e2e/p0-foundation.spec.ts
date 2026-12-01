import { expect, test } from '@playwright/test';
import {
  assertLayoutAndAccessibilityClean,
  STANDARD_VIEWPORTS,
} from './helpers/assertLayoutClean';

test.describe('P0 Foundation & Login-First Gate', () => {
  test('E2E_P0_UnauthenticatedVisitorsRedirectToLoginOrSetupWithoutSidebar', async ({ page }) => {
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
    await expect(
      page.getByTestId('login-panel').or(page.getByTestId('bootstrap-form')),
    ).toBeVisible();
    await expect(page.getByTestId('app-sidebar')).toHaveCount(0);

    for (const vp of STANDARD_VIEWPORTS) {
      await page.setViewportSize({ width: vp.width, height: vp.height });
      await assertLayoutAndAccessibilityClean(page, `p0-gate-${vp.name}-en-light`);

      await page.getByTestId('lang-toggle').click();
      await assertLayoutAndAccessibilityClean(page, `p0-gate-${vp.name}-bn-light`);

      await page.getByTestId('theme-toggle').click();
      await assertLayoutAndAccessibilityClean(page, `p0-gate-${vp.name}-bn-dark`);

      await page.getByTestId('theme-toggle').click();
      await page.getByTestId('lang-toggle').click();
    }

    for (const protectedPath of ['/dashboard', '/students', '/accounting', '/superadmin', '/vault']) {
      await page.goto(protectedPath);
      await expect(
        page.getByTestId('login-panel').or(page.getByTestId('bootstrap-form')),
      ).toBeVisible();
      await expect(page.getByTestId('app-sidebar')).toHaveCount(0);
    }

    expect(serverErrors, `Unexpected HTTP 5xx: ${serverErrors.join(', ')}`).toEqual([]);
    expect(pageErrors, `Unexpected JS errors: ${pageErrors.join(', ')}`).toEqual([]);
  });
});
