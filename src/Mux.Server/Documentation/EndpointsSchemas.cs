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
            s["EndpointSummary"] = Obj(new Dictionary<string, M>
            {
                ["Name"] = Pstr("Endpoint name."),
                ["AdapterType"] = Pstr("Adapter type (kebab-case)."),
                ["BaseUrl"] = PstrNullable("Base URL, if set."),
                ["Model"] = Pstr("Model identifier."),
                ["IsDefault"] = Pbool("Whether this endpoint is the configured default.")
            }, new Dictionary<string, object?>
            {
                ["Name"] = "local-ollama", ["AdapterType"] = "ollama", ["BaseUrl"] = "http://127.0.0.1:11434",
                ["Model"] = "qwen2.5-coder:7b", ["IsDefault"] = true
            });

            s["HeaderDto"] = Obj(new Dictionary<string, M>
            {
                ["Key"] = Pstr("Header name."),
                ["Value"] = Pstr("Header value (blank on read; blank on write preserves the stored value)."),
                ["ValueSet"] = Pbool("Whether a value is stored for this header (read-only).")
            }, new Dictionary<string, object?> { ["Key"] = "X-Org", ["Value"] = "", ["ValueSet"] = true });

            s["EndpointDto"] = Obj(new Dictionary<string, M>
            {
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
                ["Headers"] = Parr(Ref("HeaderDto"), "Custom header entries.")
            }, new Dictionary<string, object?>
            {
                ["Name"] = "openai-gpt4o", ["AdapterType"] = "openai", ["BaseUrl"] = "https://api.openai.com/v1",
                ["Model"] = "gpt-4o", ["IsDefault"] = false, ["MaxTokens"] = 4096, ["Temperature"] = 0.2,
                ["ContextWindow"] = 128000, ["TimeoutMs"] = 120000, ["AutoApproveTools"] = false,
                ["ShowThinking"] = false, ["ApiKeySet"] = true, ["ApiKey"] = "", ["Headers"] = new object[0]
            }, description: "A configured endpoint projected for editing. Secrets are masked; a blank secret on write preserves the stored value.");

            s["EndpointImportRequest"] = Obj(new Dictionary<string, M>
            {
                ["Source"] = Pstr("The endpoint whose settings the new endpoints copy."),
                ["Models"] = Parr(Pstr("Model id."), "Model ids to add, one endpoint each.")
            }, new Dictionary<string, object?> { ["Source"] = "anthropic", ["Models"] = new[] { "claude-sonnet-5-5" } }, new List<string> { "Source", "Models" });

            s["EndpointModelsDto"] = Obj(new Dictionary<string, M>
            {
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
