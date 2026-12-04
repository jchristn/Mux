namespace Mux.Server.Models
{
    using System.Collections.Generic;

    /// <summary>
    /// Body of <c>PATCH /v3.0/api/endpoints/{id}</c>: only the fields present change; every other field keeps its value
    /// on disk. Null (or absent) means "leave unchanged". A blank <see cref="ApiKey"/> keeps the stored key, and a blank
    /// header value keeps that header's stored value. An empty string clears <see cref="Region"/>, <see cref="Project"/>,
    /// <see cref="ApiVersion"/>, <see cref="AuthParameterName"/>, and <see cref="ReasoningEffort"/>.
    /// </summary>
    public sealed class EndpointPatchRequest
    {
        /// <summary>New name, unique case-insensitively; null leaves it.</summary>
        public string? Name { get; set; }

        /// <summary>Adapter type, for example <c>openai</c> or <c>ollama</c>; null leaves it.</summary>
        public string? AdapterType { get; set; }

        /// <summary>Base URL; null leaves it.</summary>
        public string? BaseUrl { get; set; }

        /// <summary>Model; null leaves it.</summary>
        public string? Model { get; set; }

        /// <summary>True makes this the default endpoint and demotes the others; false clears the flag.</summary>
        public bool? IsDefault { get; set; }

        /// <summary>Maximum output tokens.</summary>
        public int? MaxTokens { get; set; }

        /// <summary>Sampling temperature.</summary>
        public double? Temperature { get; set; }

        /// <summary>Context window in tokens.</summary>
        public int? ContextWindow { get; set; }

        /// <summary>Request timeout in milliseconds.</summary>
        public int? TimeoutMs { get; set; }

        /// <summary>Whether tool calls are approved without asking.</summary>
        public bool? AutoApproveTools { get; set; }

        /// <summary>Seconds before a pending tool call is approved automatically; 0 or less clears it.</summary>
        public int? ToolAutoApproveSeconds { get; set; }

        /// <summary>Maximum agent iterations per turn; 0 or less clears the override.</summary>
        public int? MaxAgentIterations { get; set; }

        /// <summary>Whether reasoning output is shown.</summary>
        public bool? ShowThinking { get; set; }

        /// <summary>Reasoning effort level (for example <c>low</c>, <c>medium</c>, <c>high</c>); empty or <c>none</c> clears it.</summary>
        public string? ReasoningEffort { get; set; }

        /// <summary>New API key (write-only); blank keeps the stored key.</summary>
        public string? ApiKey { get; set; }

        /// <summary>Cloud region (Vertex, Bedrock); empty clears it.</summary>
        public string? Region { get; set; }

        /// <summary>Google Cloud project (Vertex); empty clears it.</summary>
        public string? Project { get; set; }

        /// <summary>Azure OpenAI api-version; empty clears it.</summary>
        public string? ApiVersion { get; set; }

        /// <summary>Where the key goes: <c>bearer</c>, <c>header</c>, or <c>query</c>.</summary>
        public string? AuthPlacement { get; set; }

        /// <summary>Header or query parameter name for header or query placement; empty clears it.</summary>
        public string? AuthParameterName { get; set; }

        /// <summary>The complete header list; a blank value keeps that header's stored value. Null leaves headers.</summary>
        public List<HeaderDto>? Headers { get; set; }

        /// <summary>Keep this endpoint on this machine only when endpoint sync is on.</summary>
        public bool? SyncExclude { get; set; }
    }
}
