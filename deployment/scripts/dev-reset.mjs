/* global console, process, setTimeout */
import { execSync, spawn } from 'node:child_process';
import net from 'node:net';

function isPortOpen(port, host = '127.0.0.1') {
  return new Promise((resolve) => {
    const socket = net.createConnection({ port, host });
    socket.setTimeout(1000);
    socket.once('connect', () => {
      socket.destroy();
      resolve(true);
    });
    socket.once('error', () => {
      socket.destroy();
      resolve(false);
    });
    socket.once('timeout', () => {
      socket.destroy();
      resolve(false);
    });
  });
}

async function main() {
  console.log('[RESET] Stopping any existing dev servers on ports 5173 and 8080...');
  try {
    execSync('lsof -nP -iTCP:5173 -iTCP:8080 -sTCP:LISTEN -t | xargs kill -9 2>/dev/null || true', { stdio: 'inherit' });
  } catch {
    // ignore if nothing listening
  }

  if (!(await isPortOpen(5432))) {
    console.log('[RESET] Starting PostgreSQL via docker compose up -d postgres...');
    execSync('docker compose up -d postgres', { stdio: 'inherit' });
    for (let i = 0; i < 25; i++) {
      if (await isPortOpen(5432)) break;
      await new Promise((r) => setTimeout(r, 1000));
    }
  }

  console.log('[RESET] Dropping all ERP schemas in sms_erp_dev...');
  execSync(
    'docker exec sms_central_postgres psql -U sms_user -d sms_erp_dev -c "DROP SCHEMA IF EXISTS core, security, people, academics, admission, attendance, exams, finance, hr, comms, sync, vault, transport CASCADE;"',
    { stdio: 'inherit' },
  );

  console.log('[RESET] Starting fresh dev stack...');
  const child = spawn('node', ['deployment/scripts/dev-start.mjs'], { stdio: 'inherit' });
  child.on('exit', (code) => process.exit(code ?? 0));
}

void main();
