/**
 * Typed calls for the mux `/v3.0` REST API that `@mux/sdk` does not cover yet (P4.1). Each group is a small wrapper
 * over the shared `ApiClient`; pages call these named methods and never build URLs themselves. When the SDK's REST
 * client lands, a group here is replaced by a re-export from `@mux/sdk` and removed.
 */
import type { Page, PageQuery } from '../../types';
import type { ApiClient } from '../client';
import type {
  AuditRecord,
  AuthContextDto,
  CloudLoginRequest,
  CloudStatus,
  CustomCommandDto,
  DeletedCountResponse,
  EndpointDto,
  EndpointModelsDto,
  EndpointPatch,
  HealthResponse,
  HookDto,
  KeybindingCommandDto,
  KeybindingDto,
  McpServerDto,
  McpValidateResponseDto,
  ModelLoadReply,
  ModelPricingDto,
  OverviewDto,
  PaletteActiveDto,
  PaletteDto,
  PromptCatalogEntryDto,
  PromptProfileDto,
  RequestHistoryEntry,
  RequestHistorySummary,
  RestartResponse,
  RunStateReply,
  RunSummaryDto,
  SearchProviderDto,
  SearchSettingsDto,
  SessionState,
  SettingsFieldsResponse,
  SettingsUpdateResponse,
  SubagentDto,
} from '../types';

const API = '/v3.0/api';
type Query = PageQuery & Record<string, unknown>;

const seg = (value: string) => encodeURIComponent(value);

/** List, read, create, replace, and delete for a configuration record collection (P3.1 per-record routes). */
export interface RecordApi<T> {
  list(client: ApiClient, query?: Query): Promise<Page<T>>;
  get(client: ApiClient, id: string): Promise<T>;
  create(client: ApiClient, record: Partial<T>): Promise<T>;
  replace(client: ApiClient, id: string, record: Partial<T>): Promise<T>;
  remove(client: ApiClient, id: string): Promise<void>;
}

/** A RecordApi over `/v3.0/api/<resource>`. */
export function recordApi<T>(resource: string): RecordApi<T> {
  const base = API + '/' + resource;
  return {
    list: (client, query) => client.get<Page<T>>(base, { query }),
    get: (client, id) => client.get<T>(base + '/' + seg(id)),
    create: (client, record) => client.post<T>(base, record),
    replace: (client, id, record) => client.put<T>(base + '/' + seg(id), record),
    remove: async (client, id) => {
      await client.delete<null>(base + '/' + seg(id));
    },
  };
}

export const healthApi = {
  get: (client: ApiClient) => client.get<HealthResponse>(API + '/health', { skipUnauthorized: true }),
};

export const sessionApi = {
  /** The caller's authentication, or a 401 ApiError when signed out. */
  current: (client: ApiClient) => client.get<SessionState>(API + '/session', { skipUnauthorized: true }),
  signInWithKey: (client: ApiClient, apiKey: string) =>
    client.post<SessionState>(API + '/session', { apiKey }, { skipUnauthorized: true }),
  signInWithCode: (client: ApiClient, bootstrapCode: string) =>
    client.post<SessionState>(API + '/session', { bootstrapCode }, { skipUnauthorized: true }),
  signOut: (client: ApiClient) => client.delete<null>(API + '/session', undefined, { skipUnauthorized: true }),
  context: (client: ApiClient) => client.get<AuthContextDto>(API + '/auth/context'),
  wsTicket: (client: ApiClient) => client.post<{ ticket: string; expiresUtc?: string }>(API + '/ws-tickets'),
};

export const overviewApi = {
  get: (client: ApiClient) => client.get<OverviewDto>(API + '/overview'),
};

const endpointRecords = recordApi<EndpointDto>('endpoints');
export const endpointsApi = {
  list: endpointRecords.list,
  get: endpointRecords.get,
  remove: endpointRecords.remove,
  create: (client: ApiClient, endpoint: EndpointPatch) => client.post<EndpointDto>(API + '/endpoints', endpoint),
  /** Update named fields; `revision` becomes `If-Match` so a concurrent change answers 412. */
  patch: (client: ApiClient, id: string, patch: EndpointPatch, revision?: string) =>
    client.patch<EndpointDto>(API + '/endpoints/' + seg(id), patch, {
      headers: revision ? { 'If-Match': '"' + revision + '"' } : undefined,
    }),
  rename: (client: ApiClient, id: string, name: string) =>
    client.post<EndpointDto>(API + '/endpoints/' + seg(id) + '/rename', { name }),
  makeDefault: (client: ApiClient, id: string) => client.post<EndpointDto>(API + '/endpoints/' + seg(id) + '/default'),
  duplicate: (client: ApiClient, id: string, name?: string) =>
    client.post<EndpointDto>(API + '/endpoints/' + seg(id) + '/duplicate', name ? { name } : {}),
  load: (client: ApiClient, id: string) => client.post<ModelLoadReply>(API + '/endpoints/' + seg(id) + '/load'),
  models: (client: ApiClient, id: string) =>
    client.get<EndpointModelsDto>(API + '/endpoints/' + seg(id) + '/models'),
  exportMasked: (client: ApiClient) => client.get<unknown>(API + '/endpoints/export'),
  importModels: (client: ApiClient, source: string, models: string[]) =>
    client.post<Page<EndpointDto>>(API + '/endpoints/import', { source, models }),
};

export const mcpApi = {
  ...recordApi<McpServerDto>('mcp-servers'),
  validate: (client: ApiClient, id: string) =>
    client.post<McpValidateResponseDto>(API + '/mcp-servers/' + seg(id) + '/validate'),
  validateUnsaved: (client: ApiClient, server: Partial<McpServerDto>, timeoutSeconds = 20) =>
    client.post<McpValidateResponseDto>(API + '/mcp-servers/validate', { server, timeoutSeconds }),
};

