/**
 * Wire types shared between the extension and the local mux server's REST/SSE surface. These mirror the
 * server DTOs under `Mux.Server/Models`; only the fields the extension reads are declared.
 */

/** A configured endpoint, as returned by `GET /v3.0/api/endpoints`. */
export interface EndpointSummary {
    Name: string;
    AdapterType: string;
    BaseUrl?: string | null;
    Model: string;
    IsDefault: boolean;
}

/** A custom header on an endpoint (secrets blanked on read, with a set flag). */
export interface EndpointHeader {
    Key: string;
    Value: string;
    ValueSet?: boolean;
}

/** A full, editable endpoint as returned by `GET /v3.0/api/endpoints/detail` (secrets masked). */
export interface EndpointDetail {
    /** Stable endpoint id (`ep_` prefix). Sent back on save so a rename keeps the stored secrets. */
    Id?: string | null;
    Name: string;
    AdapterType: string;
    BaseUrl?: string | null;
    Model: string;
    IsDefault: boolean;
    MaxTokens?: number;
    Temperature?: number;
    ContextWindow?: number;
    TimeoutMs?: number;
    AutoApproveTools?: boolean;
    ToolAutoApproveSeconds?: number | null;
    ShowThinking?: boolean;
    ApiKey?: string;
    ApiKeySet?: boolean;
    /** How the API key is presented for the OpenAI-family adapters: 'bearer' (default), 'header', or 'query'. */
    AuthPlacement?: string;
    /** Header or query-string parameter name that carries the API key for header/query placement. */
    AuthParameterName?: string;
    /** Cloud region (vertex/bedrock). */
    Region?: string;
    /** Google Cloud project id (vertex). */
    Project?: string;
    /** Azure OpenAI api-version. */
    ApiVersion?: string;
    Headers?: EndpointHeader[];
}

/** An MCP server definition as returned by `GET /v3.0/api/mcp-servers`. */
export interface McpServer {
    /** The server-assigned id (absent until saved). */
    Id?: string;
    Name: string;
    Transport?: string;
    Command?: string;
    Args?: string[];
    Env?: string[];
    Url?: string;
    McpPath?: string;
    AuthType?: string;
    AuthHeader?: string;
    AuthSecret?: string;
    AuthSecretSet?: boolean;
    [key: string]: unknown;
}

/** A prompt profile as returned by `GET /v3.0/api/prompts`. All three prompt fields are editable; a blank
 * field inherits the built-in default. */
export interface PromptProfile {
    /** The server-assigned id (absent until saved). */
    Id?: string;
    Name: string;
    IsActive: boolean;
    SystemPrompt: string;
    ToolsDisabledPrompt?: string;
    CompactionPrompt?: string;
    [key: string]: unknown;
}

/** One operational-prompt catalog entry, as returned by `GET /v3.0/api/prompts/catalog`. */
export interface PromptCatalogEntry {
    Key: string;
    Kind: string;
    Scope: string;
    DisplayName: string;
    Description: string;
    Placeholders: string[];
    Default: string;
    Effective: string;
    Overridden: boolean;
    Editable: boolean;
}

/** A request to build a model-context block, sent to `POST /v3.0/api/context/file`. Field names are
 * lower-camel; the server parses them case-insensitively against its PascalCase DTO. */
export interface FileContextRequest {
    /** The file path (for the map note and outline heuristics). */
    path: string;

    /** The full file contents. */
    content: string;

    /** Large-file mode override (`map`/`summarize`/`truncate`); omit to use the server's configured default. */
    mode?: string;

    /** The endpoint whose context window sizes the inline threshold; omit to use the default endpoint. */
    endpointName?: string;

    /** Explicit inline size gate in bytes; omit to derive it from the endpoint's context window. */
    inlineThresholdBytes?: number;

    /** Leading lines to include in a map/truncation. */
    headLines?: number;

    /** Lines per summarizer chunk. */
    summaryChunkLines?: number;
}

/** A built file-context block, as returned by `POST /v3.0/api/context/file`. */
export interface FileContextResponse {
    /** The context block text to inline (whole file, structural map, or summary). */
    Text: string;

