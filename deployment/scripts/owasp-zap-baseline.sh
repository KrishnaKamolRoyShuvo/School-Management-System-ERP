#!/usr/bin/env bash
set -euo pipefail

# OWASP ZAP Baseline DAST scan against running API (default: http://host.docker.internal:8080)
TARGET_URL="${1:-http://host.docker.internal:8080}"
REPORT_DIR="${REPORT_DIR:-/tmp/zap-reports}"
mkdir -p "${REPORT_DIR}"

docker run --rm \
  -v "${REPORT_DIR}:/zap/wrk:rw" \
  ghcr.io/zaproxy/zaproxy:stable \
  zap-baseline.py -t "${TARGET_URL}/api/v1/health/live" -r zap-baseline-report.html
