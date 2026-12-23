namespace Mux.Cli.Commands
{
    using System;
    using System.Collections.Generic;
    using System.ComponentModel;
    using System.IO;
    using System.Linq;
    using System.Text;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Cli.App;
    using Mux.Cli.Rendering;
    using Mux.Core.Agent;
    using Mux.Core.Approvals;
    using Mux.Core.Enums;
    using Mux.Core.Jobs;
    using Mux.Core.Processes;
    using Mux.Core.Models;
    using Mux.Core.Sessions;
    using Mux.Core.Settings;
    using Mux.Core.Skills;
    using Mux.Core.Tools;
    using Mux.Core.Utility;
    using Mux.Localization;

    /// <summary>
    /// Builds, enriches, classifies, and writes the errors a <c>mux print</c> run reports. Stateless and thread safe.
    /// </summary>
    internal static class PrintErrorReporter
    {
        internal static void EmitBootstrapError(PrintSettings settings, string message)
        {
            EmitBootstrapError(settings, ClassifyBootstrapErrorCode(message), message);
        }

        internal static void EmitBootstrapError(PrintSettings settings, string code, string message)
        {
            OutputFormatEnum format = string.Equals(settings.OutputFormat, "jsonl", StringComparison.OrdinalIgnoreCase)
                ? OutputFormatEnum.Jsonl
                : OutputFormatEnum.Text;

            ErrorEvent errorEvent = StructuredOutputFormatter.CreateErrorEvent(code, message);
            errorEvent.CommandName = "print";
            errorEvent.FailureCategory = "configuration";

            TryPopulateBootstrapMetadata(errorEvent, settings);

            EmitRuntimeError(format, errorEvent, settings.IgnoreCertErrors);
        }

        internal static void EmitRuntimeError(OutputFormatEnum outputFormat, ErrorEvent errorEvent, bool ignoreCertErrors)
        {
            if (outputFormat == OutputFormatEnum.Jsonl)
            {
                Console.WriteLine(StructuredOutputFormatter.FormatEvent(errorEvent));
            }
            else
            {
                Console.Error.WriteLine(ConsoleMessageStyler.Failure(Loc.T("cli.print.error", errorEvent.Message)));
                CertificateWarningHint.WriteIfNeeded(errorEvent.Code, errorEvent.Message, ignoreCertErrors);
            }
        }

        internal static ErrorEvent CreateRuntimeError(string code, string message, ResolvedRuntime runtime)
        {
            ErrorEvent errorEvent = StructuredOutputFormatter.CreateErrorEvent(code, message);
            EnrichErrorEvent(errorEvent, runtime);
            return errorEvent;
        }

        internal static void EnrichErrorEvent(ErrorEvent errorEvent, ResolvedRuntime runtime)
        {
            errorEvent.FailureCategory = string.IsNullOrWhiteSpace(errorEvent.FailureCategory)
                ? ClassifyFailureCategory(errorEvent.Code)
                : errorEvent.FailureCategory;
            errorEvent.EndpointName = string.IsNullOrWhiteSpace(errorEvent.EndpointName) ? runtime.Endpoint.Name : errorEvent.EndpointName;
            errorEvent.AdapterType = string.IsNullOrWhiteSpace(errorEvent.AdapterType) ? runtime.Endpoint.AdapterType.ToString() : errorEvent.AdapterType;
            errorEvent.BaseUrl = string.IsNullOrWhiteSpace(errorEvent.BaseUrl) ? runtime.Endpoint.BaseUrl : errorEvent.BaseUrl;
            errorEvent.Model = string.IsNullOrWhiteSpace(errorEvent.Model) ? runtime.Endpoint.Model : errorEvent.Model;
            errorEvent.CommandName = string.IsNullOrWhiteSpace(errorEvent.CommandName) ? runtime.Metadata.CommandName : errorEvent.CommandName;
            errorEvent.ConfigDirectory = string.IsNullOrWhiteSpace(errorEvent.ConfigDirectory) ? runtime.Metadata.ConfigDirectory : errorEvent.ConfigDirectory;
            errorEvent.EndpointSelectionSource = string.IsNullOrWhiteSpace(errorEvent.EndpointSelectionSource)
                ? runtime.Metadata.EndpointSelectionSource
                : errorEvent.EndpointSelectionSource;
            if (errorEvent.CliOverridesApplied.Count == 0)
            {
                errorEvent.CliOverridesApplied = new List<string>(runtime.Metadata.CliOverridesApplied);
            }
        }

        internal static void TryPopulateBootstrapMetadata(ErrorEvent errorEvent, PrintSettings settings)
        {
            try
            {
                SettingsLoader.EnsureConfigDirectory();
                errorEvent.ConfigDirectory = SettingsLoader.GetConfigDirectory();
                errorEvent.CliOverridesApplied = GetCliOverrides(settings);
                if (!string.IsNullOrWhiteSpace(settings.Endpoint))
                {
                    errorEvent.EndpointSelectionSource = "named_endpoint";
                    errorEvent.EndpointName = settings.Endpoint!;
                }

                if (!string.IsNullOrWhiteSpace(settings.Model))
                {
                    errorEvent.Model = settings.Model!;
                }

                if (!string.IsNullOrWhiteSpace(settings.BaseUrl))
                {
                    errorEvent.BaseUrl = settings.BaseUrl!;
                }

                if (!string.IsNullOrWhiteSpace(settings.AdapterType))
                {
                    errorEvent.AdapterType = settings.AdapterType!;
                }
            }
            catch
            {
                // Best-effort only. Bootstrap error emission should not fail while collecting metadata.
            }
        }

        internal static List<string> GetCliOverrides(CommonSettings settings)
        {
            List<string> overrides = new List<string>();

            if (!string.IsNullOrWhiteSpace(settings.Endpoint)) overrides.Add("endpoint");
            if (!string.IsNullOrWhiteSpace(settings.ConfigDir)) overrides.Add("configDir");
            if (!string.IsNullOrWhiteSpace(settings.Model)) overrides.Add("model");
            if (!string.IsNullOrWhiteSpace(settings.BaseUrl)) overrides.Add("baseUrl");
            if (!string.IsNullOrWhiteSpace(settings.AdapterType)) overrides.Add("adapterType");
            if (settings.Temperature.HasValue) overrides.Add("temperature");
            if (settings.MaxTokens.HasValue) overrides.Add("maxTokens");
            if (!string.IsNullOrWhiteSpace(settings.WorkingDirectory)) overrides.Add("workingDirectory");
            if (!string.IsNullOrWhiteSpace(settings.SystemPrompt)) overrides.Add("systemPrompt");
            if (!string.IsNullOrWhiteSpace(settings.AppendSystemPrompt)) overrides.Add("appendSystemPrompt");
            if (settings.MaxTurns.HasValue) overrides.Add("maxTurns");
            if (settings.MaxTokenBudget.HasValue) overrides.Add("maxTokenBudget");
            if (settings.Yolo) overrides.Add("yolo");
            if (!string.IsNullOrWhiteSpace(settings.ApprovalPolicy)) overrides.Add("approvalPolicy");
            if (!string.IsNullOrWhiteSpace(settings.CompactionStrategy)) overrides.Add("compactionStrategy");
            if (settings.IgnoreCertErrors) overrides.Add("ignoreCertErrors");

            return overrides;
        }

        internal static string ClassifyBootstrapErrorCode(string message)
        {
            if (message.Contains("No endpoint named", StringComparison.OrdinalIgnoreCase))
            {
                return "endpoint_not_found";
            }

            if (message.Contains("--no-mcp", StringComparison.OrdinalIgnoreCase)
                || message.Contains("Approval policy 'ask' is not supported", StringComparison.OrdinalIgnoreCase))
            {
                return "unsupported_option";
            }

            if (message.Contains("Unsupported output format", StringComparison.OrdinalIgnoreCase)
                || message.Contains("Unsupported approval policy", StringComparison.OrdinalIgnoreCase)
                || message.Contains("No prompt provided", StringComparison.OrdinalIgnoreCase))
            {
                return "invalid_argument";
            }

            return "print_error";
        }

        internal static string ClassifyFailureCategory(string code)
        {
            return code switch
            {
                "endpoint_not_found" => "configuration",
                "unsupported_option" => "configuration",
                "invalid_argument" => "configuration",
                "config_error" => "configuration",
                "config_unresolved_env" => "configuration",
                "cancelled" => "cancellation",
                "tool_call_denied" => "approval",
                "approval_error" => "approval",
                "tool_execution_error" => "tool",
                "artifact_write_error" => "filesystem",
                "llm_connection_error" => "network",
                "llm_error" => "backend",
                "llm_stream_error" => "backend",
                "context_limit_exceeded" => "runtime",
                "degenerate_output" => "backend",
                "max_iterations_reached" => "runtime",
                "budget_exceeded" => "runtime",
                "schema_validation_failed" => "validation",
                "print_error" => "unknown",
                _ => "unknown"
            };
        }
    }
}
