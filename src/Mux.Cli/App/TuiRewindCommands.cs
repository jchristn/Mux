namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Checkpoints;
    using Mux.Core.Models;
    using Mux.Core.Runs;
    using Mux.Core.Sessions;
    using Mux.Localization;

    /// <summary>
    /// <c>/undo</c>, <c>/undo --conversation</c>, <c>/redo</c>, and <c>/retry [text]</c> in the interactive shell. Files
    /// rewind through the git checkpoint manager (a git work tree only); the conversation rewinds everywhere, is saved
    /// straight to the store, and every surface viewing the session is told (<c>session_rewound</c>).
    /// </summary>
    internal sealed class TuiRewindCommands
    {
        #region Private-Members

        private readonly ITuiShell _Shell;
        private readonly TuiContext _Context;
        private readonly TuiControllers _Controllers;
        private readonly Action<List<ConversationMessage>> _Redraw;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiRewindCommands"/> class.
        /// </summary>
        /// <param name="shell">The shell. Must not be null.</param>
        /// <param name="context">The shared state. Must not be null.</param>
        /// <param name="controllers">The shell's collaborators. Must not be null.</param>
        /// <param name="redraw">Redraws the transcript from a conversation. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        internal TuiRewindCommands(ITuiShell shell, TuiContext context, TuiControllers controllers, Action<List<ConversationMessage>> redraw)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
            _Context = context ?? throw new ArgumentNullException(nameof(context));
            _Controllers = controllers ?? throw new ArgumentNullException(nameof(controllers));
            _Redraw = redraw ?? throw new ArgumentNullException(nameof(redraw));
        }

        #endregion

        #region Internal-Members

        /// <summary>
        /// <c>/undo [--conversation]</c>: plain <c>/undo</c> restores files only; <c>--conversation</c> (or <c>-c</c>)
        /// also removes the turn from the conversation. Anything else prints the usage.
        /// </summary>
        /// <param name="argument">The text after <c>/undo</c>.</param>
        internal void HandleUndoArgument(string argument)
        {
            string arg = (argument ?? string.Empty).Trim();
            if (arg.Length == 0)
            {
                UndoFiles();
            }
            else if (string.Equals(arg, "--conversation", StringComparison.OrdinalIgnoreCase) || string.Equals(arg, "-c", StringComparison.OrdinalIgnoreCase))
            {
                UndoWithConversation();
            }
            else
            {
                _Shell.WriteNotice(Loc.T("tui.rewind.undoUsage"));
            }
        }

        /// <summary>
        /// Restores the working tree to before the most recent turn (the conversation is kept).
        /// </summary>
        internal void UndoFiles()
        {
            if (_Context.CheckpointManager == null)
            {
                _Shell.WriteNotice(Loc.T("tui.session.undoUnavailable"));
                return;
            }

            if (IsBusy()) return;
            try
            {
                Checkpoint? restored = _Context.CheckpointManager.UndoAsync(_Shell.ShutdownToken).GetAwaiter().GetResult();
                _Shell.WriteNotice(restored == null ? Loc.T("tui.session.nothingToUndo") : Loc.T("tui.session.undid", restored.Label));
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice(Loc.T("tui.session.undoFailed", ex.Message));
            }
        }

        /// <summary>
        /// Restores the working tree and removes the most recent turn from the conversation. Outside a git work tree only
        /// the conversation is rewound.
        /// </summary>
        internal void UndoWithConversation()
        {
            if (IsBusy()) return;
            List<ConversationMessage> history = Snapshot();
            try
            {
                if (_Context.CheckpointManager == null)
                {
                    int start = ConversationRewind.FindLastTurnStart(history);
                    if (start < 0)
                    {
                        _Shell.WriteNotice(Loc.T("tui.rewind.nothingToUndo"));
                        return;
                    }

                    ConversationCut cut = ConversationRewind.Cut(history, start);
                    ApplyRewind(cut.Kept, cut.Removed.Count, filesRestored: false);
                    _Shell.WriteNotice(Loc.T("tui.rewind.undidConversationOnly", cut.Removed.Count));
                    return;
                }

                TurnRewindResult result = _Context.CheckpointManager.UndoWithConversationAsync(history, _Shell.ShutdownToken).GetAwaiter().GetResult();
                if (result.Restored == null)
                {
                    _Shell.WriteNotice(Loc.T("tui.rewind.nothingToUndo"));
                    return;
                }

                ApplyRewind(result.Conversation, result.Removed.Count, filesRestored: true);
                _Shell.WriteNotice(Loc.T("tui.rewind.undidConversation", result.Restored.Label, result.Removed.Count));
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice(Loc.T("tui.session.undoFailed", ex.Message));
            }
        }

        /// <summary>
        /// Re-applies the most recently undone change; when that undo also cut the conversation, the cut messages come
        /// back too.
        /// </summary>
        internal void Redo()
        {
            if (_Context.CheckpointManager == null)
            {
                _Shell.WriteNotice(Loc.T("tui.session.redoUnavailable"));
                return;
            }

            if (IsBusy()) return;
            try
            {
                Checkpoint? restored = _Context.CheckpointManager.RedoAsync(_Shell.ShutdownToken).GetAwaiter().GetResult();
                if (restored == null)
                {
                    _Shell.WriteNotice(Loc.T("tui.session.nothingToRedo"));
                    return;
                }

                if (restored.RedoConversation.Count == 0)
                {
                    _Shell.WriteNotice(Loc.T("tui.session.redid", restored.Label));
                    return;
                }

                List<ConversationMessage> history;
                lock (_Shell.Sync)
                {
                    _Context.ConversationHistory.AddRange(restored.RedoConversation);
                    history = new List<ConversationMessage>(_Context.ConversationHistory);
                }

                _Redraw(history);
                _Controllers.Session.AutoSave();
                _Shell.WriteNotice(Loc.T("tui.rewind.redidConversation", restored.Label));
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice(Loc.T("tui.session.redoFailed", ex.Message));
            }
        }

        /// <summary>
        /// <c>/retry [text]</c>: rewinds the files (in a git work tree) and the conversation to before the last turn, then
        /// runs the last prompt again, or the text when given.
        /// </summary>
        /// <param name="argument">Replacement prompt text, or empty to rerun the last prompt.</param>
        internal void Retry(string argument)
        {
            if (IsBusy()) return;
            List<ConversationMessage> history = Snapshot();
            TurnRetryPlan plan;
            try
            {
                plan = new TurnRetryService(_Context.CheckpointManager).PrepareAsync(
                    history,
                    new TurnRetryRequest { EditedPrompt = argument, LastTurn = _Context.LastTurn },
                    _Shell.ShutdownToken).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice(Loc.T("tui.rewind.retryFailed", ex.Message));
                return;
            }

            if (!plan.CanRetry)
            {
                _Shell.WriteNotice(Loc.T("tui.rewind.nothingToRetry"));
                return;
            }

            ApplyRewind(plan.Conversation, plan.Removed.Count, plan.FilesRestored);
            _Shell.WriteNotice(RetryNotice(plan));
            _Controllers.Turns.EnqueueOrRun(plan.Prompt);
        }

        /// <summary>
        /// The notice that says what a retry did with the files.
        /// </summary>
        /// <param name="plan">The retry plan.</param>
        /// <returns>The localized notice.</returns>
        internal static string RetryNotice(TurnRetryPlan plan)
        {
            string prompt = TuiPresentation.Truncate(plan.Prompt, 60);
            if (!plan.FilesAvailable) return Loc.T("tui.rewind.retryConversationOnly", prompt);
            if (plan.FilesRestored) return Loc.T("tui.rewind.retryRestored", prompt);
            if (plan.FilesSkipped) return Loc.T("tui.rewind.retryFilesSkipped", prompt);
            return Loc.T("tui.rewind.retryNoCheckpoint", prompt);
        }

        #endregion

        #region Private-Methods

        private bool IsBusy()
        {
            bool busy;
            lock (_Shell.Sync)
            {
                busy = _Context.ActiveJob != null || _Context.TurnInFlight;
            }

            if (busy) _Shell.WriteNotice(Loc.T("tui.rewind.busy"));
            return busy;
        }

        private List<ConversationMessage> Snapshot()
        {
            lock (_Shell.Sync)
            {
                return new List<ConversationMessage>(_Context.ConversationHistory);
            }
        }

        // Replaces the conversation, redraws, and saves the rewind (a shorter conversation the normal save would refuse).
        private void ApplyRewind(List<ConversationMessage> conversation, int removedCount, bool filesRestored)
        {
            lock (_Shell.Sync)
            {
                _Context.ConversationHistory.Clear();
                _Context.ConversationHistory.AddRange(conversation);
            }

            _Context.LastTurn = null;
            _Redraw(new List<ConversationMessage>(conversation));
            string sessionId = string.IsNullOrEmpty(_Context.ActiveSessionId) ? _Context.JobManager.SessionId : _Context.ActiveSessionId;
            SessionRewoundNotice notice = new SessionRewoundNotice { SessionId = sessionId, MessageCount = conversation.Count, RemovedCount = removedCount, FilesRestored = filesRestored };
            PersistRewindAsync(notice, new List<ConversationMessage>(conversation)).GetAwaiter().GetResult();
        }

        private async Task PersistRewindAsync(SessionRewoundNotice notice, List<ConversationMessage> conversation)
        {
            SessionStore? store = _Context.Store;
            if (store == null || string.IsNullOrEmpty(notice.SessionId)) return;
            await _Context.SaveGate.WaitAsync(_Shell.ShutdownToken).ConfigureAwait(false);
            try
            {
                await new SessionService(store).RewindConversationAsync(notice.SessionId, conversation, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // The in-memory rewind stands; the next save writes the conversation again.
            }
            finally
            {
                _Context.SaveGate.Release();
            }

            SessionMirrorClient? mirror = _Context.Mirror;
            if (mirror != null)
            {
                try { await mirror.NotifySessionRewoundAsync(notice, _Shell.ShutdownToken).ConfigureAwait(false); }
                catch (Exception) { /* best-effort cross-surface notify */ }
            }
        }

        #endregion
    }
}
