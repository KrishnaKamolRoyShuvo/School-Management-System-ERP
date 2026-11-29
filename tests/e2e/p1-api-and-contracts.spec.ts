import { expect, test } from '@playwright/test';

const API_BASE = process.env.E2E_API_URL ?? 'http://127.0.0.1:8080';

test.describe('P1 Autonomous API Contract, Security Headers & Schema Verification', () => {
  test('API_SEC_HealthAndReadinessEnforceSecurityHeadersAndBoundedSchemas', async ({ request }) => {
    const liveRes = await request.get(`${API_BASE}/api/v1/health/live`);
    expect(liveRes.status()).toBe(200);
    expect(liveRes.headers()['cache-control']).toBe('no-store');
    expect(liveRes.headers()['x-content-type-options']).toBe('nosniff');
    expect(liveRes.headers()['x-frame-options']).toBe('DENY');
    expect(liveRes.headers()['referrer-policy']).toBe('strict-origin-when-cross-origin');

    const readyRes = await request.get(`${API_BASE}/api/v1/health/ready`);
    expect(readyRes.status()).toBe(200);
    const body = await readyRes.json();
    expect(body.status).toBe('Ready');
    expect(body.database.isReachable).toBe(true);
    expect(body.database.verifiedSchemas).toHaveLength(12);
    expect(body.database.verifiedSchemas).toContain('finance');
    expect(body.database.verifiedSchemas).toContain('vault');
  });

  test('API_SEC_UnknownRouteDoesNotLeakStackTraceOrServerInternals', async ({ request }) => {
    const res = await request.get(`${API_BASE}/api/v1/non-existent-confidential-probe`);
    expect(res.status()).toBe(404);
    const text = await res.text();
    expect(text).not.toContain('System.Exception');
    expect(text).not.toContain('Npgsql');
    expect(text).not.toContain('StackTrace');
  });
});
