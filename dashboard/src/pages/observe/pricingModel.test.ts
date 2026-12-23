import { describe, expect, it } from 'vitest';
import { callCost, originKey, sourceLines, toPricingBody, toPricingForm, validatePricing } from './pricingModel';
import type { PricingSourceStatus } from '../../api';

const record = { modelId: 'gpt-x', inputPerMTok: 2, cachedInputPerMTok: 0.5, outputPerMTok: 8 };

describe('pricing form', () => {
  it('starts blank, edits a record, and duplicates without the model id', () => {
    expect(toPricingForm(null)).toEqual({
      modelId: '',
      inputPerMTok: null,
      cachedInputPerMTok: null,
      outputPerMTok: null,
    });
    expect(toPricingForm(record).modelId).toBe('gpt-x');
    expect(toPricingForm(record, true)).toEqual({ ...record, modelId: '' });
  });
  it('validates the model id and prices', () => {
    expect(validatePricing(toPricingForm(record))).toEqual({});
    expect(validatePricing(toPricingForm(null))).toEqual({
      modelId: 'errors.detail.Required',
      inputPerMTok: 'pricing.priceInvalid',
      outputPerMTok: 'pricing.priceInvalid',
    });
    expect(validatePricing({ ...record, modelId: 'a b', cachedInputPerMTok: -1 })).toEqual({
      modelId: 'pricing.modelIdSpaces',
      cachedInputPerMTok: 'pricing.priceInvalid',
    });
  });
  it('builds the body with cached input defaulting to zero', () => {
    expect(toPricingBody({ ...record, modelId: ' gpt-x ', cachedInputPerMTok: null })).toEqual({
      ...record,
      cachedInputPerMTok: 0,
    });
  });
  it('prices a call', () => {
    expect(callCost(record, 1_000_000, 200_000, 500_000)).toBeCloseTo(1.6 + 0.1 + 4);
  });
});

const status = (over: Partial<PricingSourceStatus>): PricingSourceStatus => ({
  source: 'weathertop',
  displayName: 'Weathertop',
  known: true,
  remote: true,
  usingFallback: false,
  modelCount: 10,
  providerModelCount: 8,
  overrideCount: 1,
  stale: false,
  refreshing: false,
  refreshHours: 24,
  overridesWin: true,
  autoRefresh: true,
  providers: [],
  fallbackProviders: [],
  warnings: [],
  notices: [],
  ...over,
});

describe('pricing source', () => {
  it('names each origin and ignores unknown ones', () => {
    expect(originKey('default')).toBe('pricing.originDefault');
    expect(originKey('file')).toBe('pricing.originFile');
    expect(originKey('override')).toBe('pricing.originOverride');
    expect(originKey('provider')).toBe('pricing.originProvider');
    expect(originKey(undefined)).toBeNull();
    expect(originKey('other')).toBeNull();
  });
  it('describes file, never fetched, fetched, stale, and failed sources', () => {
    const when = (utc: string) => 'at ' + utc;
    expect(sourceLines(status({ remote: false, source: 'file' }), when)).toEqual([
      { key: 'pricing.statusFile', values: {} },
    ]);
    expect(sourceLines(status({}), when)).toEqual([{ key: 'pricing.statusNever', values: { source: 'Weathertop' } }]);
    expect(sourceLines(status({ fetchedUtc: '2026-12-22T09:00:00Z' }), when)).toEqual([
      { key: 'pricing.statusFetched', values: { models: 8, source: 'Weathertop', when: 'at 2026-12-22T09:00:00Z' } },
    ]);
    const failed = sourceLines(status({ fetchedUtc: '2026-12-20T09:00:00Z', stale: true, lastError: 'offline' }), when);
    expect(failed.map((l) => l.key)).toEqual(['pricing.statusFetched', 'pricing.statusStale', 'pricing.statusError']);
    expect(failed[2].values).toEqual({ error: 'offline' });
  });
});
