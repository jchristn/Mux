namespace Mux.Core.Settings
{
    using System.Collections.Generic;
    using System.Linq;
    using Mux.Core.Models;

    /// <summary>
    /// Normalizes <see cref="MuxSettings"/> for persistence: every nested block is rebuilt through its validating
    /// setters, so a hand-edited <c>settings.json</c> is clamped and defaulted the same way as one mux wrote. A new
    /// property must be copied here or it is lost on load.
    /// </summary>
    internal static class SettingsNormalizer
    {
        public static MuxSettings Normalize(MuxSettings settings)
        {
            MuxSettings normalized = new MuxSettings
            {
                SystemPromptPath = settings.SystemPromptPath,
                DefaultApprovalPolicy = settings.DefaultApprovalPolicy,
                ToolTimeoutMs = settings.ToolTimeoutMs,
                ProcessTimeoutMs = settings.ProcessTimeoutMs,
                ContextWindowSafetyMarginPercent = settings.ContextWindowSafetyMarginPercent,
                TokenEstimationRatio = settings.TokenEstimationRatio,
                AutoCompactEnabled = settings.AutoCompactEnabled,
                ContextWarningThresholdPercent = settings.ContextWarningThresholdPercent,
                CompactionStrategy = settings.CompactionStrategy,
                CompactionPreserveTurns = settings.CompactionPreserveTurns,
                MaxAgentIterations = settings.MaxAgentIterations,
                MaxTokenBudget = settings.MaxTokenBudget,
                MaxConcurrency = settings.MaxConcurrency,
                DefaultEnqueueBehavior = settings.DefaultEnqueueBehavior,
                IgnoreCertErrors = settings.IgnoreCertErrors,
                ShowBoundaryLines = settings.ShowBoundaryLines,
                TuiTheme = settings.TuiTheme,
                ColorPalette = settings.ColorPalette,
                CustomPalettes = settings.CustomPalettes ?? new List<Mux.Core.Theming.ColorPalette>(),
                CursorBlink = settings.CursorBlink,
                SkillsEnabled = settings.SkillsEnabled,
                SkillRefreshIntervalSeconds = settings.SkillRefreshIntervalSeconds,
                SkillsDirectory = settings.SkillsDirectory,
                ProjectSkillsEnabled = settings.ProjectSkillsEnabled,
                ProjectSkillRoots = settings.ProjectSkillRoots,
                SkillListingMode = settings.SkillListingMode,
                ProjectInstructionsEnabled = settings.ProjectInstructionsEnabled,
                ProjectInstructionsMaxBytes = settings.ProjectInstructionsMaxBytes,
                FileMentionMaxBytes = settings.FileMentionMaxBytes,
                LoopMaxIterations = settings.LoopMaxIterations,
                LoopMinIntervalSeconds = settings.LoopMinIntervalSeconds,
                BackgroundProcessMaxConcurrent = settings.BackgroundProcessMaxConcurrent,
                BackgroundProcessOutputBytes = settings.BackgroundProcessOutputBytes,
                McpServeApiKey = settings.McpServeApiKey,
                MemoryEnabled = settings.MemoryEnabled,
                MemoryMaxBytes = settings.MemoryMaxBytes,
                SkillProdPattern = settings.SkillProdPattern,
                TaskPlanningEnabled = settings.TaskPlanningEnabled,
                TaskParallelismEnabled = settings.TaskParallelismEnabled,
                SetupCompleted = settings.SetupCompleted,
                ExternalSearch = NormalizeExternalSearchSettings(settings.ExternalSearch),
                Context = NormalizeContextSettings(settings.Context),
                Rest = NormalizeRestServerSettings(settings.Rest),
                Telemetry = NormalizeTelemetrySettings(settings.Telemetry),
                Observability = NormalizeObservabilitySettings(settings.Observability),
                Cloud = NormalizeCloudSettings(settings.Cloud),
                Verify = (settings.Verify ?? new VerifySettings()).Clone(),
                ApprovalRules = Mux.Core.Approvals.Rules.ApprovalRuleValidator.NormalizeList(settings.ApprovalRules, Enums.ApprovalRuleSourceEnum.User),
                Pricing = NormalizePricingSettings(settings.Pricing),
                Update = (settings.Update ?? new UpdateSettings()).Clone(),
                Limits = (settings.Limits ?? new LimitsSettings()).Clone()
            };

            return normalized;
        }

        private static PricingSettings NormalizePricingSettings(PricingSettings? pricing)
        {
            PricingSettings source = pricing ?? new PricingSettings();
            WeathertopSettings weathertop = source.Weathertop ?? new WeathertopSettings();

            // Re-assigning through the setters re-normalizes and clamps every value.
            return new PricingSettings
            {
                Source = source.Source,
                RefreshHours = source.RefreshHours,
                OverridesWin = source.OverridesWin,
                AutoRefresh = source.AutoRefresh,
                Weathertop = new WeathertopSettings
                {
                    BaseUrl = weathertop.BaseUrl,
                    Providers = weathertop.Providers,
                    TimeoutSeconds = weathertop.TimeoutSeconds,
                    MaxRetryAfterSeconds = weathertop.MaxRetryAfterSeconds
                }
            };
        }

        private static ContextSettings NormalizeContextSettings(ContextSettings? context)
        {
            ContextSettings source = context ?? new ContextSettings();

            // Re-assigning through the setters re-normalizes and clamps every value.
            return new ContextSettings
            {
                LargeFileMode = source.LargeFileMode,
                InlineThresholdBytes = source.InlineThresholdBytes,
                InlineContextWindowFraction = source.InlineContextWindowFraction,
                SummaryChunkLines = source.SummaryChunkLines,
                SummaryCacheEnabled = source.SummaryCacheEnabled,
                SummaryCacheRetentionDays = source.SummaryCacheRetentionDays
            };
        }

        private static TelemetrySettings NormalizeTelemetrySettings(TelemetrySettings? settings)
        {
            if (settings == null)
            {
                return new TelemetrySettings();
            }

            // Re-run the validating setters on a fresh instance so a hand-edited settings.json is clamped
            // (retention range, max-rows floor) the same way a freshly loaded one is.
            return new TelemetrySettings
            {
                Enabled = settings.Enabled,
                RetentionDays = settings.RetentionDays,
                DatabasePath = settings.DatabasePath,
                PricingEnabled = settings.PricingEnabled,
                MaxRows = settings.MaxRows
            };
        }

        private static ObservabilitySettings NormalizeObservabilitySettings(ObservabilitySettings? settings)
        {
            if (settings == null)
            {
                return new ObservabilitySettings();
            }

            // Re-run the validating setters so a hand-edited settings.json is clamped/normalized.
            return new ObservabilitySettings
            {
                Enabled = settings.Enabled,
                ServiceName = settings.ServiceName,
                OtlpEnabled = settings.OtlpEnabled,
                OtlpEndpoint = settings.OtlpEndpoint,
                OtlpProtocol = settings.OtlpProtocol,
                PrometheusEnabled = settings.PrometheusEnabled,
                PrometheusHostname = settings.PrometheusHostname,
                PrometheusPort = settings.PrometheusPort,
                LogsEnabled = settings.LogsEnabled,
                LokiEnabled = settings.LokiEnabled,
                LokiEndpoint = settings.LokiEndpoint,
                TraceSamplingRatio = settings.TraceSamplingRatio,
                MetricsExportIntervalMs = settings.MetricsExportIntervalMs,
                GrafanaUrl = settings.GrafanaUrl,
                PrometheusUrl = settings.PrometheusUrl,
                TempoUrl = settings.TempoUrl,
                LokiUrl = settings.LokiUrl
            };
        }

        private static RestServerSettings NormalizeRestServerSettings(RestServerSettings? settings)
        {
            if (settings == null)
            {
                return new RestServerSettings();
            }

            // Re-run the validating setters on a fresh instance so a hand-edited settings.json is
            // clamped/normalized (port range, blank-host fallback) the same way a freshly loaded one is.
            return new RestServerSettings
            {
                Hostname = settings.Hostname,
                Port = settings.Port,
                Ssl = settings.Ssl,
                ApiKey = settings.ApiKey,
                CorsAllowOrigin = settings.CorsAllowOrigin,
                AllowedOrigins = new List<string>(settings.AllowedOrigins),
                RequestHistory = new RequestHistorySettings
                {
                    Enabled = settings.RequestHistory.Enabled,
                    RetentionDays = settings.RequestHistory.RetentionDays,
                    MaxBodyBytes = settings.RequestHistory.MaxBodyBytes,
                    MaxEntries = settings.RequestHistory.MaxEntries
                }
            };
        }

        private static CloudSettings NormalizeCloudSettings(CloudSettings? settings)
        {
            if (settings == null)
            {
                return new CloudSettings();
            }

            // Re-run the validating setters so hand-edited values are clamped and blank strings collapse to defaults.
            return new CloudSettings
            {
                Enabled = settings.Enabled,
                ServerUrl = settings.ServerUrl,
                MachineId = settings.MachineId,
                MachineName = settings.MachineName,
                MachineSecret = settings.MachineSecret,
                AccountEmail = settings.AccountEmail,
                AllowRemoteToolApproval = settings.AllowRemoteToolApproval,
                HeartbeatSeconds = settings.HeartbeatSeconds,
                ReconnectMaxDelaySeconds = settings.ReconnectMaxDelaySeconds,
                AllowInvalidCertificates = settings.AllowInvalidCertificates
            };
        }

        private static ExternalSearchSettings NormalizeExternalSearchSettings(ExternalSearchSettings settings)
        {
            ExternalSearchSettings normalized = new ExternalSearchSettings
            {
                Enabled = settings?.Enabled ?? false,
                AllowFallback = settings?.AllowFallback ?? true
            };

            List<ExternalSearchProviderConfig> providers = new List<ExternalSearchProviderConfig>();
            bool defaultAssigned = false;

            foreach (ExternalSearchProviderConfig provider in settings?.Providers ?? new List<ExternalSearchProviderConfig>())
            {
                if (provider == null)
                {
                    continue;
                }

                ExternalSearchProviderConfig copy = new ExternalSearchProviderConfig
                {
                    Id = provider.Id,
                    Name = provider.Name,
                    ProviderType = provider.ProviderType,
                    Endpoint = provider.Endpoint,
                    ApiKey = provider.ApiKey,
                    Enabled = provider.Enabled,
                    IsDefault = provider.Enabled && provider.IsDefault && !defaultAssigned,
                    TimeoutMs = provider.TimeoutMs
                };

                if (copy.IsDefault)
                {
                    defaultAssigned = true;
                }

                providers.Add(copy);
            }

            if (!defaultAssigned)
            {
                ExternalSearchProviderConfig? firstEnabled = providers.FirstOrDefault(provider => provider.Enabled);
                if (firstEnabled != null)
                {
                    firstEnabled.IsDefault = true;
                }
            }

            normalized.Providers = providers;
            return normalized;
        }
    }
}
