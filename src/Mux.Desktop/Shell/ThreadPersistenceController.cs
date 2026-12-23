namespace Mux.Desktop.Shell
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using Avalonia;
    using Avalonia.Controls;
    using Avalonia.Threading;
    using Mux.Core.Models;
    using Mux.Core.Sessions;
    using Mux.Core.Settings;
    using Mux.Desktop.Services;
    using Mux.Desktop.ViewModels;
    using Mux.Desktop.Views;

    /// <summary>
    /// Thread persistence and sync: saving a conversation through the shared session service, titles (heuristic
    /// then AI summary), rename, labels, tags, delete, export, the sidebar thread list, and the cross-surface watches
    /// (session-list hub, session store watcher, and the focused-conversation mirror).
    /// </summary>
    internal sealed class ThreadPersistenceController
    {
        private readonly MainWindow _Shell;
        internal const int TitleSummaryThreshold = 250;
        private string _MirrorSession = string.Empty;

        // Consumes the fabric: mirrors the focused conversation so a run finishing on any other surface
        // (dashboard, TUI, VS Code, another desktop) reloads this transcript automatically. On by default.
        internal Mux.Core.Runs.SessionMirrorClient? Mirror { get; private set; }

        // Global list watch: refreshes the sidebar whenever any conversation-list change is broadcast.
        internal Mux.Core.Runs.SessionMirrorClient? SessionsMirror { get; private set; }

        internal Mux.Core.Sessions.SessionStoreWatcher? StoreWatcher { get; private set; }

        /// <summary>
        /// Instantiate the collaborator for a shell window.
        /// </summary>
        /// <param name="shell">The owning main window. Required.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="shell"/> is null.</exception>
        internal ThreadPersistenceController(MainWindow shell)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
        }

        // Ctrl+S parity: desktop conversations autosave every turn, so this force-persists the current one and
        // confirms it. Mirrors the TUI's explicit "save session".
        internal void SaveCurrentSession()
        {
            TabContext? context = _Shell.TabsController.Ctx;
            if (context == null || string.IsNullOrEmpty(_Shell.TabsController.CurrentThreadId))
            {
                _Shell.Renderer.AddNotice(_Shell.L("main.noConversationToSave"), isError: false);
                return;
            }

            _ = PersistCurrentAsync(context);
            _Shell.Renderer.AddNotice(_Shell.L("main.saved"), isError: false);
        }

        // Exports the current conversation, resolving its title from the active context.
        internal Task ExportCurrentAsync()
        {
            if (string.IsNullOrEmpty(_Shell.TabsController.CurrentThreadId))
            {
                _Shell.Renderer.AddNotice(_Shell.L("main.noConversationToSave"), isError: false);
                return Task.CompletedTask;
            }

            string title = !string.IsNullOrEmpty(_Shell.TabsController.Ctx?.Title) ? _Shell.TabsController.Ctx!.Title
                : !string.IsNullOrEmpty(_Shell.LayoutBuilder.TitleText.Text) ? _Shell.LayoutBuilder.TitleText.Text!
                : _Shell.TabsController.CurrentThreadId;
            return ExportThreadAsync(_Shell.TabsController.CurrentThreadId, title);
        }

        internal async Task OpenBulkDeleteAsync()
        {
            List<string>? deleted = await new BulkDeleteConversationsWindow(_Shell.ThreadService).ShowDialog<List<string>?>(_Shell);
            if (deleted == null || deleted.Count == 0)
            {
                return;
            }

            NotifySessionsChanged(string.Empty);
            bool activeDeleted = _Shell.TabsController.Active != null && deleted.Contains(_Shell.TabsController.Active.Id);
            foreach (string id in deleted)
            {
                WorkspaceTabViewModel? tab = _Shell.TabsController.FindTabById(id);
                if (tab != null)
                {
                    tab.PropertyChanged -= _Shell.TabsController.OnTabPropertyChanged;
                    _Shell.TabsController.Workspace.CloseTab(tab);
                }

                _Shell.TabsController.RemoveTabContext(id);
            }

            _Shell.TabsController.RenderTabStrip();

            if (activeDeleted)
            {
                if (_Shell.TabsController.Workspace.ActiveTab != null)
                {
                    await _Shell.TabsController.OpenThreadAsync(_Shell.TabsController.Workspace.ActiveTab.Id);
                }
                else
                {
                    _Shell.TabsController.ClearActiveConversation();
                }
            }

            await LoadThreadsAsync();
        }

        internal async Task LoadThreadsAsync()
        {
            if (_Shell.LayoutBuilder.ThreadListPanel == null)
            {
                return;
            }

            try
            {
                IReadOnlyList<ThreadSummary> threads = await _Shell.ThreadService.ListAsync(CancellationToken.None);

                // Close any open tabs whose conversation no longer exists (e.g. after a bulk delete).
                HashSet<string> liveIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (ThreadSummary summary in threads)
                {
                    liveIds.Add(summary.Id);
                }

                _Shell.TabsController.PruneClosedTabs(liveIds);

                _Shell.LayoutBuilder.ThreadListPanel.Children.Clear();
                if (threads.Count == 0)
                {
                    _Shell.LayoutBuilder.ThreadListPanel.Children.Add(new TextBlock { Text = _Shell.L("main.noConversations"), Foreground = _Shell.ActiveTheme.Muted, FontSize = 12, Margin = new Thickness(18, 4, 10, 4) });
                    return;
                }

                foreach (ThreadSummary summary in threads)
                {
                    _Shell.LayoutBuilder.ThreadListPanel.Children.Add(_Shell.LayoutBuilder.ConversationButton(summary));
                }
            }
            catch (Exception)
            {
                // Best-effort; the list stays as-is on failure.
            }
        }

        // Subscribe to global conversation-list changes so the sidebar refreshes live when a run finishes on
        // any surface, or a rename/delete happens elsewhere. Best-effort; reconnects internally.
        internal void StartSessionsWatch()
        {
            if (SessionsMirror != null)
            {
                return;
            }

            Mux.Core.Models.RestServerSettings rest;
            try { rest = SettingsLoader.LoadSettings().Rest; }
            catch (Exception) { return; }

            string hubBaseUrl = (rest.Ssl ? "https" : "http") + "://" + rest.Hostname + ":" + rest.Port;
            Mux.Core.Runs.SessionMirrorClient client = new Mux.Core.Runs.SessionMirrorClient(hubBaseUrl, rest.ApiKey);
            client.SessionsChanged += sid => Dispatcher.UIThread.Post(() => { _ = LoadThreadsAsync(); });
            SessionsMirror = client;
            _ = client.StartAllAsync(CancellationToken.None);
        }

        // Watch the shared session store directly. This is the reliable cross-surface path, independent of the
        // WebSocket hub, because every surface reads and writes the same files: any write by another process
        // (a terminal or another desktop, a server run) refreshes the thread list, and reloads the focused
        // conversation when it is the one that changed.
        internal void StartStoreWatch()
        {
            if (StoreWatcher != null)
            {
                return;
            }

            Mux.Core.Sessions.SessionStoreWatcher watcher = new Mux.Core.Sessions.SessionStoreWatcher(_Shell.Store.RootDirectory);
            watcher.Changed += id => Dispatcher.UIThread.Post(() =>
            {
                _ = LoadThreadsAsync();
                if (_Shell.TabsController.Workspace.ActiveTab != null && string.Equals(_Shell.TabsController.Workspace.ActiveTab.Id, id, StringComparison.Ordinal))
                {
                    _ = OnExternalRunCompletedAsync(id);
                }
            });
            watcher.Removed += id => Dispatcher.UIThread.Post(() => { _ = LoadThreadsAsync(); });
            watcher.Start();
            StoreWatcher = watcher;
        }

        // Point the cross-surface mirror at the focused conversation (on by default). When a run for it
        // finishes on another surface, the transcript reloads from the shared store. Best-effort.
        internal void StartMirrorForActive(string sessionId)
        {
            if (string.Equals(sessionId, _MirrorSession, StringComparison.Ordinal))
            {
                return;
            }

            _MirrorSession = sessionId ?? string.Empty;
            Mux.Core.Runs.SessionMirrorClient? previous = Mirror;
            Mirror = null;
            if (previous != null)
            {
                _ = previous.DisposeAsync();
            }

            if (string.IsNullOrEmpty(sessionId))
            {
                return;
            }

            Mux.Core.Models.RestServerSettings rest;
            try { rest = SettingsLoader.LoadSettings().Rest; }
            catch (Exception) { return; }

            string hubBaseUrl = (rest.Ssl ? "https" : "http") + "://" + rest.Hostname + ":" + rest.Port;
            Mux.Core.Runs.SessionMirrorClient client = new Mux.Core.Runs.SessionMirrorClient(hubBaseUrl, rest.ApiKey);
            string watched = sessionId;
            client.RunCompleted += () => Dispatcher.UIThread.Post(() => { _ = OnExternalRunCompletedAsync(watched); });
            client.TranscriptChanged += () => Dispatcher.UIThread.Post(() => { _ = OnExternalRunCompletedAsync(watched); });
            client.SessionRewound += notice => Dispatcher.UIThread.Post(() => { _ = OnExternalRewindAsync(watched); });
            Mirror = client;
            _ = client.StartAsync(sessionId, CancellationToken.None);
        }

        // A run for a watched session finished (possibly on another surface). Reload the focused conversation
        // from the shared store, unless it is the tab's own in-flight turn (that renders itself).
        private async Task OnExternalRunCompletedAsync(string sessionId)
        {
            if (_Shell.TabsController.Active == null || !string.Equals(_Shell.TabsController.Active.Id, sessionId, StringComparison.Ordinal))
            {
                await LoadThreadsAsync();
                return;
            }

            if (_Shell.TabsController.Active.TurnCts != null || _Shell.TabsController.Active.IsBusy)
            {
                return;
            }

            // The producer publishes run_completed slightly BEFORE it finishes persisting the turn, so a single
            // read can be stale. Poll the shared store until it genuinely has more turns than we're showing
            // (a run added by ANOTHER surface), or give up. The count check also skips our own just-completed
            // run (already rendered) so there is no flicker.
            int shown = _Shell.TabsController.Conversation?.History.Count ?? 0;
            SessionSnapshot? snapshot = null;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                await Task.Delay(350);
                if (_Shell.TabsController.Active == null || !string.Equals(_Shell.TabsController.Active.Id, sessionId, StringComparison.Ordinal) || _Shell.TabsController.Active.TurnCts != null || _Shell.TabsController.Active.IsBusy)
                {
                    return;
                }

                SessionSnapshot? candidate = await _Shell.Store.LoadAsync(sessionId, CancellationToken.None);
                if (candidate != null && candidate.ConversationHistory.Count > shown)
                {
                    snapshot = candidate;
                    break;
                }
            }

            if (snapshot == null)
            {
                return;
            }

            _Shell.TurnController.Rewind.ShowConversation(_Shell.TabsController.Active, snapshot.ConversationHistory);
            await LoadThreadsAsync();
        }

        // Another surface cut the watched conversation back (/retry, /undo --conversation). A shorter transcript never
        // passes the "more turns" check above, so reload it from the store unconditionally while the tab is idle.
        private async Task OnExternalRewindAsync(string sessionId)
        {
            TabContext? context = _Shell.TabsController.Active;
            if (context == null || !string.Equals(context.Id, sessionId, StringComparison.Ordinal) || context.TurnCts != null || context.IsBusy)
            {
                return;
            }

            SessionSnapshot? snapshot = await _Shell.Store.LoadAsync(sessionId, CancellationToken.None);
            if (snapshot != null && ReferenceEquals(_Shell.TabsController.Active, context) && !context.IsBusy)
            {
                context.LastTurn = null;
                _Shell.TurnController.Rewind.ShowConversation(context, snapshot.ConversationHistory);
            }
        }

        internal async Task PersistCurrentAsync(TabContext context)
        {
            ConversationService? conversation = context.Conversation;
            if (conversation == null || string.IsNullOrEmpty(context.Id))
            {
                return;
            }

            // Until the conversation is substantial, use a quick heuristic title (the first user message).
            if (!context.TitlePinned && !context.TitleSummarized)
            {
                string firstUser = MainWindowText.FirstUserMessage(conversation.History);
                if (!string.IsNullOrWhiteSpace(firstUser))
                {
                    context.Title = SessionTitleHelper.Normalize(firstUser, SessionTitleHelper.DefaultTitle);
                    ApplyTabTitle(context, context.Title);
                }
            }

            // Persist through the shared SessionService: it reconciles against the store so a save can never
            // truncate a conversation another surface extended (anti-truncation), and preserves fields this
            // surface does not author (the CLI's job projection, prompt history, compaction count), so a
            // session stays fully portable when it round-trips TUI → Desktop → TUI.
            SessionSnapshot snapshot = new SessionSnapshot
            {
                Id = context.Id,
                Title = context.Title,
                TitlePinned = context.TitlePinned,
                CreatedUtc = context.CreatedUtc,
                UpdatedUtc = DateTime.UtcNow,
                EndpointName = context.Runner.EndpointName ?? string.Empty,
                Model = _Shell.ModelController.SelectedModel() ?? string.Empty,
                WorkingDirectory = context.Runner.WorkingDirectory ?? string.Empty,
                ConversationHistory = new List<ConversationMessage>(conversation.History)
            };

            try
            {
                await new SessionService(_Shell.Store).PersistConversationAsync(snapshot, CancellationToken.None);
            }
            catch (Exception)
            {
                // Best-effort persistence.
            }

            // Signal the hub that this session's transcript changed so every other surface viewing it reloads.
            // Desktop also publishes its run frames (for live token streaming to monitors), but the explicit
            // transcript signal is what reaches viewers attached only session-scoped and covers title-only saves.
            Mux.Core.Runs.SessionMirrorClient? mirror = Mirror;
            if (mirror != null && !string.IsNullOrEmpty(snapshot.Id) && string.Equals(snapshot.Id, _MirrorSession, StringComparison.Ordinal))
            {
                try { await mirror.NotifyTranscriptChangedAsync(snapshot.Id, CancellationToken.None); }
                catch (Exception) { /* best-effort cross-surface notify */ }
            }

            // Once the conversation crosses the threshold, replace the heuristic title with an AI summary
            // of the whole conversation (once). This becomes the session name in the nav.
            if (!context.TitlePinned && !context.TitleSummarized && MainWindowText.ConversationCharCount(conversation.History) >= TitleSummaryThreshold)
            {
                context.TitleSummarized = true;
                _ = GenerateAndApplyTitleAsync(context, new List<ConversationMessage>(conversation.History));
            }
        }

        // Apply a title to a tab: its tab-strip VM always, and the header title only when it is active.
        private void ApplyTabTitle(TabContext context, string title)
        {
            WorkspaceTabViewModel? tab = _Shell.TabsController.FindTabById(context.Id);
            if (tab != null)
            {
                tab.Title = _Shell.DisplayTitle(title);
                _Shell.TabsController.RenderTabStrip();
            }

            if (ReferenceEquals(context, _Shell.TabsController.Active))
            {
                _Shell.LayoutBuilder.TitleText.Text = _Shell.DisplayTitle(title);
            }
        }

        private async Task GenerateAndApplyTitleAsync(TabContext context, List<ConversationMessage> history)
        {
            string? title = await context.Runner.GenerateTitleAsync(history, CancellationToken.None);
            if (string.IsNullOrWhiteSpace(title))
            {
                return;
            }

            // Only apply while this tab is still open and unpinned.
            if (context.TitlePinned || !_Shell.TabsController.Contexts.ContainsKey(context.Id))
            {
                return;
            }

            context.Title = title!;
            ApplyTabTitle(context, title!);

            // Persist the summarized title (PersistCurrentAsync no longer overwrites it since TitleSummarized
            // is set) and refresh the nav so the session shows its new name.
            await PersistCurrentAsync(context);
            await LoadThreadsAsync();
        }

        internal async Task RenameThreadAsync(string id, string currentTitle)
        {
            string? result = await new InputDialog(_Shell.L("main.renameTitle"), _Shell.L("main.newTitleLabel"), currentTitle).ShowDialog<string?>(_Shell);
            if (string.IsNullOrWhiteSpace(result))
            {
                return;
            }

            ThreadSummary? updated = await _Shell.ThreadService.RenameAsync(id, result, CancellationToken.None);
            if (updated != null && _Shell.TabsController.Contexts.TryGetValue(id, out TabContext? renamed))
            {
                renamed.Title = updated.Title;
                renamed.TitlePinned = true;
                ApplyTabTitle(renamed, updated.Title);
            }

            await LoadThreadsAsync();
            NotifySessionsChanged(id);
        }

        // Composer slash-command handlers for the active conversation: "/label <text>" (or "rm <text>"),
        // "/labels" to list, and the tag equivalents. They mutate the current thread through the shared
        // service, so normalization and dedupe match every other surface.
        internal async Task HandleLabelSlashAsync(string argument)
        {
            string id = _Shell.TabsController.CurrentThreadId;
            if (string.IsNullOrEmpty(id)) { _Shell.Renderer.AddNotice(_Shell.L("main.metaNoThread"), isError: true); return; }

            argument = (argument ?? string.Empty).Trim();
            try
            {
                if (argument.Length == 0) { await ShowThreadMetadataAsync(id); return; }

                ThreadSummary? updated;
                if (MainWindowText.TryStripRemovePrefix(argument, out string toRemove))
                {
                    updated = await _Shell.ThreadService.RemoveLabelAsync(id, toRemove, CancellationToken.None);
                }
                else
                {
                    updated = await _Shell.ThreadService.AddLabelAsync(id, argument, CancellationToken.None);
                }

                _Shell.Renderer.AddNotice(updated == null ? _Shell.L("main.metaNoThread") : _Shell.L("thread.labels") + ": " + MainWindowText.DescribeLabels(updated), isError: false);
                await LoadThreadsAsync();
                NotifySessionsChanged(id);
            }
            catch (ArgumentException ex)
            {
                _Shell.Renderer.AddNotice(ex.Message, isError: true);
            }
        }

        internal async Task HandleTagSlashAsync(string argument)
        {
            string id = _Shell.TabsController.CurrentThreadId;
            if (string.IsNullOrEmpty(id)) { _Shell.Renderer.AddNotice(_Shell.L("main.metaNoThread"), isError: true); return; }

            argument = (argument ?? string.Empty).Trim();
            try
            {
                if (argument.Length == 0) { await ShowThreadMetadataAsync(id); return; }

                ThreadSummary? updated;
                if (MainWindowText.TryStripRemovePrefix(argument, out string keyToRemove))
                {
                    updated = await _Shell.ThreadService.RemoveTagAsync(id, keyToRemove, CancellationToken.None);
                }
                else
                {
                    int colon = argument.IndexOf(':');
                    if (colon < 0) { _Shell.Renderer.AddNotice(_Shell.L("main.tagUsage"), isError: true); return; }
                    updated = await _Shell.ThreadService.SetTagAsync(id, argument.Substring(0, colon), argument.Substring(colon + 1), CancellationToken.None);
                }

                _Shell.Renderer.AddNotice(updated == null ? _Shell.L("main.metaNoThread") : _Shell.L("thread.tags") + ": " + MainWindowText.DescribeTags(updated), isError: false);
                await LoadThreadsAsync();
                NotifySessionsChanged(id);
            }
            catch (ArgumentException ex)
            {
                _Shell.Renderer.AddNotice(ex.Message, isError: true);
            }
        }

        private async Task ShowThreadMetadataAsync(string id)
        {
            IReadOnlyList<ThreadSummary> threads = await _Shell.ThreadService.ListAsync(CancellationToken.None);
            ThreadSummary? summary = null;
            foreach (ThreadSummary s in threads)
            {
                if (string.Equals(s.Id, id, StringComparison.Ordinal)) { summary = s; break; }
            }

            if (summary == null) { _Shell.Renderer.AddNotice(_Shell.L("main.metaNoThread"), isError: true); return; }
            _Shell.Renderer.AddNotice(_Shell.L("thread.labels") + ": " + MainWindowText.DescribeLabels(summary) + "   " + _Shell.L("thread.tags") + ": " + MainWindowText.DescribeTags(summary), isError: false);
        }

        // Edit a thread's labels: prompt for a comma-separated set and reconcile (remove dropped, add new)
        // through the shared thread service so normalization matches every surface.
        internal async Task EditThreadLabelsAsync(ThreadSummary item)
        {
            string existing = string.Join(", ", item.Labels);
            string? result = await new InputDialog(_Shell.L("thread.labels"), _Shell.L("thread.labels"), existing).ShowDialog<string?>(_Shell);
            if (result == null)
            {
                return;
            }

            List<string> desired = new List<string>();
            foreach (string part in result.Split(','))
            {
                if (Mux.Core.Sessions.SessionMetadataNormalizer.TryNormalizeLabel(part, out string normalized, out _)
                    && !desired.Exists(l => string.Equals(l, normalized, StringComparison.OrdinalIgnoreCase)))
                {
                    desired.Add(normalized);
                }
            }

            foreach (string label in item.Labels)
            {
                if (!desired.Exists(l => string.Equals(l, label, StringComparison.OrdinalIgnoreCase)))
                {
                    await _Shell.ThreadService.RemoveLabelAsync(item.Id, label, CancellationToken.None);
                }
            }

            foreach (string label in desired)
            {
                await _Shell.ThreadService.AddLabelAsync(item.Id, label, CancellationToken.None);
            }

            await LoadThreadsAsync();
            NotifySessionsChanged(item.Id);
        }

        // Edit a thread's tags: prompt for a comma-separated key:value set and reconcile through the service.
        internal async Task EditThreadTagsAsync(ThreadSummary item)
        {
            List<string> existingParts = new List<string>();
            foreach (Mux.Core.Sessions.SessionTag tag in item.Tags) existingParts.Add(tag.Key + ": " + tag.Value);
            string? result = await new InputDialog(_Shell.L("thread.tags"), _Shell.L("thread.tags"), string.Join(", ", existingParts)).ShowDialog<string?>(_Shell);
            if (result == null)
            {
                return;
            }

            List<Mux.Core.Sessions.SessionTag> desired = new List<Mux.Core.Sessions.SessionTag>();
            foreach (string part in result.Split(','))
            {
                if (Mux.Core.Sessions.SessionMetadataNormalizer.TryParseTag(part, out Mux.Core.Sessions.SessionTag? tag, out _) && tag != null
                    && !desired.Exists(t => string.Equals(t.Key, tag.Key, StringComparison.OrdinalIgnoreCase)))
                {
                    desired.Add(tag);
                }
            }

            foreach (Mux.Core.Sessions.SessionTag tag in item.Tags)
            {
                if (!desired.Exists(t => string.Equals(t.Key, tag.Key, StringComparison.OrdinalIgnoreCase)))
                {
                    await _Shell.ThreadService.RemoveTagAsync(item.Id, tag.Key, CancellationToken.None);
                }
            }

            foreach (Mux.Core.Sessions.SessionTag tag in desired)
            {
                await _Shell.ThreadService.SetTagAsync(item.Id, tag.Key, tag.Value, CancellationToken.None);
            }

            await LoadThreadsAsync();
            NotifySessionsChanged(item.Id);
        }

        // Broadcast a conversation-list change (rename/delete) to the hub so other surfaces refresh live.
        private void NotifySessionsChanged(string id)
        {
            Mux.Core.Runs.SessionMirrorClient? client = SessionsMirror;
            if (client != null)
            {
                _ = client.NotifySessionsChangedAsync(id ?? string.Empty, CancellationToken.None);
            }
        }

        internal async Task DeleteThreadAsync(string id, string title)
        {
            bool confirmed = await new ConfirmDialog(_Shell.L("main.deleteTitle"), string.Format(_Shell.L("main.deleteConfirm"), title), _Shell.L("act.delete"), destructive: true).ShowDialog<bool>(_Shell);
            if (!confirmed)
            {
                return;
            }

            await _Shell.ThreadService.DeleteAsync(id, CancellationToken.None);
            NotifySessionsChanged(id);

            bool wasActive = _Shell.TabsController.Active != null && string.Equals(id, _Shell.TabsController.Active.Id, StringComparison.Ordinal);

            WorkspaceTabViewModel? tab = _Shell.TabsController.FindTabById(id);
            if (tab != null)
            {
                tab.PropertyChanged -= _Shell.TabsController.OnTabPropertyChanged;
                _Shell.TabsController.Workspace.CloseTab(tab);
            }

            _Shell.TabsController.RemoveTabContext(id);
            _Shell.TabsController.RenderTabStrip();

            if (wasActive)
            {
                if (_Shell.TabsController.Workspace.ActiveTab != null)
                {
                    await _Shell.TabsController.OpenThreadAsync(_Shell.TabsController.Workspace.ActiveTab.Id);
                }
                else
                {
                    _Shell.TabsController.ClearActiveConversation();
                }
            }

            await LoadThreadsAsync();
        }

        internal async Task ExportThreadAsync(string id, string title)
        {
            string? content = await _Shell.ThreadService.ExportAsync(id, "md", CancellationToken.None);
            if (content == null)
            {
                return;
            }

            try
            {
                string exportsDir = Path.Combine(_Shell.ConfigDirectory, "exports");
                Directory.CreateDirectory(exportsDir);
                string path = Path.Combine(exportsDir, MainWindowText.SafeFileName(title) + ".md");
                await File.WriteAllTextAsync(path, content);
                await new ConfirmDialog(_Shell.L("main.exportedTitle"), _Shell.L("main.savedTo") + path, _Shell.L("main.ok"), destructive: false).ShowDialog<bool>(_Shell);
            }
            catch (Exception ex)
            {
                await new ConfirmDialog(_Shell.L("main.exportFailedTitle"), ex.Message, _Shell.L("main.ok"), destructive: false).ShowDialog<bool>(_Shell);
            }
        }
    }
}
