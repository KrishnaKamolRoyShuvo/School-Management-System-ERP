import crypto from 'node:crypto';
import { expect, test } from '@playwright/test';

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

test.describe('P16 Full-Stack Login-First Journey & Zero-500 Audit', () => {
  test('E2E_P16_BootstrapQrLoginSeedAndWalkAllAuthenticatedModules', async ({ page }) => {
    test.setTimeout(90_000);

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

    // 4. Walk every core authenticated module via left sidebar
    await page.getByTestId('nav-students').click();
    await expect(page.getByTestId('student-card')).toHaveCount(6);

    await page.getByTestId('nav-admissions').click();
    await expect(page.getByTestId('admission-cycle-card').first()).toBeVisible();

    await page.getByTestId('nav-accounting').click();
    await expect(page.getByText('Live Trial Balance')).toBeVisible();

    await page.getByTestId('nav-reports').click();
    await expect(page.getByText('Download Ledger CSV')).toBeVisible();
    await expect(page.getByText('Download Executive PDF')).toBeVisible();

    // Verify HttpOnly session cookie persists across hard reload
    await page.reload();
    await expect(page.getByTestId('app-sidebar')).toBeVisible();
    await expect(page.getByText('Download Ledger CSV')).toBeVisible();

    await page.getByTestId('nav-comms').click();
    await expect(page.getByTestId('chatbot-input')).toBeVisible();
    await page.getByTestId('chatbot-input').fill('Show my notices');
    await page.getByTestId('chatbot-send').click();
    await expect(page.getByTestId('chatbot-reply')).toBeVisible();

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
    await expect(page.getByText(/Active License Modules/i)).toBeVisible();

    await page.getByTestId('nav-superadmin').click();
    await expect(page.getByText(/Super Admin Control Plane/i)).toBeVisible();

    await page.getByTestId('nav-branches').click();
    await expect(page.getByText('Branch Code Directory')).toBeVisible();

    await page.getByTestId('nav-diagnostics').click();
    await expect(page.getByTestId('readiness-panel')).toBeVisible();
    await expect(page.getByTestId('sample-doc-number')).toHaveText(/^[A-Z]{4}-\d{6}$/);

    await page.getByTestId('nav-vault').click();
    await page.getByRole('button', { name: 'Run Integrity Check' }).click();
    await expect(page.getByText(/Chain Intact:/i)).toBeVisible();

    await page.getByTestId('nav-help').click();
    await expect(page.getByRole('searchbox')).toBeVisible();

    // 5. Sign out -> returns to /login and sidebar disappears
    await page.getByTestId('sign-out-btn').click();
    await expect(page.getByTestId('login-panel')).toBeVisible();
    await expect(page.getByTestId('app-sidebar')).toHaveCount(0);

    expect(serverErrors, `Unexpected HTTP 5xx responses: ${serverErrors.join(', ')}`).toEqual([]);
    expect(pageErrors, `Unexpected uncaught JS errors: ${pageErrors.join(', ')}`).toEqual([]);
  });
});