export const promptsApi = {
  ...recordApi<PromptProfileDto>('prompts'),
  activate: (client: ApiClient, id: string) =>
    client.post<PromptProfileDto>(API + '/prompts/' + seg(id) + '/activate'),
  catalog: (client: ApiClient, query?: Query) =>
    client.get<Page<PromptCatalogEntryDto>>(API + '/prompts/catalog', { query }),
  /** Set an operational prompt override, or clear it with null. */
  setOverride: (client: ApiClient, key: string, content: string | null) =>
    client.put<PromptCatalogEntryDto>(API + '/prompts/catalog', { key, content }),
};

export const subagentsApi = recordApi<SubagentDto>('subagents');
export const hooksApi = recordApi<HookDto>('hooks');
export const commandsApi = recordApi<CustomCommandDto>('commands');

export const keybindingsApi = {
  overrides: (client: ApiClient, query?: Query) => client.get<Page<KeybindingDto>>(API + '/keybindings', { query }),
  commands: (client: ApiClient, query?: Query) =>
    client.get<Page<KeybindingCommandDto>>(API + '/keybindings/commands', { query }),
  set: (client: ApiClient, commandId: string, chord: string) =>
    client.put<KeybindingDto>(API + '/keybindings/' + seg(commandId), { commandId, chord }),
  reset: (client: ApiClient, commandId: string) => client.delete<null>(API + '/keybindings/' + seg(commandId)),
};

export const pricingApi = {
  list: (client: ApiClient, query?: Query) => client.get<Page<ModelPricingDto>>(API + '/pricing/models', { query }),
  get: (client: ApiClient, modelId: string) => client.get<ModelPricingDto>(API + '/pricing/models/' + seg(modelId)),
  set: (client: ApiClient, pricing: ModelPricingDto) =>
    client.put<ModelPricingDto>(API + '/pricing/models/' + seg(pricing.modelId), pricing),
  remove: (client: ApiClient, modelId: string) => client.delete<null>(API + '/pricing/models/' + seg(modelId)),
};

export const palettesApi = {
  ...recordApi<PaletteDto>('palettes'),
  active: (client: ApiClient) => client.get<PaletteActiveDto>(API + '/palettes/active'),
  setActive: (client: ApiClient, id: string) => client.put<PaletteActiveDto>(API + '/palettes/active', { id }),
};

export const searchApi = {
  settings: (client: ApiClient) => client.get<SearchSettingsDto>(API + '/search/settings'),
  setSwitches: (client: ApiClient, enabled: boolean, allowFallback: boolean) =>
    client.put<SearchSettingsDto>(API + '/search/settings', { enabled, allowFallback }),
  providers: recordApi<SearchProviderDto>('search/providers'),
  makeDefault: (client: ApiClient, id: string) =>
    client.post<SearchProviderDto>(API + '/search/providers/' + seg(id) + '/default'),
};

export const cloudApi = {
  status: (client: ApiClient) => client.get<CloudStatus>(API + '/cloud/status'),
  login: (client: ApiClient, request: CloudLoginRequest) => client.post<CloudStatus>(API + '/cloud/login', request),
  logout: (client: ApiClient) => client.post<CloudStatus>(API + '/cloud/logout'),
};

export const settingsApi = {
  fields: (client: ApiClient) => client.get<SettingsFieldsResponse>(API + '/settings/fields'),
  /** A partial settings.json-shaped object; never the whole document (P3.3). */
  patch: (client: ApiClient, changes: Record<string, unknown>) =>
    client.patch<SettingsUpdateResponse>(API + '/settings', changes),
  restart: (client: ApiClient) => client.post<RestartResponse>(API + '/restart'),
};

export const requestHistoryApi = {
  list: (client: ApiClient, query?: Query) =>
    client.get<Page<RequestHistoryEntry>>(API + '/request-history', { query }),
  get: (client: ApiClient, id: string) => client.get<RequestHistoryEntry>(API + '/request-history/' + seg(id)),
  summary: (client: ApiClient, query: { fromUtc?: string; toUtc?: string; bucketMinutes?: number }) =>
    client.get<RequestHistorySummary>(API + '/request-history/summary', { query }),
  remove: (client: ApiClient, id: string) => client.delete<null>(API + '/request-history/' + seg(id)),
  removeMatching: (client: ApiClient, query: Query) =>
    client.request<DeletedCountResponse>(API + '/request-history', { method: 'DELETE', query }),
};

export const auditApi = {
  list: (client: ApiClient, query?: Query) => client.get<Page<AuditRecord>>(API + '/audit', { query }),
  get: (client: ApiClient, id: string) => client.get<AuditRecord>(API + '/audit/' + seg(id)),
  remove: (client: ApiClient, id: string) => client.delete<null>(API + '/audit/' + seg(id)),
  removeMatching: (client: ApiClient, query: Query) =>
    client.request<DeletedCountResponse>(API + '/audit', { method: 'DELETE', query }),
};

export const runsApi = {
  list: (client: ApiClient, query?: Query) => client.get<Page<RunSummaryDto>>(API + '/runs', { query }),
  get: (client: ApiClient, runId: string) => client.get<RunStateReply>(API + '/runs/' + seg(runId)),
  cancel: (client: ApiClient, runId: string) => client.post<unknown>(API + '/runs/' + seg(runId) + '/cancel'),
};

export const openApi = {
  document: (client: ApiClient) => client.get<unknown>('/openapi.json'),
};
