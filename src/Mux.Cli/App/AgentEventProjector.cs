namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using System.Text;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Agent;
    using Mux.Core.Conversation;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Runs;
    using Mux.Core.Settings;
    using Mux.Core.Tasks;
    using Mux.Core.Tools;
    using Mux.Localization;
    using TUIKit;
    using TUIKit.Content;

    /// <summary>
    /// Projects a single job's <see cref="AgentEvent"/> stream onto a TUIKit <see cref="Pane"/>.
    /// Assistant text is buffered per block and streamed into a single reflowing Markdown block
    /// (<see cref="Pane.WriteMarkdown(string, MarkdownRenderOptions)"/>) that TUIKit lays out at the pane's
    /// width; when the block ends (a tool call, an error, or run completion) it is committed with the full text. Tool calls render as one line per call that is
    /// updated in place from "running" to a success/failure result. One projector instance drives one
    /// pane; the pane is thread-safe so projection may run on a background task while the render loop
    /// reads the pane.
    /// </summary>
    /// <remarks>
    /// This is the TUIKit implementation of <see cref="ITurnObserver"/>: run-level accumulation (captured
    /// text, completion summary, error/cancel flags, and the first-token/responded/working signals) lives in
    /// the shared <see cref="TurnProjection"/>, and this class delegates to it while keeping only the pane
    /// rendering. The projector still owns the drive loop (<see cref="ProjectAsync"/>) so existing callers
    /// are unchanged; the same <see cref="ITurnObserver"/> seam lets <c>ConversationController</c> drive a
    /// desktop renderer over an identical projection.
    /// </remarks>
    public sealed class AgentEventProjector : ITurnObserver
    {
        #region Private-Members

        private readonly Pane _Pane;
        private readonly TurnProjection _Projection = new TurnProjection();
        private readonly StringBuilder _AssistantText = new StringBuilder();
        private readonly StringBuilder _ThinkingText = new StringBuilder();
        private readonly List<PaneLineHandle> _ThinkingLines = new List<PaneLineHandle>();
        private bool _ThinkingHeaderShown;
        private readonly Dictionary<string, PaneLineHandle> _ToolLines = new Dictionary<string, PaneLineHandle>(StringComparer.Ordinal);
        private PaneLineHandle? _AssistantBlock;
        private readonly List<PaneLineHandle> _TaskLines = new List<PaneLineHandle>();
        private bool _MirrorEnabled;
        private string _MirrorSessionId = string.Empty;
        private string _MirrorEndpoint = string.Empty;
        private string _MirrorModel = string.Empty;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="AgentEventProjector"/> class.
        /// </summary>
        /// <param name="pane">The transcript pane to write to. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="pane"/> is null.</exception>
        public AgentEventProjector(Pane pane)
        {
            _Pane = pane ?? throw new ArgumentNullException(nameof(pane));
        }

        #endregion

        #region Public-Events

        /// <summary>
        /// Raised once, when the first assistant token of the run is projected. Used by the shell to
        /// stamp time-to-first-token.
        /// </summary>
        public event Action? FirstTokenReceived
        {
            add => _Projection.FirstTokenReceived += value;
            remove => _Projection.FirstTokenReceived -= value;
        }

        /// <summary>
        /// Raised when the run produces observable output (assistant text, a tool call, or an error) after
        /// a quiet stretch. Used by the shell to dismiss the "thinking" indicator the moment results begin.
        /// Re-armed by <see cref="ModelWorking"/>, so it fires again once the model resumes after tool calls.
        /// </summary>
        public event Action? ModelResponded
        {
            add => _Projection.ModelResponded += value;
            remove => _Projection.ModelResponded -= value;
        }

        /// <summary>
        /// Raised when the model goes back to work with nothing yet to show — after a step's tool calls
        /// complete and before the next model response streams (the per-step heartbeat). Used by the shell
        /// to bring the "thinking" indicator back so a working turn never looks stalled between tool runs.
        /// </summary>
        public event Action? ModelWorking
        {
            add => _Projection.ModelWorking += value;
            remove => _Projection.ModelWorking -= value;
        }

        #endregion

        #region Public-Members

        /// <summary>
        /// The shared, UI-free accumulation for this turn (captured text, completion summary, error/cancel
        /// flags, timing signals). The projector renders over it; a controller may read it after the turn.
        /// </summary>
        public TurnProjection Projection
        {
            get => _Projection;
        }

        /// <summary>
        /// The full assistant text emitted across the run, accumulated verbatim (all blocks joined).
        /// Consumed by the shell to append the assistant turn to conversation history.
        /// </summary>
        public string CapturedAssistantText
        {
            get => _Projection.AssistantText;
        }

        /// <summary>
        /// The full assistant reasoning ("thinking") text emitted across the run, or empty when the model
        /// produced none. Persisted with the assistant turn so other surfaces can show it.
        /// </summary>
        public string CapturedThinkingText
        {
            get => _Projection.ThinkingText;
        }

        /// <summary>
        /// The steering messages delivered to this run, in order. Saved with the turn between the prompt and the
        /// answer, marked as steering. Never null.
        /// </summary>
        public IReadOnlyList<RunSteeredEvent> SteeredEvents
        {
            get => _Projection.Steered;
        }

        /// <summary>
        /// The final <see cref="RunCompletedEvent"/> observed for this run, or null when the run produced
        /// none. Carries the engine's end-of-run summary (estimated tokens, duration, counts).
        /// </summary>
        public RunCompletedEvent? LastRunCompleted
        {
            get => _Projection.Completed;
        }

        /// <summary>
        /// Whether an error event was rendered during the run. When true the failure is already visible in
        /// the transcript, so the shell should not add a separate "no response" notice.
        /// </summary>
        public bool RenderedError
        {
            get => _Projection.Error != null;
        }

        /// <summary>
        /// Whether the run ended because it was cancelled. When true a cancellation notice was rendered, so
        /// the shell should not treat the empty result as an unexplained silent turn.
        /// </summary>
        public bool WasCancelled
        {
            get => _Projection.WasCancelled;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Reads an agent event stream to completion, rendering each event to the pane. Any assistant
        /// text still buffered when the stream ends is finalized.
        /// </summary>
        /// <param name="events">The event stream (typically a job's <c>ReadEventsAsync</c>). Must not be null.</param>
        /// <param name="cancellationToken">A token to stop projecting.</param>
        /// <returns>A task that completes when the stream ends.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="events"/> is null.</exception>
        public async Task ProjectAsync(IAsyncEnumerable<AgentEvent> events, CancellationToken cancellationToken)
        {
            if (events is null) throw new ArgumentNullException(nameof(events));

            // The publisher starts on the first event so the hub registers the run under the id the run's own
            // run_started carries: every mirrored frame, approval, and run route then names the run by one id.
            RunPublisher? publisher = null;
            bool publisherStarted = false;
            try
            {
                await foreach (AgentEvent agentEvent in events.WithCancellation(cancellationToken).ConfigureAwait(false))
                {
                    OnEvent(agentEvent);
                    if (!publisherStarted)
                    {
                        publisherStarted = true;
                        string runId = agentEvent is RunStartedEvent started && !string.IsNullOrEmpty(started.RunId) ? started.RunId : Guid.NewGuid().ToString("N");
                        publisher = await StartMirrorPublisherAsync(runId, cancellationToken).ConfigureAwait(false);
                    }

                    if (publisher != null)
                    {
                        // Mirror publishing is best-effort and must never interrupt the turn's rendering or
                        // completion — a publish fault here would otherwise escape and skip OnCompleted.
                        try
                        {
                            await publisher.PublishAsync(agentEvent, cancellationToken).ConfigureAwait(false);
                        }
                        catch (Exception)
                        {
                            // Ignore — the local turn continues regardless of the hub.
                        }
                    }
                }

                OnCompleted();
            }
            catch (OperationCanceledException)
            {
                OnCancelled();
            }
            finally
            {
                if (publisher != null)
                {
                    await publisher.DisposeAsync().ConfigureAwait(false);
                }
            }
        }

        /// <summary>
        /// Enables publishing this turn's run to the hub (the configured rest server) so it can be mirrored
        /// live on any surface. Call before <see cref="ProjectAsync"/>. Best-effort — a missing hub is a no-op.
        /// </summary>
        /// <param name="sessionId">The session id the run belongs to (mirror clients subscribe by session).</param>
        /// <param name="endpointName">The endpoint the run targets.</param>
        /// <param name="model">The model the run targets.</param>
        public void EnableMirrorPublishing(string sessionId, string endpointName, string model)
        {
            _MirrorEnabled = true;
            _MirrorSessionId = sessionId ?? string.Empty;
            _MirrorEndpoint = endpointName ?? string.Empty;
            _MirrorModel = model ?? string.Empty;
        }

        private async Task<RunPublisher?> StartMirrorPublisherAsync(string runId, CancellationToken cancellationToken)
        {
            if (!_MirrorEnabled)
            {
                return null;
            }

            try
            {
                RestServerSettings rest = SettingsLoader.LoadSettings().Rest;
                string hubBaseUrl = (rest.Ssl ? "https" : "http") + "://" + rest.Hostname + ":" + rest.Port;
                RunPublisher publisher = new RunPublisher(hubBaseUrl, rest.ApiKey);
                await publisher.StartAsync(runId, _MirrorSessionId, _MirrorEndpoint, _MirrorModel, cancellationToken).ConfigureAwait(false);
                SyncDiagnostics.Log("PUBLISH start hub=" + hubBaseUrl + " session=" + _MirrorSessionId + " keyPresent=" + !string.IsNullOrEmpty(rest.ApiKey) + " connected=" + publisher.IsConnected); // i18n: ignore
                return publisher;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <inheritdoc/>
        public void OnEvent(AgentEvent agentEvent)
        {
            if (agentEvent is null) throw new ArgumentNullException(nameof(agentEvent));

            // Accumulate run-level state and raise timing signals in the shared projection, then render.
            _Projection.Apply(agentEvent);

            switch (agentEvent)
            {
                case AssistantTextEvent textEvent:
                    AppendAssistantText(textEvent.Text);
                    break;

                case AssistantThinkingEvent thinkingEvent:
                    AppendThinking(thinkingEvent.Text);
                    break;

                case ToolCallProposedEvent proposedEvent:
                    FinalizeAssistantBlock();
                    string toolName = proposedEvent.ToolCall.Name;
                    PaneLineHandle line = _Pane.WriteLine(Text.From(Loc.T("tui.events.toolRunning", toolName)).Yellow());
                    if (!string.IsNullOrEmpty(proposedEvent.ToolCall.Id))
                    {
                        _ToolLines[proposedEvent.ToolCall.Id] = line;
                    }

                    break;

                case ToolCallCompletedEvent completedEvent:
                    FinalizeAssistantBlock();
                    ProjectToolCompleted(completedEvent);
                    break;

                case ErrorEvent errorEvent:
                    FinalizeAssistantBlock();
                    _Pane.WriteLine(Text.From(Loc.T("tui.events.error", errorEvent.Code, errorEvent.Message)).Red());
                    break;

                case TaskPlanUpdatedEvent taskPlanEvent:
                    FinalizeAssistantBlock();
                    ProjectTaskPlan(taskPlanEvent);
                    break;

                case RunSteeredEvent steeredEvent:
                    FinalizeAssistantBlock();
                    _Pane.WriteLine(Text.From(Loc.T("tui.events.steered", steeredEvent.Text)).Cyan());
                    break;

                case VerifyStartedEvent verifyStarted:
                    FinalizeAssistantBlock();
                    _Pane.WriteLine(Text.From(Mux.Cli.Rendering.VerifyEventText.Started(verifyStarted)).Dim());
                    break;

                case VerifyCompletedEvent verifyCompleted:
                    FinalizeAssistantBlock();
                    StyledText verifyLine = Text.From(Mux.Cli.Rendering.VerifyEventText.Completed(verifyCompleted));
                    _Pane.WriteLine(verifyCompleted.Passed ? verifyLine.Green() : verifyLine.Yellow());
                    break;

                case RouteSelectedEvent routeSelected:
                    FinalizeAssistantBlock();
                    StyledText routeLine = Text.From(Mux.Cli.Rendering.RoutingEventText.Route(routeSelected));
                    _Pane.WriteLine(string.IsNullOrEmpty(routeSelected.Warning) ? routeLine.Dim() : routeLine.Yellow());
                    break;

                case SpendStatusEvent spendStatus:
                    TuiRoutingSession.SpendTodayUsd = spendStatus.TodayUsd;
                    string? spendLine = Mux.Cli.Rendering.RoutingEventText.Spend(spendStatus);
                    if (spendLine != null)
                    {
                        FinalizeAssistantBlock();
                        _Pane.WriteLine(Text.From(spendLine).Yellow());
                    }

                    break;

                case HeartbeatEvent:
                    // The projection re-arms its "responded" latch and raises ModelWorking; nothing to paint.
                    break;

                case RunCompletedEvent:
                    FinalizeAssistantBlock();
                    break;

                default:
                    break;
            }
        }

        /// <inheritdoc/>
        public void OnCompleted()
        {
            FinalizeAssistantBlock();
        }

        /// <inheritdoc/>
        public void OnCancelled()
        {
            _Projection.MarkCancelled();
            FinalizeAssistantBlock();
            _Pane.WriteLine(Text.From(Loc.T("tui.events.cancelled")).Dim());
        }

        #endregion

        #region Private-Methods

        private void AppendThinking(string text)
        {
            if (string.IsNullOrEmpty(text)) return;

            // A dimmed, labeled block above the answer. Kept out of the projection's captured text (and
            // therefore out of conversation history) and never re-rendered as markdown — it reads as
            // context, not the result.
            if (!_ThinkingHeaderShown)
            {
                _Pane.WriteLine(Text.From(Loc.T("tui.events.thinking")).Dim());
                _ThinkingHeaderShown = true;
            }

            _ThinkingText.Append(text);

            string[] lines = _ThinkingText.ToString().Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                StyledText styled = Text.From(lines[i]).Dim();
                if (i < _ThinkingLines.Count)
                {
                    if (!_ThinkingLines[i].Update(styled))
                    {
                        _ThinkingLines[i] = _Pane.WriteLine(styled);
                    }
                }
                else
                {
                    _ThinkingLines.Add(_Pane.WriteLine(styled));
                }
            }
        }

        // Stop tracking the thinking block (the answer or a tool call is beginning); the rendered dim lines
        // stay in place above the answer, and the next thinking block starts fresh.
        private void FinalizeThinkingBlock()
        {
            if (_ThinkingHeaderShown)
            {
                // A blank line separates the thinking block from the answer (or tool call) that follows.
                _Pane.WriteLine(Text.From(string.Empty));
            }

            _ThinkingLines.Clear();
            _ThinkingText.Clear();
            _ThinkingHeaderShown = false;
        }

        private void AppendAssistantText(string text)
        {
            FinalizeThinkingBlock();
            _AssistantText.Append(text);

            // Stream the response into one Markdown block that TUIKit lays out at the pane's width (and
            // reflows on resize), so tables, lists, and code look right while they arrive. StreamingPrefix
            // holds back a half-received table row until its newline lands, and a table header until its
            // delimiter row arrives, so the grid never flickers as a paragraph.
            string source = MarkdownRenderer.StreamingPrefix(_AssistantText.ToString());
            if (source.Trim().Length == 0) return;
            WriteAssistantMarkdown(source);
        }

        private void FinalizeAssistantBlock()
        {
            FinalizeThinkingBlock();

            string markdown = _AssistantText.ToString();
            if (_AssistantBlock != null || markdown.Trim().Length > 0)
            {
                WriteAssistantMarkdown(markdown);
            }

            _AssistantBlock = null;
            _AssistantText.Clear();
        }

        private void WriteAssistantMarkdown(string markdown)
        {
            if (_AssistantBlock == null || !_AssistantBlock.UpdateMarkdown(markdown))
            {
                // First write of the block, or the block scrolled out of the pane's scrollback: commit anew.
                _AssistantBlock = _Pane.WriteMarkdown(markdown, MarkdownOptions.Create());
            }
        }

        private void ProjectToolCompleted(ToolCallCompletedEvent completedEvent)
        {
            bool success = completedEvent.Result != null && completedEvent.Result.Success;
            string mark = success ? "✓" : "✗";
            string text = $"{mark} {completedEvent.ToolName}  ({completedEvent.ElapsedMs} ms)";
            StyledText styled = success ? Text.From(text).Green() : Text.From(text).Red();

            if (!string.IsNullOrEmpty(completedEvent.ToolCallId)
                && _ToolLines.TryGetValue(completedEvent.ToolCallId, out PaneLineHandle? line)
                && line.Update(styled))
            {
                _ToolLines.Remove(completedEvent.ToolCallId);
            }
            else
            {
                _Pane.WriteLine(styled);
            }

            if (!success)
            {
                // Surface why the call failed on an attached, subordinate line so the failure can be
                // diagnosed from the transcript instead of showing only the bare "✗".
                string? reason = ToolFailureReason.Describe(completedEvent.Result?.Content);
                if (!string.IsNullOrEmpty(reason))
                {
                    _Pane.WriteLine(Text.From("    ↳ " + reason).Red().Dim());
                }
            }
        }

        private void ProjectTaskPlan(TaskPlanUpdatedEvent taskPlanEvent)
        {
            List<StyledText> lines = new List<StyledText>();
            lines.Add(Text.From(Loc.Plural("tui.events.tasksHeader", taskPlanEvent.TotalCount, taskPlanEvent.CompletedCount)).Dim());
            foreach (AgentTask task in taskPlanEvent.Tasks)
            {
                lines.Add(StyleTaskLine(task));
            }

            int i = 0;
            for (; i < lines.Count; i++)
            {
                if (i < _TaskLines.Count)
                {
                    if (!_TaskLines[i].Update(lines[i]))
                    {
                        _TaskLines[i] = _Pane.WriteLine(lines[i]);
                    }
                }
                else
                {
                    _TaskLines.Add(_Pane.WriteLine(lines[i]));
                }
            }

            // The plan shrank (for example a replace with fewer tasks): blank the leftover lines and drop
            // their handles so no stale task text remains in the block.
            for (int j = i; j < _TaskLines.Count; j++)
            {
                _TaskLines[j].Update(StyledText.Empty);
            }

            if (_TaskLines.Count > lines.Count)
            {
                _TaskLines.RemoveRange(lines.Count, _TaskLines.Count - lines.Count);
            }
        }

        private static StyledText StyleTaskLine(AgentTask task)
        {
            string text = "  " + TaskGlyph(task.Status) + " " + task.Title;
            switch (task.Status)
            {
                case AgentTaskStatusEnum.Completed:
                    return Text.From(text).Green();
                case AgentTaskStatusEnum.InProgress:
                    return Text.From(text).Yellow();
                case AgentTaskStatusEnum.Failed:
                    return Text.From(text).Red();
                case AgentTaskStatusEnum.Blocked:
                    return Text.From(text).Yellow();
                default:
                    return Text.From(text).Dim();
            }
        }

        private static string TaskGlyph(AgentTaskStatusEnum status)
        {
            switch (status)
            {
                case AgentTaskStatusEnum.Completed: return "✔";
                case AgentTaskStatusEnum.InProgress: return "◼";
                case AgentTaskStatusEnum.Failed: return "✗";
                case AgentTaskStatusEnum.Skipped: return "⊘";
                case AgentTaskStatusEnum.Blocked: return "▦";
                default: return "◻";
            }
        }

        #endregion
    }
}
