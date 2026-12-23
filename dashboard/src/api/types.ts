/**
 * Wire types for the mux `/v3.0` REST API, re-exported from `@mux/sdk` (generated from the server's OpenAPI document,
 * camelCase as the server sends them), plus the few names the dashboard gives request bodies.
 */
import type {
  ChatMessageDto,
  ChatRequest,
  EndpointPatchRequest,
  RequestBody,
  SearchProviderDto,
  UsageBreakdownRow as SdkUsageBreakdownRow,
  UsageBucket as SdkUsageBucket,
  UsageHeatmap as SdkUsageHeatmap,
  UsageHeatmapLayout,
  UsageMetrics as SdkUsageMetrics,
  UsageSeries as SdkUsageSeries,
  UsageSummary as SdkUsageSummary,
} from '@mux/sdk/rest';

export type {
  ApprovalRuleDto,
  ApprovalRulesDto,
  LimitsSettings,
  RoutingCondition,
  RoutingProfile,
  RoutingRule,
  RoutingSettingsDto,
  AuditRecord,
  AuthContextDto,
  ChatCapabilities,
  ChatMessageDto,
  ChatRequest,
  ChatStats,
  ChatToolCallDto,
  CloudLoginRequestDto,
  CloudStatus,
  CustomCommandDto,
  DeletedCountResponse,
  EndpointDto,
  EndpointModelsDto,
  EndpointPatchRequest,
  FieldError,
  HeaderDto,
  HealthResponse,
  HookDto,
  KeybindingCommandDto,
  KeybindingDto,
  McpImportCandidateDto,
  McpImportCandidatesResponseDto,
  McpImportRequestDto,
  McpImportResponseDto,
  McpImportSecret,
  McpImportSourceReport,
  McpServerDto,
  McpValidateResponseDto,
  MemoryDto,
  MemorySaveRequestDto,
  MemorySettingsDto,
  MemoryUpdateRequest,
  ModelLoadReply,
  ModelPricingDto,
  PricingProviderSummary,
  PricingRefreshResult,
  PricingSourceStatus,
  OverviewDto,
  OverviewNotice,
  PaletteActiveDto,
  PaletteDto,
  ProcessDto,
  ProcessOutputDto,
  PromptCatalogEntryDto,
  PromptProfileDto,
  RequestBody,
  RequestHistoryBucket,
  RequestHistoryEntry,
  RequestHistorySummary,
  RunStateReply,
  RunSummaryDto,
  RunTaskDto,
  SearchProviderDto,
  SearchSettingsDto,
  SessionDetailDto,
  SessionMetadataPatch,
  SessionRetryRequest,
  SessionRetryResult,
  SessionSaveRequest,
  SessionSummary,
  SessionTagDto,
  SettingsFieldInfo,
  SettingsFieldsResponse,
  SettingsUpdateResponse,
  SkillCategoryCount,
  SkillDto,
  SkillPackDto,
  SkillPackResultDto,
  SkillPackSkillDto,
  SubagentDto,
  UpdateCheckResult,
  UsageDistribution,
  UsageErrorCount,
  UsageEventRow,
  UsageFiltersDto,
  UsageHeatmapLayout,
  WorktreeDto,
} from '@mux/sdk/rest';

/** The body of `PATCH /v3.0/api/endpoints/{id}`: only the fields to change. */
export type EndpointPatch = RequestBody<EndpointPatchRequest>;

/** A transcript message as the chat page keeps and resends it (the server fills what a sent message leaves out). */
export type ChatMessage = RequestBody<ChatMessageDto>;

/** The body of `POST /v3.0/api/chat/stream`. */
export type ChatStreamRequest = RequestBody<ChatRequest>;

/** The fields a search provider form sends; `apiKey` blank or null keeps the stored key. */
export type SearchProviderInput = Omit<RequestBody<SearchProviderDto>, 'id' | 'revision' | 'apiKeySet'>;

/** Where a memory lives: the current project, or every project. */
export type MemoryScope = 'project' | 'global';

// `@mux/sdk` types a referenced nested record as optional until OpenApiBuilders can mark it required (P5.4). The usage
// routes always send these, so the usage pages use the complete shapes; `usageData` narrows an answer to them.

/** Totals and distributions for a window or a bucket, every distribution present. */
export type UsageMetrics = Required<SdkUsageMetrics>;

/** One time bucket. */
export type UsageBucket = Omit<SdkUsageBucket, 'metrics'> & { metrics: UsageMetrics };

/** One value of a split dimension over time. */
export type UsageSeries = Omit<SdkUsageSeries, 'buckets'> & { buckets: UsageBucket[] };

/** One value of a breakdown dimension. */
export type UsageBreakdownRow = Omit<SdkUsageBreakdownRow, 'metrics'> & { metrics: UsageMetrics };

/** Totals for the whole window. */
export type UsageSummary = Omit<SdkUsageSummary, 'metrics'> & { metrics: UsageMetrics };

/** The heatmap with its layout. */
export type UsageHeatmap = Omit<SdkUsageHeatmap, 'layout'> & { layout: UsageHeatmapLayout };
