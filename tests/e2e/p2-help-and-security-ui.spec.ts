import { expect, test } from '@playwright/test';
import {
  assertLayoutAndAccessibilityClean,
  STANDARD_VIEWPORTS,
} from './helpers/assertLayoutClean';

test.describe('P2 Navigation, Help Center & Dark-Mode WCAG Verification', () => {
  test('E2E_P2_UserGuideTabRendersCleanlyInLightAndDarkModes', async ({ page }) => {
    await page.goto('/');
    await expect(page.getByTestId('readiness-panel')).toBeVisible();

    await page.getByTestId('nav-help').click();
    await expect(page.getByRole('searchbox')).toBeVisible();

    for (const vp of [STANDARD_VIEWPORTS[0], STANDARD_VIEWPORTS[3]]) {
      await page.setViewportSize({ width: vp.width, height: vp.height });
      await assertLayoutAndAccessibilityClean(page, `p2-help-${vp.name}-light`);

      await page.getByTestId('theme-toggle').click();
      await assertLayoutAndAccessibilityClean(page, `p2-help-${vp.name}-dark`);

      await page.getByTestId('theme-toggle').click();
    }

    await page.getByTestId('nav-admissions').click();
    await expect(page.getByTestId('admissions-panel')).toBeVisible();
    await assertLayoutAndAccessibilityClean(page, 'p4-admissions-desktop-light');
    await page.getByTestId('theme-toggle').click();
    await assertLayoutAndAccessibilityClean(page, 'p4-admissions-desktop-dark');
    await page.getByTestId('theme-toggle').click();

    await page.getByTestId('nav-lifecycle').click();
    await expect(page.getByTestId('lifecycle-panel')).toBeVisible();
    await assertLayoutAndAccessibilityClean(page, 'p5-lifecycle-desktop-light');
    await page.getByTestId('theme-toggle').click();
    await assertLayoutAndAccessibilityClean(page, 'p5-lifecycle-desktop-dark');
    await page.getByTestId('theme-toggle').click();

    await page.getByTestId('nav-attendance').click();
    await expect(page.getByTestId('attendance-panel')).toBeVisible();
    await assertLayoutAndAccessibilityClean(page, 'p6-attendance-desktop-light');
    await page.getByTestId('theme-toggle').click();
    await assertLayoutAndAccessibilityClean(page, 'p6-attendance-desktop-dark');
    await page.getByTestId('theme-toggle').click();

    await page.getByTestId('nav-exams').click();
    await expect(page.getByTestId('exams-panel')).toBeVisible();
    await assertLayoutAndAccessibilityClean(page, 'p7-exams-desktop-light');
    await page.getByTestId('theme-toggle').click();
    await assertLayoutAndAccessibilityClean(page, 'p7-exams-desktop-dark');
    await page.getByTestId('theme-toggle').click();

    await page.getByTestId('nav-timetable').click();
    await expect(page.getByTestId('timetable-panel')).toBeVisible();
    await assertLayoutAndAccessibilityClean(page, 'p8-timetable-desktop-light');
    await page.getByTestId('theme-toggle').click();
    await assertLayoutAndAccessibilityClean(page, 'p8-timetable-desktop-dark');
    await page.getByTestId('theme-toggle').click();

    await page.getByTestId('nav-accounting').click();
    await expect(page.getByTestId('accounting-panel')).toBeVisible();
    await assertLayoutAndAccessibilityClean(page, 'p9-accounting-desktop-light');
    await page.getByTestId('theme-toggle').click();
    await assertLayoutAndAccessibilityClean(page, 'p9-accounting-desktop-dark');
    await page.getByTestId('theme-toggle').click();

    await page.getByTestId('nav-fees').click();
    await expect(page.getByTestId('fees-panel')).toBeVisible();
    await assertLayoutAndAccessibilityClean(page, 'p10-fees-desktop-light');
    await page.getByTestId('theme-toggle').click();
    await assertLayoutAndAccessibilityClean(page, 'p10-fees-desktop-dark');
    await page.getByTestId('theme-toggle').click();

    await page.getByTestId('nav-hr').click();
    await expect(page.getByTestId('hr-panel')).toBeVisible();
    await assertLayoutAndAccessibilityClean(page, 'p11-hr-desktop-light');
    await page.getByTestId('theme-toggle').click();
    await assertLayoutAndAccessibilityClean(page, 'p11-hr-desktop-dark');
    await page.getByTestId('theme-toggle').click();

    await page.getByTestId('nav-admin').click();
    await expect(page.getByTestId('admin-panel')).toBeVisible();
    await assertLayoutAndAccessibilityClean(page, 'p11_5-admin-desktop-light');
    await page.getByTestId('theme-toggle').click();
    await assertLayoutAndAccessibilityClean(page, 'p11_5-admin-desktop-dark');
    await page.getByTestId('theme-toggle').click();

    await page.getByTestId('nav-transport').click();
    await expect(page.getByTestId('transport-panel')).toBeVisible();
    await assertLayoutAndAccessibilityClean(page, 'p12-transport-desktop-light');
    await page.getByTestId('theme-toggle').click();
    await assertLayoutAndAccessibilityClean(page, 'p12-transport-desktop-dark');
    await page.getByTestId('theme-toggle').click();

    await page.getByTestId('nav-sync').click();
    await expect(page.getByTestId('sync-panel')).toBeVisible();
    await assertLayoutAndAccessibilityClean(page, 'p13-sync-desktop-light');
    await page.getByTestId('theme-toggle').click();
    await assertLayoutAndAccessibilityClean(page, 'p13-sync-desktop-dark');
    await page.getByTestId('theme-toggle').click();

    await page.getByTestId('nav-comms').click();
    await expect(page.getByTestId('comms-panel')).toBeVisible();
    await assertLayoutAndAccessibilityClean(page, 'p14-comms-desktop-light');
    await page.getByTestId('theme-toggle').click();
    await assertLayoutAndAccessibilityClean(page, 'p14-comms-desktop-dark');
    await page.getByTestId('theme-toggle').click();

    await page.getByTestId('nav-reports').click();
    await expect(page.getByTestId('reports-panel')).toBeVisible();
    await assertLayoutAndAccessibilityClean(page, 'p15-reports-desktop-light');
    await page.getByTestId('theme-toggle').click();
    await assertLayoutAndAccessibilityClean(page, 'p15-reports-desktop-dark');
    await page.getByTestId('theme-toggle').click();

    await page.getByTestId('nav-ops').click();
    await expect(page.getByTestId('ops-panel')).toBeVisible();
    await assertLayoutAndAccessibilityClean(page, 'p16-ops-desktop-light');
    await page.getByTestId('theme-toggle').click();
    await assertLayoutAndAccessibilityClean(page, 'p16-ops-desktop-dark');
    await page.getByTestId('theme-toggle').click();
  });
});
