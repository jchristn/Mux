namespace Mux.Cli.Commands
{
    using System;
    using Mux.Core.Jobs;

    /// <summary>
    /// Parses and checks the options of a <c>mux print</c> run, reporting the first invalid one. Stateless.
    /// </summary>
    internal static class PrintOptionsParser
    {
        /// <summary>The permission prompt timeout when none is given: 900 seconds.</summary>
        internal const int DefaultPermissionPromptTimeoutSeconds = 900;

        /// <summary>
        /// Parses the settings, and reads the prompt from stdin when none was given as an argument. A failure is written
        /// to the output the settings ask for.
        /// </summary>
        /// <param name="settings">The parsed command settings. Must not be null.</param>
        /// <returns>The options, or null when an error was reported and the command must exit with 1.</returns>
        internal static PrintRunOptions? Parse(PrintSettings settings)
        {
            OutputFormatEnum outputFormat;
            try
            {
                outputFormat = CommandRuntimeResolver.ParseOutputFormat(settings.OutputFormat, OutputFormatEnum.Text, OutputFormatEnum.Json, OutputFormatEnum.Jsonl);
            }
            catch (Exception ex)
            {
                PrintErrorReporter.EmitBootstrapError(settings, ex.Message);
                return null;
            }

            // Collapse output-format + --buffer + --stats/--no-stats into the concrete streaming/stats
            // decisions the run loop acts on. See HeadlessOutputPlan for the mode matrix.
            HeadlessOutputPlan plan = HeadlessOutputPlan.Resolve(outputFormat, settings.Stats, settings.Buffer);

            // Input format: text (default, one prompt) or jsonl (multi-turn records on stdin).
            bool jsonlInput;
            string normalizedInputFormat = (settings.InputFormat ?? "text").Trim().ToLowerInvariant();
            switch (normalizedInputFormat)
            {
                case "text":
                    jsonlInput = false;
                    break;
                case "jsonl":
                    jsonlInput = true;
                    break;
                default:
                    PrintErrorReporter.EmitBootstrapError(settings, $"Unsupported input format '{settings.InputFormat}'. Supported values: text, jsonl."); // i18n: ignore
                    return null;
            }

            // --loop: parse the pacing up front so a typo fails before any model call.
            bool loopRequested = !string.IsNullOrWhiteSpace(settings.Loop);
            TimeSpan? loopInterval = null;
            if (loopRequested)
            {
                if (jsonlInput)
                {
                    PrintErrorReporter.EmitBootstrapError(settings, "--loop cannot be combined with --input-format jsonl.");
                    return null;
                }

                string pacing = settings.Loop!.Trim();
                if (!string.Equals(pacing, "self", StringComparison.OrdinalIgnoreCase))
                {
                    if (!LoopCommand.TryParseInterval(pacing, out TimeSpan parsedInterval))
                    {
                        PrintErrorReporter.EmitBootstrapError(settings, $"Invalid --loop '{settings.Loop}'. Use an interval such as 30s, 5m, or 1h30m, or 'self' for a self-paced loop."); // i18n: ignore
                        return null;
                    }

                    loopInterval = parsedInterval;
                }

                if (settings.LoopMax.HasValue && settings.LoopMax.Value < 1)
                {
                    PrintErrorReporter.EmitBootstrapError(settings, "--loop-max must be at least 1.");
                    return null;
                }
            }
            else if (settings.LoopMax.HasValue)
            {
                PrintErrorReporter.EmitBootstrapError(settings, "--loop-max needs --loop.");
                return null;
            }

            // --permission-prompt-tool: tool calls that need approval are decided by an MCP tool, so ask works headless.
            bool permissionPromptRequested = !string.IsNullOrWhiteSpace(settings.PermissionPromptTool);
            int permissionPromptTimeoutSeconds = settings.PermissionPromptTimeout ?? DefaultPermissionPromptTimeoutSeconds;
            if (permissionPromptRequested)
            {
                if (string.IsNullOrWhiteSpace(settings.McpConfig) || settings.NoMcp)
                {
                    PrintErrorReporter.EmitBootstrapError(settings, "--permission-prompt-tool needs --mcp-config (and not --no-mcp) to reach the prompt tool's server.");
                    return null;
                }

                if (permissionPromptTimeoutSeconds < 10 || permissionPromptTimeoutSeconds > 86400)
                {
                    PrintErrorReporter.EmitBootstrapError(settings, "--permission-prompt-timeout must be between 10 and 86400 seconds.");
                    return null;
                }
            }
            else if (settings.PermissionPromptTimeout.HasValue || !string.IsNullOrWhiteSpace(settings.AutoApproveTools))
            {
                PrintErrorReporter.EmitBootstrapError(settings, "--permission-prompt-timeout and --auto-approve-tools need --permission-prompt-tool.");
                return null;
            }

            // In jsonl input mode the prompt stream is read from stdin (one record per line) inside the run
            // loop; the positional prompt is ignored. In text mode the single prompt comes from the argument
            // or stdin as before.
            string prompt = string.Empty;
            if (!jsonlInput)
            {
                prompt = PrintPromptSource.ResolvePrompt(settings);
                if (string.IsNullOrWhiteSpace(prompt))
                {
                    PrintErrorReporter.EmitBootstrapError(settings, "No prompt provided. Pass a prompt argument or pipe input via stdin."); // i18n: ignore
                    return null;
                }
            }

            return new PrintRunOptions
            {
                OutputFormat = outputFormat,
                Plan = plan,
                JsonlInput = jsonlInput,
                LoopRequested = loopRequested,
                LoopInterval = loopInterval,
                PermissionPromptRequested = permissionPromptRequested,
                PermissionPromptTimeoutSeconds = permissionPromptTimeoutSeconds,
                Prompt = prompt
            };
        }
    }
}
