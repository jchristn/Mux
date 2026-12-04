import assert from 'node:assert/strict';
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
