namespace Mux.Cli.Rendering
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json;
    using System.Threading.Tasks;
    using Mux.Core.Agent;
    using Mux.Core.Utility;
    using Mux.Localization;

    /// <summary>
    /// Renders agent events to the terminal.
    /// </summary>
    public static class EventRenderer
    {
        #region Private-Members

        private static readonly int _MaxResultPreview = 200;
        private static ThinkingAnimation? _ActiveAnimation = null;

        #endregion

        #region Public-Methods

        /// <summary>
        /// Asynchronously renders a stream of agent events to the console.
        /// </summary>
        /// <param name="events">The async stream of agent events to render.</param>
        /// <param name="verbose">Whether to render verbose diagnostic output.</param>
        /// <param name="ignoreCertErrors">True when mux is already bypassing certificate validation.</param>
        /// <returns>A task representing the async rendering operation.</returns>
        public static async Task RenderAsync(IAsyncEnumerable<AgentEvent> events, bool verbose, bool ignoreCertErrors = false)
        {
            bool wasStreaming = false;
            bool wasToolCall = false;
            bool waitingForFirstEvent = true;

            ThinkingAnimation animation = new ThinkingAnimation();
            _ActiveAnimation = animation;
            animation.Start();

            try
            {
                await foreach (AgentEvent agentEvent in events)
                {
                    if (waitingForFirstEvent && ShouldStopThinkingAnimation(agentEvent))
                    {
                        animation.Stop();
                        _ActiveAnimation = null;
                        waitingForFirstEvent = false;
                    }

                    bool isTextEvent = agentEvent is AssistantTextEvent;

                    if (wasStreaming && !isTextEvent)
                    {
                        Console.WriteLine();
                        wasStreaming = false;
                    }

                    if (wasToolCall && isTextEvent)
                    {
                        Console.WriteLine();
                        wasToolCall = false;
                    }

                    switch (agentEvent)
                    {
                        case AssistantTextEvent textEvent:
                            Console.Write(textEvent.Text);
                            wasStreaming = true;
                            wasToolCall = false;
                            break;

                        case ToolCallProposedEvent proposedEvent:
                            wasToolCall = true;
                            break;

                        case ToolCallApprovedEvent approvedEvent:
                            wasToolCall = true;
                            break;

                        case ToolCallCompletedEvent completedEvent:
                            RenderToolResult(completedEvent, ignoreCertErrors);
                            wasToolCall = true;
                            break;

                        case ErrorEvent errorEvent:
                            RenderError(errorEvent, ignoreCertErrors);
                            wasToolCall = false;
                            break;

                        case HeartbeatEvent heartbeatEvent:
                            if (verbose)
                            {
                                Console.Error.WriteLine(ConsoleMessageStyler.Notification(Loc.T("cli.render.step", heartbeatEvent.StepNumber)));
                            }
                            break;

                        case ContextStatusEvent contextStatusEvent:
                            RenderContextStatus(contextStatusEvent);
                            wasToolCall = false;
                            break;

                        case ContextCompactedEvent contextCompactedEvent:
                            RenderContextCompacted(contextCompactedEvent);
                            wasToolCall = false;
                            break;

                        case VerifyStartedEvent verifyStartedEvent:
                            AnsiConsole.MarkupLine($"[dim]{Markup.Escape(VerifyEventText.Started(verifyStartedEvent))}[/]");
                            wasToolCall = false;
                            break;

                        case VerifyCompletedEvent verifyCompletedEvent:
                            AnsiConsole.MarkupLine((verifyCompletedEvent.Passed ? "[green]" : "[yellow]") + Markup.Escape(VerifyEventText.Completed(verifyCompletedEvent)) + "[/]");
                            wasToolCall = false;
                            break;

                        case RouteSelectedEvent routeSelectedEvent:
                            AnsiConsole.MarkupLine((String.IsNullOrEmpty(routeSelectedEvent.Warning) ? "[dim]" : "[yellow]") + Markup.Escape(RoutingEventText.Route(routeSelectedEvent)) + "[/]");
                            wasToolCall = false;
                            break;

                        case SpendStatusEvent spendStatusEvent:
                            if (RoutingEventText.Spend(spendStatusEvent) is string spendLine) AnsiConsole.MarkupLine("[yellow]" + Markup.Escape(spendLine) + "[/]");
                            wasToolCall = false;
                            break;

                        case TaskPlanUpdatedEvent taskPlanEvent:
                            RenderTaskPlanUpdate(taskPlanEvent);
                            wasToolCall = false;
                            break;

                        default:
                            break;
                    }
                }
            }
            finally
            {
                if (waitingForFirstEvent)
                {
                    animation.Stop();
                    _ActiveAnimation = null;
                }

                animation.Dispose();
            }

            if (wasStreaming)
            {
                Console.WriteLine();
            }
        }

        /// <summary>
        /// Updates the thinking/status line in-place for retry progress.
        /// </summary>
        /// <param name="message">The status message to display.</param>
        public static void UpdateStatusLine(string message)
        {
            ThinkingAnimation? animation = _ActiveAnimation;
            if (animation != null)
            {
                animation.ShowStatus(message);
            }
            else
            {
                Console.Write("\r");
                Console.Write(new string(' ', 80));
                Console.Write("\r");
                Console.Write($"\x1b[90m{message}\x1b[0m");
            }
        }

        #endregion

        #region Private-Methods

        /// <summary>
        /// Renders a completed tool call as a single line.
        /// </summary>
        /// <param name="completedEvent">The tool call completed event.</param>
        /// <param name="ignoreCertErrors">True when mux is already bypassing certificate validation.</param>
        private static void RenderToolResult(ToolCallCompletedEvent completedEvent, bool ignoreCertErrors)
        {
            string name = completedEvent.ToolName;
            string summary = SummarizeResult(completedEvent.Result.Content);
            long elapsed = completedEvent.ElapsedMs;

            if (completedEvent.Result.Success)
            {
                string line = ToolCallRenderer.FormatToolExecutionLine(name, summary, Loc.T("cli.render.statusOk"), elapsed);
                AnsiConsole.MarkupLine(
                    $"[green]{Markup.Escape(line)}[/]");
                Console.WriteLine();
            }
            else
            {
                string line = ToolCallRenderer.FormatToolExecutionLine(name, summary, Loc.T("cli.render.statusFailed"), elapsed);
                AnsiConsole.MarkupLine(
                    $"[red]{Markup.Escape(line)}[/]");
                RenderCertificateWarningHintIfNeeded(null, completedEvent.Result.Content, ignoreCertErrors);
                Console.WriteLine();
            }
        }

        /// <summary>
        /// Renders an error event.
        /// </summary>
        /// <param name="errorEvent">The error event.</param>
        /// <param name="ignoreCertErrors">True when mux is already bypassing certificate validation.</param>
        private static void RenderError(ErrorEvent errorEvent, bool ignoreCertErrors)
        {
            AnsiConsole.MarkupLine($"[red]{Markup.Escape(Loc.T("cli.render.error", errorEvent.Code, errorEvent.Message))}[/]");
            RenderCertificateWarningHintIfNeeded(errorEvent.Code, errorEvent.Message, ignoreCertErrors);
        }

        /// <summary>
        /// Renders a context usage event.
        /// </summary>
        /// <param name="contextStatusEvent">The context status event.</param>
        private static void RenderContextStatus(ContextStatusEvent contextStatusEvent)
        {
            string line = Loc.T(
                "cli.render.contextUsage",
                contextStatusEvent.EstimatedTokens,
                contextStatusEvent.UsableInputLimit,
                contextStatusEvent.RemainingTokens);

            if (string.Equals(contextStatusEvent.WarningLevel, "critical", StringComparison.Ordinal))
            {
                AnsiConsole.MarkupLine($"[red]{Markup.Escape(line)}[/]");
            }
            else if (string.Equals(contextStatusEvent.WarningLevel, "approaching", StringComparison.Ordinal))
            {
                AnsiConsole.MarkupLine($"[dim]{Markup.Escape(line)}[/]");
            }
        }

        /// <summary>
        /// Renders a context compaction event.
        /// </summary>
        /// <param name="contextCompactedEvent">The compaction event.</param>
        private static void RenderContextCompacted(ContextCompactedEvent contextCompactedEvent)
        {
            string line = Loc.T(
                "cli.render.contextCompacted",
                contextCompactedEvent.Strategy,
                contextCompactedEvent.EstimatedTokensBefore,
                contextCompactedEvent.EstimatedTokensAfter);
            AnsiConsole.MarkupLine($"[dim]{Markup.Escape(line)}[/]");
        }

        /// <summary>
        /// Renders a task-plan change in text mode: a status change narrates the affected task, while a
        /// whole-plan change lists the current tasks with a status glyph.
        /// </summary>
        /// <param name="taskPlanEvent">The task-plan updated event.</param>
        private static void RenderTaskPlanUpdate(TaskPlanUpdatedEvent taskPlanEvent)
        {
            if (taskPlanEvent.ChangeKind == Mux.Core.Enums.TaskPlanChangeKindEnum.TaskStatusChanged
                || taskPlanEvent.ChangeKind == Mux.Core.Enums.TaskPlanChangeKindEnum.TaskNoteUpdated)
            {
                foreach (Mux.Core.Tasks.AgentTask task in taskPlanEvent.Tasks)
                {
                    if (string.Equals(task.Id, taskPlanEvent.ChangedTaskId, StringComparison.Ordinal))
                    {
                        AnsiConsole.MarkupLine($"[dim]{Markup.Escape(Loc.T("cli.render.taskStatus", TaskStatusGlyph(task.Status), task.Title, TaskStatusLabel(task.Status)))}[/]");
                        break;
                    }
                }

                return;
            }

            AnsiConsole.MarkupLine($"[dim]{Markup.Escape(Loc.Plural("cli.render.planProgress", taskPlanEvent.TotalCount, taskPlanEvent.CompletedCount))}[/]");
            foreach (Mux.Core.Tasks.AgentTask task in taskPlanEvent.Tasks)
            {
                AnsiConsole.MarkupLine($"[dim]{Markup.Escape($"  {TaskStatusGlyph(task.Status)} {task.Title}")}[/]");
            }
        }

        private static string TaskStatusGlyph(Mux.Core.Enums.AgentTaskStatusEnum status)
        {
            return status switch
            {
                Mux.Core.Enums.AgentTaskStatusEnum.Completed => "✔",
                Mux.Core.Enums.AgentTaskStatusEnum.InProgress => "◼",
                Mux.Core.Enums.AgentTaskStatusEnum.Failed => "✗",
                Mux.Core.Enums.AgentTaskStatusEnum.Skipped => "⊘",
                Mux.Core.Enums.AgentTaskStatusEnum.Blocked => "▦",
                _ => "◻"
            };
        }

        private static string TaskStatusLabel(Mux.Core.Enums.AgentTaskStatusEnum status)
        {
            return status switch
            {
                Mux.Core.Enums.AgentTaskStatusEnum.Pending => Loc.T("cli.render.taskPending"),
                Mux.Core.Enums.AgentTaskStatusEnum.InProgress => Loc.T("cli.render.taskInProgress"),
                Mux.Core.Enums.AgentTaskStatusEnum.Completed => Loc.T("cli.render.taskCompleted"),
                Mux.Core.Enums.AgentTaskStatusEnum.Failed => Loc.T("cli.render.taskFailed"),
                Mux.Core.Enums.AgentTaskStatusEnum.Skipped => Loc.T("cli.render.taskSkipped"),
                Mux.Core.Enums.AgentTaskStatusEnum.Blocked => Loc.T("cli.render.taskBlocked"),
                _ => status.ToString()
            };
        }

        /// <summary>
        /// Summarizes a tool result for compact display.
        /// </summary>
        private static string SummarizeResult(string content)
        {
            if (string.IsNullOrEmpty(content))
            {
                return Loc.T("cli.render.empty");
            }

            try
            {
                ToolResultSummary? root = JsonSerializer.Deserialize<ToolResultSummary>(content);

                if (root?.Success == true)
                {
                    if (!string.IsNullOrWhiteSpace(root.FilePath))
                    {
                        string path = root.FilePath;
                        string fileName = System.IO.Path.GetFileName(path);
                        if (root.LineCount.HasValue)
                        {
                            return Loc.Plural("cli.render.fileLines", root.LineCount.Value, fileName);
                        }
                        if (root.EditsApplied.HasValue)
                        {
                            return Loc.Plural("cli.render.fileEdits", root.EditsApplied.Value, fileName);
                        }
                        return fileName;
                    }
                    if (!string.IsNullOrWhiteSpace(root.Path))
                    {
                        return System.IO.Path.GetFileName(root.Path) + "/";
                    }
                }

                if (root?.Success == false)
                {
                    if (!string.IsNullOrWhiteSpace(root.Error))
                    {
                        return root.Error;
                    }
                    if (!string.IsNullOrWhiteSpace(root.Message))
                    {
                        return TruncateString(root.Message, _MaxResultPreview);
                    }
                }
            }
            catch
            {
                // Not JSON
            }

            int lineCount = 1;
            for (int i = 0; i < content.Length; i++)
            {
                if (content[i] == '\n')
                {
                    lineCount++;
                }
            }

            if (lineCount > 10)
            {
                return Loc.Plural("cli.render.lineCount", lineCount);
            }

            return TruncateString(content.Replace("\r\n", " ").Replace("\n", " "), _MaxResultPreview);
        }

        /// <summary>
        /// Truncates a string to the specified maximum length.
        /// </summary>
        private static string TruncateString(string value, int maxLength)
        {
            if (string.IsNullOrEmpty(value) || value.Length <= maxLength)
            {
                return value ?? string.Empty;
            }

            return value.Substring(0, maxLength) + "...";
        }

        private static void RenderCertificateWarningHintIfNeeded(string? errorCode, string? message, bool ignoreCertErrors)
        {
            if (CertificateWarningHint.ShouldDisplay(errorCode, message, ignoreCertErrors))
            {
                AnsiConsole.MarkupLine($"[dim]{Markup.Escape(CertificateWarningHint.Message)}[/]");
            }
        }

        /// <summary>
        /// Determines whether an event represents visible work output and should replace the initial thinking animation.
        /// Lifecycle-only events do not count because they can arrive immediately before the model has produced user-visible output.
        /// </summary>
        /// <param name="agentEvent">The event to inspect.</param>
        /// <returns>True if the thinking animation should stop.</returns>
        private static bool ShouldStopThinkingAnimation(AgentEvent agentEvent)
        {
            return agentEvent is AssistantTextEvent
                || agentEvent is ToolCallProposedEvent
                || agentEvent is ToolCallApprovedEvent
                || agentEvent is ToolCallCompletedEvent
                || agentEvent is ErrorEvent
                || agentEvent is ContextStatusEvent
                || agentEvent is ContextCompactedEvent
                || agentEvent is HeartbeatEvent
                || agentEvent is TaskPlanUpdatedEvent
                || agentEvent is VerifyStartedEvent;
        }

        #endregion
    }
}
