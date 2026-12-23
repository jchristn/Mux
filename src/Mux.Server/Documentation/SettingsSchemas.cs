namespace Mux.Server.Documentation
{
    using System.Collections.Generic;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// Registers the reusable component schemas (with example values) used by the <c>Settings</c> operations.
    /// </summary>
    internal static class SettingsSchemas
    {
        /// <summary>
        /// Adds this registrar's schemas to <paramref name="s"/>, keyed by component name.
        /// </summary>
        /// <param name="s">The <c>components.schemas</c> dictionary being built.</param>
        internal static void Register(Dictionary<string, M> s)
        {
            s["CloudLoginRequestDto"] = Obj(new Dictionary<string, M>
            {
                ["email"] = Pstr("Account email."),
                ["password"] = Pstr("Account password (sent once, never stored)."),
                ["serverUrl"] = PstrNullable("Mux Cloud URL; null keeps the configured one (default https://app.usemux.ai)."),
                ["machineName"] = PstrNullable("Display name; null uses the configured name or the host name.")
            }, new Dictionary<string, object?> { ["email"] = "you@example.com", ["password"] = "********" });

            s["CloudStatus"] = Obj(new Dictionary<string, M>
            {
                ["state"] = Pstr("Disabled, Connecting, Connected, Reconnecting, SignedOut, or Revoked."),
                ["stateName"] = Pstr("The state name (enum name, kept for compatibility)."),
                ["stateKey"] = Pstr("What users see: not_signed_in, off, connecting, connected, reconnecting, signed_out, or removed."),
                ["stateLabel"] = Pstr("English label for StateKey, for example Not signed in."),
                ["reason"] = Pstr("Why the connection is in this state (English, with detail), or empty."),
                ["reasonCode"] = Pstr("Stable code for Reason (for example clock_skew, unreachable, credential_rejected), or empty."),
                ["serverUrl"] = Pstr("Mux Cloud server URL."),
                ["machineId"] = Pstr("Enrolled machine id, or empty."),
                ["machineName"] = Pstr("Machine display name."),
                ["accountEmail"] = Pstr("Account email, or empty."),
                ["allowRemoteToolApproval"] = Pbool("Whether remote users may approve tools."),
                ["hostedHere"] = Pbool("Whether this process runs the tunnel."),
                ["connectionId"] = Pstr("Current connection id, or empty."),
                ["connectedUtc"] = PstrNullable("When the current connection was accepted (UTC)."),
                ["latencyMs"] = PstrNullable("Last heartbeat round trip in milliseconds."),
                ["retryInSeconds"] = PstrNullable("Seconds until the next reconnect attempt.")
            }, new Dictionary<string, object?> { ["state"] = "Connected", ["stateName"] = "Connected", ["stateKey"] = "connected", ["stateLabel"] = "Connected", ["reason"] = "", ["reasonCode"] = "", ["serverUrl"] = "https://app.usemux.ai", ["machineId"] = "mch_01JD3M5ZK7T2R8W4Q6Y9P3N1A0", ["machineName"] = "studio-mac", ["accountEmail"] = "you@example.com", ["allowRemoteToolApproval"] = true, ["hostedHere"] = true });

            s["RestSettingsDto"] = Obj(new Dictionary<string, M>
            {
                ["hostname"] = Pstr("Bind host."),
                ["port"] = Pint("Bind port."),
                ["ssl"] = Pbool("Bind with SSL."),
                ["corsAllowOrigin"] = Pstr("CORS allow-origin."),
                ["apiKeySet"] = Pbool("Whether an API key is set (the value is never returned)."),
                ["apiKey"] = PstrNullable("Write-only: a new API key to set. Ignored on read; ignored on write when blank.")
            }, new Dictionary<string, object?> { ["enabled"] = true, ["hostname"] = "127.0.0.1", ["port"] = 8710, ["ssl"] = false, ["corsAllowOrigin"] = "*", ["apiKeySet"] = true, ["apiKey"] = "" });

            s["CloudSettingsDto"] = Obj(new Dictionary<string, M>
            {
                ["enabled"] = Pbool("Whether this machine connects to Mux Cloud (effective once signed in)."),
                ["serverUrl"] = Pstr("Mux Cloud server URL."),
                ["machineName"] = PstrNullable("Machine display name; null uses the host name."),
                ["machineId"] = PstrNullable("Read only: enrolled machine id."),
                ["accountEmail"] = PstrNullable("Read only: account email."),
                ["machineSecretSet"] = Pbool("Read only: whether a machine secret is stored (never returned)."),
                ["allowRemoteToolApproval"] = Pbool("Whether remote users may approve tools on this machine."),
                ["heartbeatSeconds"] = Pint("Heartbeat interval in seconds (5-300)."),
                ["reconnectMaxDelaySeconds"] = Pint("Largest reconnect delay in seconds (5-3600)."),
                ["allowInvalidCertificates"] = Pbool("Accept invalid TLS certificates from a self-hosted server.")
            }, new Dictionary<string, object?> { ["enabled"] = true, ["serverUrl"] = "https://app.usemux.ai", ["machineName"] = "studio-mac", ["machineId"] = "mch_01JD3M5ZK7T2R8W4Q6Y9P3N1A0", ["accountEmail"] = "you@example.com", ["machineSecretSet"] = true, ["allowRemoteToolApproval"] = true, ["heartbeatSeconds"] = 20, ["reconnectMaxDelaySeconds"] = 60, ["allowInvalidCertificates"] = false });

            s["SettingsDto"] = Obj(new Dictionary<string, M>
            {
                ["toolAutoApproveSeconds"] = Pint("Interactive approval countdown in seconds; zero disables."),
                ["defaultApprovalPolicy"] = Pstr("Default approval policy (`ask`/`auto`/`deny`)."),
                ["maxAgentIterations"] = Pint("Max agent iterations (1-1024)."),
                ["maxConcurrency"] = Pint("Max concurrent jobs (1-32)."),
                ["toolTimeoutMs"] = Pint("Per-tool timeout (ms)."),
                ["processTimeoutMs"] = Pint("Per-process timeout (ms)."),
                ["autoCompactEnabled"] = Pbool("Auto-compaction enabled."),
                ["compactionStrategy"] = Pstr("Compaction strategy (`summary`/`trim`)."),
                ["compactionPreserveTurns"] = Pint("Turns preserved during compaction (1-10)."),
                ["contextWarningThresholdPercent"] = Pint("Context warning threshold percent (50-95)."),
                ["skillsEnabled"] = Pbool("Skills enabled."),
                ["taskPlanningEnabled"] = Pbool("Task planning enabled."),
                ["taskParallelismEnabled"] = Pbool("Task parallelism enabled."),
                ["ignoreCertErrors"] = Pbool("Ignore TLS certificate errors."),
                ["showBoundaryLines"] = Pbool("Show interactive boundary lines."),
                ["defaultEnqueueBehavior"] = Pstr("Default enqueue behavior."),
                ["setupCompleted"] = Pbool("Whether the first-run setup wizard has been completed or dismissed on this machine."),
                ["largeFileMode"] = Pstr("Large-file mode: `map`, `summarize`, or `truncate`."),
                ["inlineThresholdBytes"] = Pint("Inline size gate in bytes (fallback when the endpoint's context window is unknown)."),
                ["inlineContextWindowFraction"] = Pnum("Fraction of the endpoint's context window a file may occupy before it is mapped or summarized."),
                ["summaryChunkLines"] = Pint("Lines per summarizer chunk."),
                ["summaryCacheEnabled"] = Pbool("Whether summarized large-file context is cached."),
                ["summaryCacheRetentionDays"] = Pint("Summary-cache retention in days."),
                ["systemPromptPath"] = PstrNullable("Custom system prompt file, or null for the built-in prompt."),
                ["maxTokenBudget"] = PintNullable("Per-run token budget, or null for none."),
                ["contextWindowSafetyMarginPercent"] = Pint("Percent of the context window kept free (5 to 50)."),
                ["tokenEstimationRatio"] = Pnum("Characters per token for context estimates (2.0 to 6.0)."),
                ["skillRefreshIntervalSeconds"] = Pint("How often skills are rescanned, in seconds."),
                ["skillsDirectory"] = PstrNullable("Custom skills directory, or null for the default."),
                ["telemetryEnabled"] = Pbool("Whether OpenTelemetry export is on."),
                ["rest"] = Ref("RestSettingsDto"),
                ["cloud"] = Ref("CloudSettingsDto")
            }, new Dictionary<string, object?>
            {
                ["defaultApprovalPolicy"] = "ask", ["maxAgentIterations"] = 256, ["maxConcurrency"] = 3,
                ["toolTimeoutMs"] = 30000, ["processTimeoutMs"] = 120000, ["autoCompactEnabled"] = true,
                ["compactionStrategy"] = "summary", ["compactionPreserveTurns"] = 3, ["contextWarningThresholdPercent"] = 80,
                ["skillsEnabled"] = true, ["taskPlanningEnabled"] = true, ["taskParallelismEnabled"] = false,
                ["ignoreCertErrors"] = false, ["showBoundaryLines"] = false, ["defaultEnqueueBehavior"] = "ask"
            }, description: "The editable server settings (secrets masked).");

            s["SearchProviderDto"] = Obj(new Dictionary<string, M>
            {
                ["id"] = PstrNullable("The stable record id (prefixed PrettyId); null on a create body."),
                ["revision"] = PstrNullable("The record's revision, for `If-Match` (read-only)."),
                ["name"] = Pstr("Unique provider name."),
                ["providerType"] = Pstr("`tavily` or `you`."),
                ["endpoint"] = Pstr("Optional API base URL override."),
                ["apiKeySet"] = Pbool("Whether a key is stored (read only)."),
                ["apiKey"] = PstrNullable("A new key (write only); blank keeps the stored key."),
                ["enabled"] = Pbool("Whether the provider is enabled."),
                ["isDefault"] = Pbool("Whether it is the default provider."),
                ["timeoutMs"] = Pint("Request timeout in milliseconds.")
            }, new Dictionary<string, object?> { ["name"] = "tavily", ["providerType"] = "tavily", ["apiKeySet"] = true, ["enabled"] = true, ["isDefault"] = true, ["timeoutMs"] = 15000 });

            s["SearchSettingsDto"] = Obj(new Dictionary<string, M>
            {
                ["enabled"] = Pbool("Whether web search is enabled."),
                ["allowFallback"] = Pbool("Whether a failing provider falls back to the next."),
                ["providers"] = Parr(Ref("SearchProviderDto"), "The providers, in order."),
                ["providerTypes"] = Parr(Pstr("A provider type."), "Supported provider types (read only).")
            }, new Dictionary<string, object?> { ["enabled"] = true, ["allowFallback"] = true });

            s["ApprovalRuleDto"] = Obj(new Dictionary<string, M>
            {
                ["tool"] = Pstr("Tool name or glob (`*`, `?`, `|` between alternatives), for example `run_process`, `*_file`, or `github.*`."),
                ["pattern"] = PstrNullable("Optional glob over the call's subject: the command line (`run_process`, `process_start`), the path relative to the working directory (file tools), the host (`web_retrieve`), the pattern, query, or subagent name, or the compact JSON arguments (other and MCP tools). Null matches every call."),
                ["action"] = Pstr("`allow`, `ask`, or `deny`."),
                ["hard"] = Pbool("Deny rules only: wins over every other rule and over auto-approve."),
                ["description"] = PstrNullable("Optional note."),
                ["source"] = Pstr("`user` or `project` (read only)."),
                ["applied"] = Pbool("False for a project allow rule skipped because the project is not trusted (read only).")
            }, new Dictionary<string, object?> { ["tool"] = "run_process", ["pattern"] = "dotnet test *", ["action"] = "allow", ["hard"] = false, ["description"] = null, ["source"] = "user", ["applied"] = true }, new List<string> { "tool", "action" });

            s["ApprovalRulesDto"] = Obj(new Dictionary<string, M>
            {
                ["rules"] = Parr(Ref("ApprovalRuleDto"), "The user's rules, in order; the last match wins."),
                ["projectRules"] = Parr(Ref("ApprovalRuleDto"), "The project's rules from .mux/settings.json, in order (read only)."),
                ["projectRoot"] = Pstr("The project root, or empty."),
                ["projectFile"] = Pstr("The project settings file path, or empty."),
                ["projectTrusted"] = Pbool("Whether the project is trusted, so its allow rules apply."),
                ["warnings"] = Parr(Pstr("A note."), "Skipped rules and unreadable files.")
            }, new Dictionary<string, object?> { ["rules"] = new List<object?>(), ["projectRules"] = new List<object?>(), ["projectRoot"] = "/src/app", ["projectFile"] = "/src/app/.mux/settings.json", ["projectTrusted"] = false, ["warnings"] = new List<object?>() });

            s["ApprovalRulesRequest"] = Obj(new Dictionary<string, M>
            {
                ["rules"] = ParrNullable(Ref("ApprovalRuleDto"), "The new rules, in order. Required: null or missing answers 400; an empty list removes every rule.")
            }, new Dictionary<string, object?> { ["rules"] = new List<object?> { new Dictionary<string, object?> { ["tool"] = "run_process", ["pattern"] = "dotnet test *", ["action"] = "allow" } } }, new List<string> { "rules" });

            s["RoutingCondition"] = Obj(new Dictionary<string, M>
            {
                ["mode"] = PstrNullable("`plan` or `normal`; null matches both."),
                ["subagent"] = PstrNullable("Glob over the subagent name (`*`, `?`, `|`); matches only calls inside a subagent. Null matches every call."),
                ["callKind"] = PstrNullable("`main`, `compaction`, `summary`, or `title`; null matches every kind."),
                ["contextAbovePercent"] = PintNullable("Matches when more than this percent (1 to 100) of the usable context window is in use."),
                ["spendTodayAboveUsd"] = PnumNullable("Matches when today's spend is above this many US dollars.")
            }, new Dictionary<string, object?> { ["callKind"] = "compaction" }, null, "The conditions of a routing rule; every set condition must hold. Empty matches every call (a catch-all).");

            s["RoutingRule"] = Obj(new Dictionary<string, M>
            {
                ["name"] = PstrNullable("Optional label, recorded on route notices and usage records; otherwise `rule N`."),
                ["when"] = Nullable(Ref("RoutingCondition")),
                ["endpoint"] = Pstr("The endpoint name from endpoints.json the call goes to.")
            }, new Dictionary<string, object?> { ["name"] = "cheap compaction", ["when"] = new Dictionary<string, object?> { ["callKind"] = "compaction" }, ["endpoint"] = "haiku" }, new List<string> { "endpoint" });

            s["RoutingProfile"] = Obj(new Dictionary<string, M>
            {
                ["name"] = Pstr("The profile name, unique (case ignored)."),
                ["description"] = PstrNullable("Optional note."),
                ["rules"] = Parr(Ref("RoutingRule"), "The rules in order; the first match wins.")
            }, new Dictionary<string, object?> { ["name"] = "frugal", ["rules"] = new List<object?>() }, new List<string> { "name" });

            s["LimitsSettings"] = Obj(new Dictionary<string, M>
            {
                ["maxRunUsd"] = PnumNullable("Per-run spend cap in US dollars; null (the default) is off."),
                ["maxDailyUsd"] = PnumNullable("Daily spend cap in US dollars (local calendar day); null (the default) is off.")
            }, new Dictionary<string, object?> { ["maxRunUsd"] = 2.5, ["maxDailyUsd"] = 20.0 });

            s["RoutingSettingsDto"] = Obj(new Dictionary<string, M>
            {
                ["activeProfile"] = PstrNullable("The active profile, or null when routing is off."),
                ["profiles"] = Parr(Ref("RoutingProfile"), "The profiles, in order."),
                ["endpoints"] = Parr(Pstr("An endpoint name."), "Configured endpoint names a rule can route to (read only)."),
                ["callKinds"] = Parr(Pstr("A call kind."), "Call kinds a rule can name (read only)."),
                ["limits"] = Ref("LimitsSettings"),
                ["spendTodayUsd"] = Pnum("Today's recorded spend in US dollars (read only)."),
                ["warnings"] = Parr(Pstr("A note."), "Unreachable rules, unconfigured endpoints, profiles without a catch-all.")
            }, new Dictionary<string, object?> { ["activeProfile"] = "frugal", ["profiles"] = new List<object?>(), ["endpoints"] = new List<object?> { "sonnet", "haiku" }, ["callKinds"] = new List<object?> { "main", "compaction", "summary", "title" }, ["spendTodayUsd"] = 1.42, ["warnings"] = new List<object?>() });

            s["RoutingSettingsRequest"] = Obj(new Dictionary<string, M>
            {
                ["activeProfile"] = PstrNullable("The profile to make active, or null to turn routing off."),
                ["profiles"] = ParrNullable(Ref("RoutingProfile"), "The profiles, in order. Required: null or missing answers 400; an empty list removes every profile.")
            }, new Dictionary<string, object?> { ["activeProfile"] = "frugal", ["profiles"] = new List<object?> { new Dictionary<string, object?> { ["name"] = "frugal", ["rules"] = new List<object?> { new Dictionary<string, object?> { ["when"] = new Dictionary<string, object?> { ["callKind"] = "compaction" }, ["endpoint"] = "haiku" }, new Dictionary<string, object?> { ["endpoint"] = "sonnet" } } } } }, new List<string> { "profiles" });
        }
    }
}