    /** The mode actually used: `map`, `summarize`, or `truncate`. */
    Mode: string;

    /** Whether the file was small enough to be inlined whole. */
    Inlined: boolean;

    /** The number of outline entries emitted (0 when inlined or summarized). */
    OutlineEntryCount: number;

    /** Whether a summary was served from the server's cache. */
    FromCache: boolean;
}

/** A subagent definition as returned by `GET /v3.0/api/subagents`. */
export interface Subagent {
    /** The server-assigned id (absent until saved). */
    Id?: string;
    Name: string;
    Description: string;
    SystemPrompt?: string;
    EndpointName?: string | null;
    AllowedTools?: string[];
    MaxIterations?: number | null;
    [key: string]: unknown;
}

/** A skill summary as returned by `GET /v3.0/api/skills`. */
/** The result of expanding typed slash text into a skill invocation (POST /v3.0/api/skills/expand). */
export interface SkillExpansion {
    Matched: boolean;
    Skill: string;
    Arguments: string;
    Prompt: string;
    IsPlaybook: boolean;
}

/** The result of `GET /v3.0/api/files/complete`: paths matching what was typed after `@`, best first. */
export interface FileCompletion {
    WorkingDirectory: string;
    Prefix: string;
    Paths: string[];
    Mentions: string[];
}

/** The result of `POST /v3.0/api/mcp-servers/validate`. */
export interface McpValidation {
    Name: string;
    Connected: boolean;
    Method: string;
    ToolCount: number;
    Tools: string[];
    /** One-line failure cause, or null on success. */
    Error?: string | null;
    /** Diagnostic lines behind Error: URL, HTTP status, headers, response body, client error, stderr. */
    Details?: string | null;
    ElapsedMs: number;
}

export interface SkillSummary {
    Name: string;
    Title: string;
    Description: string;
    Enabled: boolean;
    Valid: boolean;
    Mutating: boolean;
    Commands: number;
    Errors: string[];
    /** The effective category (override, then SKILL.md, then inferred). */
    Category?: string;
    /** Whether Category is a per-user override from skills.json. */
    CategoryOverridden?: boolean;
    /** The category written in SKILL.md, or empty. */
    FileCategory?: string;
}

/** One category in use and how many skills it has (GET /v3.0/api/skills/categories). */
export interface SkillCategoryCount {
    Category: string;
    Count: number;
    Known: boolean;
}

/** The categories in use and the canonical ones (GET /v3.0/api/skills/categories). */
export interface SkillCategories {
    Items: SkillCategoryCount[];
    Count: number;
    Known: string[];
}

/** The masked REST sub-settings. */
export interface RestSettings {
    Enabled: boolean;
    Hostname: string;
    Port: number;
    Ssl: boolean;
    CorsAllowOrigin: string;
    ApiKeySet: boolean;
    ApiKey?: string;
}

/** The Mux Cloud block of the editable settings (the machine secret is never returned). */
export interface CloudSettings {
    Enabled: boolean;
    ServerUrl: string;
    MachineName?: string | null;
    MachineId?: string | null;
    AccountEmail?: string | null;
    MachineSecretSet: boolean;
    AllowRemoteToolApproval: boolean;
    HeartbeatSeconds: number;
    ReconnectMaxDelaySeconds: number;
    AllowInvalidCertificates: boolean;
}

/** `GET /v3.0/api/cloud/status`: the Mux Cloud tunnel status on this machine. */
export interface CloudStatus {
    /** The state name, the same as {@link StateName}. */
    State: string;
    StateName: 'Disabled' | 'Connecting' | 'Connected' | 'Reconnecting' | 'SignedOut' | 'Revoked' | string;
    /**
     * What users see as the state: `not_signed_in`, `off`, `connecting`, `connected`, `reconnecting`, `signed_out`,
     * or `removed`. Absent on hubs older than this field; fall back to {@link StateName}.
     */
    StateKey?: string;
    /** English label for {@link StateKey}, for example `Not signed in`. */
    StateLabel?: string;
    /** Why the connection is in this state (English, with detail), or empty. */
    Reason: string;
    /**
     * Stable code for {@link Reason} (`not_signed_in`, `turned_off`, `agent_not_running`, `another_process`,
     * `not_hosted_here`, `clock_skew`, `credential_rejected`, `removed`, `upgrade_required`, `unreachable`,
     * `connection_dropped`, `heartbeat_timeout`, `replaced`, `server_restarting`, `rate_limited`,
     * `handshake_rejected`), or empty. Show the translated sentence for a known code, else {@link Reason}.
     */
    ReasonCode?: string;
    ServerUrl: string;
    MachineId: string;
    MachineName: string;
    AccountEmail: string;
    AllowRemoteToolApproval: boolean;
    HostedHere: boolean;
    ConnectionId: string;
    ConnectedUtc?: string | null;
    LatencyMs?: number | null;
    RetryInSeconds?: number | null;
}

