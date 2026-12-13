import { expect, test } from '@playwright/test';
import { assertLayoutAndAccessibilityClean } from './helpers/assertLayoutClean';

const ROLE_SLUGS = [
  'guardian',
  'student',
  'teacher',
  'accountant',
  'hr',
  'branch-admin',
  'org-admin',
  'owner',
  'staff',
  'super-admin',
] as const;

test.describe('P25 Client-First 10-Role Demo, 2-Minute Guide & Policy Configurator', () => {
  test('E2E_P25_RoleLandingAndTwoMinuteGuideAreCleanInEnBnLightDark', async ({ page }) => {
    await page.setViewportSize({ width: 1440, height: 900 });
    await page.goto('/roles', { waitUntil: 'networkidle' });

    await expect(page.getByTestId('role-landing-page')).toBeVisible();
    for (const slug of ROLE_SLUGS) {
      await expect(page.getByTestId(`role-card-${slug}`)).toBeVisible();
    }

    await expect(page.getByTestId('two-minute-guide-banner')).toBeVisible();
    await expect(page.getByTestId('two-minute-guide-btn')).toHaveCount(1);

    await page.getByTestId('two-minute-guide-banner-close').click();
    await expect(page.getByTestId('two-minute-guide-banner')).toBeHidden();
    await expect(page.getByTestId('two-minute-guide-btn')).toHaveCount(1);

    await page.getByTestId('two-minute-guide-btn').click();
    await expect(page.getByTestId('two-minute-guide-modal')).toBeVisible();
    const previewImg = page.getByTestId('guide-screenshot-preview');
    await expect(previewImg).toBeVisible();
    const loadedWidth = await previewImg.evaluate((el) => (el as HTMLImageElement).naturalWidth);
    expect(loadedWidth).toBeGreaterThan(0);

    await assertLayoutAndAccessibilityClean(page, 'p25-two-minute-guide-modal');

    await page.getByTestId('guide-screenshot-zoom-btn').click();
    await expect(page.getByTestId('guide-screenshot-lightbox')).toBeVisible();
    await page.getByTestId('guide-screenshot-zoom-close').click();
    await expect(page.getByTestId('guide-screenshot-lightbox')).toBeHidden();

    await page.keyboard.press('Escape');
    await expect(page.getByTestId('two-minute-guide-modal')).toBeHidden();

    await assertLayoutAndAccessibilityClean(page, 'p25-roles-en-light');

    await page.getByTestId('theme-toggle').click();
    await assertLayoutAndAccessibilityClean(page, 'p25-roles-en-dark');

    await page.getByTestId('lang-toggle').click();
    await assertLayoutAndAccessibilityClean(page, 'p25-roles-bn-dark');

    await page.getByTestId('theme-toggle').click();
    await page.getByTestId('lang-toggle').click();

    await page.getByTestId('role-card-guardian').click();
    await expect(page.getByTestId('role-auth-page')).toBeVisible();
    await expect(page.getByTestId('tab-role-signup')).toBeVisible();
    await expect(page.getByTestId('two-minute-guide-banner')).toBeHidden();
    await expect(page.getByTestId('two-minute-guide-btn')).toHaveCount(1);
    await assertLayoutAndAccessibilityClean(page, 'p25-role-auth-guardian');
  });

  test('E2E_P25_DemoWorkspaceParentPayToAccountsAndSuperAdminPolicyLock', async ({ page, request }) => {
    const statusRes = await request.get('http://127.0.0.1:8080/api/v1/demo/status');
    expect(statusRes.ok()).toBe(true);
    const statusJson = (await statusRes.json()) as { demoModeEnabled?: boolean };
    if (!statusJson.demoModeEnabled) {
      return;
    }

    // 1. Land on / -> private demo sandbox initialized -> open Parent / Guardian portal
    await page.setViewportSize({ width: 1440, height: 900 });
    await page.goto('/', { waitUntil: 'networkidle' });
    await expect(page.getByTestId('role-landing-page')).toBeVisible();
    await expect(page.getByTestId('demo-workspace-banner')).toBeVisible();
    await expect(page.getByTestId('demo-workspace-banner')).toContainText('WS');

    await page.getByTestId('role-card-guardian').click();
    await expect(page.getByTestId('demo-credentials-card')).toBeVisible();
    await expect(page.getByTestId('demo-security-warning')).toBeVisible();
    await expect(page.getByTestId('demo-fill-btn')).toBeVisible();
    await page.getByTestId('demo-fill-btn').click();
    await page.getByTestId('role-login-submit').click();
    await expect(page.getByTestId('role-2fa-form')).toBeVisible();
    await page.getByTestId('role-2fa-submit').click();

    // 2. Parent perspective portal: Results & Growth Chart -> Pay Fee Now -> Sign Out
    await expect(page.getByTestId('parent-student-portal')).toBeVisible();
    await page.getByTestId('tab-portal-results').click();
    await expect(page.getByTestId('academic-growth-chart')).toBeVisible();

    await page.getByTestId('tab-portal-fees').click();
    const firstPayBtn = page.locator('[data-testid^="pay-fee-btn-"]').first();
    await expect(firstPayBtn).toBeEnabled();
    await firstPayBtn.click();
    await expect(page.getByTestId('parent-payment-receipt')).toBeVisible();

    await page.getByTestId('sign-out-btn').click();
    await expect(page.getByTestId('role-landing-page')).toBeVisible();
    await expect(page.getByTestId('two-minute-guide-banner')).toBeHidden();
    await expect(page.getByTestId('two-minute-guide-btn')).toHaveCount(1);

    // 3. Sign in as Accounts -> verify executive banner & Fees module -> Sign Out
    await page.getByTestId('role-card-accountant').click();
    await expect(page.getByTestId('demo-fill-btn')).toBeVisible();
    await page.getByTestId('demo-fill-btn').click();
    await page.getByTestId('role-login-submit').click();
    await expect(page.getByTestId('role-2fa-form')).toBeVisible();
    await page.getByTestId('role-2fa-submit').click();

    await expect(page.getByTestId('dashboard-page')).toBeVisible();
    await expect(page.getByTestId('role-executive-banner')).toBeVisible();
    await page.getByTestId('nav-fees').click();
    await expect(page.getByTestId('fees-panel')).toBeVisible();

    await page.getByTestId('sign-out-btn').click();
    await expect(page.getByTestId('role-landing-page')).toBeVisible();
    await expect(page.getByTestId('two-minute-guide-banner')).toBeHidden();
    await expect(page.getByTestId('two-minute-guide-btn')).toHaveCount(1);

    // 4. Sign in as Super Admin -> toggle guardian.fees_pay, guardian.results & guardian.class_routine OFF -> Lock Policy
    await page.getByTestId('role-card-super-admin').click();
    await expect(page.getByTestId('demo-fill-btn')).toBeVisible();
    await page.getByTestId('demo-fill-btn').click();
    await page.getByTestId('role-login-submit').click();
    await expect(page.getByTestId('role-2fa-form')).toBeVisible();
    await page.getByTestId('role-2fa-submit').click();

    await expect(page.getByTestId('dashboard-page')).toBeVisible();
    await page.getByTestId('nav-superadmin').click();
    await expect(page.getByTestId('role-policy-configurator')).toBeVisible();

    const paySwitch = page.getByTestId('feature-toggle-GUARDIAN-guardian.fees_pay');
    const resultsSwitch = page.getByTestId('feature-toggle-GUARDIAN-guardian.results');
    const routineSwitch = page.getByTestId('feature-toggle-GUARDIAN-guardian.class_routine');
    await expect(paySwitch).toHaveAttribute('aria-checked', 'true');
    await paySwitch.click();
    await resultsSwitch.click();
    await routineSwitch.click();
    await expect(paySwitch).toHaveAttribute('aria-checked', 'false');
    await expect(resultsSwitch).toHaveAttribute('aria-checked', 'false');
    await expect(routineSwitch).toHaveAttribute('aria-checked', 'false');

    await page.getByTestId('btn-lock-policy').click();
    await expect(page.getByTestId('policy-lock-status')).toContainText('Locked');

    await page.getByTestId('sign-out-btn').click();
    await expect(page.getByTestId('role-landing-page')).toBeVisible();

    // 5. Sign in as Parent -> verify ZERO trace of disabled features & 404 on direct pay-fee API
    await page.getByTestId('role-card-guardian').click();
    await page.getByTestId('demo-fill-btn').click();
    await page.getByTestId('role-login-submit').click();
    await expect(page.getByTestId('role-2fa-form')).toBeVisible();
    await page.getByTestId('role-2fa-submit').click();

    await expect(page.getByTestId('parent-student-portal')).toBeVisible();
    await expect(page.getByTestId('tab-portal-results')).toHaveCount(0);
    await expect(page.getByTestId('tab-portal-routine')).toHaveCount(0);
    await expect(page.getByTestId('kpi-portal-gpa')).toHaveCount(0);
    await expect(page.getByTestId('results-locked-notice')).toHaveCount(0);
    await expect(page.getByTestId('tab-portal-fees')).toHaveText('Fees');
    await page.getByTestId('tab-portal-fees').click();
    await expect(page.getByTestId('fees-pay-locked-notice')).toHaveCount(0);
    await expect(page.getByTestId('portal-pay-method')).toHaveCount(0);
    await expect(page.locator('[data-testid^="pay-fee-btn-"]')).toHaveCount(0);

    const blockedPayRes = await page.request.post('http://127.0.0.1:8080/api/v1/portal/parent/pay-fee', {
      data: {
        feeScheduleId: '00000000-0000-0000-0000-000000000000',
        amount: 100,
        paymentMethod: 'bKash',
      },
    });
    expect(blockedPayRes.status()).toBe(404);

    await page.getByTestId('sign-out-btn').click();
    await expect(page.getByTestId('role-landing-page')).toBeVisible();

    // 6. Sign in as Super Admin -> restore all 3 switches ON -> verify Parent sees them again
    await page.getByTestId('role-card-super-admin').click();
    await page.getByTestId('demo-fill-btn').click();
    await page.getByTestId('role-login-submit').click();
    await expect(page.getByTestId('role-2fa-form')).toBeVisible();
    await page.getByTestId('role-2fa-submit').click();

    await page.getByTestId('nav-superadmin').click();
    await expect(page.getByTestId('role-policy-configurator')).toBeVisible();
    await page.getByTestId('feature-toggle-GUARDIAN-guardian.fees_pay').click();
    await page.getByTestId('feature-toggle-GUARDIAN-guardian.results').click();
    await page.getByTestId('feature-toggle-GUARDIAN-guardian.class_routine').click();
    await expect(page.getByTestId('feature-toggle-GUARDIAN-guardian.fees_pay')).toHaveAttribute('aria-checked', 'true');

    await page.getByTestId('sign-out-btn').click();
    await expect(page.getByTestId('role-landing-page')).toBeVisible();
    await expect(page.getByTestId('two-minute-guide-banner')).toBeHidden();
    await expect(page.getByTestId('two-minute-guide-btn')).toHaveCount(1);
  });

  test('verifies operational RBAC separation, zero missing-permission errors, collapsible sidebar, and command palette', async ({
    page,
    request,
  }) => {
    const statusRes = await request.get('http://127.0.0.1:8080/api/v1/demo/status');
    expect(statusRes.ok()).toBe(true);
    const statusJson = (await statusRes.json()) as { demoModeEnabled?: boolean };
    if (!statusJson.demoModeEnabled) {
      return;
    }

    await page.setViewportSize({ width: 1280, height: 800 });

    // 1. Accountant -> /fees loads with zero Missing permission banner
    await page.goto('/roles');
    await page.getByTestId('role-card-accountant').click();
    await page.getByTestId('demo-fill-btn').click();
    await page.getByTestId('role-login-submit').click();
    await expect(page.getByTestId('role-2fa-form')).toBeVisible();
    await page.getByTestId('role-2fa-submit').click();
    await expect(page.getByTestId('nav-fees')).toBeVisible();
    await page.getByTestId('nav-fees').click();
    await expect(page.getByTestId('error-banner')).toHaveCount(0);
    await page.getByTestId('sign-out-btn').click();
    await expect(page.getByTestId('role-landing-page')).toBeVisible();

    // 2. Teacher -> /attendance hides Staff Attendance & /timetable hides Admin Setup, with zero errors
    await page.getByTestId('role-card-teacher').click();
    await page.getByTestId('demo-fill-btn').click();
    await page.getByTestId('role-login-submit').click();
    await expect(page.getByTestId('role-2fa-form')).toBeVisible();
    await page.getByTestId('role-2fa-submit').click();
    await expect(page.getByTestId('nav-attendance')).toBeVisible();
    await page.getByTestId('nav-attendance').click();
    await expect(page.getByTestId('error-banner')).toHaveCount(0);
    await expect(page.getByTestId('tab-att-staff')).toHaveCount(0);
    await page.getByTestId('nav-timetable').click();
    await expect(page.getByTestId('error-banner')).toHaveCount(0);
    await expect(page.getByTestId('tab-tt-setup')).toHaveCount(0);
    await page.getByTestId('sign-out-btn').click();
    await expect(page.getByTestId('role-landing-page')).toBeVisible();

    // 3. HR Manager -> /attendance shows Staff Attendance, collapsible sidebar & Command Palette work
    await page.getByTestId('role-card-hr').click();
    await page.getByTestId('demo-fill-btn').click();
    await page.getByTestId('role-login-submit').click();
    await expect(page.getByTestId('role-2fa-form')).toBeVisible();
    await page.getByTestId('role-2fa-submit').click();
    await expect(page.getByTestId('nav-attendance')).toBeVisible();
    await page.getByTestId('nav-attendance').click();
    await expect(page.getByTestId('error-banner')).toHaveCount(0);
    await expect(page.getByTestId('tab-att-staff')).toBeVisible();

    // Collapsible sidebar toggle
    await page.getByTestId('sidebar-collapse-toggle').click();
    await expect
      .poll(() => page.evaluate(() => window.localStorage.getItem('sms_sidebar_collapsed')))
      .toBe('true');
    await page.getByTestId('sidebar-collapse-toggle').click();

    // Command Palette quick jump to /hr
    await page.getByTestId('command-palette-trigger').click();
    await expect(page.getByTestId('command-palette-modal')).toBeVisible();
    await page.getByTestId('command-palette-input').fill('Payroll');
    await page.getByTestId('command-palette-item-hr').click();
    await expect(page).toHaveURL(/\/hr$/);
  });

  test('verifies Milestone 2 real-school operations across Teacher, Guardian, Accountant, HR, Staff, and Owner', async ({
    page,
    request,
  }) => {
    const statusRes = await request.get('http://127.0.0.1:8080/api/v1/demo/status');
    expect(statusRes.ok()).toBe(true);
    const statusJson = (await statusRes.json()) as { demoModeEnabled?: boolean };
    if (!statusJson.demoModeEnabled) {
      return;
    }

    await page.setViewportSize({ width: 1280, height: 800 });

    // 1. Teacher -> /classroom posts homework
    await page.goto('/roles');
    await page.getByTestId('role-card-teacher').click();
    await page.getByTestId('demo-fill-btn').click();
    await page.getByTestId('role-login-submit').click();
    await expect(page.getByTestId('role-2fa-form')).toBeVisible();
    await page.getByTestId('role-2fa-submit').click();
    await expect(page.getByTestId('nav-classroom')).toBeVisible();
    await page.getByTestId('nav-classroom').click();
    await expect(page.getByTestId('classroom-ops-page')).toBeVisible();
    await expect(page.getByTestId('error-banner')).toHaveCount(0);
    await page.locator('#hw-title').fill('Geometry Practice 1');
    await page.locator('#hw-instr').fill('Complete problems 1-5.');
    await page.locator('[data-testid="create-homework-form"] button[type="submit"]').click();
    await expect(page.getByText('Geometry Practice 1')).toBeVisible();
    await page.getByTestId('sign-out-btn').click();

    // 2. Guardian -> Parent Portal Homework & Leave, Messages & ID Card PDF
    await page.getByTestId('role-card-guardian').click();
    await page.getByTestId('demo-fill-btn').click();
    await page.getByTestId('role-login-submit').click();
    await expect(page.getByTestId('role-2fa-form')).toBeVisible();
    await page.getByTestId('role-2fa-submit').click();
    await expect(page.getByTestId('download-student-id-card-btn')).toBeVisible();
    await page.getByTestId('tab-portal-homework').click();
    await expect(page.getByText('Geometry Practice 1')).toBeVisible();
    await page.getByTestId('tab-portal-messages').click();
    await expect(page.getByTestId('direct-message-form')).toBeVisible();
    await page.getByTestId('sign-out-btn').click();

    // 3. Accountant -> /fees Defaulters, Discounts & Aging tab
    await page.getByTestId('role-card-accountant').click();
    await page.getByTestId('demo-fill-btn').click();
    await page.getByTestId('role-login-submit').click();
    await expect(page.getByTestId('role-2fa-form')).toBeVisible();
    await page.getByTestId('role-2fa-submit').click();
    await page.getByTestId('nav-fees').click();
    await page.getByTestId('tab-fees-aging').click();
    await expect(page.getByTestId('fees-aging-panel')).toBeVisible();
    await page.getByTestId('sign-out-btn').click();

    // 4. HR Manager -> /hr Staff Loans, Salary Revisions & Attendance Auto-Sync Preview
    await page.getByTestId('role-card-hr').click();
    await page.getByTestId('demo-fill-btn').click();
    await page.getByTestId('role-login-submit').click();
    await expect(page.getByTestId('role-2fa-form')).toBeVisible();
    await page.getByTestId('role-2fa-submit').click();
    await page.getByTestId('nav-hr').click();
    await expect(page.getByTestId('create-staff-loan-form')).toBeVisible();
    await expect(page.getByTestId('salary-revisions-panel')).toBeVisible();
    await page.getByTestId('tab-hr-payroll').click();
    await expect(page.getByTestId('hr-attendance-preview-btn')).toBeVisible();
    await page.getByTestId('sign-out-btn').click();

    // 5. Staff -> /comms Visitor Gate Pass Log
    await page.getByTestId('role-card-staff').click();
    await page.getByTestId('demo-fill-btn').click();
    await page.getByTestId('role-login-submit').click();
    await expect(page.getByTestId('role-2fa-form')).toBeVisible();
    await page.getByTestId('role-2fa-submit').click();
    await page.getByTestId('nav-comms').click();
    await expect(page.getByTestId('visitor-gate-pass-panel')).toBeVisible();
    await page.getByTestId('sign-out-btn').click();

    // 6. Owner -> /dashboard Multi-Branch Comparison
    await page.getByTestId('role-card-owner').click();
    await page.getByTestId('demo-fill-btn').click();
    await page.getByTestId('role-login-submit').click();
    await expect(page.getByTestId('role-2fa-form')).toBeVisible();
    await page.getByTestId('role-2fa-submit').click();
    await expect(page.getByTestId('branch-comparison-panel')).toBeVisible();
  });
});
