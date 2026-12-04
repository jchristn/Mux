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
                ["key"] = Pstr("Header name."),
                ["value"] = Pstr("Header value (blank on read; blank on write preserves the stored value)."),
                ["valueSet"] = Pbool("Whether a value is stored for this header (read-only).")
            }, new Dictionary<string, object?> { ["key"] = "X-Org", ["value"] = "", ["valueSet"] = true });

            s["EndpointDto"] = Obj(new Dictionary<string, M>
            {
                ["id"] = PstrNullable("Stable endpoint id (`ep_...`); null on create (the server mints one)."),
                ["revision"] = PstrNullable("The record's revision, for `If-Match` (read-only)."),
                ["syncExclude"] = Pbool("Keep this endpoint on this machine only when endpoint sync is on."),
                ["name"] = Pstr("Unique endpoint name."),
                ["adapterType"] = Pstr("Adapter type (kebab-case): `ollama`, `ollama-cloud`, `xai` (Grok), `openai`, `azure-openai`, `anthropic`, `vertex`, `bedrock`, …"),
                ["baseUrl"] = Pstr("Base URL."),
                ["model"] = Pstr("Model identifier (or Azure deployment name)."),
                ["isDefault"] = Pbool("Whether this endpoint is the default."),
                ["maxTokens"] = Pint("Max output tokens, 1024 to 131072. A create body that omits it gets 8192."),
                ["temperature"] = Pnum("Sampling temperature, 0.0 to 2.0. A create body that omits it gets 0.1."),
                ["contextWindow"] = Pint("Model context window in tokens, 1024 to 1048576. A create body that omits it gets 32768 (more than the 8192 default maxTokens, so input has room)."),
                ["timeoutMs"] = Pint("HTTP timeout in milliseconds, at least 10000. A create body that omits it gets 120000."),
                ["toolAutoApproveSeconds"] = PintNullable("Interactive approval countdown in seconds; null inherits global, zero disables."),
                ["autoApproveTools"] = Pbool("Auto-approve tool calls when this endpoint is active."),
                ["maxAgentIterations"] = PintNullable("Per-endpoint agent-iteration override; null inherits the global setting."),
                ["showThinking"] = Pbool("Whether the model's reasoning is displayed."),
                ["reasoningEffort"] = PstrNullable("Reasoning-effort level (off/none/minimal/low/medium/high/xhigh/max), or null."),
                ["apiKeySet"] = Pbool("Whether a stored API key exists (read-only)."),
                ["apiKey"] = PstrNullable("New API key to store; blank/null preserves the existing key. Never returned on read."),
                ["region"] = PstrNullable("Cloud region (vertex/bedrock)."),
                ["project"] = PstrNullable("Google Cloud project id (vertex)."),
                ["apiVersion"] = PstrNullable("Ignored since mux 1.8: Azure OpenAI uses the v1 API. Accepted and stored for compatibility."),
                ["authPlacement"] = Pstr("Where the key goes: `bearer`, `header`, or `query`."),
                ["authParameterName"] = PstrNullable("Header or query parameter carrying the key for header or query placement."),
                ["headers"] = Parr(Ref("HeaderDto"), "Custom header entries.")
            }, new Dictionary<string, object?>
            {
                ["id"] = "ep_2Xk9fQ", ["name"] = "openai-gpt4o", ["adapterType"] = "openai", ["baseUrl"] = "https://api.openai.com/v1",
                ["model"] = "gpt-4o", ["isDefault"] = false, ["maxTokens"] = 4096, ["temperature"] = 0.2,
                ["contextWindow"] = 128000, ["timeoutMs"] = 120000, ["autoApproveTools"] = false,
                ["showThinking"] = false, ["apiKeySet"] = true, ["apiKey"] = "", ["headers"] = new object[0]
            }, description: "A configured endpoint projected for editing. Secrets are masked; a blank secret on write preserves the stored value.");

            s["EndpointImportRequest"] = Obj(new Dictionary<string, M>
            {
                ["source"] = PstrNullable("The id (or name) of the endpoint whose settings the new endpoints copy."),
                ["models"] = ParrNullable(Pstr("Model id."), "Model ids to add, one endpoint each.")
            }, new Dictionary<string, object?> { ["source"] = "anthropic", ["models"] = new[] { "claude-sonnet-5-5" } }, new List<string> { "source", "models" });

            s["EndpointPatchRequest"] = Obj(new Dictionary<string, M>
            {
                ["name"] = PstrNullable("New name."),
                ["adapterType"] = PstrNullable("Adapter type."),
                ["baseUrl"] = PstrNullable("Base URL."),
                ["model"] = PstrNullable("Model."),
                ["isDefault"] = new M { Type = "boolean", Nullable = true, Description = "True makes it the default and demotes the others." },
                ["maxTokens"] = PintNullable("Max output tokens."),
                ["temperature"] = new M { Type = "number", Nullable = true, Description = "Sampling temperature." },
                ["contextWindow"] = PintNullable("Context window."),
                ["timeoutMs"] = PintNullable("HTTP timeout in milliseconds."),
                ["autoApproveTools"] = new M { Type = "boolean", Nullable = true, Description = "Auto-approve tool calls." },
                ["toolAutoApproveSeconds"] = PintNullable("Approval countdown; 0 or less clears it."),
                ["maxAgentIterations"] = PintNullable("Iteration override; 0 or less clears it."),
                ["showThinking"] = new M { Type = "boolean", Nullable = true, Description = "Show reasoning." },
                ["reasoningEffort"] = PstrNullable("Effort level; empty or `none` clears it."),
                ["apiKey"] = PstrNullable("New key; blank keeps the stored key."),
                ["region"] = PstrNullable("Region; empty clears it."),
                ["project"] = PstrNullable("Project; empty clears it."),
                ["apiVersion"] = PstrNullable("Azure api-version; empty clears it."),
                ["authPlacement"] = PstrNullable("`bearer`, `header`, or `query`."),
                ["authParameterName"] = PstrNullable("Key parameter name; empty clears it."),
                ["headers"] = ParrNullable(Ref("HeaderDto"), "The complete header list; a blank value keeps that header's stored value. Omitted keeps the stored headers."),
                ["syncExclude"] = new M { Type = "boolean", Nullable = true, Description = "Keep on this machine only when sync is on." }
            }, new Dictionary<string, object?> { ["model"] = "gpt-4.1", ["temperature"] = 0.1 }, description: "Only the fields present change.");

            s["EndpointNameRequest"] = Obj(new Dictionary<string, M>
            {
                ["name"] = PstrNullable("The name (required to rename; optional to duplicate).")
            }, new Dictionary<string, object?> { ["name"] = "openai-gpt4o-copy" });

            s["EndpointModelsDto"] = Obj(new Dictionary<string, M>
            {
                ["id"] = PstrNullable("Endpoint id."),
                ["name"] = Pstr("Endpoint name."),
                ["adapterType"] = Pstr("Adapter (kebab-case)."),
                ["configuredModel"] = Pstr("The endpoint's configured model."),
                ["success"] = Pbool("True when the backend listed its models."),
                ["models"] = Parr(Pstr("Model id."), "Advertised model ids."),
                ["errorCode"] = PstrNullable("Failure code, e.g. `models_not_supported`."),
                ["errorMessage"] = PstrNullable("Failure message.")
            });
        }
    }
}
