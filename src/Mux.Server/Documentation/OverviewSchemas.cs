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
                ["Level"] = Pstr("Severity: `info`, `warning`, or `success`."),
                ["Text"] = Pstr("The message text.")
            }, new Dictionary<string, object?> { ["Level"] = "warning", ["Text"] = "No default endpoint is set." });

            s["ExternalServiceDto"] = Obj(new Dictionary<string, M>
            {
                ["Kind"] = Pstr("Stable kind: `grafana`, `prometheus`, `tempo`, `loki`, or `scrape`."),
                ["Name"] = Pstr("Display name."),
                ["Url"] = Pstr("Browser-reachable URL."),
                ["Credentials"] = PstrNullable("Local default credentials as display text, or null when the tool has no login.")
            }, new Dictionary<string, object?> { ["Kind"] = "grafana", ["Name"] = "Grafana", ["Url"] = "http://127.0.0.1:3000", ["Credentials"] = "admin / admin" });

            s["OverviewObservabilityDto"] = Obj(new Dictionary<string, M>
            {
                ["Enabled"] = Pbool("Whether OpenTelemetry export is enabled in settings."),
                ["ServiceName"] = Pstr("The service.name mux reports as."),
                ["OtlpEndpoint"] = PstrNullable("The OTLP collector endpoint when OTLP push is enabled, or null."),
                ["Services"] = Parr(Ref("ExternalServiceDto"), "The bundled observability tools.")
            }, new Dictionary<string, object?>
            {
                ["Enabled"] = true, ["ServiceName"] = "mux", ["OtlpEndpoint"] = "http://127.0.0.1:4317", ["Services"] = new object[0]
            }, description: "OpenTelemetry export status and the bundled observability tools for the External Services card.");

            s["OverviewDto"] = Obj(new Dictionary<string, M>
            {
                ["Version"] = Pstr("Product version."),
                ["ConfigDir"] = Pstr("Active configuration directory."),
                ["Uptime"] = Pstr("Server uptime, formatted."),
                ["AuthEnabled"] = Pbool("Whether the REST API requires an API key."),
                ["Endpoints"] = Pint("Configured endpoint count."),
                ["DefaultEndpoint"] = PstrNullable("The default endpoint's name, or null."),
                ["DefaultAdapter"] = PstrNullable("The default endpoint's adapter type, or null."),
                ["DefaultModel"] = PstrNullable("The default endpoint's model, or null."),
                ["McpServers"] = Pint("Configured MCP server count."),
                ["Prompts"] = Pint("Prompt profile count."),
                ["ActivePrompt"] = PstrNullable("The active prompt profile name, or null."),
                ["Subagents"] = Pint("Subagent count."),
                ["SkillsTotal"] = Pint("Total skills discovered."),
                ["SkillsEnabled"] = Pint("Enabled skills."),
                ["SkillsInvalid"] = Pint("Skills that fail validation."),
                ["Hooks"] = Pint("Event hook count."),
                ["Commands"] = Pint("Custom command count."),
                ["Keybindings"] = Pint("Keybinding override count."),
                ["Sessions"] = Pint("Saved session count."),
                ["TotalMessages"] = Pint("Total messages across all saved sessions."),
                ["RecentSessions"] = Parr(Ref("SessionSummary"), "The most recently updated sessions."),
                ["Notices"] = Parr(Ref("OverviewNotice"), "Derived next-step and health notices."),
                ["Observability"] = Ref("OverviewObservabilityDto")
            }, new Dictionary<string, object?>
            {
                ["Version"] = "0.11.0", ["ConfigDir"] = "C:/Users/you/.mux", ["Uptime"] = "0.01:02:03",
                ["AuthEnabled"] = true, ["Endpoints"] = 3, ["DefaultEndpoint"] = "local-ollama", ["DefaultAdapter"] = "ollama",
                ["DefaultModel"] = "qwen2.5-coder:7b", ["McpServers"] = 1, ["Prompts"] = 2, ["ActivePrompt"] = "concise",
                ["Subagents"] = 1, ["SkillsTotal"] = 12, ["SkillsEnabled"] = 9, ["SkillsInvalid"] = 0,
                ["Hooks"] = 0, ["Commands"] = 1, ["Keybindings"] = 0, ["Sessions"] = 24, ["TotalMessages"] = 310,
                ["RecentSessions"] = new object[0], ["Notices"] = new object[0]
            }, description: "The home overview aggregate.");
        }
    }
}
