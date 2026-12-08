/* global console, fetch, process, setTimeout */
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

async function waitForHttp(url, timeoutMs = 45_000, requireSchemas = false) {
  const deadline = Date.now() + timeoutMs;
  while (Date.now() < deadline) {
    try {
      const res = await fetch(url);
      if (res.ok || res.status === 503) {
        if (!requireSchemas) return true;
        const body = await res.json();
        if (Array.isArray(body?.database?.verifiedSchemas) && body.database.verifiedSchemas.length >= 12) {
          return true;
        }
      }
    } catch {
      // retry
    }
    await new Promise((r) => setTimeout(r, 800));
  }
  return false;
}

function prefixStream(stream, prefix, target) {
  let buf = '';
  stream.on('data', (chunk) => {
    buf += chunk.toString();
    const lines = buf.split(/\r?\n/);
    buf = lines.pop() ?? '';
    for (const line of lines) {
      if (line.trim().length > 0) {
        target.write(`${prefix} ${line}\n`);
      }
    }
  });
}

async function main() {
  console.log('[DEV] Checking PostgreSQL on 127.0.0.1:5432...');
  let pgUp = await isPortOpen(5432);
  if (!pgUp) {
    console.log('[DEV] PostgreSQL not listening; starting via docker compose up -d postgres...');
    try {
      execSync('docker compose up -d postgres', { stdio: 'inherit' });
    } catch {
      console.error('[DEV] Failed to start Docker PostgreSQL. Ensure Docker Desktop is running.');
      process.exit(1);
    }

    for (let i = 0; i < 25; i++) {
      if (await isPortOpen(5432)) {
        pgUp = true;
        break;
      }
      await new Promise((r) => setTimeout(r, 1000));
    }
    if (!pgUp) {
      console.error('[DEV] PostgreSQL did not become ready on port 5432.');
      process.exit(1);
    }
  }

  const [apiBusy, webBusy] = await Promise.all([isPortOpen(8080), isPortOpen(5173)]);
  if (apiBusy || webBusy) {
    console.error('[DEV] Ports 8080 and/or 5173 are already in use. Stop existing servers or run `npm run dev:reset` for a clean start.');
    process.exit(1);
  }

  console.log('[DEV] Starting .NET 10 API on http://127.0.0.1:8080...');
  const apiProc = spawn(
    'dotnet',
    ['run', '--project', 'backend/src/Sms.Api/Sms.Api.csproj', '--urls', 'http://127.0.0.1:8080'],
    {
      env: {
        ...process.env,
        ASPNETCORE_ENVIRONMENT: 'Development',
        DEMO_MODE: process.env.DEMO_MODE ?? 'true',
      },
      stdio: ['ignore', 'pipe', 'pipe'],
    },
  );
  prefixStream(apiProc.stdout, '[API]', process.stdout);
  prefixStream(apiProc.stderr, '[API]', process.stderr);

  let webProc = null;
  const shutdown = () => {
    if (webProc && !webProc.killed) webProc.kill('SIGTERM');
    if (apiProc && !apiProc.killed) apiProc.kill('SIGTERM');
  };
  process.on('SIGINT', () => {
    shutdown();
    process.exit(0);
  });
  process.on('SIGTERM', () => {
    shutdown();
    process.exit(0);
  });

  const apiReady = await waitForHttp('http://127.0.0.1:8080/api/v1/health/ready', 60_000, true);
  if (!apiReady) {
    console.error('[DEV] Backend API failed to respond on http://127.0.0.1:8080/api/v1/health/ready.');
    shutdown();
    process.exit(1);
  }

  console.log('[DEV] Starting Vite Web App on http://localhost:5173...');
  webProc = spawn('npm', ['run', 'dev', '--workspace=apps/web', '--', '--port', '5173'], {
    stdio: ['ignore', 'pipe', 'pipe'],
  });
  prefixStream(webProc.stdout, '[WEB]', process.stdout);
  prefixStream(webProc.stderr, '[WEB]', process.stderr);

  console.log('\n[DEV] School Management ERP is ready:');
  console.log('      Web UI : http://localhost:5173');
  console.log('      API    : http://127.0.0.1:8080\n');

  apiProc.on('exit', (code) => {
    if (code !== 0 && code !== null) {
      console.error(`[DEV] API exited with code ${code}`);
      shutdown();
      process.exit(code);
    }
  });
  webProc.on('exit', (code) => {
    if (code !== 0 && code !== null) {
      console.error(`[DEV] Web exited with code ${code}`);
      shutdown();
      process.exit(code);
    }
  });
}

void main();
