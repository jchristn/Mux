/**
 * Wire types for the mux `/v3.0` REST API (camelCase, `docs/REST_API.md`, `/openapi.json`). These mirror the
 * server's response DTOs until `@mux/sdk` ships its typed REST client; then they are re-exported from there.
 */

/** Ids and revisions every configuration record carries (P2.12). */
export interface RecordIdentity {
  id?: string;
  revision?: string;
}

export interface HealthResponse {
  status: string;
  product: string;
  version: string;
  apiVersion: number;
  features: string[];
  pid: number;
  startedUtc: string;
  uptime: string;
  timestampUtc: string;
}

export interface SessionState {
  authenticated: boolean;
  scheme: string;
  expiresUtc?: string;
}

export interface AuthContextDto {
  principal: string;
  scheme: string;
  relayed: boolean;
  relayBasePath?: string | null;
  toolApprovalAllowed: boolean;
  requestId: string;
}

export interface HeaderDto {
  key: string;
  value: string;
  valueSet: boolean;
}

export interface EndpointDto {
  id?: string;
  revision?: string;
  syncExclude: boolean;
  name: string;
  adapterType: string;
  baseUrl: string;
  model: string;
  isDefault: boolean;
  maxTokens: number;
  temperature: number;
  contextWindow: number;
  timeoutMs: number;
  toolAutoApproveSeconds?: number | null;
  autoApproveTools: boolean;
  maxAgentIterations?: number | null;
  showThinking: boolean;
  reasoningEffort?: string | null;
  apiKeySet: boolean;
  apiKey?: string | null;
  region?: string | null;
  project?: string | null;
  apiVersion?: string | null;
  authPlacement: string;
  authParameterName?: string | null;
  headers: HeaderDto[];
}

export type EndpointPatch = Partial<Omit<EndpointDto, 'id' | 'revision' | 'apiKeySet'>>;

export interface EndpointModelsDto {
  id?: string;
  name: string;
  adapterType: string;
  configuredModel: string;
  success: boolean;
  models: string[];
  errorCode?: string | null;
  errorMessage?: string | null;
}

export interface ModelLoadReply {
  ok: boolean;
  reachable: boolean;
  error?: string | null;
}

export interface McpServerDto extends RecordIdentity {
  name: string;
  transport: string;
  command?: string | null;
  args: string[];
  env: string[];
  url?: string | null;
  mcpPath?: string | null;
  authType: string;
  authHeader?: string | null;
  authSecretSet: boolean;
  authSecret?: string | null;
}

export interface McpValidateResponseDto {
  name: string;
  connected: boolean;
  method: string;
  toolCount: number;
  tools: string[];
  error?: string | null;
  details?: string | null;
  elapsedMs: number;
}

export interface PromptProfileDto extends RecordIdentity {
  name: string;
  isActive: boolean;
  systemPrompt: string;
  toolsDisabledPrompt?: string | null;
  compactionPrompt?: string | null;
}

export interface PromptCatalogEntryDto {
  key: string;
  kind: string;
  scope: string;
  displayName: string;
  description: string;
  placeholders: string[];
  default: string;
  effective: string;
  overridden: boolean;
  editable: boolean;
}

export interface SubagentDto extends RecordIdentity {
  name: string;
  description: string;
  systemPrompt: string;
  endpointName?: string | null;
  allowedTools: string[];
  maxIterations?: number | null;
  isolation?: string | null;
}

export interface HookDto extends RecordIdentity {
  name: string;
  event: string;
  command: string;
  args: string[];
  blocking: boolean;
  timeoutMs: number;
}

export interface CustomCommandDto extends RecordIdentity {
  name: string;
  description: string;
  command: string;
  args: string[];
  timeoutMs: number;
}

export interface KeybindingCommandDto {
  commandId: string;
  title: string;
  category: string;
  defaultChord?: string | null;
  effectiveChord?: string | null;
  overridden: boolean;
}

export interface KeybindingDto {
  commandId: string;
  chord?: string | null;
}

export interface ModelPricingDto {
  modelId: string;
  inputPerMTok: number;
  cachedInputPerMTok: number;
  outputPerMTok: number;
}

export interface PaletteDto {
  id: string;
  name: string;
  dark: boolean;
  builtIn: boolean;
  base?: string | null;
  colors: Record<string, string>;
}

export interface PaletteActiveDto {
  active?: string | null;
  defaultId: string;
  cursorBlink: boolean;
}

export interface SearchProviderDto extends RecordIdentity {
  name: string;
  providerType: string;
  endpoint: string;
  apiKeySet: boolean;
  apiKey?: string | null;
  enabled: boolean;
  isDefault: boolean;
  timeoutMs: number;
}

export interface SearchSettingsDto {
  enabled: boolean;
  allowFallback: boolean;
  providers: SearchProviderDto[];
  providerTypes: string[];
}

