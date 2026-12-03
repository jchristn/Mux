namespace Mux.Server.Models
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// Health/status response for <c>GET /v3.0/api/health</c>.
    /// </summary>
    public class HealthResponse
    {
        /// <summary>Fixed status literal.</summary>
        public string Status { get; set; } = "healthy";

        /// <summary>Product name.</summary>
        public string Product { get; set; } = "mux";

        /// <summary>Product version.</summary>
        public string Version { get; set; } = string.Empty;

        /// <summary>
        /// The API contract version clients negotiate against. Bumped when a breaking change lands in the
        /// REST/SSE surface so a client (for example the VS Code extension) can refuse an incompatible server
        /// instead of failing mid-run. Independent of the product version.
        /// </summary>
        public string ContractVersion { get; set; } = "1.0";

        /// <summary>Process id hosting the server.</summary>
        public int Pid { get; set; } = 0;

        /// <summary>UTC time the server started.</summary>
        public DateTime StartedUtc { get; set; } = DateTime.UtcNow;

        /// <summary>Server uptime, formatted d.hh:mm:ss.</summary>
        public string Uptime { get; set; } = string.Empty;

        /// <summary>UTC time this response was produced.</summary>
        public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;
    }

    /// <summary>
    /// A configured endpoint, projected for the API (never carries secrets).
    /// </summary>
    public class EndpointSummary
    {
        /// <summary>Endpoint name.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>Adapter type (kebab-case).</summary>
        public string AdapterType { get; set; } = string.Empty;

        /// <summary>Base URL, if set.</summary>
        public string? BaseUrl { get; set; } = null;

        /// <summary>Model identifier.</summary>
        public string Model { get; set; } = string.Empty;

        /// <summary>Whether this endpoint is the configured default.</summary>
        public bool IsDefault { get; set; } = false;
    }

    /// <summary>
    /// A persisted session, projected for the API.
    /// </summary>
    public class SessionSummary
    {
        /// <summary>Session id.</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>Session title.</summary>
        public string Title { get; set; } = string.Empty;

        /// <summary>Endpoint name captured with the session.</summary>
        public string EndpointName { get; set; } = string.Empty;

        /// <summary>Model captured with the session.</summary>
        public string Model { get; set; } = string.Empty;

        /// <summary>UTC creation time.</summary>
        public DateTime CreatedUtc { get; set; } = DateTime.MinValue;

        /// <summary>UTC last-updated time.</summary>
        public DateTime UpdatedUtc { get; set; } = DateTime.MinValue;

        /// <summary>Number of messages in the session's focused conversation.</summary>
        public int MessageCount { get; set; } = 0;

        /// <summary>The working directory the session's tools run in (empty when none was recorded).</summary>
        public string WorkingDirectory { get; set; } = string.Empty;

        /// <summary>The session's freeform labels.</summary>
        public List<string> Labels { get; set; } = new List<string>();

        /// <summary>The session's key/value tags.</summary>
        public List<SessionTagDto> Tags { get; set; } = new List<SessionTagDto>();
    }

    /// <summary>
    /// A key/value session tag on the wire.
    /// </summary>
    public class SessionTagDto
    {
        /// <summary>The normalized tag key.</summary>
        public string Key { get; set; } = string.Empty;

        /// <summary>The tag value.</summary>
        public string Value { get; set; } = string.Empty;
    }

    /// <summary>
    /// Request body for <c>PATCH /v3.0/api/sessions/{id}/metadata</c>: incremental label/tag edits applied to
    /// an existing session. All fields are optional; each is applied in order (adds/sets before removals).
    /// </summary>
    public class SessionMetadataPatch
    {
        /// <summary>Labels to add (normalized; deduped case-insensitively).</summary>
        public List<string>? AddLabels { get; set; }

        /// <summary>Labels to remove.</summary>
        public List<string>? RemoveLabels { get; set; }

        /// <summary>Tags to set/upsert by key.</summary>
        public List<SessionTagDto>? SetTags { get; set; }

        /// <summary>Tag keys to remove.</summary>
        public List<string>? RemoveTagKeys { get; set; }
    }

    /// <summary>The Home/Overview aggregate: counts, the default endpoint, environment facts, recent sessions, and derived notices. Computed from config files, health, and the session store — no telemetry or database.</summary>
    public class OverviewDto
    {
        /// <summary>Product version.</summary>
        public string Version { get; set; } = string.Empty;

        /// <summary>Active configuration directory.</summary>
        public string ConfigDir { get; set; } = string.Empty;

        /// <summary>Server uptime, formatted.</summary>
        public string Uptime { get; set; } = string.Empty;

        /// <summary>Whether the REST API requires an API key.</summary>
        public bool AuthEnabled { get; set; }

        /// <summary>Configured endpoint count.</summary>
        public int Endpoints { get; set; }

        /// <summary>The default endpoint's name, or null.</summary>
        public string? DefaultEndpoint { get; set; }

        /// <summary>The default endpoint's adapter type, or null.</summary>
        public string? DefaultAdapter { get; set; }

        /// <summary>The default endpoint's model, or null.</summary>
        public string? DefaultModel { get; set; }

        /// <summary>Configured MCP server count.</summary>
        public int McpServers { get; set; }

        /// <summary>Prompt profile count.</summary>
        public int Prompts { get; set; }

        /// <summary>The active prompt profile name, or null.</summary>
        public string? ActivePrompt { get; set; }

        /// <summary>Subagent count.</summary>
        public int Subagents { get; set; }

        /// <summary>Total skills discovered.</summary>
        public int SkillsTotal { get; set; }

        /// <summary>Enabled skills.</summary>
        public int SkillsEnabled { get; set; }

        /// <summary>Skills that fail validation.</summary>
        public int SkillsInvalid { get; set; }

        /// <summary>Event hook count.</summary>
        public int Hooks { get; set; }

        /// <summary>Custom command count.</summary>
        public int Commands { get; set; }

        /// <summary>Keybinding override count.</summary>
        public int Keybindings { get; set; }

        /// <summary>Saved session count.</summary>
        public int Sessions { get; set; }

        /// <summary>Total messages across all saved sessions.</summary>
        public int TotalMessages { get; set; }

        /// <summary>The most recently updated sessions.</summary>
        public List<SessionSummary> RecentSessions { get; set; } = new List<SessionSummary>();

        /// <summary>Derived, human-readable next-step and health notices.</summary>
        public List<OverviewNotice> Notices { get; set; } = new List<OverviewNotice>();

        /// <summary>OpenTelemetry export status and the bundled observability tools (External Services card).</summary>
        public OverviewObservabilityDto Observability { get; set; } = new OverviewObservabilityDto();
    }

    /// <summary>A derived notice on the overview: a severity plus a short message.</summary>
    public class OverviewNotice
    {
        /// <summary>Severity: info, warning, or success.</summary>
        public string Level { get; set; } = "info";

        /// <summary>The message text.</summary>
        public string Text { get; set; } = string.Empty;

        /// <summary>Create a notice.</summary>
        /// <param name="level">Severity.</param>
        /// <param name="text">Message.</param>
        public OverviewNotice(string level, string text) { Level = level; Text = text; }
    }

    /// <summary>
    /// The undo/redo availability for a working directory, from <c>GET /v3.0/api/checkpoints</c>.
    /// </summary>
    public class CheckpointStatus
    {
        /// <summary>The working directory queried.</summary>
        public string WorkingDirectory { get; set; } = string.Empty;

        /// <summary>Whether the directory is a git repository (checkpoints are only available in one).</summary>
        public bool IsRepository { get; set; }

        /// <summary>Whether a turn's changes can be undone.</summary>
        public bool CanUndo { get; set; }

        /// <summary>Whether an undone turn can be redone.</summary>
        public bool CanRedo { get; set; }
    }

    /// <summary>
    /// A request to undo or redo the last turn's file changes in a working directory.
    /// </summary>
    public class CheckpointActionRequest
    {
        /// <summary>The working directory whose checkpoints to act on.</summary>
        public string WorkingDirectory { get; set; } = string.Empty;
    }

    /// <summary>
    /// The result of an undo or redo: whether the working tree was restored and the new availability.
    /// </summary>
    public class CheckpointActionResult
    {
        /// <summary>Whether a checkpoint was restored (false when there was nothing to undo/redo).</summary>
        public bool Restored { get; set; }

        /// <summary>The label of the restored checkpoint, or null.</summary>
        public string? Label { get; set; }

        /// <summary>Whether a further undo is available.</summary>
        public bool CanUndo { get; set; }

        /// <summary>Whether a redo is available.</summary>
        public bool CanRedo { get; set; }
    }

    /// <summary>
    /// Standard error envelope.
    /// </summary>
    public class ApiError
    {
        /// <summary>Short machine-readable error code.</summary>
        public string Error { get; set; } = string.Empty;

        /// <summary>Human-readable message.</summary>
        public string Message { get; set; } = string.Empty;

        /// <summary>The id of the request that failed, also sent as the <c>X-Request-Id</c> response header. Taken from
        /// the request being handled when the error is created; null (and omitted from JSON) outside a request.</summary>
        public string? RequestId { get; set; } = Security.RequestIdScope.Current;

        /// <summary>Create an error envelope.</summary>
        /// <param name="error">Error code.</param>
        /// <param name="message">Message.</param>
        public ApiError(string error, string message)
        {
            Error = error;
            Message = message;
        }
    }

    /// <summary>
    /// A list wrapper so array payloads are self-describing.
    /// </summary>
    /// <typeparam name="T">Item type.</typeparam>
    public class ListResponse<T>
    {
        /// <summary>The items.</summary>
        public List<T> Items { get; set; } = new List<T>();

        /// <summary>Item count.</summary>
        public int Count { get; set; } = 0;

        /// <summary>Wrap a list.</summary>
        /// <param name="items">Items.</param>
        public ListResponse(List<T> items)
        {
            Items = items ?? new List<T>();
            Count = Items.Count;
        }
    }
}
