import assert from 'node:assert/strict';
import { test } from 'node:test';

// Loads the pricing text helpers against a minimal fake of the VS Code API.
// eslint-disable-next-line @typescript-eslint/no-require-imports
const Module = require('node:module');

function loadPricingText(): any {
    const fake = { l10n: { t: (message: string, ...args: unknown[]) => message.replace(/\{(\d+)\}/g, (_m, i) => String(args[Number(i)])) } };
    const original = Module._load;
    Module._load = function (request: string, ...rest: unknown[]) {
        if (request === 'vscode') {
            return fake;
        }
        return original.call(this, request, ...rest);
    };
    try {
        const resolved = require.resolve('../../src/pricing/pricingText');
        delete require.cache[resolved];
        return require(resolved);
    } finally {
        Module._load = original;
    }
}

const base = {
    source: 'weathertop',
    displayName: 'Weathertop',
    known: true,
    remote: true,
    usingFallback: false,
    modelCount: 10,
    providerModelCount: 8,
    overrideCount: 0,
    stale: false,
    refreshing: false,
    refreshHours: 24,
    overridesWin: true,
    autoRefresh: true,
    providers: [],
    fallbackProviders: [],
    warnings: [],
    notices: [],
};

test('pricing summary covers file, never fetched, fetched, stale, and failed sources', () => {
    const text = loadPricingText();
    assert.match(text.pricingSummary({ ...base, source: 'file', displayName: 'pricing.json', remote: false }), /Prices come from pricing.json/);
    assert.match(text.pricingSummary(base), /Not fetched yet/);
    const fetched = text.pricingSummary({ ...base, fetchedUtc: '2026-12-22T09:00:00Z' });
    assert.match(fetched, /Weathertop\. 8 prices, fetched/);
    const failed = text.pricingSummary({ ...base, fetchedUtc: '2026-12-20T09:00:00Z', stale: true, lastError: 'offline' });
    assert.match(failed, /older than the refresh interval/);
    assert.match(failed, /Last refresh failed: offline/);
});

test('refresh message reports skipped, success, and failure', () => {
    const text = loadPricingText();
    assert.deepEqual(text.refreshMessage({ source: 'file', success: true, skipped: true, message: '', modelCount: 0, warnings: [], fallbackProviders: [] }).failed, false);
    assert.equal(text.refreshMessage({ source: 'weathertop', success: true, skipped: false, message: '', modelCount: 190, warnings: [], fallbackProviders: [] }).text, 'Refreshed weathertop: 190 model prices.');
    const failed = text.refreshMessage({ source: 'weathertop', success: false, skipped: false, message: 'Weathertop: timed out.', errorCode: 'timeout', modelCount: 0, warnings: [], fallbackProviders: [] });
    assert.equal(failed.failed, true);
    assert.match(failed.text, /timed out\. The last good prices stay in use\./);
});

test('the usage view pricing line warns on stale, failed, and fallback sources and offers Refresh only for a provider', () => {
    const text = loadPricingText();
    const file = text.pricingSourceLine({ ...base, source: 'file', displayName: 'pricing.json', remote: false });
    assert.deepEqual([file.warning, file.refreshable], [false, false]);
    assert.match(file.text, /Prices come from pricing.json/);
    const fresh = text.pricingSourceLine({ ...base, fetchedUtc: '2026-12-22T09:00:00Z' });
    assert.deepEqual([fresh.warning, fresh.refreshable], [false, true]);
    assert.match(fresh.text, /8 prices, fetched/);
    assert.equal(text.pricingSourceLine({ ...base, usingFallback: true }).warning, true, 'pricing.json standing in for the provider');
    assert.equal(text.pricingSourceLine({ ...base, fetchedUtc: '2026-12-20T09:00:00Z', stale: true }).warning, true, 'stale prices');
    assert.equal(text.pricingSourceLine({ ...base, fetchedUtc: '2026-12-22T09:00:00Z', lastError: 'offline' }).warning, true, 'failed refresh');
});
