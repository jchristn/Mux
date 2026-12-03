import assert from 'node:assert/strict';
import * as fs from 'node:fs';
import * as path from 'node:path';
import * as vm from 'node:vm';
import { test } from 'node:test';
import { signedInDashboardUrl } from '../../src/manage/dashboardLink';
import { mirrorSocketTarget } from '../../src/mirror/MirrorClient';

test('the About panel opens the dashboard with a minted bootstrap code', async () => {
    const url = await signedInDashboardUrl('http://127.0.0.1:8710/', async () => ({ DashboardPath: '/dashboard#code=abc' }));
    assert.equal(url, 'http://127.0.0.1:8710/dashboard#code=abc');
});

test('a failed or odd mint falls back to the sign-in screen', async () => {
    assert.equal(await signedInDashboardUrl('http://127.0.0.1:8710', async () => { throw new Error('401'); }), 'http://127.0.0.1:8710/dashboard');
    assert.equal(await signedInDashboardUrl('http://127.0.0.1:8710', async () => ({ DashboardPath: 'https://evil.example/' })), 'http://127.0.0.1:8710/dashboard');
});

test('the mirror socket sends the key as a bearer header, never in the URL', () => {
    const target = mirrorSocketTarget('http://127.0.0.1:8710/', 'mux_secret');
    assert.equal(target.url, 'ws://127.0.0.1:8710/v3.0/ws');
    assert.deepEqual(target.headers, { Authorization: 'Bearer mux_secret' });
    assert.ok(!target.url.includes('mux_secret'));
    assert.equal(mirrorSocketTarget('https://box:1', null).url, 'wss://box:1/v3.0/ws');
    assert.deepEqual(mirrorSocketTarget('https://box:1', null).headers, {});
});

// The dashboard's sign-in script (Mux.Server/Assets/dashboard-auth.js) removes the bootstrap code from the fragment and
// keeps any view or deep link.
const authScript = fs.readFileSync(path.join(__dirname, '..', '..', '..', '..', 'Mux.Server', 'Assets', 'dashboard-auth.js'), 'utf8');
function takeCode(): (hash: string) => { code: string | null; hash: string } {
    const found = authScript.match(/function muxTakeCode\([^]*?\n}/);
    assert.ok(found, 'muxTakeCode exists');
    const sandbox: Record<string, unknown> = {};
    vm.createContext(sandbox);
    vm.runInContext(found[0] + '\nthis.muxTakeCode = muxTakeCode;', sandbox);
    return sandbox.muxTakeCode as (hash: string) => { code: string | null; hash: string };
}

test('the dashboard strips the bootstrap code from the fragment and keeps the view', () => {
    const take = takeCode();
    assert.deepEqual({ ...take('#code=abc') }, { code: 'abc', hash: '' });
    assert.deepEqual({ ...take('#settings&code=abc') }, { code: 'abc', hash: '#settings' });
    assert.deepEqual({ ...take('#session=s1&code=x%20y') }, { code: 'x y', hash: '#session=s1' });
    assert.deepEqual({ ...take('#settings') }, { code: null, hash: '#settings' });
    assert.deepEqual({ ...take('') }, { code: null, hash: '' });
});

test('the dashboard script never puts a key in a WebSocket URL', () => {
    assert.ok(!authScript.includes('apiKey='));
    assert.ok(authScript.includes('/v3.0/ws?ticket='));
});
