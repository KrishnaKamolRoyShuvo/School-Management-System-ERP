import crypto from 'node:crypto';
import { expect, test } from '@playwright/test';
import { assertLayoutAndAccessibilityClean } from './helpers/assertLayoutClean';

function base32ToBuffer(base32: string): Buffer {
  const alphabet = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567';
  const cleaned = base32.replace(/=+$/g, '').toUpperCase();
  let bits = '';
  for (const ch of cleaned) {
    const idx = alphabet.indexOf(ch);
    if (idx >= 0) {
      bits += idx.toString(2).padStart(5, '0');
    }
  }
  const bytes: number[] = [];
  for (let i = 0; i + 8 <= bits.length; i += 8) {
    bytes.push(Number.parseInt(bits.slice(i, i + 8), 2));
  }
  return Buffer.from(bytes);
}

function computeTotp(secretBase32: string): string {
  const key = base32ToBuffer(secretBase32);
  const counter = Math.floor(Date.now() / 1000 / 30);
  const msg = Buffer.alloc(8);
  msg.writeBigUInt64BE(BigInt(counter), 0);
  const hmac = crypto.createHmac('sha1', key).update(msg).digest();
  const offset = hmac[hmac.length - 1] & 0x0f;
  const code =
    ((hmac[offset] & 0x7f) << 24) |
    ((hmac[offset + 1] & 0xff) << 16) |
    ((hmac[offset + 2] & 0xff) << 8) |
    (hmac[offset + 3] & 0xff);
  return String(code % 1_000_000).padStart(6, '0');
}

