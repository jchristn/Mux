namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Enums;
    using Mux.Core.Jobs;
    using Mux.Core.Models;
    using Mux.Localization;
    using TUIKit;
    using TUIKit.Modals;

    /// <summary>
    /// Runs conversation turns for the interactive shell: queueing, job submission and completion, plan
    /// mode, ask_user and plan-review prompts, tool approvals, and the queue and task editors.
    /// </summary>
    internal sealed class TuiTurnRunner
    {
        #region Private-Members

        private readonly ITuiShell _Shell;
        private readonly TuiContext _Context;
        private readonly TuiControllers _Controllers;
        private StyledText _CurrentPromptText = StyledText.Empty;
        private readonly List<Task> _ProjectorTasks = new List<Task>();
        private Mux.Core.Interaction.PlanProposal? _ApprovedPlan;
        private Mux.Core.Interaction.PlanReviewDecisionEnum _ApprovedDecision;
        private Mux.Core.Interaction.PlanProposal? _PlanToSeed;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiTurnRunner"/> class.
        /// </summary>
        /// <param name="shell">The shell that hosts the terminal session. Must not be null.</param>
        /// <param name="context">The state shared by the shell and its collaborators. Must not be null.</param>
        /// <param name="controllers">The shell's collaborators, for calls between them. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        internal TuiTurnRunner(ITuiShell shell, TuiContext context, TuiControllers controllers)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
            _Context = context ?? throw new ArgumentNullException(nameof(context));
            _Controllers = controllers ?? throw new ArgumentNullException(nameof(controllers));
            Steering = new TuiSteering(shell, context, controllers);
        }

        #endregion

        #region Internal-Members

        /// <summary>Steering the running turn: Ctrl+Enter and <c>/steer</c>.</summary>
        internal TuiSteering Steering { get; }

        /// <summary>
        /// Presents a tool-approval modal and resolves to a response string understood by the agent
        /// loop's approval mapping: <c>"y"</c> (approve once), <c>"n"</c> (deny), <c>"always"</c>
        /// (approve for the session), <c>"always-tool"</c>, or <c>"always-pattern:&lt;glob&gt;"</c> (approve and save an
        /// allow rule; see <see cref="Mux.Core.Approvals.ApprovalResponseParser"/>). Intended to be used as the engine's <c>PromptUserFunc</c>; it runs
        /// on the engine's worker thread and blocks that tool call until the user answers on the UI
        /// thread. Escaping the modal, or app shutdown, denies.
        /// </summary>
        /// <param name="toolCall">The tool call awaiting approval.</param>
        /// <param name="seconds">Resolved auto-approval countdown; zero disables.</param>
        /// <param name="cancellationToken">Turn cancellation.</param>
        /// <returns>The approval response string.</returns>
        internal async Task<string> RequestApprovalAsync(ToolCall toolCall, int seconds = 0, CancellationToken cancellationToken = default)
        {
            string name = toolCall != null && !string.IsNullOrWhiteSpace(toolCall.Name) ? toolCall.Name : "tool";
            string? pattern = toolCall == null ? null : Mux.Core.Approvals.Rules.ApprovalPatternSuggester.Suggest(toolCall.Name, toolCall.Arguments, System.IO.Directory.GetCurrentDirectory());
            ToolApprovalModal modal = new ToolApprovalModal(name, seconds, null, pattern);

            using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(_Shell.ShutdownToken, cancellationToken);
            stop.Token.ThrowIfCancellationRequested();
            _Shell.App.Modals.Push(modal);

            using (CancellationTokenRegistration registration = stop.Token.Register(() => modal.RequestClose(-1)))
            {
                object? result = await modal.Completion.ConfigureAwait(false);
                int index = result is int value ? value : -1;
                return modal.ResponseFor(index);
            }
        }

        /// <summary>
        /// Awaits all in-flight turn projections, including turns dequeued while draining. Test helper
        /// that makes projected transcript content deterministic before asserting.
        /// </summary>
        /// <returns>A task that completes when the conversation is idle and no projections remain.</returns>
        internal async Task DrainProjectorsAsync()
        {
            while (true)
            {
                Task[] snapshot;
                lock (_Shell.Sync)
                {
                    snapshot = _ProjectorTasks.ToArray();
                }

                await Task.WhenAll(snapshot).ConfigureAwait(false);

                lock (_Shell.Sync)
                {
                    if (!_Context.TurnInFlight && _ProjectorTasks.Count == snapshot.Length)
                    {
                        return;
                    }
                }
            }
        }

        /// <summary>
        /// Submits the startup <see cref="TuiContext.InitialPrompt"/> as the first turn, then clears it so it runs
        /// only once. Routes through the same slash-vs-turn logic as a typed prompt. No-op when unset.
        /// </summary>
        internal void SubmitInitialPrompt()
        {
            string? prompt = _Context.InitialPrompt;
            _Context.InitialPrompt = null;
            if (string.IsNullOrWhiteSpace(prompt))
            {
                return;
            }

            _Context.PromptHistory.Add(prompt);

            if (prompt.TrimStart().StartsWith("/", StringComparison.Ordinal))
            {
                _Controllers.Composer.RouteSlash(prompt.TrimStart());
                return;
            }

            EnqueueOrRun(prompt);
        }

        /// <summary>
        /// Runs a prompt now when idle, or queues it behind the running turn.
        /// </summary>
        /// <param name="prompt">The prompt.</param>
        internal void EnqueueOrRun(string prompt)
        {
            // Fire user-prompt-submit hooks before the prompt is accepted. A blocking hook that exits
            // non-zero vetoes the submission; any hook stdout is surfaced. Only runs when such hooks exist.
            if (_Context.PluginRegistry != null && _Context.PluginRegistry.HooksFor(Mux.Core.Plugins.HookEventEnum.UserPromptSubmit).Count > 0)
            {
                if (!_Controllers.Hooks.PassesPromptSubmitHooks(prompt))
                {
                    return;
                }
            }

            bool startNow;
            lock (_Shell.Sync)
            {
                _Context.HasSubmittedPrompt = true;
                // Run immediately only when idle and the queue isn't paused for editing; otherwise the
                // prompt joins the queue and is serviced in order once the model is free again.
                if (!_Context.TurnInFlight && !_Context.QueuePaused)
                {
                    _Context.TurnInFlight = true;
                    startNow = true;
                }
                else
                {
                    _Context.PendingPrompts.Add(prompt);
                    startNow = false;
                }
            }

            if (startNow)
            {
                RunTurn(prompt);
            }
            else
            {
                // A queued prompt is shown in the strip above the composer, not echoed into the transcript;
                // it is echoed there only when it actually starts.
                _Shell.UpdateQueueStrip();
                _Shell.RefreshSidebar();
                _Controllers.Completion.RefreshFooter();
            }
        }

        /// <summary>
        /// Starts a turn for a prompt as one job and projects its events into the transcript.
        /// </summary>
        /// <param name="prompt">The prompt.</param>
        internal void RunTurn(string prompt)
        {
            _Context.HasSubmittedPrompt = true;
            // Record a per-turn workspace checkpoint before the turn can mutate any files, so /undo can
            // roll the working tree back to this point. Best-effort and only active when checkpointing was
            // enabled (a git work tree); a failure here must never block the turn.
            if (_Context.CheckpointManager != null)
            {
                try
                {
                    _Context.CheckpointManager.RecordAsync(TuiPresentation.Truncate(prompt, 60), _Context.ConversationHistory.Count, _Shell.ShutdownToken).GetAwaiter().GetResult();
                }
                catch (Exception)
                {
                    // Checkpointing is advisory; ignore failures (e.g. transient git errors).
                }
            }

            _Context.LastTurn = new Mux.Core.Checkpoints.TurnMarker(prompt, _Context.ConversationHistory.Count);
            // Echo the prompt into the transcript when the turn actually starts, so the transcript shows
            // real turns in order rather than prompts that are still waiting in the queue.
            EchoPrompt(prompt);

            // @path mentions attach the named files (or directory listings) to what the model receives; the
            // transcript keeps the prompt as typed, and the conversation history keeps what was actually sent.
            string submitted = _Controllers.Completion.ExpandFileMentions(prompt);

            List<ConversationMessage> seed;
            lock (_Shell.Sync)
            {
                seed = new List<ConversationMessage>(_Context.ConversationHistory);
            }

            Job job = _Context.JobManager
                .SubmitAsync(submitted, EffectiveApprovalPolicy(), seed, ConfigureJob, _Shell.ShutdownToken)
                .GetAwaiter()
                .GetResult();

            AgentEventProjector projector = new AgentEventProjector(_Context.Conversation);
            // Publish this turn to the hub keyed by the session actually shown (a resumed foreign session, or the
            // launch session), so live subscribers for that session, not the terminal's launch id, receive it.
            string produceSessionId = string.IsNullOrEmpty(_Context.ActiveSessionId) ? _Context.JobManager.SessionId : _Context.ActiveSessionId;
            projector.EnableMirrorPublishing(produceSessionId, _Context.EndpointName, string.Empty);
            Stopwatch stopwatch = Stopwatch.StartNew();
            long[] ttft = { -1 };
            projector.FirstTokenReceived += () => ttft[0] = stopwatch.ElapsedMilliseconds;

            // Dismiss the thinking indicator the instant the model produces output, and bring it back
            // whenever the model resumes work after a step's tool calls so a busy turn never looks stalled.
            projector.ModelResponded += _Controllers.Thinking.StopThinking;
            projector.ModelWorking += _Controllers.Thinking.StartThinking;

            lock (_Shell.Sync)
            {
                _Context.ActiveJob = job;
                _Context.TurnJobIds.Add(job.Id);
            }

            job.Steering.Changed += (object? sender, EventArgs e) => _Shell.RefreshSidebar();

            _Shell.RefreshSidebar();
            _Controllers.Completion.RefreshFooter();

            // Show a thinking indicator beneath the echoed prompt until results begin streaming.
            _Controllers.Thinking.StartThinking();

            Task projection = Task.Run(async () =>
            {
                try
                {
                    await projector.ProjectAsync(job.ReadEventsAsync(_Shell.ShutdownToken), _Shell.ShutdownToken).ConfigureAwait(false);
                }
                finally
                {
                    // Always finalize the turn, clear the in-flight job, record it, persist it, and start the
                    // next queued prompt, even if the projection loop faulted. A stuck _ActiveJob would
                    // otherwise block every subsequent cross-surface reload (the reload guard skips while a turn
                    // is in flight) and the turn would never be persisted for other surfaces to pick up.
                    long total = stopwatch.ElapsedMilliseconds;
                    OnTurnComplete(submitted, projector, total, ttft[0]);
                }
            });

            lock (_Shell.Sync)
            {
                _ProjectorTasks.Add(projection);
            }
        }

        /// <summary>
        /// The current turn mode (normal, auto-approve, or plan).
        /// </summary>
        internal Mux.Core.Interaction.InteractionModeEnum InteractionMode => _Context.Mode;

        /// <summary>
        /// Cycles the turn mode: normal, auto-approve, plan, and back (Shift+Tab).
        /// </summary>
        internal void CycleInteractionMode()
        {
            SetInteractionMode(_Context.Mode switch
            {
                Mux.Core.Interaction.InteractionModeEnum.Normal => Mux.Core.Interaction.InteractionModeEnum.AutoApprove,
                Mux.Core.Interaction.InteractionModeEnum.AutoApprove => Mux.Core.Interaction.InteractionModeEnum.Plan,
                _ => Mux.Core.Interaction.InteractionModeEnum.Normal
            });
        }

        /// <summary>
        /// Sets the turn mode for the next turns and announces it.
        /// </summary>
        /// <param name="mode">The mode.</param>
        internal void SetInteractionMode(Mux.Core.Interaction.InteractionModeEnum mode)
        {
            _Context.Mode = mode;
            _Shell.WriteNotice(mode switch
            {
                Mux.Core.Interaction.InteractionModeEnum.Plan => Loc.T("tui.turn.modePlan"),
                Mux.Core.Interaction.InteractionModeEnum.AutoApprove => Loc.T("tui.turn.modeAutoApprove"),
                _ => Loc.T("tui.turn.modeNormal")
            });
            _Shell.RefreshSidebar();
            _Controllers.Completion.RefreshFooter();
        }

        /// <summary>
        /// "/plan" toggles plan mode; "/plan &lt;prompt&gt;" enters plan mode and submits the prompt.
        /// </summary>
        internal void HandlePlanArgument(string argument)
        {
            if (string.IsNullOrWhiteSpace(argument))
            {
                SetInteractionMode(_Context.Mode == Mux.Core.Interaction.InteractionModeEnum.Plan
                    ? Mux.Core.Interaction.InteractionModeEnum.Normal
                    : Mux.Core.Interaction.InteractionModeEnum.Plan);
                return;
            }

            if (_Context.Mode != Mux.Core.Interaction.InteractionModeEnum.Plan)
            {
                SetInteractionMode(Mux.Core.Interaction.InteractionModeEnum.Plan);
            }

            EnqueueOrRun(argument.Trim());
        }

        /// <summary>
        /// Shows an <c>ask_user</c> question: the options, plus "Other" for a typed answer. A yes/no question also
        /// takes the keys y, n, and o. Escape dismisses it.
        /// </summary>
        /// <param name="request">The question. Must not be null.</param>
        /// <param name="cancellationToken">Closes the question when cancelled.</param>
        /// <returns>The answer.</returns>
        internal async Task<Mux.Core.Interaction.AskUserResponse> AskUserAsync(Mux.Core.Interaction.AskUserRequest request, CancellationToken cancellationToken)
        {
            if (request is null) throw new ArgumentNullException(nameof(request));

            _Shell.WriteNotice("? " + request.Question);
            List<string> labels = new List<string>();
            foreach (Mux.Core.Interaction.AskUserOption option in request.Options)
            {
                labels.Add(string.IsNullOrWhiteSpace(option.Description) ? option.Label : option.Label + ": " + option.Description);
            }

            string otherLabel = Loc.T("tui.turn.askOther");
            labels.Add(otherLabel);
            List<string> chosen = new List<string>();
            bool other = false;
            if (request.MultiSelect)
            {
                MultiSelectModal<string> modal = new MultiSelectModal<string>(Loc.T("tui.turn.askMultiSelectTitle", request.Question), labels, null);
                _Shell.App.Modals.Push(modal);
                object? result;
                using (CancellationTokenRegistration registration = Link(cancellationToken, () => modal.RequestClose(null)))
                {
                    result = await modal.Completion.ConfigureAwait(false);
                }

                if (result is not IReadOnlyList<int> indices)
                {
                    return Mux.Core.Interaction.AskUserResponse.Dismiss();
                }

                foreach (int index in indices)
                {
                    if (index == labels.Count - 1) other = true;
                    else if (index >= 0 && index < request.Options.Count) chosen.Add(request.Options[index].Label);
                }
            }
            else
            {
                WideSelectModal modal = request.Kind == Mux.Core.Interaction.AskUserKindEnum.Confirm
                    ? AskUserConfirmPrompt.Create(request.Question, Loc.T("tui.turn.askYes"), Loc.T("tui.turn.askNo"), otherLabel)
                    : WideSelectModal.Fit(request.Question, labels);
                _Shell.App.Modals.Push(modal);
                object? result;
                using (CancellationTokenRegistration registration = Link(cancellationToken, () => modal.RequestClose(-1)))
                {
                    result = await modal.Completion.ConfigureAwait(false);
                }

                int index = result is int value ? value : -1;
                if (index < 0)
                {
                    return Mux.Core.Interaction.AskUserResponse.Dismiss();
                }

                if (index == labels.Count - 1) other = true;
                else chosen.Add(request.Options[index].Label);
            }

            string? typed = null;
            if (other)
            {
                PromptModal prompt = new PromptModal(request.Question, string.Empty);
                _Shell.App.Modals.Push(prompt);
                using (CancellationTokenRegistration registration = Link(cancellationToken, () => prompt.RequestClose(null)))
                {
                    typed = await prompt.Completion.ConfigureAwait(false) as string;
                }
            }

            Mux.Core.Interaction.AskUserResponse response = new Mux.Core.Interaction.AskUserResponse { Selected = chosen, OtherText = string.IsNullOrWhiteSpace(typed) ? null : typed };
            if (chosen.Count == 0 && response.OtherText == null)
            {
                return Mux.Core.Interaction.AskUserResponse.Dismiss();
            }

            _Shell.WriteNotice("  → " + string.Join(", ", chosen) + (response.OtherText != null ? (chosen.Count > 0 ? ", " : string.Empty) + response.OtherText : string.Empty));
            return response;
        }

        /// <summary>
        /// Shows a plan presented with <c>exit_plan</c> and asks the user to approve it (with or without auto-accept)
        /// or keep planning with feedback. An approval is carried out after the current turn ends.
        /// </summary>
        /// <param name="proposal">The plan. Must not be null.</param>
        /// <param name="cancellationToken">Closes the review when cancelled.</param>
        /// <returns>The review.</returns>
        internal async Task<Mux.Core.Interaction.PlanReview> ReviewPlanAsync(Mux.Core.Interaction.PlanProposal proposal, CancellationToken cancellationToken)
        {
            if (proposal is null) throw new ArgumentNullException(nameof(proposal));

            _Shell.WriteNotice(Loc.T("tui.turn.proposedPlan"));
            _Context.Conversation.WriteMarkdown(proposal.ToText(), MarkdownOptions.Create());
            WideSelectModal modal = WideSelectModal.Fit(Loc.T("tui.turn.planApproveTitle"), new List<string>
            {
                Loc.T("tui.turn.planApproveAutoAccept"),
                Loc.T("tui.turn.planApprove"),
                Loc.T("tui.turn.planKeepPlanning")
            });
            _Shell.App.Modals.Push(modal);
            object? result;
            using (CancellationTokenRegistration registration = Link(cancellationToken, () => modal.RequestClose(-1)))
            {
                result = await modal.Completion.ConfigureAwait(false);
            }

            int index = result is int value ? value : -1;
            if (index == 0 || index == 1)
            {
                Mux.Core.Interaction.PlanReviewDecisionEnum decision = index == 0
                    ? Mux.Core.Interaction.PlanReviewDecisionEnum.ApproveAutoAccept
                    : Mux.Core.Interaction.PlanReviewDecisionEnum.Approve;
                lock (_Shell.Sync)
                {
                    _ApprovedPlan = proposal;
                    _ApprovedDecision = decision;
                }

                return new Mux.Core.Interaction.PlanReview { Decision = decision };
            }

            string? feedback = null;
            if (index == 2)
            {
                PromptModal prompt = new PromptModal(Loc.T("tui.turn.planFeedbackTitle"), string.Empty);
                _Shell.App.Modals.Push(prompt);
                using (CancellationTokenRegistration registration = Link(cancellationToken, () => prompt.RequestClose(null)))
                {
                    feedback = await prompt.Completion.ConfigureAwait(false) as string;
                }
            }

            return new Mux.Core.Interaction.PlanReview
            {
                Decision = Mux.Core.Interaction.PlanReviewDecisionEnum.KeepPlanning,
                Feedback = string.IsNullOrWhiteSpace(feedback) ? "The user did not approve the plan yet; ask what to change or refine it." : feedback! // i18n: ignore
            };
        }

        /// <summary>
        /// Opens the queue editor. Processing pauses while it is open so a turn finishing mid-edit does not
        /// start the next prompt; on close the edited list becomes the queue and processing resumes.
        /// </summary>
        internal void OpenQueueEditor()
        {
            List<string> snapshot;
            lock (_Shell.Sync)
            {
                _Context.QueuePaused = true;
                snapshot = new List<string>(_Context.PendingPrompts);
            }

            _Shell.UpdateQueueStrip();
            _Shell.RefreshSidebar();

            QueueEditorModal modal = new QueueEditorModal(snapshot);
            _Shell.App.Modals.Push(modal);
            _ = ResolveQueueEditorAsync(modal);
        }

        /// <summary>
        /// Opens the tasks viewer for the focused job's plan, letting a human inspect and annotate task
        /// status and notes. Changes apply to the live plan, so they persist and show in the sidebar.
        /// </summary>
        internal void OpenTasksModal()
        {
            Job? focusedJob = _Context.JobManager.FocusedJob; // never under the shell lock (see TuiSidebarController.Refresh)
            Job? planJob;
            lock (_Shell.Sync)
            {
                planJob = _Context.ActiveJob ?? focusedJob;
            }

            Mux.Core.Tasks.TaskPlan plan = planJob?.TaskPlan ?? new Mux.Core.Tasks.TaskPlan();
            TasksModal modal = new TasksModal(plan);
            _Shell.App.Modals.Push(modal);
            _ = ResolveTasksModalAsync(modal);
        }

        /// <summary>
        /// Cancels the running turn, if any.
        /// </summary>
        internal void CancelActiveTurn()
        {
            Job? active;
            lock (_Shell.Sync)
            {
                active = _Context.ActiveJob;
            }

            if (active != null)
            {
                _ = _Context.JobManager.CancelAsync(active.Id, _Shell.ShutdownToken);
            }
        }

        /// <summary>
        /// Writes a submitted prompt into the transcript on the input surface and makes it the pinnable prompt.
        /// </summary>
        /// <param name="prompt">The prompt.</param>
        internal void EchoPrompt(string prompt)
        {
            // "> <prompt>" with a leading blank line; ">" in green, the prompt in grey. A multi-line
            // prompt keeps its newlines: the first line follows the ">" marker and each subsequent line
            // is indented to align under it. The thinking indicator is shown directly beneath the prompt.
            _Context.Conversation.WriteLine(Text.From(string.Empty));

            string[] lines = (prompt ?? string.Empty).Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');
            _Context.PinnedPrompt.Clear();
            _Context.PinnedPrompt.WriteLine(Text.From(TuiLayoutMetrics.PromptText + lines[0], _Context.InputSurface));
            for (int i = 1; i < lines.Length; i++) _Context.PinnedPrompt.WriteLine(Text.From(lines[i], _Context.InputSurface));
            _Context.HasPinnedPrompt = true;
            _Context.PromptPinned = false;
            lock (_Shell.Sync) _Shell.RebuildLayoutNoLock();

            _Context.CurrentPromptLine?.Update(_CurrentPromptText);
            _CurrentPromptText = Text.From(TuiLayoutMetrics.PromptText, _Context.InputSurface).Green().Bold().Append(Text.From(lines[0], _Context.InputSurface));
            _Context.CurrentPromptLine = _Context.Conversation.WriteLine(Text.From(TuiLayoutMetrics.PromptText, _Context.InputSurface.WithBackground(_Context.CurrentPromptMarker)).Green().Bold()
                .Append(Text.From(lines[0], _Context.InputSurface)));

            string indent = new string(' ', TuiLayoutMetrics.PromptText.Length);
            for (int i = 1; i < lines.Length; i++)
            {
                _Context.Conversation.WriteLine(Text.From(indent + lines[i], _Context.InputSurface));
            }
        }

        #endregion

        #region Private-Methods

        private void OnTurnComplete(string prompt, AgentEventProjector projector, long totalMs, long ttftMs)
        {
            SyncDiagnostics.Log("TURN complete active=" + _Context.ActiveSessionId + " answerChars=" + (projector.CapturedAssistantText?.Length ?? 0) + " completed=" + (projector.LastRunCompleted != null) + " cancelled=" + projector.WasCancelled); // i18n: ignore

            // Safety net: dismiss the indicator even if the turn produced no observable output.
            _Controllers.Thinking.StopThinking();

            string? next;
            string? loopId;
            List<string> undelivered;
            lock (_Shell.Sync)
            {
                loopId = _Context.ActiveLoopId;
                _Context.ActiveLoopId = null;

                // Record the exchange when the turn ran to completion, even if the model chose to answer
                // with nothing (keep the user prompt so the next turn has context; the empty assistant reply
                // preserves alternation). Only a cancelled/stopped turn, or one that ended with no answer AND
                // no completion (errored / timed out), is dropped, so an interrupted turn never leaves a
                // dangling user message that the next turn would batch with the new prompt.
                string? answer = projector.CapturedAssistantText;
                bool completed = projector.LastRunCompleted != null;
                if (!projector.WasCancelled && (!string.IsNullOrEmpty(answer) || completed))
                {
                    string thinking = projector.CapturedThinkingText;
                    _Context.ConversationHistory.Add(new ConversationMessage { Role = RoleEnum.User, Content = prompt });
                    foreach (Mux.Core.Agent.RunSteeredEvent steered in projector.SteeredEvents) _Context.ConversationHistory.Add(Mux.Core.Agent.SteeringDelivery.ToConversationMessage(steered.Text));
                    _Context.ConversationHistory.Add(new ConversationMessage
                    {
                        Role = RoleEnum.Assistant,
                        Content = answer ?? string.Empty,
                        Reasoning = string.IsNullOrEmpty(thinking) ? null : thinking
                    });
                }

                _Context.StatsAggregator.RecordTurn(projector.LastRunCompleted, totalMs, ttftMs);

                // Steering the turn ended before delivering runs next, ahead of anything already queued.
                undelivered = TuiSteering.TakeUndelivered(_Context.ActiveJob);
                _Context.PendingPrompts.InsertRange(0, undelivered);
                _Context.ActiveJob = null;

                // Start the next queued prompt in order, unless the queue is paused for editing, in which
                // case the shell goes idle and resumes when the editor closes. Never advance the queue while
                // the app is shutting down: a turn whose projection ended because the app was disposed must not
                // dequeue and launch the next prompt (which would echo it and start a doomed turn).
                if (!_Context.QueuePaused && !_Shell.ShutdownToken.IsCancellationRequested && _Context.PendingPrompts.Count > 0)
                {
                    next = _Context.PendingPrompts[0];
                    _Context.PendingPrompts.RemoveAt(0);
                }
                else
                {
                    next = null;
                    _Context.TurnInFlight = false;
                }
            }

            WriteEmptyTurnNoticeIfNeeded(projector);
            if (undelivered.Count > 0) _Shell.PostNotice(Loc.Plural("tui.steer.undelivered", undelivered.Count));
            _Controllers.Loops.CompleteLoopIteration(loopId, projector);

            _Shell.UpdateQueueStrip();
            _Shell.RefreshSidebar();
            _Controllers.Completion.RefreshFooter();
            _Controllers.Session.AutoSave();

            if (next != null)
            {
                RunTurn(next);
            }

            StartApprovedPlan();
        }

        // The approval policy for the next turn: auto-approve mode overrides the session's policy.
        private ApprovalPolicyEnum EffectiveApprovalPolicy()
        {
            return _Context.Mode == Mux.Core.Interaction.InteractionModeEnum.AutoApprove ? ApprovalPolicyEnum.AutoApprove : _Context.ApprovalPolicy;
        }

        // Applies the turn mode to a new job before it starts: plan mode, and the steps of a just-approved plan as the
        // job's task list.
        private void ConfigureJob(Job job)
        {
            job.PlanMode = _Context.Mode == Mux.Core.Interaction.InteractionModeEnum.Plan;
            job.Routing = TuiRoutingSession.ForTurn(); // reloaded each turn, so dashboard and desktop edits apply here
            // Attribute the job's run events, hooks, and usage telemetry to the session shown in the transcript , 
            // a resumed foreign session, or the launch session, not the terminal's immutable launch session id.
            job.SessionIdOverride = string.IsNullOrEmpty(_Context.ActiveSessionId) ? _Context.JobManager.SessionId : _Context.ActiveSessionId;
            Mux.Core.Interaction.PlanProposal? seed;
            lock (_Shell.Sync)
            {
                seed = _PlanToSeed;
                _PlanToSeed = null;
            }

            if (seed != null && seed.Steps.Count > 0)
            {
                try
                {
                    job.TaskPlan.SetPlan(seed.ToTasks());
                }
                catch (Exception)
                {
                    // An invalid step list leaves the plan empty; the model can still call plan_tasks.
                }
            }
        }

        // After a turn in which the user approved a plan: leave plan mode (auto-approve when the user chose
        // auto-accept) and submit the plan for execution, seeding its steps as the task list.
        private void StartApprovedPlan()
        {
            Mux.Core.Interaction.PlanProposal? plan;
            Mux.Core.Interaction.PlanReviewDecisionEnum decision;
            lock (_Shell.Sync)
            {
                plan = _ApprovedPlan;
                decision = _ApprovedDecision;
                _ApprovedPlan = null;
                if (plan != null)
                {
                    _PlanToSeed = plan;
                }
            }

            if (plan == null)
            {
                return;
            }

            SetInteractionMode(decision == Mux.Core.Interaction.PlanReviewDecisionEnum.ApproveAutoAccept
                ? Mux.Core.Interaction.InteractionModeEnum.AutoApprove
                : Mux.Core.Interaction.InteractionModeEnum.Normal);
            _Shell.WriteNotice(Loc.T(decision == Mux.Core.Interaction.PlanReviewDecisionEnum.ApproveAutoAccept ? "tui.turn.planApprovedAutoAccept" : "tui.turn.planApprovedNormal"));
            EnqueueOrRun(plan.ToExecutionPrompt());
        }

        // Closes a modal when the turn is cancelled (the turn's token) or, for callers without one, when the shell
        // shuts down. A job's token is already cancelled on shutdown, so one registration covers both.
        private CancellationTokenRegistration Link(CancellationToken token, Action close)
        {
            return token.CanBeCanceled ? token.Register(close) : _Shell.ShutdownToken.Register(close);
        }

        // When a turn ends with no assistant answer and no error or cancellation, the model finished
        // without a final response, commonly an empty completion after tool calls, which the agent loop
        // treats as "done" and stops on. Without this the transcript renders nothing after the last tool
        // line and the shell looks frozen even though it is idle; surface the outcome instead. When the
        // model's reasoning is hidden (THINK off), its answer may have gone only to the reasoning channel,
        // so point at that lever.
        private void WriteEmptyTurnNoticeIfNeeded(AgentEventProjector projector)
        {
            if (!string.IsNullOrEmpty(projector.CapturedAssistantText)
                || projector.RenderedError
                || projector.WasCancelled)
            {
                return;
            }

            _Context.Conversation.WriteLine(Text.From(Loc.T("tui.turn.emptyResponse")).Yellow());

            if (string.Equals(_Context.ThinkingLabel, "off", StringComparison.OrdinalIgnoreCase))
            {
                _Context.Conversation.WriteLine(Text.From(Loc.T("tui.turn.emptyResponseThinkingHint")).Dim());
            }
        }

        private async Task ResolveTasksModalAsync(TasksModal modal)
        {
            await modal.Completion.ConfigureAwait(false);
            _Shell.RefreshSidebar();
            _Controllers.Session.AutoSave();
        }

        private async Task ResolveQueueEditorAsync(QueueEditorModal modal)
        {
            object? result = await modal.Completion.ConfigureAwait(false);

            string? next = null;
            lock (_Shell.Sync)
            {
                if (result is List<string> edited)
                {
                    _Context.PendingPrompts.Clear();
                    _Context.PendingPrompts.AddRange(edited);
                }

                _Context.QueuePaused = false;

                // Resume: if the model is idle and prompts remain, start the next one in order.
                if (!_Context.TurnInFlight && _Context.PendingPrompts.Count > 0)
                {
                    _Context.TurnInFlight = true;
                    next = _Context.PendingPrompts[0];
                    _Context.PendingPrompts.RemoveAt(0);
                }
            }

            _Shell.UpdateQueueStrip();
            _Shell.RefreshSidebar();
            _Controllers.Completion.RefreshFooter();

            if (next != null)
            {
                RunTurn(next);
            }
        }

        #endregion
    }
}
