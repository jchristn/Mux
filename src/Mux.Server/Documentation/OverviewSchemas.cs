namespace Mux.Server.Documentation
{
    using System.Collections.Generic;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// Registers the reusable component schemas (with example values) used by the <c>Overview</c> operations.
    /// </summary>
    internal static class OverviewSchemas
    {
        /// <summary>
        /// Adds this registrar's schemas to <paramref name="s"/>, keyed by component name.
        /// </summary>
        /// <param name="s">The <c>components.schemas</c> dictionary being built.</param>
        internal static void Register(Dictionary<string, M> s)
        {
            s["OverviewNotice"] = Obj(new Dictionary<string, M>
            {
                ["level"] = Pstr("Severity: `info`, `warning`, or `success`."),
                ["text"] = Pstr("The message text.")
            }, new Dictionary<string, object?> { ["level"] = "warning", ["text"] = "No default endpoint is set." });

            s["ExternalServiceDto"] = Obj(new Dictionary<string, M>
            {
                ["kind"] = Pstr("Stable kind: `grafana`, `prometheus`, `tempo`, `loki`, or `scrape`."),
                ["name"] = Pstr("Display name."),
                ["url"] = Pstr("Browser-reachable URL."),
                ["credentials"] = PstrNullable("Local default credentials as display text, or null when the tool has no login.")
            }, new Dictionary<string, object?> { ["kind"] = "grafana", ["name"] = "Grafana", ["url"] = "http://127.0.0.1:3000", ["credentials"] = "admin / admin" });

            s["OverviewObservabilityDto"] = Obj(new Dictionary<string, M>
            {
                ["enabled"] = Pbool("Whether OpenTelemetry export is enabled in settings."),
                ["serviceName"] = Pstr("The service.name mux reports as."),
                ["otlpEndpoint"] = PstrNullable("The OTLP collector endpoint when OTLP push is enabled, or null."),
                ["services"] = Parr(Ref("ExternalServiceDto"), "The bundled observability tools.")
            }, new Dictionary<string, object?>
            {
                ["enabled"] = true, ["serviceName"] = "mux", ["otlpEndpoint"] = "http://127.0.0.1:4317", ["services"] = new object[0]
            }, description: "OpenTelemetry export status and the bundled observability tools for the External Services card.");

            s["OverviewDto"] = Obj(new Dictionary<string, M>
            {
                ["version"] = Pstr("Product version."),
                ["configDir"] = Pstr("Active configuration directory."),
                ["uptime"] = Pstr("Server uptime, formatted."),
                ["authEnabled"] = Pbool("Whether the REST API requires an API key."),
                ["endpoints"] = Pint("Configured endpoint count."),
                ["defaultEndpoint"] = PstrNullable("The default endpoint's name, or null."),
                ["defaultAdapter"] = PstrNullable("The default endpoint's adapter type, or null."),
                ["defaultModel"] = PstrNullable("The default endpoint's model, or null."),
                ["mcpServers"] = Pint("Configured MCP server count."),
                ["prompts"] = Pint("Prompt profile count."),
                ["activePrompt"] = PstrNullable("The active prompt profile name, or null."),
                ["subagents"] = Pint("Subagent count."),
                ["skillsTotal"] = Pint("Total skills discovered."),
                ["skillsEnabled"] = Pint("Enabled skills."),
                ["skillsInvalid"] = Pint("Skills that fail validation."),
                ["hooks"] = Pint("Event hook count."),
                ["commands"] = Pint("Custom command count."),
                ["keybindings"] = Pint("Keybinding override count."),
                ["sessions"] = Pint("Saved session count."),
                ["totalMessages"] = Pint("Total messages across all saved sessions."),
                ["recentSessions"] = Parr(Ref("SessionSummary"), "The most recently updated sessions."),
                ["notices"] = Parr(Ref("OverviewNotice"), "Derived next-step and health notices."),
                ["observability"] = Ref("OverviewObservabilityDto")
            }, new Dictionary<string, object?>
            {
                ["version"] = "0.11.0", ["configDir"] = "C:/Users/you/.mux", ["uptime"] = "0.01:02:03",
                ["authEnabled"] = true, ["endpoints"] = 3, ["defaultEndpoint"] = "local-ollama", ["defaultAdapter"] = "ollama",
                ["defaultModel"] = "qwen2.5-coder:7b", ["mcpServers"] = 1, ["prompts"] = 2, ["activePrompt"] = "concise",
                ["subagents"] = 1, ["skillsTotal"] = 12, ["skillsEnabled"] = 9, ["skillsInvalid"] = 0,
                ["hooks"] = 0, ["commands"] = 1, ["keybindings"] = 0, ["sessions"] = 24, ["totalMessages"] = 310,
                ["recentSessions"] = new object[0], ["notices"] = new object[0]
            }, description: "The home overview aggregate.");
        }
    }
}
