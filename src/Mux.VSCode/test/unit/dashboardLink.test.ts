import assert from 'node:assert/strict';
import { test } from 'node:test';
import { signedInDashboardUrl } from '../../src/manage/dashboardLink';

test('the About panel opens the dashboard with a minted bootstrap code', async () => {
    const url = await signedInDashboardUrl('http://127.0.0.1:8710/', async () => ({ dashboardPath: '/dashboard#code=abc' }));
    assert.equal(url, 'http://127.0.0.1:8710/dashboard#code=abc');
});

test('a failed or odd mint falls back to the sign-in screen', async () => {
    assert.equal(await signedInDashboardUrl('http://127.0.0.1:8710', async () => { throw new Error('401'); }), 'http://127.0.0.1:8710/dashboard');
    assert.equal(await signedInDashboardUrl('http://127.0.0.1:8710', async () => ({ dashboardPath: 'https://evil.example/' })), 'http://127.0.0.1:8710/dashboard');
});

test('a page path opens that dashboard page with the code still in the fragment', async () => {
    assert.equal(await signedInDashboardUrl('http://127.0.0.1:8710', async () => ({ dashboardPath: '/dashboard#code=abc' }), '/approval-rules'), 'http://127.0.0.1:8710/dashboard/approval-rules#code=abc');
    assert.equal(await signedInDashboardUrl('http://127.0.0.1:8710', async () => { throw new Error('401'); }, '/approval-rules'), 'http://127.0.0.1:8710/dashboard/approval-rules');
    assert.equal(await signedInDashboardUrl('http://127.0.0.1:8710', async () => ({ dashboardPath: '/dashboard#code=abc' }), '//evil.example'), 'http://127.0.0.1:8710/dashboard#code=abc');
});
