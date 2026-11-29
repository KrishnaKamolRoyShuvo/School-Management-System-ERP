// =============================================================================
// Grafana k6 Overload & Result-Day Stampede Benchmark (Layer L4)
// Run: k6 run deployment/scripts/load-test.k6.js
// =============================================================================
/* global __ENV */
import http from 'k6/http';
import { check, sleep } from 'k6';

export const options = {
  stages: [
    { duration: '15s', target: 50 },
    { duration: '30s', target: 200 },
    { duration: '10s', target: 0 },
  ],
  thresholds: {
    http_req_failed: ['rate<0.01'],
    http_req_duration: ['p(95)<300'],
  },
};

const BASE_URL = __ENV.API_BASE_URL || 'http://127.0.0.1:8080';

export default function () {
  const res = http.get(`${BASE_URL}/api/v1/health/ready`);
  check(res, {
    'status is 200': (r) => r.status === 200,
    'db reachable': (r) => r.json('database.isReachable') === true,
  });
  sleep(0.1);
}
