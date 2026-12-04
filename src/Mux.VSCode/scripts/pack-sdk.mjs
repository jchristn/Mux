#!/usr/bin/env node
// Runs before `vsce package` (vscode:prepublish). node_modules/@mux/sdk is a link to ../../sdk/typescript, and vsce
// refuses files that resolve outside the extension folder, so package.json sets `vsce.dependencies: false` and this
// script copies the run-time dependencies into out/node_modules instead, where Node finds them from out/src: `ws`, and
// @mux/sdk's package.json plus its CommonJS build. node_modules itself is left alone.

import { cpSync, existsSync, mkdirSync, realpathSync, rmSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const target = join(root, 'out', 'node_modules');
rmSync(target, { recursive: true, force: true });

const ws = join(root, 'node_modules', 'ws');
if (!existsSync(ws)) throw new Error('pack-sdk: node_modules/ws is missing; run npm ci first');
cpSync(ws, join(target, 'ws'), { recursive: true });

const sdk = realpathSync(join(root, 'node_modules', '@mux', 'sdk'));
mkdirSync(join(target, '@mux', 'sdk', 'dist'), { recursive: true });
cpSync(join(sdk, 'package.json'), join(target, '@mux', 'sdk', 'package.json'));
cpSync(join(sdk, 'dist', 'cjs'), join(target, '@mux', 'sdk', 'dist', 'cjs'), { recursive: true });
console.log('pack-sdk: copied ws and @mux/sdk (package.json, dist/cjs) into out/node_modules');
