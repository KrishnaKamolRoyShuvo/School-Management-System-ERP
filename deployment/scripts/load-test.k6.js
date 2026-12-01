// =============================================================================
// Grafana k6 Overload & Result-Day Stampede Benchmark (Layer L4)
// Run: k6 run deployment/scripts/load-test.k6.js
// =============================================================================
/* global __ENV */
import http from 'k6/http';
import { check, sleep } from 'k6';

export const options = {
  scenarios: {
    readiness_stampede: {
      executor: 'ramping-vus',
      startVUs: 0,
      stages: [
        { duration: '15s', target: 50 },
        { duration: '30s', target: 200 },
        { duration: '10s', target: 0 },
      ],
    },
    ten_k_executive_reports: {
      executor: 'constant-vus',
      vus: 15,
      duration: '20s',
      exec: 'reportsAndHelpScenario',
    },
  },
  thresholds: {
    http_req_failed: ['rate<0.01'],
    http_req_duration: ['p(95)<500'],
  },
};

const BASE_URL = __ENV.API_BASE_URL || 'http://127.0.0.1:8080';
const BEARER_TOKEN = __ENV.SMS_BEARER_TOKEN || '';

export default function () {
  const res = http.get(`${BASE_URL}/api/v1/health/ready`);
  check(res, {
    'status is 200': (r) => r.status === 200,
    'db reachable': (r) => r.json('database.isReachable') === true,
  });
  sleep(0.1);
}

export function reportsAndHelpScenario() {
  const helpRes = http.get(`${BASE_URL}/api/v1/help/search?q=fee`);
  check(helpRes, { 'help search 200': (r) => r.status === 200 });

  if (BEARER_TOKEN) {
    const dashRes = http.get(`${BASE_URL}/api/v1/reports/dashboard`, {
      headers: { Authorization: `Bearer ${BEARER_TOKEN}` },
    });
    check(dashRes, { 'executive dashboard 200': (r) => r.status === 200 });
  }
  sleep(0.1);
}
