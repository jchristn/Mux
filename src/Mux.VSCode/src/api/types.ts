/**
 * The server types the extension reads, named as the extension has always named them. Every wire shape comes from the
 * typed `/v3.0` client in `@mux/sdk/rest` (generated from the server's OpenAPI document), so there is one definition
 * of each DTO across mux's TypeScript clients. Only the chat view's own render payloads are declared here.
 */

import type * as sdk from '@mux/sdk/rest';

/** A configured endpoint, as returned by `GET /v3.0/api/endpoints`. */
export type EndpointSummary = sdk.EndpointDto;

/** A full, editable endpoint (secrets masked), as returned by `GET /v3.0/api/endpoints`. */
export type EndpointDetail = sdk.EndpointDto;

/** One custom header of an endpoint (values masked). */
export type EndpointHeader = sdk.HeaderDto;

/** An MCP server (secrets masked). */
export type McpServer = sdk.McpServerDto;

/** A prompt profile. */
export type PromptProfile = sdk.PromptProfileDto;

/** One operational-prompt catalog entry, as returned by `GET /v3.0/api/prompt-catalog`. */
export type PromptCatalogEntry = sdk.PromptCatalogEntryDto;

/** The body of `POST /v3.0/api/context/file`. */
export type FileContextRequest = sdk.RequestBody<sdk.FileContextRequestDto>;

/** The answer of `POST /v3.0/api/context/file`. */
export type FileContextResponse = sdk.FileContextResponseDto;

/** A subagent. */
export type Subagent = sdk.SubagentDto;

/** The answer of `POST /v3.0/api/skills/expand`. */
export type SkillExpansion = sdk.SkillExpandResponseDto;

/** The answer of `GET /v3.0/api/files/complete`. */
export type FileCompletion = sdk.FileCompletionDto;

/** The answer of `POST /v3.0/api/mcp-servers/{id}/validate`. */
export type McpValidation = sdk.McpValidateResponseDto;

/** An installed skill. */
export type SkillSummary = sdk.SkillDto;

/** One skill category and how many skills use it (`GET /v3.0/api/skill-categories`). */
export type SkillCategoryCount = sdk.SkillCategoryCount;

/** The categories in use and the canonical ones, gathered from `GET /v3.0/api/skill-categories`. */
export interface SkillCategories {
    /** The categories at least one skill uses. */
    items: SkillCategoryCount[];

    /** How many categories are in use. */
    count: number;

    /** The canonical categories, in order. */
    known: string[];
}

/** The `rest` section of the settings. */
export type RestSettings = sdk.RestSettingsDto;

/** The `cloud` section of the settings. */
export type CloudSettings = sdk.CloudSettingsDto;

/** This machine's Mux Cloud connection status. */
export type CloudStatus = sdk.CloudStatus;

/** The editable server settings (secrets masked), as returned by `GET /v3.0/api/settings`. */
export type MuxServerSettings = sdk.SettingsDto;

/** A latency or throughput distribution. */
export type UsageDistribution = sdk.UsageDistribution;

/** Aggregate usage metrics. */
export type UsageMetrics = sdk.UsageMetrics;

/** The answer of `GET /v3.0/api/usage/summary` (the server always sends `metrics`). */
export type UsageSummary = sdk.UsageSummary & { metrics: UsageMetrics };

/** One bucket of a usage time series (the server always sends `metrics`). */
export type UsageBucket = sdk.UsageBucket & { metrics: UsageMetrics };

/** The grid of a usage heatmap. */
export type UsageHeatmapLayout = sdk.UsageHeatmapLayout;

/** The answer of `GET /v3.0/api/usage/heatmap` (the server always sends `layout`). */
export type UsageHeatmap = sdk.UsageHeatmap & { layout: UsageHeatmapLayout };

/** One series of `GET /v3.0/api/usage/timeseries/split`. */
export type UsageSeries = sdk.UsageSeries & { buckets: UsageBucket[] };

/** Failed calls sharing an error code. */
export type UsageErrorCount = sdk.UsageErrorCount;

