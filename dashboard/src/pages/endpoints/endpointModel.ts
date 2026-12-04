import type { EndpointDto, EndpointPatch, HeaderDto } from '../../api';

/** Every adapter mux speaks, in the order the form offers them. */
export const ADAPTERS = [
  'ollama',
  'ollama-cloud',
  'xai',
  'openai',
  'openai-compatible',
  'vllm',
  'anthropic',
  'gemini',
  'azure-openai',
  'vertex',
  'bedrock',
] as const;

export const AUTH_PLACEMENTS = ['bearer', 'header', 'query'] as const;
export const REASONING_EFFORTS = ['', 'minimal', 'low', 'medium', 'high'] as const;

/** OpenAI-compatible servers, where the key can go in a header or the query string. */
export function isOpenAiFamily(adapter: string): boolean {
  return adapter === 'ollama' || adapter === 'openai-compatible' || adapter === 'vllm';
}

/** Adapters that take an API key. */
export function usesApiKey(adapter: string): boolean {
  return (
    isOpenAiFamily(adapter) ||
    ['openai', 'xai', 'ollama-cloud', 'anthropic', 'gemini', 'azure-openai'].includes(adapter)
  );
}

export function usesParameterName(adapter: string, placement: string): boolean {
  return isOpenAiFamily(adapter) && (placement === 'header' || placement === 'query');
}

export const usesRegion = (adapter: string) => adapter === 'vertex' || adapter === 'bedrock';
export const usesProject = (adapter: string) => adapter === 'vertex';
export const usesApiVersion = (adapter: string) => adapter === 'azure-openai';

/** The editable form state: the wire fields plus a typed-in secret (empty keeps the stored key). */
export interface EndpointForm {
  name: string;
  adapterType: string;
  baseUrl: string;
  model: string;
  isDefault: boolean;
  maxTokens: number | null;
  temperature: number | null;
  contextWindow: number | null;
  timeoutMs: number | null;
  toolAutoApproveSeconds: number | null;
  autoApproveTools: boolean;
  maxAgentIterations: number | null;
  showThinking: boolean;
  reasoningEffort: string;
  apiKey: string;
  apiKeySet: boolean;
  region: string;
  project: string;
  apiVersion: string;
  authPlacement: string;
  authParameterName: string;
  headers: HeaderDto[];
  /** "Sync to my other machines" is the inverse of `syncExclude`. */
  sync: boolean;
}

/** A new endpoint's defaults: a local Ollama model, the first-run shape. */
export function blankEndpoint(isDefault = false): EndpointForm {
  return {
    name: '',
    adapterType: 'ollama',
    baseUrl: 'http://127.0.0.1:11434',
    model: '',
    isDefault,
    maxTokens: 8192,
    temperature: 0.1,
    contextWindow: 32768,
    timeoutMs: 120000,
    toolAutoApproveSeconds: null,
    autoApproveTools: false,
    maxAgentIterations: null,
    showThinking: false,
    reasoningEffort: '',
    apiKey: '',
    apiKeySet: false,
    region: '',
    project: '',
    apiVersion: '',
    authPlacement: 'bearer',
    authParameterName: '',
    headers: [],
    sync: true,
  };
}

/** Form state from a stored endpoint. Header values are never sent back; `valueSet` says one is stored. */
export function toForm(e: EndpointDto): EndpointForm {
  return {
    name: e.name,
    adapterType: e.adapterType,
    baseUrl: e.baseUrl ?? '',
    model: e.model ?? '',
    isDefault: e.isDefault,
    maxTokens: e.maxTokens,
    temperature: e.temperature,
    contextWindow: e.contextWindow,
    timeoutMs: e.timeoutMs,
    toolAutoApproveSeconds: e.toolAutoApproveSeconds ?? null,
    autoApproveTools: e.autoApproveTools,
    maxAgentIterations: e.maxAgentIterations ?? null,
    showThinking: e.showThinking,
    reasoningEffort: e.reasoningEffort ?? '',
    apiKey: '',
    apiKeySet: e.apiKeySet,
    region: e.region ?? '',
    project: e.project ?? '',
    apiVersion: e.apiVersion ?? '',
    authPlacement: e.authPlacement || 'bearer',
    authParameterName: e.authParameterName ?? '',
    headers: (e.headers ?? []).map((h) => ({ key: h.key, value: '', valueSet: h.valueSet })),
    sync: !e.syncExclude,
  };
}