/** The editable settings object as returned by `GET /v3.0/api/settings`. */
export interface MuxServerSettings {
    DefaultApprovalPolicy: string;
    ToolAutoApproveSeconds: number;
    MaxAgentIterations: number;
    MaxConcurrency: number;
    ToolTimeoutMs: number;
    ProcessTimeoutMs: number;
    AutoCompactEnabled: boolean;
    CompactionStrategy: string;
    CompactionPreserveTurns: number;
    ContextWarningThresholdPercent: number;
    SkillsEnabled: boolean;
    TaskPlanningEnabled: boolean;
    TaskParallelismEnabled: boolean;
    /** Whether the first-run setup wizard has been completed or dismissed on this machine. */
    SetupCompleted: boolean;
    IgnoreCertErrors: boolean;
    ShowBoundaryLines: boolean;
    DefaultEnqueueBehavior: string;
    Rest: RestSettings;
    Cloud?: CloudSettings;
    [key: string]: unknown;
}

/** A min/avg/p95/p99/max distribution, used for latency/TTFT/streaming/throughput. */
export interface UsageDistribution {
    Min: number;
    Avg: number;
    P95: number;
    P99: number;
    Max: number;
    Count: number;
}

/** Aggregate usage metrics from `GET /v3.0/api/usage/summary`. */
export interface UsageMetrics {
    Calls: number;
    Errors: number;
    ErrorRate: number;
    InputTokens: number;
    CachedTokens: number;
    OutputTokens: number;
    TotalTokens: number;
    CostUsd: number;
    AvgTtftMs: number;
    AvgTotalMs: number;
    AvgStreamMs: number;
    AvgTokensPerSec: number;
    TotalMsDist?: UsageDistribution;
    TtftMsDist?: UsageDistribution;
    StreamMsDist?: UsageDistribution;
    ThroughputDist?: UsageDistribution;
    [key: string]: unknown;
}

/** The usage summary response. */
export interface UsageSummary {
    FromUnixMs: number;
    ToUnixMs: number;
    Metrics: UsageMetrics;
}

/** One time bucket in a usage timeseries. */
export interface UsageBucket {
    BucketStartUnixMs: number;
    Metrics: UsageMetrics;
}

/**
 * The clock-aligned grid of `GET /v3.0/api/usage/heatmap`, shared by every mux surface. `Columns` are the x-axis and
 * `Rows` the y-axis; cell index i is row-major in display order (row x Columns + column). Time runs left to right:
 * each column is one period in the viewer's local time (at `UtcOffsetMinutes`, east positive) and each row one step
 * within it; the month is a calendar of 14 half-day columns x 5 or 6 Monday-start week rows. Every cell's start and
 * out-of-window flag come from the server. Changed in 1.7.0: the axes were transposed, and `RowMs`, `RowUnit`, and
 * `RowStartsUnixMs` were replaced by `ColumnUnit`, `RowTimesUnixMs`, `ColumnTimesUnixMs`, `ColumnLabelAnchors`,
 * `CellStartsUnixMs`, and `OutsideWindow`.
 */
