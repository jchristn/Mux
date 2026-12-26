namespace Mux.Cli.Commands
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Agent;
    using Mux.Core.Models;

    /// <summary>
    /// Runs one prompt through the agent loop and writes its events and result. Stateless.
    /// </summary>
    internal static class PrintTurnRunner
    {
        /// <summary>
        /// Runs one turn.
        /// </summary>
        /// <param name="prompt">The expanded prompt.</param>
        /// <param name="loopOptions">The loop options, holding the history the turn continues. Must not be null.</param>
        /// <param name="runtime">The resolved runtime. Must not be null.</param>
        /// <param name="plan">The output format, streaming, and statistics decisions.</param>
        /// <param name="outputSchemaJson">The JSON schema the answer must satisfy, or null.</param>
        /// <param name="sessionId">The session id reported in the json summary. Empty when there is none.</param>
        /// <param name="verbose">True to write each tool call and its result in text mode.</param>
        /// <param name="cancellationToken">A token to cancel the turn.</param>
        /// <returns>The turn's exit code, answer, and conversation.</returns>
        internal static async Task<PrintTurnResult> RunAsync(
            string prompt,
            AgentLoopOptions loopOptions,
            ResolvedRuntime runtime,
            HeadlessOutputPlan plan,
            string? outputSchemaJson,
            string sessionId,
            bool verbose,
            CancellationToken cancellationToken)
        {
            int exitCode = 0;
            PrintTurnEventWriter writer = new PrintTurnEventWriter(plan, runtime, verbose);
            List<ConversationMessage> finalConversation = new List<ConversationMessage>();
            string resultText = string.Empty;

            using (AgentLoop agentLoop = new AgentLoop(loopOptions))
            {
                await foreach (AgentEvent agentEvent in agentLoop.RunAsync(prompt, cancellationToken).WithCancellation(cancellationToken).ConfigureAwait(false))
                {
                    writer.Write(agentEvent);
                }

                exitCode = writer.ExitCode;

                // Plan mode: the plan presented with exit_plan is the result (the streamed text is commentary).
                string? planText = loopOptions.PlanMode ? agentLoop.Interaction.LastProposal?.ToText() : null;
                resultText = planText ?? writer.AssistantText;

                bool schemaFailed = false;
                if (outputSchemaJson != null && exitCode == 0)
                {
                    string? schemaViolation = OutputSchemaValidator.Validate(outputSchemaJson, resultText);
                    if (schemaViolation != null)
                    {
                        PrintErrorReporter.EmitRuntimeError(
                            plan.Format,
                            PrintErrorReporter.CreateRuntimeError("schema_validation_failed", $"Output did not conform to --output-schema: {schemaViolation}", runtime), // i18n: ignore
                            runtime.MuxSettings.IgnoreCertErrors);
                        exitCode = 1;
                        schemaFailed = true;
                    }
                }

                if (plan.Format == OutputFormatEnum.Text)
                {
                    // Buffered text withholds the answer until the run is done, then emits it in one write.
                    if (!plan.Streamed)
                    {
                        Console.Write(resultText);
                    }
                    else if (planText != null)
                    {
                        Console.WriteLine();
                        Console.WriteLine();
                        Console.Write(planText);
                    }

                    Console.WriteLine();

                    // Text output never carries stats inline; --stats surfaces them as a one-line stderr
                    // footer so stdout stays exactly the answer.
                    if (plan.EmitTextStatsFooter)
                    {
                        Console.Error.WriteLine(StructuredOutputFormatter.FormatTextStatsFooter(writer.Completed));
                    }
                }

                if (plan.Format == OutputFormatEnum.Json && !schemaFailed)
                {
                    Console.WriteLine(StructuredOutputFormatter.FormatRunSummary(
                        writer.Completed, resultText, sessionId, plan.IncludeStats));
                }

                finalConversation = new List<ConversationMessage>(agentLoop.FinalConversation);
            }

            return new PrintTurnResult
            {
                ExitCode = exitCode,
                AssistantText = resultText,
                FinalConversation = finalConversation
            };
        }
    }
}
