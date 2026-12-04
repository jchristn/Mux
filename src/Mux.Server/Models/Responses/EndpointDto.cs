namespace Mux.Server.Models
{
    using System.Collections.Generic;
    using Mux.Core.Models;

    /// <summary>
    /// A configured endpoint projected for editing in the dashboard. Secret values are never sent to the
    /// client: <see cref="ApiKey"/> is write-only (blank on read) with <see cref="ApiKeySet"/> reporting
    /// whether one is stored, and header values are blanked on read (their keys are preserved). On write, a
    /// blank secret preserves the stored value.
    /// </summary>
    public sealed class EndpointDto
    {
        /// <summary>Stable endpoint id (<c>ep_</c> prefix). Null on a new endpoint; the server mints one when it saves.</summary>
        public string? Id { get; set; }

        /// <summary>
        /// The record's revision. Send it as <c>If-Match</c> on <c>PATCH</c> or <c>DELETE</c> to refuse the write with
        /// <c>412</c> when the endpoint changed meanwhile. Output only.
        /// </summary>
        public string? Revision { get; set; }

        /// <summary>
        /// Whether this endpoint stays on this machine when endpoint sync is on.
        /// </summary>
        public bool SyncExclude { get; set; }

        /// <summary>Unique endpoint name.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>Adapter type (kebab-case).</summary>
        public string AdapterType { get; set; } = "ollama";

        /// <summary>Base URL.</summary>
        public string BaseUrl { get; set; } = string.Empty;

        /// <summary>Model identifier (or Azure deployment name).</summary>
        public string Model { get; set; } = string.Empty;

        /// <summary>Whether this endpoint is the default.</summary>
        public bool IsDefault { get; set; }

        /// <summary>Max output tokens (1024 to 131072). Defaults to 8192 when a create body omits it.</summary>
        public int MaxTokens { get; set; } = EndpointConfig.DefaultMaxTokens;

        /// <summary>Sampling temperature (0.0 to 2.0). Defaults to 0.1 when a create body omits it.</summary>
        public double Temperature { get; set; } = EndpointConfig.DefaultTemperature;

        /// <summary>Model context window in tokens (1024 to 1048576). Defaults to 32768 when a create body omits it.</summary>
        public int ContextWindow { get; set; } = EndpointConfig.DefaultContextWindow;

        /// <summary>HTTP timeout in milliseconds (at least 10000). Defaults to 120000 when a create body omits it.</summary>
        public int TimeoutMs { get; set; } = EndpointConfig.DefaultTimeoutMs;

        /// <summary>Auto-approve tool calls when this endpoint is active.</summary>
        public bool AutoApproveTools { get; set; }

        /// <summary>Interactive approval countdown; null inherits global, zero disables.</summary>
        public int? ToolAutoApproveSeconds { get; set; }

        /// <summary>Per-endpoint agent-iteration override; null inherits the global setting.</summary>
        public int? MaxAgentIterations { get; set; }

        /// <summary>Whether the model's reasoning is displayed.</summary>
        public bool ShowThinking { get; set; }

        /// <summary>Reasoning-effort level (off/none/minimal/low/medium/high/xhigh/max), or null.</summary>
        public string? ReasoningEffort { get; set; }

        /// <summary>Whether a stored API key exists (read-only indicator).</summary>
        public bool ApiKeySet { get; set; }

        /// <summary>New API key to store; blank/null preserves the existing key. Never populated on read.</summary>
        public string? ApiKey { get; set; }

        /// <summary>Cloud region (vertex/bedrock).</summary>
        public string? Region { get; set; }

        /// <summary>Google Cloud project id (vertex).</summary>
        public string? Project { get; set; }

        /// <summary>Azure OpenAI api-version.</summary>
        public string? ApiVersion { get; set; }

        /// <summary>
        /// How the API key is presented for the OpenAI-family adapters: <c>bearer</c> (default), <c>header</c>,
        /// or <c>query</c>. Ignored by native adapters (anthropic/gemini/azure-openai/vertex/bedrock).
        /// </summary>
        public string AuthPlacement { get; set; } = "bearer";

        /// <summary>Header or query-string parameter name that carries the API key for header/query placement.</summary>
        public string? AuthParameterName { get; set; }

        /// <summary>Header entries; values are blanked on read and preserved-on-blank on write.</summary>
        public List<HeaderDto> Headers { get; set; } = new List<HeaderDto>();
    }
}
