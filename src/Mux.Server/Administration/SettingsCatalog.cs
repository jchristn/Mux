namespace Mux.Server.Administration
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using Mux.Core.Models;

    /// <summary>
    /// Every setting the local server lets a caller read with metadata and change through <c>PATCH /v3.0/api/settings</c>,
    /// keyed by its <c>settings.json</c> path. Live fields are read from <c>settings.json</c> on each use (or applied to
    /// the running server at once); restart fields are captured when the server or its host process starts.
    /// The Mux Cloud credential (<see cref="ReadOnlyPaths"/>) changes only by signing in or out.
    /// <para>Thread safety: immutable; safe to use concurrently.</para>
    /// </summary>
    public static class SettingsCatalog
    {
        #region Public-Members

        /// <summary>
        /// Every field, in display order (section by section).
        /// </summary>
        public static IReadOnlyList<SettingsField> All { get; } = Build();

        /// <summary>
        /// Paths that exist in <c>settings.json</c> but are never changed through settings administration.
        /// </summary>
        public static IReadOnlyList<string> ReadOnlyPaths { get; } = new List<string> { "cloud.machineId", "cloud.machineSecret", "cloud.accountEmail" };

        #endregion

        #region Private-Members

        private const SettingsApplyModeEnum Live = SettingsApplyModeEnum.Live;
        private const SettingsApplyModeEnum Restart = SettingsApplyModeEnum.Restart;

        #endregion

        #region Public-Methods

        /// <summary>
        /// Find a field by path, ignoring case.
        /// </summary>
        /// <param name="path">The path.</param>
        /// <returns>The field, or null.</returns>
        public static SettingsField? Find(string? path)
        {
            if (String.IsNullOrWhiteSpace(path)) return null;
            return All.FirstOrDefault(f => String.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Whether a path is an object that contains fields, for example <c>rest</c> or <c>rest.requestHistory</c>.
        /// </summary>
        /// <param name="path">The path.</param>
        /// <returns>True for a group.</returns>
        public static bool IsGroup(string? path)
        {
            if (String.IsNullOrWhiteSpace(path)) return false;
            return All.Any(f => f.Path.StartsWith(path + ".", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Whether a path is read only (see <see cref="ReadOnlyPaths"/>).
        /// </summary>
        /// <param name="path">The path.</param>
        /// <returns>True when read only.</returns>
        public static bool IsReadOnly(string? path)
        {
            return ReadOnlyPaths.Any(p => String.Equals(p, path, StringComparison.OrdinalIgnoreCase));
        }

        #endregion

        #region Private-Methods

        private static List<SettingsField> Build()
        {
            return new List<SettingsField>
            {
                Choice("defaultApprovalPolicy", Live, new[] { "ask", "auto_approve", "deny", "auto_safe" }, s => s.DefaultApprovalPolicy, (s, v) => s.DefaultApprovalPolicy = v, "Default tool approval policy for new runs."),
                Int("toolAutoApproveSeconds", Live, 0, 3600, s => s.ToolAutoApproveSeconds, (s, v) => s.ToolAutoApproveSeconds = v, "Countdown a client may show before approving a prompting tool; 0 turns it off."),
                Int("maxAgentIterations", Live, 1, 1024, s => s.MaxAgentIterations, (s, v) => s.MaxAgentIterations = v, "Most model turns in one run."),
                Int("maxConcurrency", Live, 1, 32, s => s.MaxConcurrency, (s, v) => s.MaxConcurrency = v, "Most concurrent jobs."),
                Int("maxTokenBudget", Live, 0, 1000000000, s => s.MaxTokenBudget ?? 0, (s, v) => s.MaxTokenBudget = v > 0 ? v : (int?)null, "Token budget per run; 0 means no budget."),
                Real("limits.maxRunUsd", Live, 0.0, 1000000.0, s => s.Limits.MaxRunUsd ?? 0, (s, v) => s.Limits.MaxRunUsd = v > 0 ? v : (double?)null, "Spend cap per run in US dollars; 0 means no cap. A run that reaches it stops with budget_exceeded."),
                Real("limits.maxDailyUsd", Live, 0.0, 1000000.0, s => s.Limits.MaxDailyUsd ?? 0, (s, v) => s.Limits.MaxDailyUsd = v > 0 ? v : (double?)null, "Spend cap per local day in US dollars across all runs; 0 means no cap."),
                Int("toolTimeoutMs", Live, 1000, 300000, s => s.ToolTimeoutMs, (s, v) => s.ToolTimeoutMs = v, "Per-tool timeout in milliseconds."),
                Int("processTimeoutMs", Live, 1000, 3600000, s => s.ProcessTimeoutMs, (s, v) => s.ProcessTimeoutMs = v, "Per-process timeout in milliseconds."),
                Flag("autoCompactEnabled", Live, s => s.AutoCompactEnabled, (s, v) => s.AutoCompactEnabled = v, "Compact the conversation automatically near the context limit.", null),
                Choice("compactionStrategy", Live, new[] { "summary", "trim" }, s => s.CompactionStrategy, (s, v) => s.CompactionStrategy = v, "How history is compacted."),
                Int("compactionPreserveTurns", Live, 1, 10, s => s.CompactionPreserveTurns, (s, v) => s.CompactionPreserveTurns = v, "Recent turns kept verbatim when compacting."),
                Int("contextWarningThresholdPercent", Live, 50, 95, s => s.ContextWarningThresholdPercent, (s, v) => s.ContextWarningThresholdPercent = v, "Context use, in percent, that raises a warning."),
                Int("contextWindowSafetyMarginPercent", Live, 5, 50, s => s.ContextWindowSafetyMarginPercent, (s, v) => s.ContextWindowSafetyMarginPercent = v, "Share of the context window held back, in percent."),
                Real("tokenEstimationRatio", Live, 2.0, 6.0, s => s.TokenEstimationRatio, (s, v) => s.TokenEstimationRatio = v, "Characters per token used for estimates."),
                Choice("defaultEnqueueBehavior", Live, new[] { "ask", "run_now", "queue_after", "add_to_focused" }, s => s.DefaultEnqueueBehavior, (s, v) => s.DefaultEnqueueBehavior = v, "What a prompt sent during a run does."),
                Flag("ignoreCertErrors", Live, s => s.IgnoreCertErrors, (s, v) => s.IgnoreCertErrors = v, "Ignore TLS certificate errors when calling model endpoints.", "MUX_IGNORE_CERT_ERRORS"),
                Flag("showBoundaryLines", Live, s => s.ShowBoundaryLines, (s, v) => s.ShowBoundaryLines = v, "Show boundary lines in the terminal.", null),
                Text("systemPromptPath", Live, s => s.SystemPromptPath ?? String.Empty, (s, v) => s.SystemPromptPath = String.IsNullOrWhiteSpace(v) ? null : v.Trim(), "File with a custom system prompt; empty uses the built-in one.", SettingsTextFormatEnum.Any, null),
                Text("locale", Live, s => s.Locale ?? String.Empty, (s, v) => s.Locale = v, "Interface language (en, es, pt, fr, it, de, zh, ar, ru, ms, hi, ja); empty follows LC_ALL, LANG, and the OS.", SettingsTextFormatEnum.Any, "MUX_LOCALE"),
                Flag("setupCompleted", Live, s => s.SetupCompleted, (s, v) => s.SetupCompleted = v, "Whether first-run setup was completed or dismissed.", null),
                Flag("skillsEnabled", Live, s => s.SkillsEnabled, (s, v) => s.SkillsEnabled = v, "Load skills.", null),
                Int("skillRefreshIntervalSeconds", Live, 5, 86400, s => s.SkillRefreshIntervalSeconds, (s, v) => s.SkillRefreshIntervalSeconds = v, "How often skills are rescanned, in seconds."),
                Text("skillsDirectory", Live, s => s.SkillsDirectory ?? String.Empty, (s, v) => s.SkillsDirectory = String.IsNullOrWhiteSpace(v) ? null : v.Trim(), "Skills folder; empty uses the default.", SettingsTextFormatEnum.Any, null),
                Flag("projectSkillsEnabled", Live, s => s.ProjectSkillsEnabled, (s, v) => s.ProjectSkillsEnabled = v, "Load skills from trusted projects.", null),
                Choice("skillListingMode", Live, new[] { "relevant", "all", "none" }, s => s.SkillListingMode, (s, v) => s.SkillListingMode = v, "Which skills are listed to the model."),
                Flag("projectInstructionsEnabled", Live, s => s.ProjectInstructionsEnabled, (s, v) => s.ProjectInstructionsEnabled = v, "Read project instruction files.", null),
                Int("projectInstructionsMaxBytes", Live, 0, 1048576, s => s.ProjectInstructionsMaxBytes, (s, v) => s.ProjectInstructionsMaxBytes = v, "Most bytes of project instructions read."),
                Flag("memoryEnabled", Live, s => s.MemoryEnabled, (s, v) => s.MemoryEnabled = v, "Read and write persistent memories.", null),
                Int("memoryMaxBytes", Live, 0, 262144, s => s.MemoryMaxBytes, (s, v) => s.MemoryMaxBytes = v, "Most bytes of memories added to a turn."),
                Flag("taskPlanningEnabled", Live, s => s.TaskPlanningEnabled, (s, v) => s.TaskPlanningEnabled = v, "Let the model keep a task plan.", null),
                Flag("taskParallelismEnabled", Live, s => s.TaskParallelismEnabled, (s, v) => s.TaskParallelismEnabled = v, "Let the model run independent tasks in parallel.", null),
                Flag("repetitionGuardEnabled", Live, s => s.RepetitionGuardEnabled, (s, v) => s.RepetitionGuardEnabled = v, "Stop runs that repeat the same tool call.", null),
                Int("backgroundProcessMaxConcurrent", Restart, 1, Mux.Core.Processes.BackgroundProcessRegistry.MaxConcurrentLimit, s => s.BackgroundProcessMaxConcurrent, (s, v) => s.BackgroundProcessMaxConcurrent = v, "Most background processes at once."),
                Int("backgroundProcessOutputBytes", Restart, Mux.Core.Processes.BackgroundProcessRegistry.MinOutputCapacity, Mux.Core.Processes.BackgroundProcessRegistry.MaxOutputCapacity, s => s.BackgroundProcessOutputBytes, (s, v) => s.BackgroundProcessOutputBytes = v, "Output kept per background process, in bytes."),

                Choice("context.largeFileMode", Live, new[] { "map", "summarize", "truncate", "refuse" }, s => s.Context.LargeFileMode, (s, v) => s.Context.LargeFileMode = v, "How a file too large to inline is handled."),
                Int("context.inlineThresholdBytes", Live, 1024, 10485760, s => s.Context.InlineThresholdBytes, (s, v) => s.Context.InlineThresholdBytes = v, "Largest file inlined when the context window is unknown, in bytes."),
                Real("context.inlineContextWindowFraction", Live, 0.05, 0.9, s => s.Context.InlineContextWindowFraction, (s, v) => s.Context.InlineContextWindowFraction = v, "Share of the context window one file may use."),
                Int("context.summaryChunkLines", Live, 50, 5000, s => s.Context.SummaryChunkLines, (s, v) => s.Context.SummaryChunkLines = v, "Lines per summarizer chunk."),
                Flag("context.summaryCacheEnabled", Live, s => s.Context.SummaryCacheEnabled, (s, v) => s.Context.SummaryCacheEnabled = v, "Cache large-file summaries.", null),
                Int("context.summaryCacheRetentionDays", Live, 1, 365, s => s.Context.SummaryCacheRetentionDays, (s, v) => s.Context.SummaryCacheRetentionDays = v, "Days a cached summary is kept."),

                Text("verify.command", Live, s => s.Verify.Command ?? String.Empty, (s, v) => s.Verify.Command = v, "Command run after a run that changed files (for example dotnet test); empty turns verify off.", SettingsTextFormatEnum.Any, null),
                Int("verify.maxAttempts", Live, 0, VerifySettings.MaxAttemptsLimit, s => s.Verify.MaxAttempts, (s, v) => s.Verify.MaxAttempts = v, "Times a failing verify is handed back to the model in one run; 0 only reports it."),
                Int("verify.timeoutMs", Live, VerifySettings.MinTimeoutMs, VerifySettings.MaxTimeoutMs, s => s.Verify.TimeoutMs, (s, v) => s.Verify.TimeoutMs = v, "How long the verify command may run, in milliseconds."),
                Int("verify.outputBytes", Live, VerifySettings.MinOutputBytes, VerifySettings.MaxOutputBytes, s => s.Verify.OutputBytes, (s, v) => s.Verify.OutputBytes = v, "Most verify output handed to the model, in characters."),
                Choice("update.autoCheck", Live, new[] { UpdateSettings.AutoCheckAuto, UpdateSettings.AutoCheckOn, UpdateSettings.AutoCheckOff }, s => s.Update.AutoCheck, (s, v) => s.Update.AutoCheck = v, "When mux looks for a new release once a day: auto (one-line installs only), on, or off. MUX_NO_UPDATE=1 turns it off."),

                Text("rest.hostname", Restart, s => s.Rest.Hostname, (s, v) => s.Rest.Hostname = v.Trim(), "Bind address; 127.0.0.1 keeps the server on this machine.", SettingsTextFormatEnum.Hostname, "MUX_REST_HOST"),
                new SettingsField("rest.port", SettingsFieldTypeEnum.Integer, Restart, s => (long)s.Rest.Port, (s, v) => s.Rest.Port = (int)Convert.ToInt64(v, System.Globalization.CultureInfo.InvariantCulture), "Listener port.", minimum: 1, maximum: 65535, environmentVariable: "MUX_REST_PORT"),
                Flag("rest.ssl", Restart, s => s.Rest.Ssl, (s, v) => s.Rest.Ssl = v, "Whether the listener uses TLS.", null),
                new SettingsField("rest.apiKey", SettingsFieldTypeEnum.String, Restart, s => s.Rest.ApiKey ?? String.Empty, (s, v) => s.Rest.ApiKey = ((string?)v ?? String.Empty).Trim(), "The local API key. Changing it signs out every client that uses the old key.", secret: true, format: SettingsTextFormatEnum.Key, environmentVariable: "MUX_REST_APIKEY"),
                new SettingsField("rest.allowedOrigins", SettingsFieldTypeEnum.StringList, Restart, s => new List<string>(s.Rest.AllowedOrigins), (s, v) => s.Rest.AllowedOrigins = new List<string>((List<string>)v!), "Browser origins allowed to call the API cross-origin.", format: SettingsTextFormatEnum.Url),
                Flag("rest.requestHistory.enabled", Live, s => s.Rest.RequestHistory.Enabled, (s, v) => s.Rest.RequestHistory.Enabled = v, "Record calls to this server in requests.db.", null),
                Int("rest.requestHistory.retentionDays", Live, 1, 3650, s => s.Rest.RequestHistory.RetentionDays, (s, v) => s.Rest.RequestHistory.RetentionDays = v, "Days recorded requests are kept."),
                Int("rest.requestHistory.maxBodyBytes", Live, 0, 1048576, s => s.Rest.RequestHistory.MaxBodyBytes, (s, v) => s.Rest.RequestHistory.MaxBodyBytes = v, "Most bytes of each recorded body; 0 keeps none."),
                Int("rest.requestHistory.maxEntries", Live, 100, 1000000, s => s.Rest.RequestHistory.MaxEntries, (s, v) => s.Rest.RequestHistory.MaxEntries = v, "Most recorded requests kept."),

                Flag("telemetry.enabled", Restart, s => s.Telemetry.Enabled, (s, v) => s.Telemetry.Enabled = v, "Record usage telemetry in usage.db.", "MUX_TELEMETRY_ENABLED"),
                Int("telemetry.retentionDays", Restart, 0, 3650, s => s.Telemetry.RetentionDays, (s, v) => s.Telemetry.RetentionDays = v, "Days usage is kept; 0 keeps it forever."),
                Flag("telemetry.pricingEnabled", Restart, s => s.Telemetry.PricingEnabled, (s, v) => s.Telemetry.PricingEnabled = v, "Estimate cost from the pricing table.", null),

                Choice("pricing.source", Live, Mux.Core.Pricing.PricingProviderRegistry.Default.Names.ToArray(), s => s.Pricing.Source, (s, v) => s.Pricing.Source = v, "Where usage cost comes from: file (pricing.json) or a pricing provider such as weathertop."),
                Int("pricing.refreshHours", Live, PricingSettings.MinRefreshHours, PricingSettings.MaxRefreshHours, s => s.Pricing.RefreshHours, (s, v) => s.Pricing.RefreshHours = v, "Hours before a provider's cached prices are refreshed."),
                Flag("pricing.overridesWin", Live, s => s.Pricing.OverridesWin, (s, v) => s.Pricing.OverridesWin = v, "Let prices you set in pricing.json win over the provider's.", null),
                Flag("pricing.autoRefresh", Live, s => s.Pricing.AutoRefresh, (s, v) => s.Pricing.AutoRefresh = v, "Refresh stale provider prices in the background.", null),
                Text("pricing.weathertop.baseUrl", Live, s => s.Pricing.Weathertop.BaseUrl, (s, v) => s.Pricing.Weathertop.BaseUrl = v, "Weathertop service URL (self-hosted instances work).", SettingsTextFormatEnum.Url, null),
                new SettingsField("pricing.weathertop.providers", SettingsFieldTypeEnum.StringList, Live, s => new List<string>(s.Pricing.Weathertop.Providers), (s, v) => s.Pricing.Weathertop.Providers = new List<string>((List<string>)v!), "Weathertop providers to read, in preference order."),
                Int("pricing.weathertop.timeoutSeconds", Live, 1, 300, s => s.Pricing.Weathertop.TimeoutSeconds, (s, v) => s.Pricing.Weathertop.TimeoutSeconds = v, "Seconds one Weathertop request may take."),
                Int("pricing.weathertop.maxRetryAfterSeconds", Live, 0, 120, s => s.Pricing.Weathertop.MaxRetryAfterSeconds, (s, v) => s.Pricing.Weathertop.MaxRetryAfterSeconds = v, "Longest Retry-After wait honored on a 429, in seconds."),

                Flag("observability.enabled", Restart, s => s.Observability.Enabled, (s, v) => s.Observability.Enabled = v, "Export OpenTelemetry signals.", "MUX_OBSERVABILITY_ENABLED"),
                Text("observability.serviceName", Restart, s => s.Observability.ServiceName, (s, v) => s.Observability.ServiceName = v, "OpenTelemetry service name.", SettingsTextFormatEnum.NotBlank, "MUX_OTEL_SERVICE_NAME"),
                Flag("observability.otlpEnabled", Restart, s => s.Observability.OtlpEnabled, (s, v) => s.Observability.OtlpEnabled = v, "Export over OTLP.", null),
                Text("observability.otlpEndpoint", Restart, s => s.Observability.OtlpEndpoint, (s, v) => s.Observability.OtlpEndpoint = v, "OTLP collector URL.", SettingsTextFormatEnum.Url, "MUX_OTLP_ENDPOINT"),
                new SettingsField("observability.otlpProtocol", SettingsFieldTypeEnum.Enum, Restart, s => s.Observability.OtlpProtocol, (s, v) => s.Observability.OtlpProtocol = (string?)v ?? "grpc", "OTLP protocol.", allowedValues: new List<string> { "grpc", "httpprotobuf" }, environmentVariable: "MUX_OTLP_PROTOCOL"),
                Flag("observability.prometheusEnabled", Restart, s => s.Observability.PrometheusEnabled, (s, v) => s.Observability.PrometheusEnabled = v, "Serve a Prometheus scrape endpoint.", "MUX_PROMETHEUS_ENABLED"),
                new SettingsField("observability.prometheusPort", SettingsFieldTypeEnum.Integer, Restart, s => (long)s.Observability.PrometheusPort, (s, v) => s.Observability.PrometheusPort = (int)Convert.ToInt64(v, System.Globalization.CultureInfo.InvariantCulture), "Prometheus scrape port.", minimum: 1, maximum: 65535, environmentVariable: "MUX_PROMETHEUS_PORT"),
                Real("observability.traceSamplingRatio", Restart, 0.0, 1.0, s => s.Observability.TraceSamplingRatio, (s, v) => s.Observability.TraceSamplingRatio = v, "Share of root spans sampled."),

                Flag("cloud.enabled", Live, s => s.Cloud.Enabled, (s, v) => s.Cloud.Enabled = v, "Connect this machine to Mux Cloud (effective once signed in).", "MUX_CLOUD_ENABLED"),
                Text("cloud.serverUrl", Live, s => s.Cloud.ServerUrl, (s, v) => s.Cloud.ServerUrl = v, "Mux Cloud URL.", SettingsTextFormatEnum.Url, "MUX_CLOUD_SERVER_URL"),
                Text("cloud.machineName", Live, s => s.Cloud.MachineName ?? String.Empty, (s, v) => s.Cloud.MachineName = String.IsNullOrWhiteSpace(v) ? null : v.Trim(), "Name shown for this machine; empty uses the host name.", SettingsTextFormatEnum.Any, null),
                Flag("cloud.allowRemoteToolApproval", Live, s => s.Cloud.AllowRemoteToolApproval, (s, v) => s.Cloud.AllowRemoteToolApproval = v, "Let Mux Cloud users approve tools on this machine.", "MUX_CLOUD_ALLOW_REMOTE_TOOL_APPROVAL"),
                Int("cloud.heartbeatSeconds", Live, 5, 300, s => s.Cloud.HeartbeatSeconds, (s, v) => s.Cloud.HeartbeatSeconds = v, "Tunnel heartbeat in seconds."),
                Int("cloud.reconnectMaxDelaySeconds", Live, 5, 3600, s => s.Cloud.ReconnectMaxDelaySeconds, (s, v) => s.Cloud.ReconnectMaxDelaySeconds = v, "Longest wait between reconnects, in seconds."),
                Flag("cloud.allowInvalidCertificates", Live, s => s.Cloud.AllowInvalidCertificates, (s, v) => s.Cloud.AllowInvalidCertificates = v, "Accept invalid TLS certificates from Mux Cloud (testing only).", null)
            };
        }

        private static SettingsField Text(string path, SettingsApplyModeEnum mode, Func<MuxSettings, string> get, Action<MuxSettings, string> set, string description, SettingsTextFormatEnum format, string? env)
        {
            return new SettingsField(path, SettingsFieldTypeEnum.String, mode, s => get(s), (s, v) => set(s, (string?)v ?? String.Empty), description, format: format, environmentVariable: env);
        }

        private static SettingsField Int(string path, SettingsApplyModeEnum mode, long minimum, long maximum, Func<MuxSettings, int> get, Action<MuxSettings, int> set, string description)
        {
            return new SettingsField(path, SettingsFieldTypeEnum.Integer, mode, s => (long)get(s), (s, v) => set(s, (int)Math.Clamp(Convert.ToInt64(v, System.Globalization.CultureInfo.InvariantCulture), minimum, maximum)), description, minimum: minimum, maximum: maximum);
        }

        private static SettingsField Real(string path, SettingsApplyModeEnum mode, double minimum, double maximum, Func<MuxSettings, double> get, Action<MuxSettings, double> set, string description)
        {
            return new SettingsField(path, SettingsFieldTypeEnum.Number, mode, s => get(s), (s, v) => set(s, Math.Clamp(Convert.ToDouble(v, System.Globalization.CultureInfo.InvariantCulture), minimum, maximum)), description, minimum: minimum, maximum: maximum);
        }

        private static SettingsField Flag(string path, SettingsApplyModeEnum mode, Func<MuxSettings, bool> get, Action<MuxSettings, bool> set, string description, string? env)
        {
            return new SettingsField(path, SettingsFieldTypeEnum.Boolean, mode, s => get(s), (s, v) => set(s, v is bool b && b), description, environmentVariable: env);
        }

        private static SettingsField Choice(string path, SettingsApplyModeEnum mode, string[] allowed, Func<MuxSettings, string> get, Action<MuxSettings, string> set, string description)
        {
            return new SettingsField(path, SettingsFieldTypeEnum.Enum, mode, s => get(s), (s, v) => set(s, (string?)v ?? allowed[0]), description, allowedValues: new List<string>(allowed));
        }

        #endregion
    }
}
