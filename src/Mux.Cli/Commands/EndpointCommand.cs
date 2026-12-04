namespace Mux.Cli.Commands
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Cli.Rendering;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Core.Utility;
    using Mux.Localization;

    /// <summary>
    /// Lists or shows configured endpoints in a machine-readable form.
    /// </summary>
    public class EndpointCommand : AsyncCommand<EndpointSettings>
    {
        private static readonly Translator _English = new Translator(LocaleRegistry.SourceLocaleCode);

        /// <inheritdoc />
        public override async Task<int> ExecuteAsync(CommandContext context, EndpointSettings settings, CancellationToken cancellationToken)
        {
            using IDisposable configScope = SettingsLoader.PushConfigDirectoryOverride(settings.ConfigDir);

            OutputFormatEnum outputFormat;
            try
            {
                outputFormat = CommandRuntimeResolver.ParseOutputFormat(settings.OutputFormat, OutputFormatEnum.Text, OutputFormatEnum.Json);
            }
            catch (Exception ex)
            {
                EmitError(settings.OutputFormat, "invalid_argument", ex.Message, SettingsLoader.GetConfigDirectory());
                return 1;
            }

            try
            {
                SettingsLoader.EnsureConfigDirectory();
                string configDirectory = SettingsLoader.GetConfigDirectory();
                List<EndpointConfig> endpoints = SettingsLoader.LoadEndpoints();
                MuxSettings muxSettings = SettingsLoader.LoadSettings();
                string action = (settings.Action ?? string.Empty).Trim().ToLowerInvariant();

                switch (action)
                {
                    case "list":
                    case "ls":
                        return HandleList(outputFormat, configDirectory, endpoints, muxSettings);
                    case "show":
                        return HandleShow(outputFormat, configDirectory, endpoints, settings.Name, muxSettings);
                    case "models":
                        return await HandleModelsAsync(outputFormat, configDirectory, endpoints, muxSettings, settings.Name, cancellationToken).ConfigureAwait(false);
                    default:
                        EmitError(outputFormat, "invalid_argument", Message(outputFormat, "cli.endpoint.usage"), configDirectory);
                        return 1;
                }
            }
            catch (Exception ex)
            {
                EmitError(outputFormat, "endpoint_error", ex.Message, SettingsLoader.GetConfigDirectory());
                return 1;
            }
        }

        private static int HandleList(OutputFormatEnum outputFormat, string configDirectory, List<EndpointConfig> endpoints, MuxSettings muxSettings)
        {
            List<EndpointInspectionRecord> inspected = endpoints.Select(endpoint => ToInspectionRecord(endpoint, muxSettings)).ToList();
            EndpointListResult result = new EndpointListResult
            {
                Success = true,
                ConfigDirectory = configDirectory,
                Endpoints = inspected
            };

            if (outputFormat == OutputFormatEnum.Json)
            {
                Console.WriteLine(StructuredOutputFormatter.FormatObject(result));
            }
            else
            {
                Table table = new Table();
                table.AddColumn(Loc.T("cli.endpoint.columnName"));
                table.AddColumn(Loc.T("cli.endpoint.columnAdapter"));
                table.AddColumn(Loc.T("cli.endpoint.columnModel"));
                table.AddColumn(Loc.T("cli.endpoint.columnBaseUrl"));
                table.AddColumn(Loc.T("cli.endpoint.columnDefault"));
                table.AddColumn(Loc.T("cli.endpoint.columnApproval"));
                table.AddColumn(Loc.T("cli.endpoint.columnIterations"));
                table.AddColumn(Loc.T("cli.endpoint.columnTools"));

                foreach (EndpointInspectionRecord endpoint in inspected)
                {
                    table.AddRow(
                        endpoint.Name,
                        endpoint.AdapterType,
                        endpoint.Model,
                        endpoint.BaseUrl,
                        endpoint.IsDefault ? Loc.T("cli.endpoint.yes") : Loc.T("cli.endpoint.no"),
                        endpoint.AutoApproveTools ? "[green]auto[/]" : "ask",
                        FormatEndpointIterationsForTable(endpoint),
                        endpoint.ToolsEnabled ? Loc.T("cli.endpoint.enabled") : Loc.T("cli.endpoint.disabled"));
                }

                AnsiConsole.Write(table);
            }

            return 0;
        }

        private static int HandleShow(OutputFormatEnum outputFormat, string configDirectory, List<EndpointConfig> endpoints, string? endpointName, MuxSettings muxSettings)
        {
            if (string.IsNullOrWhiteSpace(endpointName))
            {
                EmitError(outputFormat, "invalid_argument", Message(outputFormat, "cli.endpoint.showUsage"), configDirectory);
                return 1;
            }

            EndpointConfig? found = endpoints.FirstOrDefault(
                endpoint => string.Equals(endpoint.Name, endpointName, StringComparison.OrdinalIgnoreCase));

            if (found == null)
            {
                EmitError(outputFormat, "endpoint_not_found", Message(outputFormat, "cli.endpoint.notFound", endpointName, System.IO.Path.Combine(configDirectory, "endpoints.json")), configDirectory);
                return 1;
            }

            EndpointInspectionRecord inspected = ToInspectionRecord(found, muxSettings);
            EndpointShowResult result = new EndpointShowResult
            {
                Success = true,
                ConfigDirectory = configDirectory,
                Endpoint = inspected
            };

            if (outputFormat == OutputFormatEnum.Json)
            {
                Console.WriteLine(StructuredOutputFormatter.FormatObject(result));
            }
            else
            {
                WriteTextEndpoint(inspected);
            }

            return 0;
        }

        private static async Task<int> HandleModelsAsync(
            OutputFormatEnum outputFormat,
            string configDirectory,
            List<EndpointConfig> endpoints,
            MuxSettings muxSettings,
            string? endpointName,
            CancellationToken cancellationToken)
        {
            List<EndpointConfig> targets = endpoints;
            if (!string.IsNullOrWhiteSpace(endpointName))
            {
                EndpointConfig? found = endpoints.FirstOrDefault(
                    endpoint => string.Equals(endpoint.Name, endpointName, StringComparison.OrdinalIgnoreCase));

                if (found == null)
                {
                    EmitError(outputFormat, "endpoint_not_found", Message(outputFormat, "cli.endpoint.notFound", endpointName, System.IO.Path.Combine(configDirectory, "endpoints.json")), configDirectory);
                    return 1;
                }

                targets = new List<EndpointConfig> { found };
            }

            List<EndpointModelListing> listings = new List<EndpointModelListing>();
            foreach (EndpointConfig endpoint in targets)
            {
                EndpointModelListResult result = await EndpointModelLister
                    .ListModelsAsync(endpoint, muxSettings.IgnoreCertErrors, cancellationToken)
                    .ConfigureAwait(false);

                listings.Add(new EndpointModelListing
                {
                    Name = endpoint.Name,
                    AdapterType = endpoint.AdapterType.ToString(),
                    BaseUrl = endpoint.BaseUrl,
                    ConfiguredModel = endpoint.Model,
                    IsDefault = endpoint.IsDefault,
                    Success = result.Success,
                    Models = result.Models,
                    ModelCount = result.Models.Count,
                    ErrorCode = result.ErrorCode,
                    ErrorMessage = result.ErrorMessage
                });
            }

            EndpointModelsResult payload = new EndpointModelsResult
            {
                Success = listings.All(listing => listing.Success),
                ConfigDirectory = configDirectory,
                Endpoints = listings
            };

            if (outputFormat == OutputFormatEnum.Json)
            {
                Console.WriteLine(StructuredOutputFormatter.FormatObject(payload));
            }
            else
            {
                WriteModelsTable(listings);
            }

            // A reachable-but-empty catalog is still a success; only a backend query failure fails the command.
            return listings.All(listing => listing.Success) ? 0 : 1;
        }

        private static void WriteModelsTable(List<EndpointModelListing> listings)
        {
            Table table = new Table();
            table.AddColumn(Loc.T("cli.endpoint.columnEndpoint"));
            table.AddColumn(Loc.T("cli.endpoint.columnAdapter"));
            table.AddColumn(Loc.T("cli.endpoint.columnModel"));
            table.AddColumn(Loc.T("cli.endpoint.columnNotes"));

            foreach (EndpointModelListing listing in listings)
            {
                if (!listing.Success)
                {
                    table.AddRow(
                        Markup.Escape(listing.Name),
                        Markup.Escape(listing.AdapterType),
                        Loc.T("cli.endpoint.queryFailed"),
                        $"[red]{Markup.Escape(listing.ErrorCode)}: {Markup.Escape(listing.ErrorMessage)}[/]");
                    continue;
                }

                if (listing.Models.Count == 0)
                {
                    table.AddRow(
                        Markup.Escape(listing.Name),
                        Markup.Escape(listing.AdapterType),
                        Loc.T("cli.endpoint.noneAdvertised"),
                        string.Empty);
                    continue;
                }

                bool first = true;
                foreach (string model in listing.Models)
                {
                    bool isConfigured = string.Equals(model, listing.ConfiguredModel, StringComparison.OrdinalIgnoreCase);
                    table.AddRow(
                        first ? Markup.Escape(listing.Name) : string.Empty,
                        first ? Markup.Escape(listing.AdapterType) : string.Empty,
                        Markup.Escape(model),
                        isConfigured ? Loc.T("cli.endpoint.configured") : string.Empty);
                    first = false;
                }
            }

            AnsiConsole.Write(table);
        }

        private static EndpointInspectionRecord ToInspectionRecord(EndpointConfig endpoint, MuxSettings muxSettings)
        {
            BackendQuirks quirks = endpoint.Quirks ?? Defaults.QuirksForAdapter(endpoint.AdapterType);
            Dictionary<string, string> headers = endpoint.Headers ?? new Dictionary<string, string>();
            bool hasEndpointIterationOverride = endpoint.MaxAgentIterations.HasValue;

            return new EndpointInspectionRecord
            {
                Name = endpoint.Name,
                AdapterType = endpoint.AdapterType.ToString(),
                BaseUrl = endpoint.BaseUrl,
                Model = endpoint.Model,
                IsDefault = endpoint.IsDefault,
                MaxTokens = endpoint.MaxTokens,
                Temperature = endpoint.Temperature,
                ContextWindow = endpoint.ContextWindow,
                TimeoutMs = endpoint.TimeoutMs,
                AutoApproveTools = endpoint.AutoApproveTools,
                ToolAutoApproveSeconds = endpoint.ToolAutoApproveSeconds,
                MaxAgentIterations = endpoint.MaxAgentIterations,
                EffectiveMaxAgentIterations = muxSettings.GetEffectiveMaxAgentIterations(endpoint),
                MaxAgentIterationsSource = hasEndpointIterationOverride ? "endpoint" : "settings",
                ToolsEnabled = quirks.SupportsTools,
                HeaderNames = headers.Keys.OrderBy(key => key, StringComparer.OrdinalIgnoreCase).ToList(),
                Headers = headers.ToDictionary(
                    pair => pair.Key,
                    pair => string.IsNullOrWhiteSpace(pair.Value) ? string.Empty : "[redacted]"),
                Advisories = Mux.Core.Settings.EndpointAdvisories.For(endpoint).Select(advisory => advisory.Message).ToList()
            };
        }

        private static void WriteTextEndpoint(EndpointInspectionRecord endpoint)
        {
            AnsiConsole.MarkupLine(Loc.T("cli.endpoint.fieldName", Markup.Escape(endpoint.Name)));
            AnsiConsole.MarkupLine(Loc.T("cli.endpoint.fieldAdapter", Markup.Escape(endpoint.AdapterType)));
            AnsiConsole.MarkupLine(Loc.T("cli.endpoint.fieldBaseUrl", Markup.Escape(endpoint.BaseUrl)));
            AnsiConsole.MarkupLine(Loc.T("cli.endpoint.fieldModel", Markup.Escape(endpoint.Model)));
            AnsiConsole.MarkupLine(Loc.T("cli.endpoint.fieldDefault", endpoint.IsDefault ? Loc.T("cli.endpoint.yes") : Loc.T("cli.endpoint.no")));
            AnsiConsole.MarkupLine(Loc.T("cli.endpoint.fieldMaxTokens", endpoint.MaxTokens));
            AnsiConsole.MarkupLine(Loc.T("cli.endpoint.fieldTemperature", endpoint.Temperature));
            AnsiConsole.MarkupLine(Loc.T("cli.endpoint.fieldContextWindow", endpoint.ContextWindow));
            AnsiConsole.MarkupLine(Loc.T("cli.endpoint.fieldTimeout", endpoint.TimeoutMs));
            AnsiConsole.MarkupLine(Loc.T("cli.endpoint.fieldToolApproval", endpoint.AutoApproveTools ? "[green]auto[/]" : "ask"));
            AnsiConsole.MarkupLine(Loc.T("cli.endpoint.fieldToolAutoApproveSeconds", endpoint.ToolAutoApproveSeconds.HasValue ? endpoint.ToolAutoApproveSeconds.Value.ToString(CultureInfo.InvariantCulture) : Loc.T("cli.endpoint.global")));
            AnsiConsole.MarkupLine(Loc.T("cli.endpoint.fieldMaxAgentIterations", Markup.Escape(FormatEndpointIterationsForText(endpoint))));
            AnsiConsole.MarkupLine(Loc.T("cli.endpoint.fieldToolCalling", endpoint.ToolsEnabled ? Loc.T("cli.endpoint.enabled") : Loc.T("cli.endpoint.disabled")));
            if (endpoint.HeaderNames.Count > 0)
            {
                AnsiConsole.MarkupLine(Loc.T("cli.endpoint.fieldHeaders", Markup.Escape(string.Join(", ", endpoint.HeaderNames))));
            }
            else
            {
                AnsiConsole.MarkupLine(Loc.T("cli.endpoint.fieldHeaders", Loc.T("cli.endpoint.none")));
            }

            foreach (string advisory in endpoint.Advisories)
            {
                AnsiConsole.MarkupLine(Loc.T("cli.endpoint.note", Markup.Escape(advisory)));
            }
        }

        private static string FormatEndpointIterationsForTable(EndpointInspectionRecord endpoint)
        {
            return endpoint.MaxAgentIterations.HasValue
                ? endpoint.EffectiveMaxAgentIterations.ToString()
                : Loc.T("cli.endpoint.iterationsGlobal", endpoint.EffectiveMaxAgentIterations);
        }

        private static string FormatEndpointIterationsForText(EndpointInspectionRecord endpoint)
        {
            return endpoint.MaxAgentIterations.HasValue
                ? endpoint.EffectiveMaxAgentIterations.ToString()
                : Loc.T("cli.endpoint.iterationsInheritGlobal", endpoint.EffectiveMaxAgentIterations);
        }

        private static string Message(OutputFormatEnum outputFormat, string key, params object?[] args)
        {
            return outputFormat == OutputFormatEnum.Json ? _English.T(key, args) : Loc.T(key, args);
        }

        private static void EmitError(OutputFormatEnum outputFormat, string errorCode, string message, string configDirectory)
        {
            if (outputFormat == OutputFormatEnum.Json)
            {
                Console.WriteLine(StructuredOutputFormatter.FormatObject(new EndpointInspectionErrorResult
                {
                    Success = false,
                    ErrorCode = errorCode,
                    ErrorMessage = message,
                    ConfigDirectory = configDirectory
                }));
            }
            else
            {
                Console.Error.WriteLine(message);
            }
        }

        private static void EmitError(string? outputFormatValue, string errorCode, string message, string configDirectory)
        {
            bool wantsJson = string.Equals(outputFormatValue, "json", StringComparison.OrdinalIgnoreCase);
            EmitError(wantsJson ? OutputFormatEnum.Json : OutputFormatEnum.Text, errorCode, message, configDirectory);
        }
    }
}
