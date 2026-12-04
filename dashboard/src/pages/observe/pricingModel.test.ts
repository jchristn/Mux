import { describe, expect, it } from 'vitest';
import { callCost, toPricingBody, toPricingForm, validatePricing } from './pricingModel';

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