/** Normalize adapter-specific values the way mux expects them (hosted adapters fix their URL and auth). */
export function normalize(form: EndpointForm): EndpointForm {
  const next = { ...form };
  if (next.adapterType === 'ollama-cloud') {
    next.baseUrl = 'https://ollama.com';
    next.authPlacement = 'bearer';
    next.authParameterName = '';
  }
  if (next.adapterType === 'xai') {
    next.baseUrl = next.baseUrl || 'https://api.x.ai/v1';
    next.authPlacement = 'bearer';
    next.authParameterName = '';
  }
  if (!isOpenAiFamily(next.adapterType)) {
    next.authPlacement = 'bearer';
    next.authParameterName = '';
  }
  return next;
}

/** Client-side checks before saving; keys are field names, values catalog keys. */
export function validate(form: EndpointForm): Record<string, string> {
  const errors: Record<string, string> = {};
  if (!form.name.trim()) errors.name = 'errors.detail.Required';
  if (!form.model.trim()) errors.model = 'errors.detail.Required';
  if (form.adapterType === 'azure-openai' && !form.baseUrl.trim()) errors.baseUrl = 'errors.detail.Required';
  if (form.temperature !== null && (form.temperature < 0 || form.temperature > 2)) errors.temperature = 'errors.detail.OutOfRange';
  if (form.maxTokens !== null && form.maxTokens < 1) errors.maxTokens = 'errors.detail.OutOfRange';
  if (form.contextWindow !== null && form.contextWindow < 1) errors.contextWindow = 'errors.detail.OutOfRange';
  if (usesParameterName(form.adapterType, form.authPlacement) && !form.authParameterName.trim())
    errors.authParameterName = 'errors.detail.Required';
  return errors;
}

/**
 * The body to send. A create sends every field; an edit sends only the fields that changed (PATCH semantics), and a
 * secret only when the user typed one. A header with an empty value and `valueSet` keeps its stored value.
 */
export function toPatch(form: EndpointForm, original: EndpointForm | null): EndpointPatch {
  const n = normalize(form);
  const full: EndpointPatch = {
    name: n.name.trim(),
    adapterType: n.adapterType,
    baseUrl: n.baseUrl.trim(),
    model: n.model.trim(),
    isDefault: n.isDefault,
    maxTokens: n.maxTokens ?? undefined,
    temperature: n.temperature ?? undefined,
    contextWindow: n.contextWindow ?? undefined,
    timeoutMs: n.timeoutMs ?? undefined,
    toolAutoApproveSeconds: n.toolAutoApproveSeconds,
    autoApproveTools: n.autoApproveTools,
    maxAgentIterations: n.maxAgentIterations,
    showThinking: n.showThinking,
    reasoningEffort: n.reasoningEffort || null,
    region: n.region.trim() || null,
    project: n.project.trim() || null,
    apiVersion: n.apiVersion.trim() || null,
    authPlacement: n.authPlacement,
    authParameterName: n.authParameterName.trim() || null,
    headers: n.headers.filter((h) => h.key.trim()).map((h) => ({ key: h.key.trim(), value: h.value, valueSet: h.valueSet })),
    syncExclude: !n.sync,
  };
  if (n.apiKey) full.apiKey = n.apiKey;
  if (!original) return full;
  const base = toPatch(original, null);
  const patch: EndpointPatch = {};
  for (const key of Object.keys(full) as Array<keyof EndpointPatch>) {
    if (key === 'name') continue;
    if (JSON.stringify(full[key]) !== JSON.stringify(base[key])) (patch as Record<string, unknown>)[key] = full[key];
  }
  if (n.headers.some((h) => h.value)) patch.headers = full.headers;
  return patch;
}
