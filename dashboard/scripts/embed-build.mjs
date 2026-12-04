// Builds the dashboard for embedding in Mux.Server (src/Mux.Server/Mux.Server.csproj runs this before it compiles).
// Mux.Server builds once per target framework, often in parallel, so the build takes a lock (an exclusive directory)
// and re-checks staleness after it gets the lock: the first build does the work and the others find dist/ current.
// Exit codes: 0 built or already current, 1 the build failed or the lock could not be taken.
import { spawnSync } from 'node:child_process';
import { existsSync, mkdirSync, readdirSync, rmSync, statSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = fileURLToPath(new URL('..', import.meta.url));
const lockDir = join(root, 'node_modules', '.mux-embed-lock');
const output = join(root, 'dist', 'index.html');
const INPUTS = ['src', '../sdk/typescript/src', 'public', 'index.html', 'package.json', 'package-lock.json', 'vite.config.ts', 'tsconfig.json', 'tsconfig.app.json'];
const STALE_LOCK_MS = 10 * 60 * 1000;

function newest(path) {
  if (!existsSync(path)) return 0;
  const stat = statSync(path);
  if (!stat.isDirectory()) return stat.mtimeMs;
  let latest = stat.mtimeMs;
  for (const name of readdirSync(path)) latest = Math.max(latest, newest(join(path, name)));
  return latest;
}

function isCurrent() {
  if (!existsSync(output)) return false;
  const built = statSync(output).mtimeMs;
  return INPUTS.every((input) => newest(join(root, input)) <= built);
}

function sleep(ms) {
  Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, ms);
}

function acquire() {
  const deadline = Date.now() + STALE_LOCK_MS;
  for (;;) {
    try {
      mkdirSync(lockDir);
      return true;
    } catch {
      try {
        if (Date.now() - statSync(lockDir).mtimeMs > STALE_LOCK_MS) rmSync(lockDir, { recursive: true, force: true });
      } catch {
        // The holder released it between the two calls.
      }
      if (Date.now() > deadline) return false;
      sleep(250);
    }
  }
}

if (isCurrent()) process.exit(0);
if (!acquire()) {
  console.error('embed-build: could not take the build lock ' + lockDir);
  process.exit(1);
}
try {
  if (!isCurrent()) build();
} finally {
  rmSync(lockDir, { recursive: true, force: true });
}

function build() {
  const npm = process.platform === 'win32' ? 'npm.cmd' : 'npm';
  const result = spawnSync(npm, ['run', 'build'], { cwd: root, stdio: 'inherit', shell: process.platform === 'win32' });
  process.exitCode = result.status === 0 ? 0 : 1;
}
