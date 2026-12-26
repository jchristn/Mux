namespace Mux.Cli.Commands
{
    using System;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Agent;
    using Mux.Core.Utility;
    using Mux.Localization;

    /// <summary>
    /// Single-shot command that runs a prompt through the agent and prints the result to stdout.
    /// Designed for use in pipelines and non-interactive contexts.
    /// </summary>
    public class PrintCommand : AsyncCommand<PrintSettings>
    {
        #region Public-Methods

        /// <summary>
        /// Executes the single-shot print command.
        /// </summary>
        /// <param name="context">The command context.</param>
        /// <param name="settings">The resolved command settings.</param>
        /// <param name="cancellationToken">A token to observe for cancellation requests.</param>
        /// <returns>Exit code: 0 success, 1 error, 2 tool denied.</returns>
        public override async Task<int> ExecuteAsync(CommandContext context, PrintSettings settings, CancellationToken cancellationToken)
        {
            PrintRunOptions? options = PrintOptionsParser.Parse(settings);
            if (options == null)
            {
                return 1;
            }

            PrintRunInputs? inputs = await PrintRunInputsLoader.LoadAsync(settings, options, cancellationToken).ConfigureAwait(false);
            if (inputs == null)
            {
                return 1;
            }

            ResolvedRuntime runtime = inputs.Runtime;

            // Durable usage telemetry for the one-shot run. Best-effort; disposed below to flush events.
            Mux.Core.Telemetry.UsageTelemetry usageTelemetry = Mux.Core.Telemetry.UsageTelemetry.Create(
                runtime.MuxSettings, runtime.Metadata.ConfigDirectory, null);

            AgentLoopOptions loopOptions = PrintLoopOptionsBuilder.Build(settings, inputs, usageTelemetry);

            int exitCode = 0;

            if (runtime.MuxSettings.IgnoreCertErrors)
            {
                Console.Error.WriteLine(ConsoleMessageStyler.Notification(Loc.T("cli.print.tlsValidationDisabled")));
            }

            PrintToolHost tools = new PrintToolHost();

            using (CancellationTokenSource cts = new CancellationTokenSource())
            {
                Console.CancelKeyPress += (object? sender, ConsoleCancelEventArgs e) =>
                {
                    e.Cancel = true;
                    cts.Cancel();
                };

                try
                {
                    await tools.AttachAsync(loopOptions, settings, options, inputs, cts.Token).ConfigureAwait(false);

                    PrintTurnSequence turns = new PrintTurnSequence(settings, options, inputs, loopOptions, tools.Skills);
                    await turns.RunAsync(cts.Token).ConfigureAwait(false);
                    exitCode = turns.ExitCode;

                    if (exitCode == 0 && !string.IsNullOrWhiteSpace(inputs.OutputLastMessagePath))
                    {
                        PrintLastMessageFile.Write(inputs.OutputLastMessagePath!, turns.LastAssistantText);
                    }

                    // Persist the resumable session (opt-in). Saved after the run(s) so the stored history is
                    // exactly what the loop produced; the leading system message is dropped because the loop
                    // re-adds it from the system prompt on the next resume.
                    if (inputs.PersistSession && inputs.SessionStore != null && turns.LatestConversation.Count > 0)
                    {
                        await PrintSessionResolver.PersistSessionAsync(
                            inputs.SessionStore,
                            inputs.SessionId,
                            inputs.LoadedSnapshot,
                            runtime,
                            options.JsonlInput ? "(multi-turn session)" : options.Prompt, // i18n: ignore
                            turns.LatestConversation,
                            settings.Labels,
                            settings.Tags,
                            cancellationToken).ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException)
                {
                    PrintErrorReporter.EmitRuntimeError(
                        options.OutputFormat,
                        PrintErrorReporter.CreateRuntimeError("cancelled", "Operation was cancelled.", runtime), // i18n: ignore
                        runtime.MuxSettings.IgnoreCertErrors);
                    exitCode = 1;
                }
                catch (Exception ex)
                {
                    string errorCode = ex is IOException || ex is UnauthorizedAccessException
                        ? "artifact_write_error"
                        : "print_error";
                    PrintErrorReporter.EmitRuntimeError(
                        options.OutputFormat,
                        PrintErrorReporter.CreateRuntimeError(errorCode, ex.Message, runtime),
                        runtime.MuxSettings.IgnoreCertErrors);
                    exitCode = 1;
                }
                finally
                {
                    tools.Dispose();

                    // Flush and close usage telemetry so the one-shot run's events are written before exit.
                    usageTelemetry.Dispose();
                }
            }

            return exitCode;
        }

        #endregion
    }
}