export interface UsageHeatmapLayout {
    Range: string;
    NowUnixMs: number;
    UtcOffsetMinutes: number;
    FromUnixMs: number;
    /** The start of the range's window; earlier cells (the month's and year's first week) are outside it. */
    WindowFromUnixMs: number;
    ToUnixMs: number;
    BucketMs: number;
    /** The y-axis count, top to bottom. */
    Rows: number;
    /** The x-axis count, left to right (oldest first). */
    Columns: number;
    /** Consecutive columns sharing one label: 2 for `halfday` (a weekday's AM and PM), else 1. */
    ColumnGroup: number;
    CellCount: number;
    /** Column (x) label format: `minuteofhour`, `hour`, `time`, `datetime`, `weekdate`, `halfday`, `date`, `month`, or `fulldate`. */
    ColumnKind: string;
    /** Row (y) label format: `minute`, `minuteofhour`, `hours`, `clock`, `weekday`, `week`, or `weeks`. */
    RowKind: string;
    /** What a column is, for the x caption: `5m`, `1h`, `1d`, `halfday`, `1w`, `month`, or `period`. */
    ColumnUnit: string;
    /** The instant each column's label describes. */
    ColumnTimesUnixMs: number[];
    /** The instant each row's label describes (its cell in the first column). */
    RowTimesUnixMs: number[];
    ColumnLabels: string[];
    RowLabels: string[];
    /** The columns that may carry a label, ascending (thin them so labels never collide). */
    ColumnLabelAnchors: number[];
    /** Each cell's start in display order. */
    CellStartsUnixMs: number[];
    /** Whether each cell, in display order, is outside the window (future, or before `WindowFromUnixMs`). */
    OutsideWindow: boolean[];
    Caption: string;
}

/** `GET /v3.0/api/usage/heatmap`: the layout and one value per cell, in display order (row-major). */
export interface UsageHeatmap {
    Layout: UsageHeatmapLayout;
    TotalTokens: number[];
    Calls: number[];
}

/** One series of `GET /v3.0/api/usage/timeseries/split`: a dimension value's buckets, aligned with the timeseries. */
export interface UsageSeries {
    Key: string;
    IsOther: boolean;
    Buckets: UsageBucket[];
}

/** One error code and its count from `GET /v3.0/api/usage/errors`. */
export interface UsageErrorCount {
    ErrorCode: string;
    Count: number;
}

/** One row of `GET /v3.0/api/usage/breakdown`: a dimension value's totals over the window. */
export interface UsageBreakdownRow {
    Dimension: string;
    Value: string;
    Metrics: UsageMetrics;
}

/** One raw call from `GET /v3.0/api/usage/events`. */
export interface UsageEventRow {
    Id: number;
    TimestampUnixMs: number;
    CallKind: string;
    EndpointName: string;
    Model: string;
    InputTokens: number;
    CachedTokens: number;
    OutputTokens: number;
    TotalTokens: number;
    TimeToFirstTokenMs?: number | null;
    TotalMs?: number | null;
    Success: boolean;
    ErrorCode?: string | null;
    CostUsd: number;
    /** The reasoning-effort wire value actually sent to the provider, or null when none was sent. */
    AppliedReasoningEffort?: string | null;
    [key: string]: unknown;
}

/** A page of raw calls from `GET /v3.0/api/usage/events`, newest first. */
export interface UsageEventPage {
    Items: UsageEventRow[];
    TotalCount: number;
    PageNumber: number;
    PageSize: number;
}

/** Distinct endpoints/models for usage filter controls, from `GET /v3.0/api/usage/filters`. */
export interface UsageFilters {
    Enabled: boolean;
    Endpoints: string[];
    Models: string[];
}

/** A key/value session tag on the wire. */
export interface SessionTagDto {
    Key: string;
    Value: string;
}

/** A persisted session summary, as returned by `GET /v3.0/api/sessions`. */
export interface SessionSummary {
    Id: string;
    Title: string;
    EndpointName: string;
    Model: string;
    CreatedUtc: string;
    UpdatedUtc: string;
    MessageCount: number;
    Labels?: string[];
    Tags?: SessionTagDto[];
}

/** The label/tag edit body for `POST /v3.0/api/sessions/{id}/metadata`. */
export interface SessionMetadataPatch {
    AddLabels?: string[];
    RemoveLabels?: string[];
    SetTags?: SessionTagDto[];
    RemoveTagKeys?: string[];
}

