import { describe, expect, it } from 'vitest';
import type { EndpointDto } from '../../api';
import { blankEndpoint, normalize, toForm, toPatch, usesApiKey, usesParameterName, validate } from './endpointModel';

const stored: EndpointDto = {
  id: 'ep_1',
  revision: 'r1',
  syncExclude: false,
  name: 'local',
  adapterType: 'ollama',
  baseUrl: 'http://127.0.0.1:11434',
  model: 'qwen3',
  isDefault: true,
  maxTokens: 8192,
  temperature: 0.1,
  contextWindow: 32768,
  timeoutMs: 120000,
  autoApproveTools: false,
  showThinking: false,
  apiKeySet: true,
  authPlacement: 'bearer',
  headers: [{ key: 'X-Org', value: '', valueSet: true }],
};

describe('endpoint form model', () => {
  it('knows which adapters take a key and a parameter name', () => {
    expect(usesApiKey('anthropic')).toBe(true);
    expect(usesApiKey('bedrock')).toBe(false);
    expect(usesParameterName('vllm', 'header')).toBe(true);
    expect(usesParameterName('openai', 'header')).toBe(false);
  });

  it('fixes hosted adapters to their URL and bearer auth', () => {
    const form = normalize({ ...blankEndpoint(), adapterType: 'ollama-cloud', authPlacement: 'query' });
    expect(form.baseUrl).toBe('https://ollama.com');
    expect(form.authPlacement).toBe('bearer');
  });

  it('requires a name and a model', () => {
    expect(validate(blankEndpoint())).toEqual({ name: 'errors.detail.Required', model: 'errors.detail.Required' });
  });

  it('sends only changed fields on edit and never an empty secret', () => {
    const original = toForm(stored);
    expect(toPatch(original, original)).toEqual({});
    const patch = toPatch({ ...original, model: 'qwen3.5', sync: false }, original);
    expect(patch).toEqual({ model: 'qwen3.5', syncExclude: true });
    expect(toPatch({ ...original, apiKey: 'sk-new' }, original)).toEqual({ apiKey: 'sk-new' });
  });

  it('sends every field on create', () => {
    const body = toPatch({ ...blankEndpoint(true), name: ' a ', model: 'm' }, null);
    expect(body.name).toBe('a');
    expect(body.isDefault).toBe(true);
    expect(body.apiKey).toBeUndefined();
    expect(body.syncExclude).toBe(false);
  });
});
