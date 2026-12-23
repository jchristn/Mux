namespace Mux.Desktop.Shell
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Checkpoints;
    using Mux.Core.Models;
    using Mux.Core.Runs;
    using Mux.Core.Sessions;
    using Mux.Desktop.Services;

    /// <summary>
    /// The desktop app's <c>/retry</c> (toolbar, menu, palette, slash), <c>/undo --conversation</c>, and the conversation
    /// half of redo. Files rewind through the git checkpoint manager; the conversation rewinds on every machine, is
    /// saved straight to the store, and viewers on other surfaces get <c>session_rewound</c>.
    /// </summary>
    internal sealed class DesktopRewindController
    {
        private readonly MainWindow _Shell;

        /// <summary>
        /// Instantiate for a shell window.
        /// </summary>
        /// <param name="shell">The owning main window. Required.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="shell"/> is null.</exception>
        internal DesktopRewindController(MainWindow shell)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
        }

        internal async Task HandleUndoSlashAsync(string argument)
        {
            string arg = (argument ?? string.Empty).Trim();
            if (arg.Length == 0)
            {
                await _Shell.TurnController.UndoLastTurnAsync();
            }
            else if (string.Equals(arg, "--conversation", StringComparison.OrdinalIgnoreCase) || string.Equals(arg, "-c", StringComparison.OrdinalIgnoreCase))
            {
                await UndoWithConversationAsync();
            }
            else
            {
                _Shell.Renderer.AddNotice(_Shell.L("main.undoUsage"), isError: false);
            }
        }

        internal async Task UndoWithConversationAsync()
        {
            TabContext? context = IdleTab();
            if (context == null || context.Conversation == null) return;
            await _Shell.TurnController.EnsureCheckpointManagerAsync();
            List<ConversationMessage> history = new List<ConversationMessage>(context.Conversation.History);
            try
            {
                CheckpointManager? files = _Shell.TurnController.Checkpoints;
                if (files == null)
                {
                    int start = ConversationRewind.FindLastTurnStart(history);
                    if (start < 0)
                    {
                        _Shell.Renderer.AddNotice(_Shell.L("main.nothingToUndo"), isError: false);
                        return;
                    }

                    ConversationCut cut = ConversationRewind.Cut(history, start);
                    await ApplyRewindAsync(context, cut.Kept, cut.Removed.Count, filesRestored: false);
                    _Shell.Renderer.AddNotice("↶ " + string.Format(_Shell.L("main.undidConversationOnly"), cut.Removed.Count), isError: false);
                    return;
                }

                TurnRewindResult result = await files.UndoWithConversationAsync(history, CancellationToken.None);
                if (result.Restored == null)
                {
                    _Shell.Renderer.AddNotice(_Shell.L("main.nothingToUndo"), isError: false);
                    return;
                }

                await ApplyRewindAsync(context, result.Conversation, result.Removed.Count, filesRestored: true);
                _Shell.Renderer.AddNotice("↶ " + string.Format(_Shell.L("main.undidConversation"), result.Restored.Label, result.Removed.Count), isError: false);
            }
            catch (Exception ex)
            {
                _Shell.Renderer.AddNotice(_Shell.L("main.undoFailed") + ex.Message, isError: true);
            }

            _Shell.TurnController.UpdateUndoRedoButtons();
        }

        // After a redo, puts back the messages the matching undo cut, if any. True when the conversation changed.
        internal bool ApplyRedoConversation(Checkpoint restored)
        {
            TabContext? context = _Shell.TabsController.Active;
            if (restored == null || restored.RedoConversation.Count == 0 || context == null || context.Conversation == null) return false;
            List<ConversationMessage> history = new List<ConversationMessage>(context.Conversation.History);
            history.AddRange(restored.RedoConversation);
            ShowConversation(context, history);
            _ = _Shell.PersistenceController.PersistCurrentAsync(context);
            return true;
        }

        internal async Task RetryAsync(string argument)
        {
            TabContext? context = IdleTab();
            if (context == null || context.Conversation == null)
            {
                if (context == null && _Shell.TabsController.Active == null) _Shell.Renderer.AddNotice(_Shell.L("main.retryNothing"), isError: false);
                return;
            }

            await _Shell.TurnController.EnsureCheckpointManagerAsync();
            TurnRetryPlan plan;
            try
            {
                plan = await new TurnRetryService(_Shell.TurnController.Checkpoints).PrepareAsync(
                    new List<ConversationMessage>(context.Conversation.History),
                    new TurnRetryRequest { EditedPrompt = argument, LastTurn = context.LastTurn },
                    CancellationToken.None);
            }
            catch (Exception ex)
            {
                _Shell.Renderer.AddNotice(_Shell.L("main.retryFailed") + ex.Message, isError: true);
                return;
            }

            if (!plan.CanRetry)
            {
                _Shell.Renderer.AddNotice(_Shell.L("main.retryNothing"), isError: false);
                return;
            }

            await ApplyRewindAsync(context, plan.Conversation, plan.Removed.Count, plan.FilesRestored);
            _Shell.Renderer.AddNotice("↻ " + string.Format(_Shell.L(RetryNoticeKey(plan)), MainWindowText.CheckpointLabel(plan.Prompt)), isError: false);
            _Shell.TurnController.UpdateUndoRedoButtons();
            _Shell.LayoutBuilder.Composer.Text = plan.Prompt;
            await _Shell.TurnController.SendAsync();
        }

        // Replaces the tab's conversation with a stored or rewound one and redraws its transcript.
        internal void ShowConversation(TabContext context, List<ConversationMessage> history)
        {
            _Shell.TabsController.AttachConversation(context, new ConversationService(context.Runner, history));
            _Shell.Renderer.ResetStreamingState();
            context.Transcript.Children.Clear();
            _Shell.TabsController.WithContext(context, () =>
            {
                foreach (ConversationMessage message in history)
                {
                    _Shell.Renderer.RenderPersistedMessage(message);
                }
            });

            _Shell.Renderer.UpdateEmptyState();
        }

        private static string RetryNoticeKey(TurnRetryPlan plan)
        {
            if (!plan.FilesAvailable) return "main.retryConversationOnly";
            if (plan.FilesRestored) return "main.retryRestored";
            return plan.FilesSkipped ? "main.retryFilesSkipped" : "main.retryNoCheckpoint";
        }

        private TabContext? IdleTab()
        {
            TabContext? context = _Shell.TabsController.Active;
            return context == null || context.IsBusy ? null : context;
        }

        private async Task ApplyRewindAsync(TabContext context, List<ConversationMessage> conversation, int removedCount, bool filesRestored)
        {
            context.LastTurn = null;
            ShowConversation(context, conversation);
            try
            {
                await new SessionService(_Shell.Store).RewindConversationAsync(context.Id, conversation, CancellationToken.None);
            }
            catch (Exception)
            {
                // The rewind stands in the window; the next save writes the conversation again.
            }

            SessionMirrorClient? mirror = _Shell.PersistenceController.Mirror;
            if (mirror != null)
            {
                SessionRewoundNotice notice = new SessionRewoundNotice { SessionId = context.Id, MessageCount = conversation.Count, RemovedCount = removedCount, FilesRestored = filesRestored };
                try { await mirror.NotifySessionRewoundAsync(notice, CancellationToken.None); }
                catch (Exception) { /* best-effort cross-surface notify */ }
            }
        }
    }
}
