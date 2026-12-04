namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Agent;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Sessions;
    using Mux.Core.Settings;
    using Mux.Localization;
    using TUIKit;

    /// <summary>
    /// Session persistence for the interactive shell: snapshot, save, restore and replay, undo and redo,
    /// transcript clearing and compaction, and the cross-surface session mirror.
    /// </summary>
    internal sealed class TuiSessionController
    {
        #region Private-Members

        private readonly ITuiShell _Shell;
        private readonly TuiContext _Context;
        private readonly TuiControllers _Controllers;
        private List<string>? _LaunchLabels;
        private List<Mux.Core.Sessions.SessionTag>? _LaunchTags;
        private bool _LaunchMetadataSeeded;
        private string _MirrorSession = string.Empty;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiSessionController"/> class.
        /// </summary>
        /// <param name="shell">The shell that hosts the terminal session. Must not be null.</param>
        /// <param name="context">The state shared by the shell and its collaborators. Must not be null.</param>
        /// <param name="controllers">The shell's collaborators, for calls between them. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        internal TuiSessionController(ITuiShell shell, TuiContext context, TuiControllers controllers)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
            _Context = context ?? throw new ArgumentNullException(nameof(context));
            _Controllers = controllers ?? throw new ArgumentNullException(nameof(controllers));
        }

        #endregion

        #region Internal-Members

        /// <summary>
        /// Builds a snapshot of the current session (turn jobs, histories, prompt history, metadata).
        /// </summary>
        /// <returns>The session snapshot.</returns>
        internal SessionSnapshot BuildSnapshot()
        {
            // Persist under the session actually shown in the transcript, not the immutable launch id. When a
            // session started on another surface is resumed here (_ActiveSessionId points at it), a turn made in
            // it must be written back to THAT session's file so every surface watching it picks the turn up , 
            // otherwise the turn lands in the terminal's original launch session and appears nowhere else.
            SessionSnapshot snapshot = SessionSnapshotBuilder.Build(
                _Context.JobManager,
                string.IsNullOrEmpty(_Context.ActiveSessionId) ? _Context.JobManager.SessionId : _Context.ActiveSessionId,
                _Context.Title,
                _Context.EndpointName,
                _Context.Model,
                _Context.PromptHistory.Snapshot(),
                DateTime.UtcNow,
                _Context.HookWorkingDirectory);

            // The flat conversation history other surfaces read must be the FULL visible transcript. The
            // snapshot builder derives it from the focused job, but the focused job never advances past the
            // first turn, so it would persist only turn one, leaving every later terminal turn invisible to
            // other surfaces (and, with the anti-truncation reconcile, dropped entirely). _ConversationHistory
            // is the authoritative running transcript (maintained on every turn and on cross-surface reload),
            // so persist that.
            lock (_Shell.Sync)
            {
                snapshot.ConversationHistory = new List<ConversationMessage>(_Context.ConversationHistory);
            }

            // Loops that can still fire persist with the session (null when this shell has no scheduler, which
            // keeps whatever the store holds).
            if (_Context.Loops != null)
            {
                snapshot.Loops = _Context.Loops.Snapshot();
            }

            // Seed launch-time labels/tags (`mux --label ... --tag ...`) exactly once, on the first snapshot
            // written. Seeding only once means a later `/label rm` is not resurrected by the next turn's save.
            if (!_LaunchMetadataSeeded)
            {
                _LaunchMetadataSeeded = true;
                if (_LaunchLabels != null)
                {
                    foreach (string label in _LaunchLabels)
                    {
                        if (!snapshot.Labels.Exists(l => string.Equals(l, label, StringComparison.OrdinalIgnoreCase)))
                        {
                            snapshot.Labels.Add(label);
                        }
                    }
                }

                if (_LaunchTags != null)
                {
                    foreach (Mux.Core.Sessions.SessionTag tag in _LaunchTags)
                    {
                        Mux.Core.Sessions.SessionTag? existing = snapshot.Tags.Find(t => string.Equals(t.Key, tag.Key, StringComparison.OrdinalIgnoreCase));
                        if (existing != null) existing.Value = tag.Value;
                        else snapshot.Tags.Add(new Mux.Core.Sessions.SessionTag(tag.Key, tag.Value));
                    }
                }
            }

            return snapshot;
        }

        /// <summary>
        /// Seeds labels/tags supplied at launch (<c>mux --label &lt;text&gt; --tag &lt;key:value&gt;</c>). They are
        /// applied to the session once, on the first snapshot persisted.
        /// </summary>
        /// <param name="labels">Normalized labels to seed, or null.</param>
        /// <param name="tags">Normalized tags to seed, or null.</param>
        internal void SeedLaunchMetadata(IEnumerable<string>? labels, IEnumerable<Mux.Core.Sessions.SessionTag>? tags)
        {
            _LaunchLabels = labels == null ? null : new List<string>(labels);
            _LaunchTags = tags == null ? null : new List<Mux.Core.Sessions.SessionTag>(tags);
        }

        /// <summary>
        /// Saves the current session to the injected store. No-op when no store was supplied.
        /// </summary>
        /// <returns>A task that completes when the save finishes.</returns>
        internal async Task SaveSessionAsync()
        {
            if (_Context.Store == null)
            {
                return;
            }

            SessionSnapshot snapshot = BuildSnapshot();

            // Serialize writes so a background autosave and an explicit/manual save never race on the
            // same session file (each SaveAsync is an atomic temp+move; two at once can collide). Persist
            // through the shared SessionService so the terminal uses the same anti-truncation reconcile and
            // field-preservation as the desktop and server, a save can never shorten a conversation another
            // surface extended.
            await _Context.SaveGate.WaitAsync(_Shell.ShutdownToken).ConfigureAwait(false);
            try
            {
                SyncDiagnostics.Log("SAVE begin session=" + snapshot.Id + " count=" + snapshot.ConversationHistory.Count + " store=" + _Context.Store.RootDirectory); // i18n: ignore
                SessionSnapshot persisted = await new SessionService(_Context.Store).PersistConversationAsync(snapshot, _Shell.ShutdownToken).ConfigureAwait(false);
                SyncDiagnostics.Log("SAVE ok session=" + persisted.Id + " persistedCount=" + persisted.ConversationHistory.Count); // i18n: ignore
            }
            catch (Exception ex)
            {
                SyncDiagnostics.Log("SAVE EX session=" + snapshot.Id + " " + ex.GetType().Name + ": " + ex.Message); // i18n: ignore
                throw;
            }
            finally
            {
                _Context.SaveGate.Release();
            }

            // The TUI drives the engine in its own process and writes the store directly, so no run flows
            // through the hub. Signal the hub that this session's transcript changed so every other surface
            // viewing it reloads, this is what carries a TUI turn to the web/desktop/editor.
            Mux.Core.Runs.SessionMirrorClient? mirror = _Context.Mirror;
            if (mirror != null && !string.IsNullOrEmpty(snapshot.Id))
            {
                try { await mirror.NotifyTranscriptChangedAsync(snapshot.Id, _Shell.ShutdownToken).ConfigureAwait(false); }
                catch (Exception) { /* best-effort cross-surface notify */ }
            }
        }

        /// <summary>
        /// Replays a resumed session into the single conversation transcript and rebuilds the prompt and
        /// conversation history. Nothing is auto-run.
        /// </summary>
        /// <param name="resume">The resumed session state. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="resume"/> is null.</exception>
        internal void RestoreSession(SessionResumeResult resume)
        {
            if (resume is null) throw new ArgumentNullException(nameof(resume));

            lock (_Shell.Sync)
            {
                _Context.Conversation.Clear();
                _Context.PinnedPrompt.Clear();
                _Context.HasPinnedPrompt = false;
                _Context.PromptPinned = false;
                _Context.CurrentPromptLine = null;
                _Shell.RebuildLayoutNoLock();
                _Context.ConversationHistory.Clear();
                _Context.HasSubmittedPrompt = false;
                _Context.TurnJobIds.Clear();
                _Context.PendingPrompts.Clear();
                _Context.QueuePaused = false;
            }

            _Shell.UpdateQueueStrip();
            _Context.PromptHistory.Restore(resume.PromptHistory);

            // The tab shows the resumed session's name if the user gave it one, and the terminal's own title if not.
            _Controllers.SessionMetadata.ApplySessionTitleToTerminal(resume.Title, resume.TitlePinned);

            // Flat history is the portable transcript, including notices between turns.
            bool replayFlat = resume.ConversationHistory.Count > 0;
            if (replayFlat)
            {
                ReplayConversationHistory(resume.ConversationHistory);
                StartSessionMirror(_Context.JobManager.SessionId);
            }

            foreach (PersistedJobSnapshot job in resume.CompletedJobs)
            {
                if (!replayFlat) ReplayJob(job, interrupted: false);
            }

            foreach (PersistedJobSnapshot job in resume.InterruptedJobs)
            {
                if (!replayFlat) ReplayJob(job, interrupted: true);
                else _Shell.WriteNotice(Loc.T("tui.session.interruptedRerun", job.Prompt));
            }

            // Loops come back paused: a resumed session never starts running prompts on its own.
            if (_Context.Loops != null)
            {
                int restored = _Context.Loops.Restore(resume.Loops);
                if (restored > 0)
                {
                    _Shell.WriteNotice(Loc.Plural("tui.session.loopsRestored", restored));
                }
            }

            _Shell.RefreshSidebar();
            _Controllers.Completion.RefreshFooter();
        }

        /// <summary>
        /// Saves the session in the background at a turn boundary.
        /// </summary>
        internal void AutoSave()
        {
            if (_Context.Store == null)
            {
                return;
            }

            _ = SaveQuietlyAsync();
        }

        /// <summary>
        /// Saves the session and reports the outcome.
        /// </summary>
        internal void SaveSession()
        {
            if (_Context.Store == null)
            {
                _Shell.WriteNotice(Loc.T("tui.sessions.persistenceDisabled"));
                return;
            }

            _ = SaveWithNoticeAsync();
        }

        /// <summary>
        /// Exports the current session to a self-contained HTML file and a Markdown file in the working
        /// directory, then posts a notice with the paths. Server-free: it renders the in-memory snapshot
        /// directly, so it works even when session persistence is disabled.
        /// </summary>
        internal void ExportSession()
        {
            try
            {
                SessionSnapshot snapshot = BuildSnapshot();
                string stem = TuiPresentation.SanitizeFileStem(!string.IsNullOrWhiteSpace(snapshot.Title) ? snapshot.Title : snapshot.Id);
                if (string.IsNullOrWhiteSpace(stem))
                {
                    stem = "mux-session";
                }

                string directory = System.IO.Directory.GetCurrentDirectory();
                string htmlPath = System.IO.Path.Combine(directory, stem + ".html");
                string mdPath = System.IO.Path.Combine(directory, stem + ".md");

                System.IO.File.WriteAllText(htmlPath, SessionExporter.ToHtml(snapshot));
                System.IO.File.WriteAllText(mdPath, SessionExporter.ToMarkdown(snapshot));

                _Shell.WriteNotice(Loc.T("tui.session.exported", htmlPath, mdPath));
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice(Loc.T("tui.session.exportFailed", ex.Message));
            }
        }

        /// <summary>
        /// Restores the working tree to the state before the most recent turn, if checkpointing is active.
        /// </summary>
        internal void UndoLastTurn()
        {
            if (_Context.CheckpointManager == null)
            {
                _Shell.WriteNotice(Loc.T("tui.session.undoUnavailable"));
                return;
            }

            try
            {
                Mux.Core.Checkpoints.Checkpoint? restored = _Context.CheckpointManager.UndoAsync(_Shell.ShutdownToken).GetAwaiter().GetResult();
                if (restored == null)
                {
                    _Shell.WriteNotice(Loc.T("tui.session.nothingToUndo"));
                    return;
                }

                _Shell.WriteNotice(Loc.T("tui.session.undid", restored.Label));
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice(Loc.T("tui.session.undoFailed", ex.Message));
            }
        }

        /// <summary>
        /// Re-applies the most recently undone change, if checkpointing is active.
        /// </summary>
        internal void RedoLastUndo()
        {
            if (_Context.CheckpointManager == null)
            {
                _Shell.WriteNotice(Loc.T("tui.session.redoUnavailable"));
                return;
            }

            try
            {
                Mux.Core.Checkpoints.Checkpoint? restored = _Context.CheckpointManager.RedoAsync(_Shell.ShutdownToken).GetAwaiter().GetResult();
                if (restored == null)
                {
                    _Shell.WriteNotice(Loc.T("tui.session.nothingToRedo"));
                    return;
                }

                _Shell.WriteNotice(Loc.T("tui.session.redid", restored.Label));
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice(Loc.T("tui.session.redoFailed", ex.Message));
            }
        }

        /// <summary>
        /// Clears the transcript and the conversation.
        /// </summary>
        internal void ClearTranscript()
        {
            _Context.Conversation.Clear();
            _Context.PinnedPrompt.Clear();
            _Context.HasPinnedPrompt = false;
            _Context.PromptPinned = false;
            _Context.CurrentPromptLine = null;
            _Shell.RebuildLayoutNoLock();
        }

        /// <summary>
        /// Compacts the conversation in the background.
        /// </summary>
        internal void CompactConversation()
        {
            _ = CompactConversationAsync();
        }

        /// <summary>
        /// Point the cross-surface mirror at a session (on by default). When a run for it finishes on another
        /// surface, the transcript reloads from the shared store. Best-effort.
        /// </summary>
        internal void StartSessionMirror(string? sessionId)
        {
            string target = sessionId ?? string.Empty;
            if (string.Equals(target, _MirrorSession, StringComparison.Ordinal))
            {
                return;
            }

            _MirrorSession = target;
            Mux.Core.Runs.SessionMirrorClient? previous = _Context.Mirror;
            _Context.Mirror = null;
            if (previous != null)
            {
                _ = previous.DisposeAsync();
            }

            if (string.IsNullOrEmpty(target) || _Context.Store == null)
            {
                return;
            }

            Mux.Core.Models.RestServerSettings rest;
            try { rest = SettingsLoader.LoadSettings().Rest; }
            catch (Exception) { return; }

            string hubBaseUrl = (rest.Ssl ? "https" : "http") + "://" + rest.Hostname + ":" + rest.Port;
            Mux.Core.Runs.SessionMirrorClient client = new Mux.Core.Runs.SessionMirrorClient(hubBaseUrl, rest.ApiKey);
            string watched = target;
            client.RunCompleted += () => { _ = ReloadMirroredSessionAsync(watched); };
            client.TranscriptChanged += () => { _ = ReloadMirroredSessionAsync(watched); };
            _Context.Mirror = client;
            _ = client.StartAsync(target, CancellationToken.None);
        }

        /// <summary>
        /// A run for the mirrored session finished (possibly elsewhere). Reload from the shared store and redraw
        /// , unless it's our own in-flight turn, or the store has nothing new (our own just-finished run).
        /// </summary>
        internal async Task ReloadMirroredSessionAsync(string sessionId)
        {
            if (_Context.ActiveJob != null || _Context.Store == null || !string.Equals(_Context.ActiveSessionId, sessionId, StringComparison.Ordinal))
            {
                return;
            }

            List<ConversationMessage> shownHistory;
            lock (_Shell.Sync)
            {
                shownHistory = new List<ConversationMessage>(_Context.ConversationHistory);
            }

            // The producer publishes run_completed slightly BEFORE it finishes persisting the turn, so a single
            // read can be stale. Poll the shared store until it holds a conversation that DIFFERS from what we're
            // showing, or give up. Comparing content (not just a longer count) also catches a turn another
            // surface replaced rather than appended (a divergent reconcile keeps the same length), while an
            // identical store, our own just-persisted turn, is correctly skipped.
            SessionSnapshot? snapshot = null;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                await Task.Delay(350).ConfigureAwait(false);
                if (_Context.ActiveJob != null || !string.Equals(_Context.ActiveSessionId, sessionId, StringComparison.Ordinal))
                {
                    return;
                }

                SessionSnapshot? candidate;
                try { candidate = await _Context.Store.LoadAsync(sessionId, _Shell.ShutdownToken).ConfigureAwait(false); }
                catch (Exception) { return; }
                if (candidate != null && !TuiPresentation.HistoryEquals(candidate.ConversationHistory, shownHistory))
                {
                    snapshot = candidate;
                    break;
                }
            }

            if (snapshot == null)
            {
                return;
            }

            // The change arrives on a background thread (a store-watcher timer or the mirror socket); the redraw
            // touches the TUI's panes, so marshal it onto the application loop thread.
            List<ConversationMessage> reloaded = snapshot.ConversationHistory;
            _Shell.App.Post(() =>
            {
                lock (_Shell.Sync)
                {
                    _Context.ConversationHistory.Clear();
                    _Context.ConversationHistory.AddRange(reloaded);
                }

                RedrawTranscriptFromHistory(reloaded);
            });
        }

        #endregion

        #region Private-Methods

        private void ReplayConversationHistory(IReadOnlyList<ConversationMessage> history)
        {
            foreach (ConversationMessage message in history)
            {
                if (message.DisplayOnly)
                {
                    _Shell.WriteNotice(message.Content ?? string.Empty);
                }
                else if (message.Role == RoleEnum.User && !string.IsNullOrEmpty(message.Content))
                {
                    _Controllers.Turns.EchoPrompt(message.Content);
                }
                else if (message.Role == RoleEnum.Assistant && !string.IsNullOrEmpty(message.Content))
                {
                    _Context.Conversation.WriteMarkdown(message.Content, MarkdownOptions.Create());
                }

                // Preserve every message (including tool calls / tool results, which have no text to echo)
                // so the next turn continues from the full, unmodified history.
                lock (_Shell.Sync)
                {
                    _Context.ConversationHistory.Add(message);
                }
            }
        }

        private async Task SaveQuietlyAsync()
        {
            try
            {
                await SaveSessionAsync().ConfigureAwait(false);
            }
            catch (Exception)
            {
                // Autosave is best-effort; a failed background save must never disrupt the UI.
            }
        }

        private async Task SaveWithNoticeAsync()
        {
            try
            {
                await SaveSessionAsync().ConfigureAwait(false);
                _Shell.WriteNotice(Loc.T("tui.session.saved"));
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice(Loc.T("tui.session.saveFailed", ex.Message));
            }
        }

        private void ReplayJob(PersistedJobSnapshot job, bool interrupted)
        {
            string label = string.IsNullOrWhiteSpace(job.Title) ? job.Prompt : job.Title;
            _Context.Conversation.WriteLine(Text.From(Loc.T("tui.session.resumedJob", label)).Dim());

            foreach (ConversationMessage message in job.ConversationHistory)
            {
                if (message.DisplayOnly)
                {
                    _Shell.WriteNotice(message.Content ?? string.Empty);
                }
                else if (message.Role == RoleEnum.User && !string.IsNullOrEmpty(message.Content))
                {
                    _Controllers.Turns.EchoPrompt(message.Content);
                    lock (_Shell.Sync)
                    {
                        _Context.ConversationHistory.Add(new ConversationMessage { Role = RoleEnum.User, Content = message.Content });
                    }
                }
                else if (message.Role == RoleEnum.Assistant && !string.IsNullOrEmpty(message.Content))
                {
                    _Context.Conversation.WriteMarkdown(message.Content, MarkdownOptions.Create());
                    lock (_Shell.Sync)
                    {
                        _Context.ConversationHistory.Add(new ConversationMessage { Role = RoleEnum.Assistant, Content = message.Content });
                    }
                }
            }

            if (interrupted)
            {
                _Context.Conversation.WriteLine(Text.From(Loc.T("tui.session.interrupted")).Yellow());
            }

            // Re-point the cross-surface mirror at the resumed conversation.
            StartSessionMirror(_Context.JobManager.SessionId);
        }

        private async Task CompactConversationAsync()
        {
            List<ConversationMessage> snapshot;
            lock (_Shell.Sync)
            {
                snapshot = new List<ConversationMessage>(_Context.ConversationHistory);
            }

            if (snapshot.Count == 0)
            {
                _Shell.PostNotice(Loc.T("tui.session.nothingToCompact"));
                return;
            }

            EndpointConfig? endpoint = _Controllers.ModelSettings.LoadActiveEndpoint();
            if (endpoint == null)
            {
                _Shell.PostNotice(Loc.T("tui.session.noCompactEndpoint"));
                return;
            }

            MuxSettings settings = SettingsLoader.LoadSettings();
            string compactionPrompt = SettingsLoader.GetActivePromptProfile().CompactionPrompt ?? string.Empty;

            _Shell.PostNotice(Loc.T("tui.session.compacting"));

            CompactionResult result = await ConversationCompactor.CompactAsync(
                snapshot,
                endpoint,
                compactionPrompt,
                settings.CompactionPreserveTurns,
                settings.IgnoreCertErrors,
                CancellationToken.None).ConfigureAwait(false);

            if (!result.Compacted || result.History == null)
            {
                _Shell.PostNotice(result.Message);
                return;
            }

            lock (_Shell.Sync)
            {
                _Context.ConversationHistory.Clear();
                _Context.ConversationHistory.AddRange(result.History);
            }

            RedrawTranscriptFromHistory(result.History);
            _Shell.PostNotice(result.Message);
        }

        private void RedrawTranscriptFromHistory(List<ConversationMessage> history)
        {
            _Context.Conversation.Clear();
            _Context.PinnedPrompt.Clear();
            _Context.HasPinnedPrompt = false;
            _Context.PromptPinned = false;
            _Context.CurrentPromptLine = null;
            _Shell.RebuildLayoutNoLock();
            _Shell.WriteHeader();
            foreach (ConversationMessage message in history)
            {
                if (message.DisplayOnly)
                {
                    _Shell.WriteNotice(message.Content ?? string.Empty);
                }
                else if (message.Role == RoleEnum.User && !string.IsNullOrEmpty(message.Content))
                {
                    _Controllers.Turns.EchoPrompt(message.Content!);
                }
                else if (message.Role == RoleEnum.Assistant && !string.IsNullOrEmpty(message.Content))
                {
                    _Context.Conversation.WriteMarkdown(message.Content!, MarkdownOptions.Create());
                }
                else if (message.Role == RoleEnum.System && !string.IsNullOrEmpty(message.Content)
                    && message.Content!.StartsWith(ConversationCompactor.SummaryPrefix, StringComparison.Ordinal))
                {
                    _Shell.WriteNotice(Loc.T("tui.session.summarized"));
                }
            }
        }

        #endregion
    }
}