/** A tool call carried on a persisted message. */
export interface ToolCallDto {
    Id: string;
    Name: string;
    Arguments: string;
    ThoughtSignature?: string | null;
}

/** One message in a session's transcript, as returned by `GET /v3.0/api/sessions/detail`. */
export interface ChatMessageDto {
    DisplayOnly?: boolean;
    Role: string;
    Content: string;
    Reasoning?: string | null;
    /** Opaque continuation state, retained but never rendered. */
    ProviderState?: unknown;
    ToolCalls?: ToolCallDto[] | null;
    ToolCallId?: string | null;
}

/** The full transcript of a session, as returned by `GET /v3.0/api/sessions/detail`. */
export interface SessionDetail {
    Id: string;
    Title: string;
    EndpointName: string;
    Model: string;
    Messages: ChatMessageDto[];
}

/** The health/readiness response, including the API contract version the extension negotiates against. */
export interface HealthResponse {
    Status: string;
    Product: string;
    Version: string;
    /** The REST API version (3 for the `/v3.0` paths). */
    ApiVersion: number;
    /** Optional capabilities the server offers. */
    Features?: string[];
    Pid: number;
}

/** Undo/redo availability for a working directory, from `GET /v3.0/api/checkpoints`. */
export interface CheckpointStatus {
    WorkingDirectory: string;
    IsRepository: boolean;
    CanUndo: boolean;
    CanRedo: boolean;
}

/** The result of an undo or redo, from `POST /v3.0/api/checkpoints/undo|redo`. */
export interface CheckpointActionResult {
    Restored: boolean;
    Label?: string | null;
    CanUndo: boolean;
    CanRedo: boolean;
}

/** The request body for `POST /v3.0/api/chat/stream`. */
export interface ChatStreamRequest {
    endpoint: string;
    id?: string;
    workingDirectory?: string;
    messages: Array<{ role: string; content: string }>;
}

/** Per-turn statistics carried on the terminal `turn_completed` event. */
export interface ChatStats {
    TtftMs: number;
    StreamingMs: number;
    TotalMs: number;
    InputTokens: number;
    OutputTokens: number;
    TotalTokens: number;
}

/** The terminal `turn_completed` payload of a streamed run, as the chat view consumes it. */
export interface ChatDone {
    Id: string;
    Content: string;
    Model: string;
    Stats: ChatStats;
}

/** The run/session announcement streamed first, as `run_accepted`, so the client can address the run (cancel, subscribe). */
export interface ChatRunEvent {
    RunId: string;
    SessionId: string;
}

/** A tool lifecycle event, from `tool_call_proposed` (running) or `tool_call_completed` (ok or fail). */
export interface ChatToolEvent {
    Id: string;
    Name: string;
    Status: string;
    ElapsedMs: number;
}

/** An approval prompt streamed as `approval_requested` when the server runs with `--allow-tools`. */
export interface ChatApprovalRequest {
    ToolAutoApproveSeconds?: number;
    RunId: string;
    ToolCallId: string;
    Name: string;
    Arguments: string;
}

/**
 * A streamed run event as the chat view consumes it. {@link toStreamEvent} maps the server's events onto these:
 * `run_accepted` to `run`, `assistant_text` to `token`, `assistant_thinking` to `thinking`, `tool_call_proposed` and
 * `tool_call_completed` to `tool`, `approval_requested` to `approval`, `turn_completed` to `done`, `run_canceled` to
 * `canceled`, and the terminal `error` to `error`.
 */
export type StreamEvent =
    | { event: 'run'; data: ChatRunEvent }
    | { event: 'token'; data: string }
    | { event: 'thinking'; data: string }
    | { event: 'tool'; data: ChatToolEvent }
    | { event: 'approval'; data: ChatApprovalRequest }
    | { event: 'done'; data: ChatDone }
    | { event: 'canceled'; data: ChatRunEvent }
    | { event: 'error'; data: string };

/** The models an endpoint's backend advertises, from `GET /v3.0/api/endpoints/models`. */
export interface EndpointModels {
    Name: string;
    AdapterType: string;
    ConfiguredModel: string;
    Success: boolean;
    Models: string[];
    ErrorCode?: string | null;
    ErrorMessage?: string | null;
}
