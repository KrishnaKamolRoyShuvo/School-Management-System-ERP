#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
cd "$ROOT_DIR"

echo "==> [1/5] Checking .NET NuGet Dependency Security Advisories..."
dotnet list backend/Sms.slnx package --vulnerable

echo "==> [2/5] Running .NET 10 Suites (Unit, NetArchTest, FsCheck Property, Real PG16 Triggers/Spikes, Concurrency & NBomber Load)..."
dotnet test backend/Sms.slnx --verbosity normal

echo "==> [3/5] Running ESLint (TypeScript + React Hooks + JSX-A11y) & Typechecks..."
npm run lint
npm run typecheck

echo "==> [4/5] Building Shared Package & Production Web Bundle..."
npm run build

echo "==> [5/5] Running Vitest + fast-check Property Fuzzing + V8 Coverage..."
npm run test:coverage

echo "All autonomous verification gates passed."
