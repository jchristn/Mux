#!/usr/bin/env node
// Builds the @mux/sdk package this extension depends on (`file:../../sdk/typescript`), so `tsc` finds its typings
// and the extension host finds its CommonJS build. Installs the SDK's own dev dependencies first when they are missing.

import { execSync } from 'node:child_process';
import { existsSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const sdk = join(dirname(fileURLToPath(import.meta.url)), '..', '..', '..', 'sdk', 'typescript');
const run = (command) => execSync(command, { cwd: sdk, stdio: 'inherit' });
if (!existsSync(join(sdk, 'node_modules', 'typescript'))) {
    run('npm ci --no-audit --no-fund');
}
run('npm run build --silent');
