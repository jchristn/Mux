import { describe, expect, it } from 'vitest';
import { providerInput, validateProvider, type ProviderForm } from './searchModel';

const form: ProviderForm = {
  name: ' tavily ',
  providerType: 'tavily',
  endpoint: '',
  apiKey: '',
  enabled: true,
  isDefault: true,
  timeoutMs: 15000,
};

describe('search provider form', () => {
  it('accepts a complete form and keeps the stored key with null', () => {
    expect(validateProvider(form)).toEqual({});
    expect(providerInput(form)).toEqual({
      name: 'tavily',
      providerType: 'tavily',
      endpoint: '',
      apiKey: null,
      enabled: true,
      isDefault: true,
      timeoutMs: 15000,
    });
    expect(providerInput({ ...form, apiKey: ' tvly-1 ' }).apiKey).toBe('tvly-1');
  });

  it('flags a missing name, a bad endpoint, and a bad timeout', () => {
    expect(validateProvider({ ...form, name: ' ', endpoint: 'ftp://x', timeoutMs: null })).toEqual({
      name: 'errors.detail.Required',
      endpoint: 'search.invalidUrl',
      timeoutMs: 'search.invalidTimeout',
    });
    expect(validateProvider({ ...form, endpoint: 'https://api.tavily.com', timeoutMs: 0 })).toEqual({
      timeoutMs: 'search.invalidTimeout',
    });
  });
});
