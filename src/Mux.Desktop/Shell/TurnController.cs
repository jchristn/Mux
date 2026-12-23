namespace Mux.Desktop.Shell
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Globalization;
    using System.Threading;
    using System.Threading.Tasks;
    using Avalonia.Threading;
    using Mux.Core.Agent;
    using Mux.Core.Checkpoints;
    using Mux.Core.Conversation;
    using Mux.Core.Jobs;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Desktop.Services;
    using Mux.Desktop.Views;
    using Mux.Localization;

    /// <summary>
    /// Runs agent turns for the active tab: sending a prompt (memory quick-add, @ mentions, checkpoints), plan
    /// mode hand-off, ask_user and plan-review dialogs, tool approval, compaction, and git checkpoint undo/redo.
    /// </summary>
    internal sealed class TurnController
    {
        private readonly MainWindow _Shell;
        private static readonly SemaphoreSlim _CheckpointGate = new SemaphoreSlim(1, 1);
        private Mux.Core.Interaction.PlanProposal? _ApprovedPlan;
        private Mux.Core.Interaction.PlanReviewDecisionEnum _ApprovedDecision;

        internal bool PlanMode { get; set; }
        internal bool AutoApprove { get; set; }
        internal CheckpointManager? Checkpoints { get; set; }
        internal DesktopRewindController Rewind { get; }
        internal Task? CheckpointProbe { get; set; }

        /// <summary>
        /// Instantiate the collaborator for a shell window.
        /// </summary>
        /// <param name="shell">The owning main window. Required.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="shell"/> is null.</exception>
        internal TurnController(MainWindow shell)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
            Rewind = new DesktopRewindController(shell);
        }

        internal Task EnsureCheckpointManagerAsync()
        {
            // Probe exactly once and share the same task with every caller, so a turn that awaits the probe
            // always sees the completed result (not an in-flight probe kicked off elsewhere).
            return CheckpointProbe ??= ProbeCheckpointsAsync();
        }

        private async Task ProbeCheckpointsAsync()
        {
            try
            {
                GitCheckpointService service = new GitCheckpointService(_Shell.TabsController.Runner.WorkingDirectory);
                if (await service.IsRepositoryAsync(CancellationToken.None))
                {
                    Checkpoints = new CheckpointManager(service);
                }
            }
            catch (Exception)
            {
                // git unavailable or probe failed; leave undo/redo disabled.
            }

            UpdateUndoRedoButtons();
        }

        internal void UpdateUndoRedoButtons()
        {
            bool available = Checkpoints != null;
            _Shell.LayoutBuilder.UndoButton.IsVisible = available;
            _Shell.LayoutBuilder.RedoButton.IsVisible = available;
            if (!available)
            {
                return;
            }

            _Shell.LayoutBuilder.UndoButton.IsEnabled = Checkpoints!.CanUndo;
            _Shell.LayoutBuilder.RedoButton.IsEnabled = Checkpoints!.CanRedo;
        }

        internal async Task UndoLastTurnAsync()
        {
            await EnsureCheckpointManagerAsync();
            if (Checkpoints == null)
            {
                _Shell.Renderer.AddNotice(_Shell.L("main.undoUnavailable"), isError: false);
                return;
            }

            if (_Shell.TabsController.Active != null && _Shell.TabsController.Active.IsBusy)
            {
                return;
            }

            try
            {
                Checkpoint? restored = await Checkpoints.UndoAsync(CancellationToken.None);
                if (restored == null)
                {
                    _Shell.Renderer.AddNotice(_Shell.L("main.nothingToUndo"), isError: false);
                }
                else
                {
                    _Shell.Renderer.AddNotice("↶ " + string.Format(_Shell.L("main.undid"), restored.Label), isError: false);
                }
            }
            catch (Exception ex)
            {
                _Shell.Renderer.AddNotice(_Shell.L("main.undoFailed") + ex.Message, isError: true);
            }

            UpdateUndoRedoButtons();
        }

        internal async Task RedoLastUndoAsync()
        {
            await EnsureCheckpointManagerAsync();
            if (Checkpoints == null)
            {
                _Shell.Renderer.AddNotice(_Shell.L("main.redoUnavailable"), isError: false);
                return;
            }

            if (_Shell.TabsController.Active != null && _Shell.TabsController.Active.IsBusy)
            {
                return;
            }

            try
            {
                Checkpoint? restored = await Checkpoints.RedoAsync(CancellationToken.None);
                if (restored == null)
                {
                    _Shell.Renderer.AddNotice(_Shell.L("main.nothingToRedo"), isError: false);
                }
                else
                {
                    _Shell.Renderer.AddNotice("↷ " + string.Format(_Shell.L(Rewind.ApplyRedoConversation(restored) ? "main.redidConversation" : "main.redid"), restored.Label), isError: false);
                }
            }
            catch (Exception ex)
            {
                _Shell.Renderer.AddNotice(_Shell.L("main.redoFailed") + ex.Message, isError: true);
            }

            UpdateUndoRedoButtons();
        }

        internal async Task CompactCurrentAsync()
        {
            if (_Shell.TabsController.Conversation == null || _Shell.TabsController.Conversation.History.Count == 0)
            {
                _Shell.Renderer.AddNotice(_Shell.L("main.nothingToCompact"), isError: false);
                return;
            }

            if (!(_Shell.LayoutBuilder.ModelPicker.SelectedItem is EndpointConfig picked))
            {
                _Shell.Renderer.AddNotice(_Shell.L("main.selectEndpointCompact"), isError: false);
                return;
            }

            MuxSettings settings = SettingsLoader.LoadSettings();
            string compactionPrompt = SettingsLoader.GetActivePromptProfile().CompactionPrompt ?? string.Empty;

            _Shell.Renderer.AddNotice(_Shell.L("main.compacting"), isError: false);

            CompactionResult result = await ConversationCompactor.CompactAsync(
                _Shell.TabsController.Conversation.History,
                picked,
                compactionPrompt,
                settings.CompactionPreserveTurns,
                settings.IgnoreCertErrors,
                CancellationToken.None);

            if (!result.Compacted || result.History == null)
            {
                _Shell.Renderer.AddNotice(result.Message, isError: !result.Success);
                return;
            }

            TabContext? context = _Shell.TabsController.Active;
            if (context == null)
            {
                return;
            }

            _Shell.TabsController.AttachConversation(context, new ConversationService(context.Runner, result.History));

            _Shell.Renderer.ResetStreamingState();
            context.Transcript.Children.Clear();
            _Shell.TabsController.WithContext(context, () =>
            {
                foreach (ConversationMessage message in result.History)
                {
                    _Shell.Renderer.RenderPersistedMessage(message);
                }
            });

            _Shell.Renderer.UpdateEmptyState();

            await _Shell.PersistenceController.PersistCurrentAsync(context);
            await _Shell.PersistenceController.LoadThreadsAsync();
            _Shell.Renderer.AddNotice(result.Message, isError: false);
        }

        internal async Task SendAsync()
        {
            string prompt = (_Shell.LayoutBuilder.Composer.Text ?? string.Empty).Trim();
            if (prompt.Length == 0)
            {
                return;
            }

            _Shell.ComposerController.RecordPrompt(prompt);

            if (prompt.StartsWith("/", StringComparison.Ordinal))
            {
                _Shell.LayoutBuilder.Composer.Text = string.Empty;
                _Shell.SlashRouter.HandleSlashCommand(prompt);
                return;
            }

            // "# text" (or "#global text") saves a memory without a model call.
            if (SettingsLoader.LoadSettings().MemoryEnabled
                && Mux.Core.Memory.MemoryQuickAdd.TryParse(prompt, out Mux.Core.Memory.MemoryScopeEnum memoryScope, out string memoryText))
            {
                _Shell.LayoutBuilder.Composer.Text = string.Empty;
                try
                {
                    _Shell.Renderer.AddNotice(Loc.T("turn.memorySaved", Mux.Core.Memory.MemoryQuickAdd.Save(Mux.Core.Memory.MemoryStore.FromConfigDirectory(), memoryScope, memoryText, _Shell.TabsController.Runner.WorkingDirectory)), isError: false);
                }
                catch (Exception ex)
                {
                    _Shell.Renderer.AddNotice(Loc.T("turn.memorySaveFailed", ex.Message), isError: true);
                }

                return;
            }

            // Only block a second turn in the SAME tab; other tabs may run their own turns concurrently.
            if (_Shell.TabsController.Active != null && _Shell.TabsController.Active.IsBusy)
            {
                return;
            }

            if (_Shell.TabsController.Active == null || _Shell.TabsController.Active.Conversation == null)
            {
                ThreadSummary created = await _Shell.ThreadService.CreateAsync(null, _Shell.ModelController.SelectedEndpointName(), _Shell.ModelController.SelectedModel(), CancellationToken.None);
                await _Shell.TabsController.OpenThreadAsync(created.Id);
                if (_Shell.TabsController.Active == null || _Shell.TabsController.Active.Conversation == null)
                {
                    return;
                }
            }

            TabContext context = _Shell.TabsController.Active;
            ConversationService conversation = context.Conversation!;

            _Shell.LayoutBuilder.Composer.Text = string.Empty;
            _Shell.TabsController.WithContext(context, () =>
            {
                _Shell.Renderer.ResetStreamingState();
                _Shell.TabsController.TurnStopwatch = Stopwatch.StartNew();
                _Shell.TabsController.TurnCts = new CancellationTokenSource();
                _Shell.Renderer.AddUserBubble(prompt);
                _Shell.Renderer.StartPendingIndicator();
                _Shell.Renderer.UpdateEmptyState();
            });
            _Shell.TabsController.SetTabBusy(context, true);
            context.LastTurn = new Mux.Core.Checkpoints.TurnMarker(prompt, conversation.History.Count);

            // All tabs share one working tree, so serialize git checkpoint recording to avoid index races.
            await EnsureCheckpointManagerAsync();
            if (Checkpoints != null)
            {
                await _CheckpointGate.WaitAsync().ConfigureAwait(true);
                try
                {
                    await Checkpoints.RecordAsync(MainWindowText.CheckpointLabel(prompt), conversation.History.Count, context.TurnCts!.Token);
                    UpdateUndoRedoButtons();
                }
                catch (Exception)
                {
                    // Best-effort snapshot; never block the turn on checkpointing.
                }
                finally
                {
                    _CheckpointGate.Release();
                }
            }

            // @path mentions attach the named files (or directory listings) to what the model receives; the bubble
            // keeps the prompt as typed.
            string submitted = prompt;
            if (prompt.IndexOf('@') >= 0)
            {
                try
                {
                    Mux.Core.Context.FileMentionResolver resolver = new Mux.Core.Context.FileMentionResolver(context.Runner.WorkingDirectory, SettingsLoader.LoadSettings().FileMentionMaxBytes);
                    Mux.Core.Context.FileMentionResult mentions = await resolver.ResolveAsync(prompt, context.TurnCts!.Token);
                    submitted = mentions.Prompt;
                    List<string> lines = Mux.Core.Context.FileMentionResolver.Describe(mentions);
                    if (lines.Count > 0)
                    {
                        bool problems = mentions.Unresolved.Count > 0 || mentions.Notes.Count > 0;
                        _Shell.TabsController.WithContext(context, () => _Shell.Renderer.AddNotice(string.Join("\n", lines), isError: problems));
                    }
                }
                catch (OperationCanceledException)
                {
                    // Stopped while the mentions were being read; handled below.
                }
                catch (Exception ex)
                {
                    _Shell.TabsController.WithContext(context, () => _Shell.Renderer.AddNotice(Loc.T("turn.mentionsFailed", ex.Message), isError: true));
                }
            }

            context.Runner.PlanMode = PlanMode;
            context.Runner.AutoApprove = AutoApprove;
            context.Steering = new SteeringInbox();
            context.Steering.Changed += (sender, args) => Dispatcher.UIThread.Post(_Shell.ComposerController.UpdateSendButton);
            context.Runner.Steering = context.Steering;
            List<string> undelivered = new List<string>();
            try
            {
                // Stop can be pressed before the model is called (while the checkpoint and mentions are prepared);
                // the turn then never starts, and the finally below still returns the tab to idle.
                if (context.TurnCts!.IsCancellationRequested)
                {
                    _Shell.TabsController.WithContext(context, () => _Shell.Renderer.AddNotice(_Shell.L("main.stopped"), isError: false));
                }
                else
                {
                    TurnProjection projection = await conversation.RunTurnAsync(submitted, context.TurnCts!.Token);
                    if (projection.WasCancelled)
                    {
                        _Shell.TabsController.WithContext(context, () => _Shell.Renderer.AddNotice(_Shell.L("main.stopped"), isError: false));
                    }
                }
            }
            catch (Exception ex)
            {
                _Shell.TabsController.WithContext(context, () => _Shell.Renderer.AddNotice(_Shell.L("main.errorPrefix") + ex.Message, isError: true));
            }
            finally
            {
                _Shell.TabsController.WithContext(context, () =>
                {
                    _Shell.Renderer.StopPendingIndicator();
                    _Shell.Renderer.FinalizeAssistantBubble();
                });
                context.TurnCts?.Dispose();
                context.TurnCts = null;
                foreach (SteeringMessage leftover in context.Steering.Close()) undelivered.Add(leftover.Text);
                context.Steering = null;
                context.Runner.Steering = null;
                _Shell.TabsController.SetTabBusy(context, false);
                await _Shell.PersistenceController.PersistCurrentAsync(context);
                await _Shell.PersistenceController.LoadThreadsAsync();
            }

            // "Send now" messages the turn ended before delivering run next as one prompt, so nothing typed is lost.
            if (undelivered.Count > 0 && ReferenceEquals(_Shell.TabsController.Active, context))
            {
                _Shell.LayoutBuilder.Composer.Text = string.Join("\n\n", undelivered);
                await SendAsync();
                return;
            }

            await StartApprovedPlanAsync();
        }

        /// <summary>
        /// "Send now" (and Ctrl+Enter while busy): sends the composer text into the active tab's running turn, where
        /// it reaches the model before its next step. With no turn running, or for a slash command, it sends normally.
        /// </summary>
        /// <returns>A task that completes when the text was handled.</returns>
        internal async Task SendNowAsync()
        {
            string text = (_Shell.LayoutBuilder.Composer.Text ?? string.Empty).Trim();
            if (text.Length == 0) return;
            TabContext? context = _Shell.TabsController.Active;
            SteeringInbox? inbox = context?.Steering;
            if (inbox == null || text.StartsWith("/", StringComparison.Ordinal) || text.Length > SteeringInbox.MaxMessageLength)
            {
                await SendAsync();
                return;
            }

            SteeringPostResultEnum result = inbox.TryPost(text, "desktop", out SteeringMessage? _);
            if (result == SteeringPostResultEnum.Full)
            {
                _Shell.Renderer.AddNotice(string.Format(CultureInfo.CurrentCulture, _Shell.L("main.steerFull"), SteeringInbox.MaxPending), isError: true);
                return;
            }

            if (result == SteeringPostResultEnum.Closed)
            {
                await SendAsync();
                return;
            }

            _Shell.ComposerController.RecordPrompt(text);
            _Shell.LayoutBuilder.Composer.Text = string.Empty;
            _Shell.Renderer.AddNotice(_Shell.L("main.steerSent"), isError: false);
        }

        // After a turn in which the user approved a plan: leave plan mode (auto-approving edits when chosen) and send
        // the plan as the next prompt.
        private async System.Threading.Tasks.Task StartApprovedPlanAsync()
        {
            Mux.Core.Interaction.PlanProposal? plan = _ApprovedPlan;
            _ApprovedPlan = null;
            if (plan == null)
            {
                return;
            }

            PlanMode = false;
            AutoApprove = _ApprovedDecision == Mux.Core.Interaction.PlanReviewDecisionEnum.ApproveAutoAccept;
            _Shell.ComposerController.UpdateModeIndicator();
            _Shell.Renderer.AddNotice(_Shell.L(AutoApprove ? "turn.planApprovedAutoApprove" : "turn.planApproved"), isError: false);
            _Shell.LayoutBuilder.Composer.Text = plan.ToExecutionPrompt();
            await SendAsync();
        }

        // ask_user: show the question as a dialog on the UI thread.
        internal System.Threading.Tasks.Task<Mux.Core.Interaction.AskUserResponse> AskUserAsync(Mux.Core.Interaction.AskUserRequest request, CancellationToken token)
        {
            TaskCompletionSource<Mux.Core.Interaction.AskUserResponse> completion = new TaskCompletionSource<Mux.Core.Interaction.AskUserResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
            Dispatcher.UIThread.Post(async () =>
            {
                try
                {
                    AskUserDialog dialog = new AskUserDialog(request);
                    using (token.Register(() => Dispatcher.UIThread.Post(() => dialog.Close(Mux.Core.Interaction.AskUserResponse.Dismiss()))))
                    {
                        Mux.Core.Interaction.AskUserResponse? result = await dialog.ShowDialog<Mux.Core.Interaction.AskUserResponse?>(_Shell);
                        completion.TrySetResult(result ?? Mux.Core.Interaction.AskUserResponse.Dismiss());
                    }
                }
                catch (Exception)
                {
                    completion.TrySetResult(Mux.Core.Interaction.AskUserResponse.Dismiss());
                }
            });
            return completion.Task;
        }

        // exit_plan: show the plan for approval; an approval is carried out after the turn ends.
        internal System.Threading.Tasks.Task<Mux.Core.Interaction.PlanReview> ReviewPlanAsync(Mux.Core.Interaction.PlanProposal proposal, CancellationToken token)
        {
            TaskCompletionSource<Mux.Core.Interaction.PlanReview> completion = new TaskCompletionSource<Mux.Core.Interaction.PlanReview>(TaskCreationOptions.RunContinuationsAsynchronously);
            Dispatcher.UIThread.Post(async () =>
            {
                Mux.Core.Interaction.PlanReview review;
                try
                {
                    PlanReviewDialog dialog = new PlanReviewDialog(proposal);
                    using (token.Register(() => Dispatcher.UIThread.Post(() => dialog.Close(null))))
                    {
                        review = await dialog.ShowDialog<Mux.Core.Interaction.PlanReview?>(_Shell) ?? new Mux.Core.Interaction.PlanReview { Feedback = "The user closed the plan without approving it." }; // i18n: ignore
                    }
                }
                catch (Exception)
                {
                    review = new Mux.Core.Interaction.PlanReview { Feedback = "The plan could not be shown for review." }; // i18n: ignore
                }

                if (review.Approved)
                {
                    _ApprovedPlan = proposal;
                    _ApprovedDecision = review.Decision;
                }

                completion.TrySetResult(review);
            });
            return completion.Task;
        }

        internal Task<string> ApproveToolAsync(ToolCall toolCall, int seconds, CancellationToken cancellationToken)
        {
            TaskCompletionSource<string> completion = new TaskCompletionSource<string>();

            Dispatcher.UIThread.Post(async () =>
            {
                try
                {
                    if (cancellationToken.IsCancellationRequested) { completion.SetResult("n"); return; }
                    string result = await new ApprovalDialog(toolCall, seconds, cancellationToken).ShowDialog<string>(_Shell);
                    completion.SetResult(string.IsNullOrEmpty(result) ? "n" : result);
                }
                catch (Exception)
                {
                    completion.SetResult("n");
                }
            });

            return completion.Task;
        }
    }
}
