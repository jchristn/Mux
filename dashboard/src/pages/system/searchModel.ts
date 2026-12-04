import type { SearchProviderInput } from '../../api';

/** The search provider form's values; `timeoutMs` is null while the input is empty. */
export interface ProviderForm {
  name: string;
  providerType: string;
  endpoint: string;
  apiKey: string;
  enabled: boolean;
  isDefault: boolean;
  timeoutMs: number | null;
}

/** Problems keyed by field, as catalog keys. Empty when the form can be sent. */
export function validateProvider(form: ProviderForm): Partial<Record<keyof ProviderForm, string>> {
  const problems: Partial<Record<keyof ProviderForm, string>> = {};
  if (!form.name.trim()) problems.name = 'errors.detail.Required';
  if (!form.providerType) problems.providerType = 'errors.detail.Required';
  const endpoint = form.endpoint.trim();
  if (endpoint) {
    try {
      const url = new URL(endpoint);
      if (url.protocol !== 'http:' && url.protocol !== 'https:') problems.endpoint = 'search.invalidUrl';
    } catch {
      problems.endpoint = 'search.invalidUrl';
    }
  }
  if (form.timeoutMs === null || !Number.isInteger(form.timeoutMs) || form.timeoutMs < 1 || form.timeoutMs > 600000)
    problems.timeoutMs = 'search.invalidTimeout';
  return problems;
}

/** The request body. A blank key is sent as null, which keeps the stored key. */
export function providerInput(form: ProviderForm): SearchProviderInput {
  return {
    name: form.name.trim(),
    providerType: form.providerType,
    endpoint: form.endpoint.trim(),
    apiKey: form.apiKey.trim() ? form.apiKey.trim() : null,
    enabled: form.enabled,
    isDefault: form.isDefault,
    timeoutMs: form.timeoutMs ?? 15000,
  };
}
