namespace Mux.Server.Documentation
{
    using System.Collections.Generic;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// Registers the reusable component schemas (with example values) used by the <c>Endpoints</c> operations.
    /// </summary>
    internal static class EndpointsSchemas
    {
        /// <summary>
        /// Adds this registrar's schemas to <paramref name="s"/>, keyed by component name.
        /// </summary>
        /// <param name="s">The <c>components.schemas</c> dictionary being built.</param>
        internal static void Register(Dictionary<string, M> s)
        {
            s["HeaderDto"] = Obj(new Dictionary<string, M>
            {
                ["Key"] = Pstr("Header name."),
                ["Value"] = Pstr("Header value (blank on read; blank on write preserves the stored value)."),
                ["ValueSet"] = Pbool("Whether a value is stored for this header (read-only).")
            }, new Dictionary<string, object?> { ["Key"] = "X-Org", ["Value"] = "", ["ValueSet"] = true });

            s["EndpointDto"] = Obj(new Dictionary<string, M>
            {
                ["Id"] = PstrNullable("Stable endpoint id (`ep_...`); null on create (the server mints one)."),
                ["Revision"] = PstrNullable("The record's revision, for `If-Match` (read-only)."),
                ["SyncExclude"] = Pbool("Keep this endpoint on this machine only when endpoint sync is on."),
                ["Name"] = Pstr("Unique endpoint name."),
                ["AdapterType"] = Pstr("Adapter type (kebab-case): `ollama`, `ollama-cloud`, `xai` (Grok), `openai`, `azure-openai`, `anthropic`, `vertex`, `bedrock`, …"),
                ["BaseUrl"] = Pstr("Base URL."),
                ["Model"] = Pstr("Model identifier (or Azure deployment name)."),
                ["IsDefault"] = Pbool("Whether this endpoint is the default."),
                ["MaxTokens"] = Pint("Max output tokens."),
                ["Temperature"] = Pnum("Sampling temperature."),
                ["ContextWindow"] = Pint("Model context window."),
                ["TimeoutMs"] = Pint("HTTP timeout in milliseconds."),
                ["ToolAutoApproveSeconds"] = PintNullable("Interactive approval countdown in seconds; null inherits global, zero disables."),
                ["AutoApproveTools"] = Pbool("Auto-approve tool calls when this endpoint is active."),
                ["MaxAgentIterations"] = PintNullable("Per-endpoint agent-iteration override; null inherits the global setting."),
                ["ShowThinking"] = Pbool("Whether the model's reasoning is displayed."),
                ["ReasoningEffort"] = PstrNullable("Reasoning-effort level (off/none/minimal/low/medium/high/xhigh/max), or null."),
                ["ApiKeySet"] = Pbool("Whether a stored API key exists (read-only)."),
                ["ApiKey"] = PstrNullable("New API key to store; blank/null preserves the existing key. Never returned on read."),
                ["Region"] = PstrNullable("Cloud region (vertex/bedrock)."),
                ["Project"] = PstrNullable("Google Cloud project id (vertex)."),
                ["ApiVersion"] = PstrNullable("Ignored since mux 1.8: Azure OpenAI uses the v1 API. Accepted and stored for compatibility."),
                ["AuthPlacement"] = Pstr("Where the key goes: `bearer`, `header`, or `query`."),
                ["AuthParameterName"] = PstrNullable("Header or query parameter carrying the key for header or query placement."),
                ["Headers"] = Parr(Ref("HeaderDto"), "Custom header entries.")
            }, new Dictionary<string, object?>
            {
                ["Id"] = "ep_2Xk9fQ", ["Name"] = "openai-gpt4o", ["AdapterType"] = "openai", ["BaseUrl"] = "https://api.openai.com/v1",
                ["Model"] = "gpt-4o", ["IsDefault"] = false, ["MaxTokens"] = 4096, ["Temperature"] = 0.2,
                ["ContextWindow"] = 128000, ["TimeoutMs"] = 120000, ["AutoApproveTools"] = false,
                ["ShowThinking"] = false, ["ApiKeySet"] = true, ["ApiKey"] = "", ["Headers"] = new object[0]
            }, description: "A configured endpoint projected for editing. Secrets are masked; a blank secret on write preserves the stored value.");

            s["EndpointImportRequest"] = Obj(new Dictionary<string, M>
            {
                ["Source"] = Pstr("The id (or name) of the endpoint whose settings the new endpoints copy."),
                ["Models"] = Parr(Pstr("Model id."), "Model ids to add, one endpoint each.")
            }, new Dictionary<string, object?> { ["Source"] = "anthropic", ["Models"] = new[] { "claude-sonnet-5-5" } }, new List<string> { "Source", "Models" });

            s["EndpointPatchRequest"] = Obj(new Dictionary<string, M>
            {
                ["Name"] = PstrNullable("New name."),
                ["AdapterType"] = PstrNullable("Adapter type."),
                ["BaseUrl"] = PstrNullable("Base URL."),
                ["Model"] = PstrNullable("Model."),
                ["IsDefault"] = new M { Type = "boolean", Nullable = true, Description = "True makes it the default and demotes the others." },
                ["MaxTokens"] = PintNullable("Max output tokens."),
                ["Temperature"] = new M { Type = "number", Nullable = true, Description = "Sampling temperature." },
                ["ContextWindow"] = PintNullable("Context window."),
                ["TimeoutMs"] = PintNullable("HTTP timeout in milliseconds."),
                ["AutoApproveTools"] = new M { Type = "boolean", Nullable = true, Description = "Auto-approve tool calls." },
                ["ToolAutoApproveSeconds"] = PintNullable("Approval countdown; 0 or less clears it."),
                ["MaxAgentIterations"] = PintNullable("Iteration override; 0 or less clears it."),
                ["ShowThinking"] = new M { Type = "boolean", Nullable = true, Description = "Show reasoning." },
                ["ReasoningEffort"] = PstrNullable("Effort level; empty or `none` clears it."),
                ["ApiKey"] = PstrNullable("New key; blank keeps the stored key."),
                ["Region"] = PstrNullable("Region; empty clears it."),
                ["Project"] = PstrNullable("Project; empty clears it."),
                ["ApiVersion"] = PstrNullable("Azure api-version; empty clears it."),
                ["AuthPlacement"] = PstrNullable("`bearer`, `header`, or `query`."),
                ["AuthParameterName"] = PstrNullable("Key parameter name; empty clears it."),
                ["Headers"] = Parr(Ref("HeaderDto"), "The complete header list; a blank value keeps that header's stored value."),
                ["SyncExclude"] = new M { Type = "boolean", Nullable = true, Description = "Keep on this machine only when sync is on." }
            }, new Dictionary<string, object?> { ["Model"] = "gpt-4.1", ["Temperature"] = 0.1 }, description: "Only the fields present change.");

            s["EndpointNameRequest"] = Obj(new Dictionary<string, M>
            {
                ["Name"] = Pstr("The name (required to rename; optional to duplicate).")
            }, new Dictionary<string, object?> { ["Name"] = "openai-gpt4o-copy" });

            s["EndpointModelsDto"] = Obj(new Dictionary<string, M>
            {
                ["Id"] = PstrNullable("Endpoint id."),
                ["Name"] = Pstr("Endpoint name."),
                ["AdapterType"] = Pstr("Adapter (kebab-case)."),
                ["ConfiguredModel"] = Pstr("The endpoint's configured model."),
                ["Success"] = Pbool("True when the backend listed its models."),
                ["Models"] = Parr(Pstr("Model id."), "Advertised model ids."),
                ["ErrorCode"] = PstrNullable("Failure code, e.g. `models_not_supported`."),
                ["ErrorMessage"] = PstrNullable("Failure message.")
            });
        }
    }
}
