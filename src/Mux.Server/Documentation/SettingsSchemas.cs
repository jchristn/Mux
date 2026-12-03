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
                ["Email"] = Pstr("Account email."),
                ["Password"] = Pstr("Account password (sent once, never stored)."),
                ["ServerUrl"] = PstrNullable("Mux Cloud URL; null keeps the configured one (default https://app.usemux.ai)."),
                ["MachineName"] = PstrNullable("Display name; null uses the configured name or the host name.")
            }, new Dictionary<string, object?> { ["Email"] = "you@example.com", ["Password"] = "********" });

            s["CloudStatus"] = Obj(new Dictionary<string, M>
            {
                ["State"] = Pstr("Disabled, Connecting, Connected, Reconnecting, SignedOut, or Revoked."),
                ["StateName"] = Pstr("The state name (enum name, kept for compatibility)."),
                ["StateKey"] = Pstr("What users see: not_signed_in, off, connecting, connected, reconnecting, signed_out, or removed."),
                ["StateLabel"] = Pstr("English label for StateKey, for example Not signed in."),
                ["Reason"] = Pstr("Why the connection is in this state (English, with detail), or empty."),
                ["ReasonCode"] = Pstr("Stable code for Reason (for example clock_skew, unreachable, credential_rejected), or empty."),
                ["ServerUrl"] = Pstr("Mux Cloud server URL."),
                ["MachineId"] = Pstr("Enrolled machine id, or empty."),
                ["MachineName"] = Pstr("Machine display name."),
                ["AccountEmail"] = Pstr("Account email, or empty."),
                ["AllowRemoteToolApproval"] = Pbool("Whether remote users may approve tools."),
                ["HostedHere"] = Pbool("Whether this process runs the tunnel."),
                ["ConnectionId"] = Pstr("Current connection id, or empty."),
                ["ConnectedUtc"] = PstrNullable("When the current connection was accepted (UTC)."),
                ["LatencyMs"] = PstrNullable("Last heartbeat round trip in milliseconds."),
                ["RetryInSeconds"] = PstrNullable("Seconds until the next reconnect attempt.")
            }, new Dictionary<string, object?> { ["State"] = "Connected", ["StateName"] = "Connected", ["StateKey"] = "connected", ["StateLabel"] = "Connected", ["Reason"] = "", ["ReasonCode"] = "", ["ServerUrl"] = "https://app.usemux.ai", ["MachineId"] = "mch_01JD3M5ZK7T2R8W4Q6Y9P3N1A0", ["MachineName"] = "studio-mac", ["AccountEmail"] = "you@example.com", ["AllowRemoteToolApproval"] = true, ["HostedHere"] = true });

            s["RestSettingsDto"] = Obj(new Dictionary<string, M>
            {
                ["Hostname"] = Pstr("Bind host."),
                ["Port"] = Pint("Bind port."),
                ["Ssl"] = Pbool("Bind with SSL."),
                ["CorsAllowOrigin"] = Pstr("CORS allow-origin."),
                ["ApiKeySet"] = Pbool("Whether an API key is set (the value is never returned)."),
                ["ApiKey"] = PstrNullable("Write-only: a new API key to set. Ignored on read; ignored on write when blank.")
            }, new Dictionary<string, object?> { ["Enabled"] = true, ["Hostname"] = "127.0.0.1", ["Port"] = 8710, ["Ssl"] = false, ["CorsAllowOrigin"] = "*", ["ApiKeySet"] = true, ["ApiKey"] = "" });

            s["CloudSettingsDto"] = Obj(new Dictionary<string, M>
            {
                ["Enabled"] = Pbool("Whether this machine connects to Mux Cloud (effective once signed in)."),
                ["ServerUrl"] = Pstr("Mux Cloud server URL."),
                ["MachineName"] = PstrNullable("Machine display name; null uses the host name."),
                ["MachineId"] = PstrNullable("Read only: enrolled machine id."),
                ["AccountEmail"] = PstrNullable("Read only: account email."),
                ["MachineSecretSet"] = Pbool("Read only: whether a machine secret is stored (never returned)."),
                ["AllowRemoteToolApproval"] = Pbool("Whether remote users may approve tools on this machine."),
                ["HeartbeatSeconds"] = Pint("Heartbeat interval in seconds (5-300)."),
                ["ReconnectMaxDelaySeconds"] = Pint("Largest reconnect delay in seconds (5-3600)."),
                ["AllowInvalidCertificates"] = Pbool("Accept invalid TLS certificates from a self-hosted server.")
            }, new Dictionary<string, object?> { ["Enabled"] = true, ["ServerUrl"] = "https://app.usemux.ai", ["MachineName"] = "studio-mac", ["MachineId"] = "mch_01JD3M5ZK7T2R8W4Q6Y9P3N1A0", ["AccountEmail"] = "you@example.com", ["MachineSecretSet"] = true, ["AllowRemoteToolApproval"] = true, ["HeartbeatSeconds"] = 20, ["ReconnectMaxDelaySeconds"] = 60, ["AllowInvalidCertificates"] = false });

            s["SettingsDto"] = Obj(new Dictionary<string, M>
            {
                ["ToolAutoApproveSeconds"] = Pint("Interactive approval countdown in seconds; zero disables."),
                ["DefaultApprovalPolicy"] = Pstr("Default approval policy (`ask`/`auto`/`deny`)."),
                ["MaxAgentIterations"] = Pint("Max agent iterations (1-1024)."),
                ["MaxConcurrency"] = Pint("Max concurrent jobs (1-32)."),
                ["ToolTimeoutMs"] = Pint("Per-tool timeout (ms)."),
                ["ProcessTimeoutMs"] = Pint("Per-process timeout (ms)."),
                ["AutoCompactEnabled"] = Pbool("Auto-compaction enabled."),
                ["CompactionStrategy"] = Pstr("Compaction strategy (`summary`/`trim`)."),
                ["CompactionPreserveTurns"] = Pint("Turns preserved during compaction (1-10)."),
                ["ContextWarningThresholdPercent"] = Pint("Context warning threshold percent (50-95)."),
                ["SkillsEnabled"] = Pbool("Skills enabled."),
                ["TaskPlanningEnabled"] = Pbool("Task planning enabled."),
                ["TaskParallelismEnabled"] = Pbool("Task parallelism enabled."),
                ["IgnoreCertErrors"] = Pbool("Ignore TLS certificate errors."),
                ["ShowBoundaryLines"] = Pbool("Show interactive boundary lines."),
                ["DefaultEnqueueBehavior"] = Pstr("Default enqueue behavior."),
                ["SystemPromptPath"] = PstrNullable("Custom system prompt file, or null for the built-in prompt."),
                ["MaxTokenBudget"] = PintNullable("Per-run token budget, or null for none."),
                ["ContextWindowSafetyMarginPercent"] = Pint("Percent of the context window kept free (5 to 50)."),
                ["TokenEstimationRatio"] = Pnum("Characters per token for context estimates (2.0 to 6.0)."),
                ["SkillRefreshIntervalSeconds"] = Pint("How often skills are rescanned, in seconds."),
                ["SkillsDirectory"] = PstrNullable("Custom skills directory, or null for the default."),
                ["TelemetryEnabled"] = Pbool("Whether OpenTelemetry export is on."),
                ["Rest"] = Ref("RestSettingsDto"),
                ["Cloud"] = Ref("CloudSettingsDto")
            }, new Dictionary<string, object?>
            {
                ["DefaultApprovalPolicy"] = "ask", ["MaxAgentIterations"] = 256, ["MaxConcurrency"] = 3,
                ["ToolTimeoutMs"] = 30000, ["ProcessTimeoutMs"] = 120000, ["AutoCompactEnabled"] = true,
                ["CompactionStrategy"] = "summary", ["CompactionPreserveTurns"] = 3, ["ContextWarningThresholdPercent"] = 80,
                ["SkillsEnabled"] = true, ["TaskPlanningEnabled"] = true, ["TaskParallelismEnabled"] = false,
                ["IgnoreCertErrors"] = false, ["ShowBoundaryLines"] = false, ["DefaultEnqueueBehavior"] = "ask"
            }, description: "The editable server settings (secrets masked).");

            s["SearchProviderDto"] = Obj(new Dictionary<string, M>
            {
                ["Name"] = Pstr("Unique provider name."),
                ["ProviderType"] = Pstr("`tavily` or `you`."),
                ["Endpoint"] = Pstr("Optional API base URL override."),
                ["ApiKeySet"] = Pbool("Whether a key is stored (read only)."),
                ["ApiKey"] = PstrNullable("A new key (write only); blank keeps the stored key."),
                ["Enabled"] = Pbool("Whether the provider is enabled."),
                ["IsDefault"] = Pbool("Whether it is the default provider."),
                ["TimeoutMs"] = Pint("Request timeout in milliseconds.")
            }, new Dictionary<string, object?> { ["Name"] = "tavily", ["ProviderType"] = "tavily", ["ApiKeySet"] = true, ["Enabled"] = true, ["IsDefault"] = true, ["TimeoutMs"] = 15000 });

            s["SearchSettingsDto"] = Obj(new Dictionary<string, M>
            {
                ["Enabled"] = Pbool("Whether web search is enabled."),
                ["AllowFallback"] = Pbool("Whether a failing provider falls back to the next."),
                ["Providers"] = Parr(Ref("SearchProviderDto"), "The providers, in order."),
                ["ProviderTypes"] = Parr(Pstr("A provider type."), "Supported provider types (read only).")
            }, new Dictionary<string, object?> { ["Enabled"] = true, ["AllowFallback"] = true });
        }
    }
}
