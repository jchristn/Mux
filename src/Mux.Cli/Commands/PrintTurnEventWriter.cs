namespace Mux.Cli.Commands
{
    using System;
    using System.Text;
    using Mux.Cli.Rendering;
    using Mux.Core.Agent;
    using Mux.Core.Enums;
    using Mux.Core.Utility;
    using Mux.Localization;

    /// <summary>
    /// Writes the agent events of one <c>mux print</c> turn as they arrive (JSON lines on stdout, or answer text on stdout
    /// with progress on stderr) and keeps what the turn's result needs. Not thread safe.
    /// </summary>
    internal sealed class PrintTurnEventWriter
    {
        private readonly HeadlessOutputPlan _Plan;
        private readonly ResolvedRuntime _Runtime;
        private readonly bool _Verbose;
        private readonly StringBuilder _AssistantResponse = new StringBuilder();
        private int _ExitCode = 0;
        private int _StepCount = 0;
        private string _LastProposedTool = string.Empty;
        private RunCompletedEvent? _Completed = null;

        /// <summary>
        /// Initializes a new instance of the <see cref="PrintTurnEventWriter"/> class.
        /// </summary>
        /// <param name="plan">The output format, streaming, and statistics decisions.</param>
        /// <param name="runtime">The resolved runtime, used to complete error events. Must not be null.</param>
        /// <param name="verbose">True to write each tool call and its result in text mode.</param>
        internal PrintTurnEventWriter(HeadlessOutputPlan plan, ResolvedRuntime runtime, bool verbose)
        {
            _Plan = plan;
            _Runtime = runtime;
            _Verbose = verbose;
        }

        /// <summary>The exit code of the events so far: 0 success, 1 error, 2 tool call denied, 3 spend cap reached.</summary>
        internal int ExitCode
        {
            get => _ExitCode;
        }

        /// <summary>The assistant text of the events so far.</summary>
        internal string AssistantText
        {
            get => _AssistantResponse.ToString();
        }

        /// <summary>The run's completion event, or null when it has not arrived.</summary>
        internal RunCompletedEvent? Completed
        {
            get => _Completed;
        }

        /// <summary>
        /// Writes one event.
        /// </summary>
        /// <param name="agentEvent">The event. An error event is completed with the runtime's metadata. Must not be null.</param>
        internal void Write(AgentEvent agentEvent)
        {
            if (agentEvent is ErrorEvent structuredErrorEvent)
            {
                PrintErrorReporter.EnrichErrorEvent(structuredErrorEvent, _Runtime);
            }

            if (agentEvent is RunCompletedEvent runCompletedForSummary)
            {
                _Completed = runCompletedForSummary;
            }

            if (_Plan.Format == OutputFormatEnum.Jsonl)
            {
                Console.WriteLine(StructuredOutputFormatter.FormatEvent(agentEvent, _Plan.IncludeStats));
            }

            switch (agentEvent)
            {
                case AssistantTextEvent textEvent:
                    _AssistantResponse.Append(textEvent.Text);
                    if (_Plan.Format == OutputFormatEnum.Text && _Plan.Streamed)
                    {
                        Console.Write(textEvent.Text);
                    }
                    break;

                case AssistantThinkingEvent thinkingEvent:
                    // Thinking is display-only: never part of the final response, and in text mode it
                    // goes to stderr so stdout stays the answer (and --output-last-message is clean).
                    if (_Plan.Format == OutputFormatEnum.Text)
                    {
                        Console.Error.Write(thinkingEvent.Text);
                    }
                    break;

                case HeartbeatEvent heartbeatEvent:
                    _StepCount = heartbeatEvent.StepNumber;
                    if (_Plan.Format == OutputFormatEnum.Text)
                    {
                        Console.Error.WriteLine(ConsoleMessageStyler.Notification(Loc.T("cli.print.working", heartbeatEvent.StepNumber)));
                    }
                    break;

                case ContextStatusEvent contextStatusEvent:
                    if (_Plan.Format == OutputFormatEnum.Text)
                    {
                        string contextLine =
                            Loc.T("cli.print.contextUsage", contextStatusEvent.EstimatedTokens, contextStatusEvent.UsableInputLimit, contextStatusEvent.RemainingTokens);
                        if (string.Equals(contextStatusEvent.WarningLevel, "critical", StringComparison.Ordinal))
                        {
                            Console.Error.WriteLine(ConsoleMessageStyler.Failure(contextLine));
                        }
                        else if (string.Equals(contextStatusEvent.WarningLevel, "approaching", StringComparison.Ordinal))
                        {
                            Console.Error.WriteLine(ConsoleMessageStyler.Notification(contextLine));
                        }
                    }
                    break;

                case VerifyStartedEvent verifyStartedEvent:
                    if (_Plan.Format == OutputFormatEnum.Text) Console.Error.WriteLine(ConsoleMessageStyler.Notification(VerifyEventText.Started(verifyStartedEvent)));
                    break;

                case RouteSelectedEvent routeSelectedEvent:
                    if (_Plan.Format == OutputFormatEnum.Text) Console.Error.WriteLine(ConsoleMessageStyler.Notification(RoutingEventText.Route(routeSelectedEvent)));
                    break;

                case SpendStatusEvent spendStatusEvent:
                    if (_Plan.Format == OutputFormatEnum.Text && RoutingEventText.Spend(spendStatusEvent) is string spendLine) Console.Error.WriteLine(ConsoleMessageStyler.Notification(spendLine));
                    break;

                case VerifyCompletedEvent verifyCompletedEvent:
                    if (_Plan.Format == OutputFormatEnum.Text) Console.Error.WriteLine(verifyCompletedEvent.Passed ? ConsoleMessageStyler.Notification(VerifyEventText.Completed(verifyCompletedEvent)) : ConsoleMessageStyler.Failure(VerifyEventText.Completed(verifyCompletedEvent)));
                    break;

                case ContextCompactedEvent contextCompactedEvent:
                    if (_Plan.Format == OutputFormatEnum.Text)
                    {
                        Console.Error.WriteLine(
                            ConsoleMessageStyler.Notification(
                                Loc.T("cli.print.autoCompacted", contextCompactedEvent.Strategy, contextCompactedEvent.EstimatedTokensBefore, contextCompactedEvent.EstimatedTokensAfter)));
                    }
                    break;

                case ErrorEvent errorEvent:
                    // Under Deny a refused call is reported as such; an approval rule may have allowed others.
                    if (_Plan.Format == OutputFormatEnum.Text && errorEvent.Code == "tool_call_denied" && _Runtime.ApprovalPolicy == ApprovalPolicyEnum.Deny)
                    {
                        Console.Error.WriteLine(ConsoleMessageStyler.Failure(ToolCallRenderer.FormatToolLogLine(Loc.T("cli.print.toolCallDenied", _LastProposedTool), isTerminal: true)));
                    }
                    if (_Plan.Format == OutputFormatEnum.Text)
                    {
                        Console.Error.WriteLine(ConsoleMessageStyler.Failure(Loc.T("cli.print.errorWithCode", errorEvent.Code, errorEvent.Message)));
                        CertificateWarningHint.WriteIfNeeded(
                            errorEvent.Code,
                            errorEvent.Message,
                            _Runtime.MuxSettings.IgnoreCertErrors);
                    }
                    if (_ExitCode == 0 || errorEvent.Code != "tool_call_denied")
                    {
                        _ExitCode = errorEvent.Code == "tool_call_denied" ? 2 : errorEvent.Code == "spend_cap_reached" ? 3 : 1;
                    }
                    break;

                case ToolCallProposedEvent proposedEvent:
                    _StepCount++;
                    if (_Plan.Format == OutputFormatEnum.Text)
                    {
                        Console.Error.WriteLine(ConsoleMessageStyler.Notification(Loc.T("cli.print.working", _StepCount)));
                        if (_Verbose)
                        {
                            string summary = ToolCallRenderer.FormatToolSummary(
                                proposedEvent.ToolCall.Name,
                                proposedEvent.ToolCall.Arguments);
                            Console.Error.WriteLine(
                                ConsoleMessageStyler.Notification(ToolCallRenderer.FormatToolCallLine(summary)));
                        }
                    }
                    _LastProposedTool = proposedEvent.ToolCall.Name;
                    break;

                case ToolCallCompletedEvent completedEvent:
                    if (_Plan.Format == OutputFormatEnum.Text)
                    {
                        if (_Verbose)
                        {
                            string resultPreview = completedEvent.Result.Content ?? Loc.T("cli.print.noContent");
                            if (resultPreview.Length > 200)
                            {
                                resultPreview = resultPreview.Substring(0, 200) + "...";
                            }
                            string status = completedEvent.Result.Success ? "ok" : "failed";
                            string line = ToolCallRenderer.FormatToolExecutionLine(
                                completedEvent.ToolName,
                                resultPreview,
                                status,
                                completedEvent.ElapsedMs);
                            string styledLine = completedEvent.Result.Success
                                ? ConsoleMessageStyler.Success(line)
                                : ConsoleMessageStyler.Failure(line);
                            Console.Error.WriteLine(styledLine);
                            if (!completedEvent.Result.Success)
                            {
                                CertificateWarningHint.WriteIfNeeded(
                                    null,
                                    completedEvent.Result.Content,
                                    _Runtime.MuxSettings.IgnoreCertErrors);
                            }
                            Console.Error.WriteLine();
                        }
                        else if (!completedEvent.Result.Success)
                        {
                            CertificateWarningHint.WriteIfNeeded(
                                null,
                                completedEvent.Result.Content,
                                _Runtime.MuxSettings.IgnoreCertErrors);
                        }
                    }
                    break;

                default:
                    break;
            }
        }
    }
}