export interface CloudStatus {
  state: string;
  stateName: string;
  stateKey: string;
  stateLabel: string;
  reason: string;
  reasonCode: string;
  serverUrl: string;
  machineId: string;
  machineName: string;
  accountEmail: string;
  allowRemoteToolApproval: boolean;
  hostedHere: boolean;
  connectionId: string;
  connectedUtc?: string | null;
  latencyMs?: string | number | null;
  retryInSeconds?: string | number | null;
}

export interface CloudLoginRequest {
  email: string;
  password: string;
  serverUrl?: string;
  machineName?: string;
}

export interface SettingsFieldInfo {
  path: string;
  section: string;
  type: string;
  applyMode: string;
  restartRequired: boolean;
  pendingRestart: boolean;
  secret: boolean;
  secretSet?: boolean | null;
  value?: unknown;
  default?: unknown;
  minimum?: number | null;
  maximum?: number | null;
  allowedValues: string[];
  format: string;
  environmentVariable?: string | null;
  envOverridden: boolean;
  description: string;
}

export interface SettingsFieldsResponse {
  fields: SettingsFieldInfo[];
  restartAvailable: boolean;
  pendingRestart: string[];
}

export interface SettingsUpdateResponse extends SettingsFieldsResponse {
  changed: string[];
  restartRequired: string[];
}

export interface RestartResponse {
  accepted: boolean;
  pendingRestart: string[];
}

export interface OverviewNotice {
  level: string;
  text: string;
}

export interface ExternalServiceDto {
  kind: string;
  name: string;
  url: string;
  credentials?: string | null;
}

export interface SessionSummary {
  id: string;
  title: string;
  endpointName: string;
  model: string;
  createdUtc: string;
  updatedUtc: string;
  messageCount: number;
  workingDirectory: string;
}

export interface OverviewDto {
  version: string;
  configDir: string;
  uptime: string;
  authEnabled: boolean;
  endpoints: number;
  defaultEndpoint?: string | null;
  defaultAdapter?: string | null;
  defaultModel?: string | null;
  mcpServers: number;
  prompts: number;
  activePrompt?: string | null;
  subagents: number;
  skillsTotal: number;
  skillsEnabled: number;
  skillsInvalid: number;
  hooks: number;
  commands: number;
  keybindings: number;
  sessions: number;
  totalMessages: number;
  recentSessions: SessionSummary[];
  notices: OverviewNotice[];
  observability: { enabled: boolean; serviceName: string; otlpEndpoint?: string | null; services: ExternalServiceDto[] };
}

export interface RequestHistoryEntry {
  id: string;
  requestId: string;
  method: string;
  path: string;
  query: string;
  statusCode: number;
  durationMs: number;
  requestBytes: number;
  responseBytes: number;
  sourceIp: string;
  userAgent: string;
  authScheme: string;
  isRelayed: boolean;
  requestHeaders?: Record<string, string> | null;
  responseHeaders?: Record<string, string> | null;
  requestBody?: string | null;
  responseBody?: string | null;
  requestBodyTruncated: boolean;
  responseBodyTruncated: boolean;
  bodiesExcluded: boolean;
  createdUtc: string;
}

export interface RequestHistoryBucket {
  bucketStartUtc: string;
  bucketEndUtc: string;
  successCount: number;
  failureCount: number;
  averageDurationMs: number;
}

export interface RequestHistorySummary {
  fromUtc: string;
  toUtc: string;
  bucketMinutes: number;
  totalCount: number;
  totalSuccess: number;
  totalFailure: number;
  averageDurationMs: number;
  buckets: RequestHistoryBucket[];
}

export interface AuditRecord {
  id: string;
  eventType: string;
  result: string;
  reason: string;
  requestId: string;
  traceId: string;
  principal: string;
  authScheme: string;
  isRelayed: boolean;
  method: string;
  path: string;
  sourceIp: string;
  statusCode: number;
  resource: string;
  detail: string;
  createdUtc: string;
}

export interface DeletedCountResponse {
  deletedCount: number;
}

export interface RunSummaryDto {
  runId: string;
  sessionId: string;
  endpointName: string;
  model: string;
  status: string;
  isTerminal: boolean;
  startedUtc: string;
  completedUtc?: string | null;
  pendingApprovalCount: number;
  pendingQuestionCount: number;
}

export interface RunTaskDto {
  id: string;
  title: string;
  status: string;
}

export interface RunStateReply extends RunSummaryDto {
  iterationsCompleted: number;
  toolCallCount: number;
  errorCount: number;
  inputTokens: number;
  outputTokens: number;
  totalTokens: number;
  finalEstimatedTokens: number;
  currentToolName?: string | null;
  lastError?: string | null;
  totalTaskCount: number;
  completedTaskCount: number;
  tasks: RunTaskDto[];
}