/** One row of `GET /v3.0/api/usage/breakdown` (the server always sends `metrics`). */
export type UsageBreakdownRow = sdk.UsageBreakdownRow & { metrics: UsageMetrics };

/** One recorded model call, as listed by `GET /v3.0/api/usage/events`. */
export type UsageEventRow = sdk.UsageEventRow;

/** One page of `GET /v3.0/api/usage/events`. */
export type UsageEventPage = sdk.Page<sdk.UsageEventRow>;

/** The answer of `GET /v3.0/api/usage/filters`. */
export type UsageFilters = sdk.UsageFiltersDto;

/** A key/value session tag. */
export type SessionTagDto = sdk.SessionTagDto;

/** A saved conversation's summary. */
export type SessionSummary = sdk.SessionSummary;

/** The body of `PUT /v3.0/api/sessions/{id}/metadata`. */
export type SessionMetadataPatch = sdk.RequestBody<sdk.SessionMetadataPatch>;

/** A tool call an assistant message requested. */
export type ToolCallDto = sdk.ChatToolCallDto;

/** One message of a saved conversation. */
export type ChatMessageDto = sdk.ChatMessageDto;

/** A message the chat view keeps in its history and sends back with the next turn. */
export type HistoryMessage = sdk.RequestBody<sdk.ChatMessageDto> & { role: string; content: string };

/** A saved conversation with its transcript, as returned by `GET /v3.0/api/sessions/{id}`. */
export type SessionDetail = sdk.SessionDetailDto;

/** The answer of `POST /v3.0/api/sessions/{id}/retry`: the prompt to run again and the shorter conversation. */
export type SessionRetryResult = sdk.SessionRetryResult;

/** The answer of `GET /v3.0/api/health`. */
export type HealthResponse = sdk.HealthResponse;

/** The answer of `GET /v3.0/api/checkpoints`. */
export type CheckpointStatus = sdk.CheckpointStatus;

/** The answer of `POST /v3.0/api/checkpoints/undo` and `/redo`. */
export type CheckpointActionResult = sdk.CheckpointActionResult;

/** The body of `POST /v3.0/api/chat/stream`. */
export type ChatStreamRequest = sdk.RequestBody<sdk.ChatRequest>;

/** Per-turn statistics carried on the terminal `turn_completed` event. */
export type ChatStats = sdk.ChatStats;

/** The models an endpoint's backend advertises, from `GET /v3.0/api/endpoints/{id}/models`. */
export type EndpointModels = sdk.EndpointModelsDto;

/** One approval rule (`GET /v3.0/api/settings/approval-rules`). */
export type ApprovalRule = sdk.ApprovalRuleDto;

/** The user's and the project's approval rules. */
export type ApprovalRules = sdk.ApprovalRulesDto;

/**
 * An answer to an approval prompt: `y`, `always` (the rest of the run), `always-tool` or `always-pattern[:<glob>]`
 * (approve and save an allow rule on the machine), or `n`.
 */
export type ApprovalDecision = 'y' | 'always' | 'always-tool' | 'always-pattern' | `always-pattern:${string}` | 'n';

/** A tool row the chat view renders, from `tool_call_proposed` (running) or `tool_call_completed` (ok or fail). */
export interface ChatToolEvent {
    /** The tool call id. */
    id: string;

    /** The tool name. */
    name: string;

    /** `running`, `ok`, or `fail`. */
    status: string;

    /** Elapsed milliseconds, 0 while running. */
    elapsedMs: number;
}

/** An approval prompt the chat view renders, from `approval_requested`. */
export interface ChatApprovalRequest {
    /** Seconds the view counts down before approving on the user's behalf; 0 or absent means no countdown. */
    toolAutoApproveSeconds?: number;

    /** The run waiting for the decision. */
    runId: string;

    /** The tool call to decide. */
    toolCallId: string;

    /** The tool name. */
    name: string;

    /** The tool arguments as text. */
    arguments: string;

    /** The approval-rule pattern "always allow this pattern" saves; absent when the tool has none (MCP tools). */
    suggestedPattern?: string;

    /** The approval rule that asked for this prompt, for example `#2 ask read_file ".env*" (user)`; absent when none did. */
    matchedRule?: string;
}
