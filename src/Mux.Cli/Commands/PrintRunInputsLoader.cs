namespace Mux.Cli.Commands
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Jobs;
    using Mux.Core.Models;
    using Mux.Core.Sessions;
    using Mux.Core.Settings;

    /// <summary>
    /// Loads what a <c>mux print</c> run works from, reporting the first thing that cannot be loaded. Stateless.
    /// </summary>
    internal static class PrintRunInputsLoader
    {
        /// <summary>
        /// Resolves the runtime, loop limits, last-message path, session, output schema, and MCP servers, in that order.
        /// A failure is written to the output the settings ask for.
        /// </summary>
        /// <param name="settings">The parsed command settings. Must not be null.</param>
        /// <param name="options">The checked options. Must not be null.</param>
        /// <param name="cancellationToken">A token to observe for cancellation while the session is read.</param>
        /// <returns>The inputs, or null when an error was reported and the command must exit with 1.</returns>
        internal static async Task<PrintRunInputs?> LoadAsync(PrintSettings settings, PrintRunOptions options, CancellationToken cancellationToken)
        {
            // MCP is opt-in for print: supplying --mcp-config enables it (unless --no-mcp overrides). This
            // keeps a plain `mux print` hermetic while allowing scripted MCP tool use when asked for.
            bool mcpConfigSupplied = !string.IsNullOrWhiteSpace(settings.McpConfig);
            bool mcpRequested = mcpConfigSupplied && !settings.NoMcp;

            ResolvedRuntime runtime;
            try
            {
                runtime = CommandRuntimeResolver.ResolveRuntime(settings, "print", supportsMcp: mcpConfigSupplied, allowAskApproval: options.PermissionPromptRequested);
                SettingsLoader.ValidateEnvironmentReferences(runtime.Endpoint);
            }
            catch (UnresolvedEnvironmentReferenceException ex)
            {
                PrintErrorReporter.EmitBootstrapError(settings, UnresolvedEnvironmentReferenceException.ErrorCode, ex.Message);
                return null;
            }
            catch (Exception ex)
            {
                PrintErrorReporter.EmitBootstrapError(settings, ex.Message);
                return null;
            }

            LoopScheduler? loopScheduler = null;
            if (options.LoopRequested)
            {
                loopScheduler = new LoopScheduler(runtime.MuxSettings.LoopMaxIterations, runtime.MuxSettings.LoopMinIntervalSeconds);
                if (options.LoopInterval.HasValue && options.LoopInterval.Value.TotalSeconds < loopScheduler.MinIntervalSeconds)
                {
                    PrintErrorReporter.EmitBootstrapError(settings, $"--loop interval must be at least {LoopCommand.FormatInterval(TimeSpan.FromSeconds(loopScheduler.MinIntervalSeconds))} (setting loopMinIntervalSeconds).");
                    return null;
                }
            }

            string? outputLastMessagePath;
            try
            {
                outputLastMessagePath = PrintLastMessageFile.PreparePath(settings.OutputLastMessage);
            }
            catch (Exception ex)
            {
                PrintErrorReporter.EmitBootstrapError(settings, $"Invalid --output-last-message path: {ex.Message}"); // i18n: ignore
                return null;
            }

            // Resolve any requested session up front so the run can continue its history and so its id is
            // surfaced on the run events. Persistence is opt-in: a plain `mux print` remains stateless and
            // only a session flag (--resume / --continue / --session-id / --fork-session) engages the store.
            SessionStore? sessionStore = null;
            SessionSnapshot? loadedSnapshot = null;
            string sessionId = string.Empty;
            bool persistSession = false;
            bool sessionRequested = !string.IsNullOrWhiteSpace(settings.Resume)
                || settings.Continue
                || !string.IsNullOrWhiteSpace(settings.SessionId)
                || settings.ForkSession;

            if (sessionRequested)
            {
                // Resolve the sessions directory via the config directory (honoring MUX_CONFIG_DIR) so headless
                // resume/continue reads the same store as the interactive TUI, desktop, and web surfaces.
                sessionStore = new SessionStore(Path.Combine(SettingsLoader.GetConfigDirectory(), "sessions"));
                try
                {
                    loadedSnapshot = await PrintSessionResolver.ResolveSessionSnapshotAsync(sessionStore, settings, cancellationToken).ConfigureAwait(false);
                }
                catch (InvalidOperationException ex)
                {
                    PrintErrorReporter.EmitBootstrapError(settings, ex.Message);
                    return null;
                }

                persistSession = !settings.NoSessionPersistence;
                sessionId = PrintSessionResolver.ResolveEffectiveSessionId(settings, loadedSnapshot);
            }

            // Load and validate the optional output schema up front, and fold its directive into the system
            // prompt so the model is told to conform. The response is checked against it after the run.
            string? outputSchemaJson = null;
            if (!string.IsNullOrWhiteSpace(settings.OutputSchema))
            {
                try
                {
                    string schemaPath = Path.GetFullPath(Environment.ExpandEnvironmentVariables(settings.OutputSchema!.Trim()));
                    outputSchemaJson = File.ReadAllText(schemaPath);
                }
                catch (Exception ex)
                {
                    PrintErrorReporter.EmitBootstrapError(settings, $"Invalid --output-schema path: {ex.Message}"); // i18n: ignore
                    return null;
                }

                if (!OutputSchemaValidator.IsValidSchemaDocument(outputSchemaJson, out string schemaError))
                {
                    PrintErrorReporter.EmitBootstrapError(settings, $"--output-schema is not valid JSON: {schemaError}");
                    return null;
                }
            }

            string effectiveSystemPrompt = outputSchemaJson == null
                ? runtime.SystemPrompt
                : runtime.SystemPrompt + Environment.NewLine + Environment.NewLine + BuildSchemaDirective(outputSchemaJson);

            // Load MCP servers for the run (from --mcp-config, plus the config directory unless strict).
            List<McpServerConfig> mcpServers = new List<McpServerConfig>();
            if (mcpRequested)
            {
                try
                {
                    mcpServers = LoadMcpServersForPrint(settings);
                }
                catch (Exception ex)
                {
                    PrintErrorReporter.EmitBootstrapError(settings, $"Invalid --mcp-config: {ex.Message}"); // i18n: ignore
                    return null;
                }
            }

            return new PrintRunInputs
            {
                Runtime = runtime,
                LoopScheduler = loopScheduler,
                OutputLastMessagePath = outputLastMessagePath,
                SessionStore = sessionStore,
                LoadedSnapshot = loadedSnapshot,
                SessionId = sessionId,
                PersistSession = persistSession,
                OutputSchemaJson = outputSchemaJson,
                SystemPrompt = effectiveSystemPrompt,
                McpRequested = mcpRequested,
                McpServers = mcpServers
            };
        }

        private static List<McpServerConfig> LoadMcpServersForPrint(PrintSettings settings)
        {
            string raw = settings.McpConfig!.Trim();
            string json = raw.StartsWith("{", StringComparison.Ordinal)
                ? raw
                : File.ReadAllText(Path.GetFullPath(Environment.ExpandEnvironmentVariables(raw)));

            List<McpServerConfig> servers = new List<McpServerConfig>(SettingsLoader.ParseMcpServers(json));

            // Unless strict, merge in the config directory's servers so --mcp-config adds to, rather than
            // replaces, the standing configuration.
            if (!settings.StrictMcpConfig)
            {
                servers.AddRange(SettingsLoader.LoadMcpServers());
            }

            return servers;
        }

        private static string BuildSchemaDirective(string schemaJson)
        {
            return "You must respond with a single JSON value that strictly conforms to the following JSON " // i18n: ignore
                + "Schema. Output only the JSON value: no prose, no explanation, and no Markdown code fences." // i18n: ignore
                + Environment.NewLine + Environment.NewLine
                + "JSON Schema:" + Environment.NewLine + schemaJson; // i18n: ignore
        }
    }
}