test.describe('P16 Full-Stack Login-First & Wave 1 UI-to-DB Audit', () => {
  test('E2E_P16_BootstrapQrLoginSeedAndWalkAllAuthenticatedModules', async ({ page }) => {
    test.setTimeout(240_000);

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
    await expect(page.getByTestId('bootstrap-form')).toBeVisible();

    // 1. Complete Bootstrap Wizard and verify scannable QR code + secret
    await page.locator('#boot-sa-pass').fill('SuperPass#2026!');
    await page.locator('#boot-sa-pass-confirm').fill('SuperPass#2026!');
    await page.locator('#boot-vault-pass').fill('VaultPass#2026!');
    await page.getByTestId('bootstrap-submit').click();
    await expect(page.getByTestId('bootstrap-success')).toBeVisible();
    await expect(page.getByTestId('bootstrap-totp-qr')).toBeVisible();
    const qrSrc = await page.getByTestId('bootstrap-totp-qr').getAttribute('src');
    expect(qrSrc).toMatch(/^data:image\/png;base64,/);

    const totpSecret = (await page.getByTestId('bootstrap-totp-secret').innerText()).trim();
    expect(totpSecret.length).toBeGreaterThan(10);

    // 2. Proceed to /login, sign in with credentials + TOTP -> land on /dashboard
    await page.getByTestId('proceed-to-signin').click();
    await expect(page.getByTestId('login-panel')).toBeVisible();
    await page.locator('#login-user').fill('superadmin');
    await page.locator('#login-pass').fill('SuperPass#2026!');
    await page.getByRole('button', { name: 'Continue' }).click();

    await expect(page.locator('#totp-input')).toBeVisible();
    await page.locator('#totp-input').fill(computeTotp(totpSecret));
    await page.getByRole('button', { name: 'Verify 2FA' }).click();

    await expect(page.getByTestId('app-sidebar')).toBeVisible();
    await expect(page.getByTestId('kpi-active-students')).toBeVisible();

    // 3. Seed realistic sample school data from Dashboard
    await page.getByTestId('dev-seed-btn').click();
    await expect(page.getByTestId('dev-seed-success')).toBeVisible();
    await expect(page.getByTestId('kpi-active-students')).toContainText('6 / 80');

    // 4. Wave 1 Academics UI-to-DB: Setup, Subject, Subject Group, Reload Persistence + WCAG
    await page.getByTestId('nav-academics').click();
    await expect(page.getByTestId('academics-panel')).toBeVisible();
    await page.getByTestId('academic-setup-submit').click();
    await expect(page.getByTestId('academics-success')).toBeVisible();

    await page.locator('#sub-code').fill('ICT101');
    await page.locator('#sub-en').fill('ICT');
    await page.locator('#sub-bn').fill('তথ্য প্রযুক্তি');
    await page.getByTestId('create-subject-submit').click();
    await expect(page.getByTestId('academics-success')).toContainText('ICT101');

    await page.locator('#grp-code').fill('BUS');
    await page.locator('#grp-en').fill('Business Studies');
    await page.locator('#grp-bn').fill('ব্যবসায় শিক্ষা');
    await page.getByTestId('create-group-submit').click();
    await expect(page.getByTestId('academics-success')).toContainText('BUS');

    await page.reload();
    await expect(page.getByTestId('academics-panel')).toContainText('Section C');
    await expect(page.getByTestId('academics-panel')).toContainText('ICT101');
    await expect(page.getByTestId('academics-panel')).toContainText('BUS');

    await assertLayoutAndAccessibilityClean(page, 'wave1-academics-desktop-light');
    await page.getByTestId('theme-toggle').click();
    await assertLayoutAndAccessibilityClean(page, 'wave1-academics-desktop-dark');
    await page.getByTestId('theme-toggle').click();

    // 5. Wave 1 People UI-to-DB: Student, Guardian + Flag Update, Employee + WCAG
    await page.getByTestId('nav-students').click();
    await expect(page.getByTestId('students-panel')).toBeVisible();
    await expect(page.getByTestId('student-card')).toHaveCount(6);

    await page.getByTestId('toggle-create-student').click();
    await page.locator('#stu-code').fill('DHKA-2027-0101');
    await page.locator('#stu-name-en').fill('Karim Uddin');
    await page.locator('#stu-name-bn').fill('করিম উদ্দিন');
    await page.getByTestId('create-student-submit').click();
    await expect(page.getByTestId('people-success')).toContainText('DHKA-2027-0101');

    await page.reload();
    const karimCard = page.getByTestId('student-card').filter({ hasText: 'DHKA-2027-0101' });
    await expect(karimCard).toBeVisible();
    await karimCard.getByTestId('manage-guardians-btn').click();
    await expect(page.getByTestId('guardian-panel')).toBeVisible();

    await page.locator('#g-name-en').fill('Salam Uddin');
    await page.locator('#g-name-bn').fill('সালাম উদ্দিন');
    await page.getByTestId('link-guardian-submit').click();
    await expect(page.getByTestId('guardian-card')).toHaveCount(1);

    const pickupCheckbox = page.getByTestId('guardian-card').first().getByLabel('Pick Up Child');
    await pickupCheckbox.uncheck();
    await page.getByTestId('guardian-card').first().locator('input[placeholder="Reason for permission update"]').fill('Updated pickup authorization');
    await page.getByTestId('save-guardian-flags-btn').first().click();
    await expect(page.getByTestId('people-success')).toContainText('Salam Uddin');

    await page.reload();
    await page.getByTestId('student-card').filter({ hasText: 'DHKA-2027-0101' }).getByTestId('manage-guardians-btn').click();
    await expect(page.getByTestId('guardian-card').first().getByLabel('Pick Up Child')).not.toBeChecked();

    await assertLayoutAndAccessibilityClean(page, 'wave1-people-desktop-light');
    await page.getByTestId('theme-toggle').click();
    await assertLayoutAndAccessibilityClean(page, 'wave1-people-desktop-dark');
    await page.getByTestId('theme-toggle').click();

    await page.getByTestId('tab-employees').click();
    await page.getByTestId('toggle-create-employee').click();
    await page.locator('#emp-code').fill('EMP-W1-01');
    await page.locator('#emp-name-en').fill('Rafiq Teacher');
    await page.locator('#emp-name-bn').fill('রফিক শিক্ষক');
    await page.getByTestId('create-employee-submit').click();
    await expect(page.getByTestId('employee-card')).toHaveCount(1);

    await page.getByTestId('toggle-create-employee').click();
    await page.locator('#emp-code').fill('EMP-W2-02');
    await page.locator('#emp-name-en').fill('Kamal Teacher');
    await page.locator('#emp-name-bn').fill('কামাল শিক্ষক');
    await page.getByTestId('create-employee-submit').click();
    await expect(page.getByTestId('employee-card')).toHaveCount(2);

    await page.reload();
    await page.getByTestId('tab-employees').click();
    await expect(page.getByTestId('employee-card').filter({ hasText: 'EMP-W1-01' })).toBeVisible();

    // 6. Wave 1 Enrollment UI-to-DB: Enroll Karim Uddin into Section C
    await page.getByTestId('nav-academics').click();
    const stuOptionVal = await page.locator('#enr-student option').filter({ hasText: 'DHKA-2027-0101' }).getAttribute('value');
    const secOptionVal = await page.locator('#enr-section option').filter({ hasText: 'Section C' }).getAttribute('value');
    expect(stuOptionVal).toBeTruthy();
    expect(secOptionVal).toBeTruthy();
    await page.locator('#enr-student').selectOption(stuOptionVal!);
    await page.locator('#enr-section').selectOption(secOptionVal!);
    await page.locator('#enr-roll').fill('1');
    await page.getByTestId('create-enrollment-submit').click();
    await expect(page.getByTestId('academics-success')).toContainText('Section C');
    await expect(page.getByTestId('section-card').filter({ hasText: 'Section C' })).toContainText('1 / 35');

    // 7. Wave 1 Admissions UI-to-DB: Cycle -> Apply -> Merit -> Hold -> Confirm -> Student Created
    await page.getByTestId('nav-admissions').click();
    await expect(page.getByTestId('admissions-panel')).toBeVisible();
    await page.getByTestId('toggle-create-cycle').click();
    const cycSecVal = await page.locator('#cyc-section option').filter({ hasText: 'Section C' }).getAttribute('value');
    await page.locator('#cyc-section').selectOption(cycSecVal!);
    await page.locator('#cyc-code').fill('ADM-2027-CLS08');
    await page.locator('#cyc-en').fill('Class 8 Admission 2027');
    await page.locator('#cyc-bn').fill('অষ্টম শ্রেণি ভর্তি ২০২৭');
    await page.getByTestId('create-cycle-submit').click();

    const newCycleCard = page.getByTestId('admission-cycle-card').filter({ hasText: 'ADM-2027-CLS08' });
    await expect(newCycleCard).toBeVisible();
    await newCycleCard.getByTestId('open-apply-btn').click();

    await page.locator('#app-name-en').fill('Nusrat Jahan');
    await page.locator('#app-name-bn').fill('নুসরাত জাহান');
    await page.locator('#app-g-en').fill('Farida Begum');
    await page.locator('#app-g-bn').fill('ফরিদা বেগম');
    await page.getByTestId('admission-apply-submit').click();
    await expect(page.getByTestId('application-tracking-code')).toBeVisible();

    await newCycleCard.getByTestId('manage-applications-btn').click();
    await expect(page.getByTestId('cycle-applications-panel')).toBeVisible();
    await page.getByTestId('score-input').first().fill('88');
    await page.getByTestId('publish-merit-btn').click();
    await expect(page.getByTestId('application-row').first()).toContainText('MeritListed');

    await page.getByTestId('reserve-hold-btn').first().click();
    await expect(page.getByTestId('application-row').first()).toContainText('SeatHeld');

    await page.getByTestId('confirm-admission-btn').first().click();
    await expect(page.getByTestId('admission-confirmed-banner')).toBeVisible();
    await expect(page.getByTestId('admission-confirmed-banner')).toContainText('Student Code:');

    await assertLayoutAndAccessibilityClean(page, 'wave1-admissions-desktop-light');
    await page.getByTestId('theme-toggle').click();
    await assertLayoutAndAccessibilityClean(page, 'wave1-admissions-desktop-dark');
    await page.getByTestId('theme-toggle').click();

    await page.getByTestId('nav-students').click();
    await expect(page.getByTestId('student-card').filter({ hasText: 'Nusrat Jahan' })).toBeVisible();

    // 7b. Wave 2 Attendance UI-to-DB: Roll Call, Correction (Maker-Checker), Staff Attendance + WCAG
    await page.getByTestId('nav-attendance').click();
    await expect(page.getByTestId('attendance-panel')).toBeVisible();
    const attSecVal = await page.locator('#att-section option').filter({ hasText: 'Section C' }).getAttribute('value');
    await page.locator('#att-section').selectOption(attSecVal!);
    await expect(page.getByTestId('att-student-row').first()).toBeVisible();
    await page.getByTestId('mark-attendance-submit').click();
    await expect(page.getByTestId('attendance-success')).toBeVisible();

    await page.reload();
    await expect(page.getByTestId('att-session-row').filter({ hasText: 'Section C' })).toBeVisible();

    await page.getByTestId('tab-att-corrections').click();
    const corrRecVal = await page.locator('#corr-record option').filter({ hasText: 'DHKA-2027-0101' }).first().getAttribute('value');
    expect(corrRecVal).toBeTruthy();
    await page.locator('#corr-record').selectOption(corrRecVal!);
    await page.locator('#corr-reason').fill('Traffic delay');
    await page.getByTestId('request-correction-submit').click();
    await expect(page.getByTestId('correction-row').first()).toBeVisible();
    await expect(page.getByTestId('approve-correction-btn').first()).toBeDisabled();

    await page.getByTestId('tab-att-staff').click();
    await page.getByTestId('mark-staff-att-submit').click();
    await expect(page.getByTestId('attendance-success')).toBeVisible();
    await page.reload();
    await page.getByTestId('tab-att-staff').click();
    await expect(page.getByTestId('staff-att-row').first()).toBeVisible();

    await assertLayoutAndAccessibilityClean(page, 'wave2-attendance-desktop-light');
    await page.getByTestId('theme-toggle').click();
    await assertLayoutAndAccessibilityClean(page, 'wave2-attendance-desktop-dark');
    await page.getByTestId('theme-toggle').click();

    // 7c. Wave 2 Exams UI-to-DB: Grading Scale -> Term -> Subject Config -> Routine -> Marks -> Verify (Maker-Checker) + WCAG
    await page.getByTestId('nav-exams').click();
    await expect(page.getByTestId('exams-panel')).toBeVisible();
    await page.getByTestId('tab-exam-scales').click();
    await page.getByTestId('create-scale-submit').click();
    await expect(page.getByTestId('grading-scale-card').first()).toBeVisible();

    await page.getByTestId('tab-exam-terms').click();
    await page.getByTestId('create-term-submit').click();
    await expect(page.getByTestId('exam-term-card').filter({ hasText: 'HALF-2027' })).toBeVisible();

    await page.getByTestId('tab-exam-marks').click();
    const ictOptVal = await page.locator('#cfg-sub option').filter({ hasText: 'ICT101' }).getAttribute('value');
    await page.locator('#cfg-sub').selectOption(ictOptVal!);
    await page.getByTestId('configure-subject-submit').click();
    await expect(page.getByTestId('exams-success')).toBeVisible();

    await page.getByTestId('suggest-routine-submit').click();
    await expect(page.getByTestId('routine-row').first()).toBeVisible();

    await page.locator('#mark-sub').selectOption(ictOptVal!);
    await page.getByTestId('enter-marks-submit').click();
    await expect(page.getByTestId('exams-success')).toContainText('marks');

    await page.getByTestId('tab-exam-terms').click();
    const halfTermCard = page.getByTestId('exam-term-card').filter({ hasText: 'HALF-2027' });
    await halfTermCard.getByTestId('verify-term-btn').click();
    await expect(halfTermCard).toContainText('Verified');
    await page.reload();
    const halfTermCardReloaded = page.getByTestId('exam-term-card').filter({ hasText: 'HALF-2027' });
    await expect(halfTermCardReloaded).toContainText('Verified');
    await expect(halfTermCardReloaded.getByTestId('approve-term-btn')).toBeDisabled();

    await assertLayoutAndAccessibilityClean(page, 'wave2-exams-desktop-light');
    await page.getByTestId('theme-toggle').click();
    await assertLayoutAndAccessibilityClean(page, 'wave2-exams-desktop-dark');
    await page.getByTestId('theme-toggle').click();

    // 7d. Wave 2 Timetable UI-to-DB: Period + Room + Holiday -> Auto-Generate -> Substitute + WCAG
    await page.getByTestId('nav-timetable').click();
    await expect(page.getByTestId('timetable-panel')).toBeVisible();
    await page.getByTestId('tab-tt-setup').click();
    const dayShiftVal = await page.locator('#sp-shift option').filter({ hasText: 'DAY' }).getAttribute('value');
    await page.locator('#sp-shift').selectOption(dayShiftVal!);
    await page.getByTestId('create-period-submit').click();
    await expect(page.getByTestId('period-card').first()).toBeVisible();
    await page.getByTestId('create-room-submit').click();
    await expect(page.getByTestId('room-card').first()).toBeVisible();
    await page.getByTestId('create-holiday-submit').click();
    await expect(page.getByTestId('holiday-card').first()).toBeVisible();

    await page.getByTestId('tab-tt-grid').click();
    const ttSessVal = await page.locator('#tt-session option').filter({ hasText: '2027' }).getAttribute('value');
    const ttSecVal = await page.locator('#tt-section option').filter({ hasText: 'Section C' }).getAttribute('value');
    const ttTeacherVal = await page.locator('#tt-teacher option').filter({ hasText: 'EMP-W1-01' }).getAttribute('value');
    expect(ttTeacherVal).toBeTruthy();
    await page.locator('#tt-session').selectOption(ttSessVal!);
    await page.locator('#tt-shift').selectOption(dayShiftVal!);
    await page.locator('#tt-section').selectOption(ttSecVal!);
    await page.locator('#tt-teacher').selectOption(ttTeacherVal!);
    await page.getByTestId('auto-generate-tt-submit').click();
    await expect(page.getByTestId('tt-slot-row').first()).toBeVisible();

    await page.reload();
    await expect(page.getByTestId('tt-slot-row').first()).toBeVisible();

    await page.getByTestId('tab-tt-subs').click();
    const subEmpVal = await page.locator('#sub-emp option').filter({ hasText: 'EMP-W2-02' }).getAttribute('value');
    expect(subEmpVal).toBeTruthy();
    await page.locator('#sub-emp').selectOption(subEmpVal!);
    await page.getByTestId('assign-sub-submit').click();
    await expect(page.getByTestId('sub-row').first()).toBeVisible();
    await page.reload();
    await page.getByTestId('tab-tt-subs').click();
    await expect(page.getByTestId('sub-row').first()).toBeVisible();

    await assertLayoutAndAccessibilityClean(page, 'wave2-timetable-desktop-light');
    await page.getByTestId('theme-toggle').click();
    await assertLayoutAndAccessibilityClean(page, 'wave2-timetable-desktop-dark');
    await page.getByTestId('theme-toggle').click();

    // 8. Wave 3 Accounting UI-to-DB: COA + Balanced Journal + Expense Voucher (Maker-Checker) + FY + WCAG
    await page.getByTestId('nav-accounting').click();
    await expect(page.getByText('Live Trial Balance')).toBeVisible();
    await page.locator('#coa-code').fill('2200');
    await page.locator('#coa-en').fill('Student Advance Liability');
    await page.locator('#coa-bn').fill('অগ্রিম ফি দায়');
    await page.getByTestId('create-account-submit').click();
    await expect(page.getByTestId('account-row').filter({ hasText: '2200' })).toBeVisible();

    await page.getByTestId('tab-acc-journals').click();
    await page.getByTestId('post-journal-submit').click();
    await expect(page.getByTestId('journal-row').first()).toBeVisible();

    await page.getByTestId('tab-acc-expenses').click();
    await page.getByTestId('create-expense-submit').click();
    await expect(page.getByTestId('expense-row').first()).toBeVisible();
    await expect(page.getByTestId('approve-expense-btn').first()).toBeDisabled();
    await page.getByTestId('create-fy-submit').click();
    await expect(page.getByTestId('fy-row').filter({ hasText: 'FY-2027' })).toBeVisible();

    await page.reload();
    await expect(page.getByTestId('account-row').filter({ hasText: '2200' })).toBeVisible();
    await assertLayoutAndAccessibilityClean(page, 'wave3-accounting-desktop-light');
    await page.getByTestId('theme-toggle').click();
    await assertLayoutAndAccessibilityClean(page, 'wave3-accounting-desktop-dark');
    await page.getByTestId('theme-toggle').click();

    // 9. Wave 3 Fees UI-to-DB: Generate Schedule -> Checkout -> Receipt -> Fee Form + WCAG
    await page.getByTestId('nav-fees').click();
    await expect(page.getByTestId('fees-panel')).toBeVisible();
    const karimEnrVal = await page.locator('#gen-enr option').filter({ hasText: 'DHKA-2027-0101' }).getAttribute('value');
    expect(karimEnrVal).toBeTruthy();
    await page.locator('#gen-enr').selectOption(karimEnrVal!);
    await page.getByTestId('generate-schedule-submit').click();
    await expect(page.getByTestId('fees-success')).toBeVisible();

    await page.locator('#chk-enr').selectOption(karimEnrVal!);
    await expect(page.getByTestId('schedule-checkbox').first()).toBeVisible();
    await page.getByTestId('schedule-checkbox').first().check();
    await page.getByTestId('fee-checkout-submit').click();
    await expect(page.getByTestId('fee-receipt-banner')).toBeVisible();
    await expect(page.getByTestId('fee-payment-row').first()).toBeVisible();

    await page.getByTestId('tab-fees-forms').click();
    await page.getByTestId('create-fee-form-submit').click();
    await expect(page.getByTestId('fee-form-card').filter({ hasText: 'BOARD-2027' })).toBeVisible();

    await page.reload();
    await expect(page.getByTestId('fee-payment-row').first()).toBeVisible();
    await assertLayoutAndAccessibilityClean(page, 'wave3-fees-desktop-light');
    await page.getByTestId('theme-toggle').click();
    await assertLayoutAndAccessibilityClean(page, 'wave3-fees-desktop-dark');
    await page.getByTestId('theme-toggle').click();

    // 10. Wave 3 HR & Payroll UI-to-DB: Contract + PIN -> Leave -> Incentive -> Payroll -> Cash Pay + WCAG
    await page.getByTestId('nav-hr').click();
    await expect(page.getByTestId('hr-panel')).toBeVisible();
    const hrEmpVal = await page.locator('#con-emp option').filter({ hasText: 'EMP-W1-01' }).getAttribute('value');
    expect(hrEmpVal).toBeTruthy();
    await page.locator('#con-emp').selectOption(hrEmpVal!);
    await page.getByTestId('create-contract-submit').click();
    await expect(page.getByTestId('contract-card').filter({ hasText: 'EMP-W1-01' })).toBeVisible();

    await page.locator('#pin-emp').selectOption(hrEmpVal!);
    await page.getByTestId('set-pin-submit').click();
    await expect(page.getByTestId('hr-success')).toContainText('PIN');

    await page.getByTestId('tab-hr-leave').click();
    await page.getByTestId('create-leave-type-submit').click();
    await expect(page.getByTestId('hr-success')).toContainText('CL');
    await page.locator('#bal-emp').selectOption(hrEmpVal!);
    await page.getByTestId('allocate-leave-submit').click();
    await page.locator('#lr-emp').selectOption(hrEmpVal!);
    await page.getByTestId('create-leave-req-submit').click();
    await expect(page.getByTestId('leave-req-row').first()).toBeVisible();
    await page.getByTestId('approve-leave-btn').first().click();
    await expect(page.getByTestId('leave-req-row').first()).toContainText('Approved');

    await page.getByTestId('tab-hr-payroll').click();
    await page.locator('#inc-emp').selectOption(hrEmpVal!);
    await page.getByTestId('create-incentive-submit').click();
    await page.locator('#pr-emp').selectOption(hrEmpVal!);
    await page.getByTestId('create-payroll-run-submit').click();
    await expect(page.getByTestId('payroll-run-card').first()).toBeVisible();

    await page.getByTestId('approve-run-btn').first().click();
    await expect(page.getByTestId('payroll-run-card').first()).toContainText('Approved');
    await page.getByTestId('pay-cash-btn').first().click();
    await expect(page.getByTestId('salary-payment-row').first()).toBeVisible();

    await page.reload();
    await page.getByTestId('tab-hr-payroll').click();
    await expect(page.getByTestId('salary-payment-row').first()).toBeVisible();
    await assertLayoutAndAccessibilityClean(page, 'wave3-hr-desktop-light');
    await page.getByTestId('theme-toggle').click();
    await assertLayoutAndAccessibilityClean(page, 'wave3-hr-desktop-dark');
    await page.getByTestId('theme-toggle').click();

    // 11. Wave 4 & Remaining Modules: Lifecycle, Reports, Transport, Comms, Sync, Ops, Admin, SuperAdmin, Branches, Vault, Help, Diagnostics
    await page.getByTestId('nav-lifecycle').click();
    await expect(page.getByTestId('lifecycle-panel')).toBeVisible();
    await page.getByRole('button', { name: 'Run Dry-Run Check' }).click();
    await expect(page.getByText(/valid ·/i)).toBeVisible();
    await page.getByRole('button', { name: 'Commit Valid Rows' }).click();
    await expect(page.getByText(/valid ·/i)).toBeVisible();

    await page.getByTestId('nav-reports').click();
    await expect(page.getByText('Download Ledger CSV')).toBeVisible();
    await expect(page.getByText('Download Executive PDF')).toBeVisible();
    await expect(page.getByRole('progressbar', { name: 'Seat Occupancy' })).toBeVisible();
    const csvResp = await page.request.get('/api/v1/reports/ledger.csv');
    expect(csvResp.status()).toBe(200);
    expect((await csvResp.body()).byteLength).toBeGreaterThan(0);
    const pdfResp = await page.request.get('/api/v1/reports/executive.pdf');
    expect(pdfResp.status()).toBe(200);
    expect((await pdfResp.body()).byteLength).toBeGreaterThan(0);

    await page.reload();
    await expect(page.getByTestId('app-sidebar')).toBeVisible();
    await expect(page.getByText('Download Ledger CSV')).toBeVisible();

    // Wave 4 Transport UI-to-DB: Vehicle -> Driver -> Route -> Rider -> Idempotent Invoicing -> Expense + Reload + WCAG
    await page.getByTestId('nav-transport').click();
    await expect(page.getByTestId('transport-panel')).toBeVisible();
    await page.getByTestId('create-vehicle-submit').click();
    await expect(page.getByTestId('vehicle-card').filter({ hasText: 'DHK-METRO-BA-11-2027' })).toBeVisible();
    await page.getByTestId('create-driver-submit').click();
    await expect(page.getByTestId('driver-card').filter({ hasText: 'DL-DHK-2027-01' })).toBeVisible();
    await page.getByTestId('create-route-submit').click();
    await expect(page.getByTestId('route-card').filter({ hasText: 'RT-UTTARA-01' })).toBeVisible();

    await page.getByTestId('tab-tr-riders').click();
    await page.getByTestId('assign-rider-submit').click();
    await expect(page.getByTestId('rider-row').first()).toBeVisible();
    await page.getByTestId('generate-tr-inv-submit').click();
    await expect(page.getByTestId('tr-invoice-result')).toContainText('Generated: 1');
    await page.getByTestId('generate-tr-inv-submit').click();
    await expect(page.getByTestId('tr-invoice-result')).toContainText('Skipped: 1');

    await page.getByTestId('tab-tr-expenses').click();
    await page.getByTestId('record-veh-exp-submit').click();
    await expect(page.getByTestId('veh-expense-row').first()).toBeVisible();

    await page.reload();
    await expect(page.getByTestId('vehicle-card').filter({ hasText: 'DHK-METRO-BA-11-2027' })).toBeVisible();
    await page.getByTestId('tab-tr-riders').click();
    await expect(page.getByTestId('rider-row').first()).toBeVisible();
    await page.getByTestId('tab-tr-expenses').click();
    await expect(page.getByTestId('veh-expense-row').first()).toBeVisible();
    await assertLayoutAndAccessibilityClean(page, 'wave4-transport-desktop-light');
    await page.getByTestId('theme-toggle').click();
    await assertLayoutAndAccessibilityClean(page, 'wave4-transport-desktop-dark');
    await page.getByTestId('theme-toggle').click();

    // Comms: Publish Bilingual Notice -> Reload -> Chatbot + WCAG
    await page.getByTestId('nav-comms').click();
    await expect(page.getByTestId('comms-panel')).toBeVisible();
    await page.getByTestId('publish-notice-submit').click();
    await expect(page.getByTestId('notice-card').filter({ hasText: 'Annual Sports Day 2027' })).toBeVisible();
    await page.reload();
    await expect(page.getByTestId('notice-card').filter({ hasText: 'Annual Sports Day 2027' })).toBeVisible();
    await page.getByTestId('chatbot-input').fill('What are school fee rules?');
    await page.getByTestId('chatbot-send').click();
    await expect(page.getByTestId('chatbot-reply')).toBeVisible();
    await assertLayoutAndAccessibilityClean(page, 'wave4-comms-desktop-light');
    await page.getByTestId('theme-toggle').click();
    await assertLayoutAndAccessibilityClean(page, 'wave4-comms-desktop-dark');
    await page.getByTestId('theme-toggle').click();

    // Sync & Failover: Register Node -> Patroni Failover Drill + WCAG
    await page.getByTestId('nav-sync').click();
    await expect(page.getByTestId('sync-panel')).toBeVisible();
    await page.getByTestId('register-node-submit').click();
    await expect(page.getByTestId('sync-node-result')).toContainText('DHKA-Local-Node-01');
    await page.getByTestId('run-failover-drill-btn').click();
    await expect(page.getByTestId('failover-drill-result')).toContainText('Passed');
    await assertLayoutAndAccessibilityClean(page, 'wave4-sync-desktop-light');
    await page.getByTestId('theme-toggle').click();
    await assertLayoutAndAccessibilityClean(page, 'wave4-sync-desktop-dark');
    await page.getByTestId('theme-toggle').click();

    await page.getByTestId('nav-ops').click();
    await expect(page.getByTestId('ops-panel')).toBeVisible();
    await page.getByTestId('ops-create-backup').click();
    await expect(page.getByTestId('ops-backup-count')).toHaveText('1');
    await page.getByTestId('ops-restore-drill').click();
    await expect(page.getByTestId('ops-restore-result')).toContainText('Passed');
    await page.getByTestId('ops-chat-purge').click();
    await expect(page.getByTestId('ops-retention-result')).toContainText('120-Day Chat Retention Purge');
    await page.getByTestId('ops-upgrade-drill').click();
    await expect(page.getByTestId('ops-upgrade-result')).toContainText('Passed');

    await page.getByTestId('nav-admin').click();
    await expect(page.getByTestId('admin-panel')).toBeVisible();
    await expect(page.getByText(/Active License Modules/i)).toBeVisible();
    await expect(page.getByTestId('admin-users-section')).toBeVisible();
    await page.locator('#admin-user-username').fill('e2e_teacher');
    await page.locator('#admin-user-email').fill('e2e_teacher@school.edu.bd');
    await page.locator('#admin-user-name-en').fill('E2E Teacher');
    await page.locator('#admin-user-name-bn').fill('ই২ই শিক্ষক');
    await page.locator('#admin-user-role').selectOption('TEACHER');
    await page.locator('#admin-user-pass').fill('TeacherPass#2026!');
    await page.getByTestId('create-user-submit').click();
    await expect(page.getByTestId('created-user-2fa-card')).toBeVisible();
    await expect(page.getByTestId('admin-users-table')).toContainText('e2e_teacher');

    await page.getByTestId('nav-superadmin').click();
    await expect(page.getByTestId('superadmin-panel')).toBeVisible();
    const firstFeatureBtn = page.getByTestId('superadmin-panel').getByRole('button').first();
    const initialFeatureText = await firstFeatureBtn.innerText();
    await firstFeatureBtn.click();
    await expect(firstFeatureBtn).not.toHaveText(initialFeatureText);
    await firstFeatureBtn.click();
    await expect(firstFeatureBtn).toHaveText(initialFeatureText);

    await page.getByTestId('nav-branches').click();
    await expect(page.getByTestId('branches-panel')).toBeVisible();
    await page.getByPlaceholder('Code (e.g. DHKD)').fill('DHKD');
    await page.getByPlaceholder('Branch Name (EN)').fill('Dhanmondi Branch');
    await page.getByPlaceholder('Branch Name (BN)').fill('ধানমন্ডি শাখা');
    await page.getByRole('button', { name: 'Add Branch' }).click();
    await expect(page.getByTestId('branches-panel')).toContainText('DHKD');
    await page.reload();
    await expect(page.getByTestId('branches-panel')).toContainText('DHKD');

    await page.getByTestId('nav-diagnostics').click();
    await expect(page.getByTestId('readiness-panel')).toBeVisible();
    await expect(page.getByTestId('sample-doc-number')).toHaveText(/^[A-Z]{4}-\d{6}$/);
    await expect(page.getByTestId('sample-fee-amount')).toBeVisible();

    await page.getByTestId('nav-vault').click();
    await expect(page.getByTestId('vault-panel')).toBeVisible();
    await page.getByRole('button', { name: 'Run Integrity Check' }).click();
    await expect(page.getByText(/Chain Intact: true/i)).toBeVisible();

    await page.getByTestId('nav-help').click();
    await expect(page.getByRole('searchbox')).toBeVisible();
    await page.getByRole('searchbox').fill('2FA');
    await expect(page.getByTestId('help-article-card').first()).toBeVisible();

    // 12. Sign out -> Test 2FA Password Recovery -> Sign back in with recovered password
    await page.getByTestId('sign-out-btn').click();
    await expect(page.getByTestId('login-panel')).toBeVisible();
    await expect(page.getByTestId('app-sidebar')).toHaveCount(0);

    await page.getByTestId('forgot-password-toggle').click();
    await expect(page.getByTestId('recover-password-form')).toBeVisible();
    await page.locator('#recover-user').fill('superadmin');
    await page.locator('#recover-totp').fill(computeTotp(totpSecret));
    await page.locator('#recover-new-pass').fill('RecoveredPass#2026!');
    await page.locator('#recover-confirm-pass').fill('RecoveredPass#2026!');
    await page.getByTestId('recover-password-submit').click();
    await expect(page.getByTestId('recover-password-success')).toBeVisible();

    await page.locator('#login-user').fill('superadmin');
    await page.locator('#login-pass').fill('RecoveredPass#2026!');
    await page.getByRole('button', { name: 'Continue' }).click();
    await expect(page.locator('#totp-input')).toBeVisible();
    await page.locator('#totp-input').fill(computeTotp(totpSecret));
    await page.getByRole('button', { name: 'Verify 2FA' }).click();
    await expect(page.getByTestId('app-sidebar')).toBeVisible();

    await page.getByTestId('sign-out-btn').click();
    await expect(page.getByTestId('login-panel')).toBeVisible();
    await expect(page.getByTestId('app-sidebar')).toHaveCount(0);

    expect(serverErrors, `Unexpected HTTP 5xx responses: ${serverErrors.join(', ')}`).toEqual([]);
    expect(pageErrors, `Unexpected uncaught JS errors: ${pageErrors.join(', ')}`).toEqual([]);
  });
});
