namespace Mux.Desktop.Shell
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Threading;
    using System.Threading.Tasks;
    using Avalonia;
    using Avalonia.Controls;
    using Avalonia.Controls.Primitives;
    using Avalonia.Layout;
    using Avalonia.Media;
    using Avalonia.Threading;
    using Mux.Core.Agent;
    using Mux.Core.Models;
    using Mux.Core.Sessions;
    using Mux.Desktop.Conversation;
    using Mux.Desktop.Services;
    using Mux.Desktop.ViewModels;
    using Mux.Desktop.Views;

    /// <summary>
    /// The tabbed workspace: one <see cref="TabContext"/> per open thread (own runner, conversation, transcript,
    /// streaming widgets, and turn state), so tabs run agent turns concurrently and switching never blocks.
    /// <see cref="Ctx"/> is the render target: the tab whose event is being applied, else the active tab. Git
    /// checkpointing is serialized elsewhere because all tabs share one working tree.
    /// </summary>
    internal sealed class ConversationTabsController
    {
        private readonly MainWindow _Shell;
        internal Dictionary<string, TabContext> Contexts { get; } = new Dictionary<string, TabContext>(StringComparer.Ordinal);
        internal TabContext? Active { get; set; }
        internal WorkspaceViewModel Workspace { get; } = new WorkspaceViewModel();
        internal StackPanel DefaultTranscript { get; } = new StackPanel { Margin = new Thickness(24, 16, 24, 16), Spacing = 14 };
        private Border _TabStripHost = null!;
        private TabContext? _RenderCtx;

        // The per-conversation values below are proxied to Ctx so render and turn code always operates on the
        // right tab.
        internal TabContext? Ctx
        {
            get => _RenderCtx ?? Active;
        }

        internal StackPanel Transcript
        {
            get => Ctx?.Transcript ?? DefaultTranscript;
        }

        internal AgentLoopTurnRunner Runner
        {
            get => Ctx?.Runner ?? _Shell.FallbackRunner;
        }

        internal ConversationService? Conversation
        {
            get => Ctx?.Conversation;
            set { if (Ctx != null) { Ctx.Conversation = value; } }
        }

        internal Stopwatch? TurnStopwatch { get => Ctx?.TurnStopwatch; set { if (Ctx != null) { Ctx.TurnStopwatch = value; } } }
        internal int LastEstimatedTokens { get => Ctx?.LastEstimatedTokens ?? 0; set { if (Ctx != null) { Ctx.LastEstimatedTokens = value; } } }
        internal CancellationTokenSource? TurnCts { get => Ctx?.TurnCts; set { if (Ctx != null) { Ctx.TurnCts = value; } } }
        internal string CurrentThreadId { get => Ctx?.Id ?? string.Empty; set { if (Ctx != null) { Ctx.Id = value; } } }
        internal string CurrentTitle { get => Ctx?.Title ?? string.Empty; set { if (Ctx != null) { Ctx.Title = value; } } }

        /// <summary>
        /// Instantiate the collaborator for a shell window.
        /// </summary>
        /// <param name="shell">The owning main window. Required.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="shell"/> is null.</exception>
        internal ConversationTabsController(MainWindow shell)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
        }

        internal Control BuildTabStrip()
        {
            _TabStripHost = new Border
            {
                Background = _Shell.ActiveTheme.SurfaceAlt,
                BorderBrush = _Shell.ActiveTheme.Border,
                BorderThickness = new Thickness(0, 0, 0, 1)
            };
            DockPanel.SetDock(_TabStripHost, Dock.Top);
            RenderTabStrip();
            return _TabStripHost;
        }

        internal void RenderTabStrip()
        {
            if (_TabStripHost == null)
            {
                return;
            }

            if (!Workspace.HasTabs)
            {
                _TabStripHost.IsVisible = false;
                _TabStripHost.Child = null;
                return;
            }

            _TabStripHost.IsVisible = true;

            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(8, 5, 8, 5) };
            foreach (WorkspaceTabViewModel tab in Workspace.Tabs)
            {
                row.Children.Add(BuildTabButton(tab));
            }

            _TabStripHost.Child = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = row
            };
        }

        private Control BuildTabButton(WorkspaceTabViewModel tab)
        {
            bool active = ReferenceEquals(tab, Workspace.ActiveTab);

            StackPanel content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, VerticalAlignment = VerticalAlignment.Center };

            content.Children.Add(new Avalonia.Controls.Shapes.Ellipse
            {
                Width = 8,
                Height = 8,
                Fill = StatusDotBrush(tab.Status),
                VerticalAlignment = VerticalAlignment.Center
            });

            string label = string.IsNullOrEmpty(tab.Title) ? _Shell.L("main.untitledTab") : tab.Title;
            if (tab.UnreadCount > 0 && !active)
            {
                label += "  (" + tab.UnreadCount + ")";
            }

            content.Children.Add(new TextBlock
            {
                Text = label,
                Foreground = active ? _Shell.ActiveTheme.AccentText : _Shell.ActiveTheme.Text,
                FontSize = 12,
                FontWeight = active ? FontWeight.SemiBold : FontWeight.Normal,
                VerticalAlignment = VerticalAlignment.Center,
                MaxWidth = 200,
                TextTrimming = TextTrimming.CharacterEllipsis
            });

            Button close = new Button
            {
                Content = "✕",
                Background = Brushes.Transparent,
                Foreground = active ? _Shell.ActiveTheme.AccentText : _Shell.ActiveTheme.Muted,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(3, 0, 3, 0),
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center
            };
            close.Tip(_Shell.L("main.closeTab.tip"));
            close.Click += async (sender, args) => await CloseTabAsync(tab);
            content.Children.Add(close);

            Border chrome = new Border
            {
                Background = active ? _Shell.ActiveTheme.AccentButton : Brushes.Transparent,
                BorderBrush = active ? _Shell.ActiveTheme.AccentButton : _Shell.ActiveTheme.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(9, 4, 6, 4),
                Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
                Child = content
            };
            chrome.Tip(tab.Title);
            chrome.Tapped += async (sender, args) =>
            {
                if (!close.IsPointerOver)
                {
                    await SelectTabAsync(tab);
                }
            };

            return chrome;
        }

        private IBrush StatusDotBrush(TabStatus status)
        {
            switch (status)
            {
                case TabStatus.NeedsApproval:
                    return new SolidColorBrush(Color.Parse("#d1242f"));
                case TabStatus.Error:
                    return _Shell.ActiveTheme.Error;
                case TabStatus.Unread:
                    return new SolidColorBrush(Color.Parse("#0969da"));
                case TabStatus.Running:
                    return new SolidColorBrush(Color.Parse("#bf8700"));
                default:
                    return _Shell.ActiveTheme.Border;
            }
        }

        private WorkspaceTabViewModel OpenOrFocusTab(string id, string title)
        {
            WorkspaceTabViewModel tab = Workspace.OpenTab(id, title);
            tab.PropertyChanged -= OnTabPropertyChanged;
            tab.PropertyChanged += OnTabPropertyChanged;
            RenderTabStrip();
            return tab;
        }

        internal void OnTabPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            Dispatcher.UIThread.Post(RenderTabStrip);
        }

        private async Task SelectTabAsync(WorkspaceTabViewModel tab)
        {
            // Parallel tabs: switching is always allowed. A busy tab keeps streaming into its own transcript
            // in the background; switching back shows its progress.
            if (Active != null && string.Equals(tab.Id, Active.Id, StringComparison.Ordinal))
            {
                return;
            }

            await OpenThreadAsync(tab.Id);
        }

        private async Task CloseTabAsync(WorkspaceTabViewModel tab)
        {
            // Closing a tab cancels its in-flight turn (if any) rather than blocking on it.
            bool wasActive = ReferenceEquals(tab, Workspace.ActiveTab);

            tab.PropertyChanged -= OnTabPropertyChanged;
            Workspace.CloseTab(tab);
            RemoveTabContext(tab.Id);
            RenderTabStrip();

            if (!wasActive)
            {
                return;
            }

            if (Workspace.ActiveTab != null)
            {
                await OpenThreadAsync(Workspace.ActiveTab.Id);
            }
            else
            {
                ClearActiveConversation();
            }
        }

        // Cancel a tab's in-flight turn, detach its conversation, and drop its context. Leaves the workspace
        // tab VM alone (callers close that separately).
        internal void RemoveTabContext(string id)
        {
            if (Contexts.TryGetValue(id, out TabContext? context))
            {
                try { context.TurnCts?.Cancel(); }
                catch (ObjectDisposedException) { }
                DetachConversation(context);
                Contexts.Remove(id);
                if (ReferenceEquals(context, Active))
                {
                    Active = null;
                }
            }
        }

        // Deactivate to the "no conversation" state (no tab selected): show the empty default transcript.
        // Does not close or cancel background tabs: they keep running and can be switched back to.
        internal void ClearActiveConversation()
        {
            Active = null;
            DefaultTranscript.Children.Clear();
            _Shell.LayoutBuilder.TranscriptScroll.Content = DefaultTranscript;
            _Shell.LayoutBuilder.TitleText.Text = "mux";
            _Shell.ModelController.UpdateContextIndicator();
            _Shell.Renderer.UpdateEmptyState();
            _Shell.LayoutBuilder.RefreshThreadSelection();
            _Shell.ComposerController.UpdateSendButton();
        }

        internal WorkspaceTabViewModel? FindTabById(string id)
        {
            foreach (WorkspaceTabViewModel tab in Workspace.Tabs)
            {
                if (string.Equals(tab.Id, id, StringComparison.Ordinal))
                {
                    return tab;
                }
            }

            return null;
        }

        internal void PruneClosedTabs(HashSet<string> liveIds)
        {
            List<WorkspaceTabViewModel> stale = new List<WorkspaceTabViewModel>();
            foreach (WorkspaceTabViewModel tab in Workspace.Tabs)
            {
                if (!liveIds.Contains(tab.Id))
                {
                    stale.Add(tab);
                }
            }

            if (stale.Count == 0)
            {
                return;
            }

            foreach (WorkspaceTabViewModel tab in stale)
            {
                tab.PropertyChanged -= OnTabPropertyChanged;
                Workspace.CloseTab(tab);
                RemoveTabContext(tab.Id);
            }

            RenderTabStrip();
        }

        // Cancel and drop every tab context (used on a full layout rebuild).
        internal void ClearAllTabs()
        {
            foreach (TabContext context in Contexts.Values)
            {
                try { context.TurnCts?.Cancel(); }
                catch (ObjectDisposedException) { }
                DetachConversation(context);
            }

            Contexts.Clear();
            Active = null;
            _RenderCtx = null;
        }

        // True when the current render target is the visible tab (so it is safe to touch shared visible
        // controls). False while applying a background tab's event.
        internal bool RenderingActive
        {
            get => _RenderCtx == null || ReferenceEquals(_RenderCtx, Active);
        }

        internal async Task OpenThreadAsync(string id)
        {
            // If this thread already has a live tab, reconcile it with the store before showing it; it may
            // have grown on another surface since we last rendered it (the "reopened a session but it showed a
            // stale/empty transcript" case). Never disturb a tab mid-turn: its own streaming owns the transcript.
            if (Contexts.TryGetValue(id, out TabContext? existing))
            {
                if (existing.TurnCts == null && !existing.IsBusy)
                {
                    await ReloadTabFromStoreAsync(existing);
                }

                ActivateContext(existing);
                OpenOrFocusTab(existing.Id, existing.Title);
                return;
            }

            SessionSnapshot? snapshot = await _Shell.Store.LoadAsync(id, CancellationToken.None);
            if (snapshot == null)
            {
                return;
            }

            StackPanel panel = new StackPanel { Margin = new Thickness(24, 16, 24, 16), Spacing = 14 };
            TabContext context = new TabContext(snapshot.Id, _Shell.CreateRunner(), panel);
            context.Runner.SessionId = snapshot.Id;
            context.Runner.EndpointName = (_Shell.LayoutBuilder.ModelPicker.SelectedItem as EndpointConfig)?.Name ?? _Shell.FallbackRunner.EndpointName;
            context.Title = snapshot.Title;
            context.TitlePinned = snapshot.TitlePinned;
            // Treat an already-substantial conversation as already titled so we don't re-summarize on reopen;
            // a short one may still cross the threshold and get an AI title as it grows.
            context.TitleSummarized = MainWindowText.ConversationCharCount(snapshot.ConversationHistory) >= ThreadPersistenceController.TitleSummaryThreshold;
            context.CreatedUtc = snapshot.CreatedUtc == default ? DateTime.UtcNow : snapshot.CreatedUtc;
            Contexts[snapshot.Id] = context;

            // Render persisted history into the tab's own panel (RenderPersistedMessage targets the render ctx).
            TabContext? previousRender = _RenderCtx;
            _RenderCtx = context;
            try
            {
                foreach (ConversationMessage message in snapshot.ConversationHistory)
                {
                    _Shell.Renderer.RenderPersistedMessage(message);
                }
            }
            finally
            {
                _RenderCtx = previousRender;
            }

            AttachConversation(context, new ConversationService(context.Runner, snapshot.ConversationHistory));

            ActivateContext(context);
            OpenOrFocusTab(snapshot.Id, snapshot.Title);
        }

        // Re-render an already-open tab from the shared store when the store has more turns than the tab is
        // showing (a turn was added on another surface). No-op when nothing new landed, so reopening a current
        // tab never flickers. The caller guarantees the tab is not mid-turn.
        private async Task ReloadTabFromStoreAsync(TabContext context)
        {
            SessionSnapshot? snapshot;
            try
            {
                snapshot = await _Shell.Store.LoadAsync(context.Id, CancellationToken.None);
            }
            catch (Exception)
            {
                return;
            }

            if (snapshot == null)
            {
                return;
            }

            int shown = context.Conversation?.History.Count ?? 0;
            if (snapshot.ConversationHistory.Count <= shown)
            {
                return;
            }

            context.Transcript.Children.Clear();
            TabContext? previousRender = _RenderCtx;
            _RenderCtx = context;
            try
            {
                foreach (ConversationMessage message in snapshot.ConversationHistory)
                {
                    _Shell.Renderer.RenderPersistedMessage(message);
                }
            }
            finally
            {
                _RenderCtx = previousRender;
            }

            AttachConversation(context, new ConversationService(context.Runner, snapshot.ConversationHistory));
        }

        // Make a tab the visible/active one: show its transcript, and reflect its title, endpoint, context
        // usage, and busy state in the shared header controls. Never blocks on a busy tab.
        private void ActivateContext(TabContext context)
        {
            Active = context;
            _Shell.LayoutBuilder.TranscriptScroll.Content = context.Transcript;
            _Shell.LayoutBuilder.TitleText.Text = _Shell.DisplayTitle(context.Title);
            _Shell.ModelController.SyncModelPickerToActive();
            _Shell.ModelController.UpdateContextIndicator();
            _Shell.Renderer.UpdateEmptyState();
            _Shell.LayoutBuilder.RefreshThreadSelection();
            _Shell.ComposerController.UpdateSendButton();
            _Shell.PersistenceController.StartMirrorForActive(context.Id);
        }

        // Run a synchronous UI burst against a specific tab's context (its transcript + streaming widgets),
        // so a turn that started on one tab renders into that tab even after the user switches away. Safe to
        // nest with OnTabEvent because all UI work runs on the single dispatcher thread.
        internal void WithContext(TabContext context, Action action)
        {
            TabContext? previous = _RenderCtx;
            _RenderCtx = context;
            try
            {
                action();
            }
            finally
            {
                _RenderCtx = previous;
            }
        }

        // Reflect a tab's busy state on its tab dot, and (when it is the active tab) on the shared send
        // button (Send ↔ red Stop). A background tab's turn updates only its dot, not the visible button.
        internal void SetTabBusy(TabContext context, bool busy)
        {
            FindTabById(context.Id)?.NotifyBusy(busy);
            if (ReferenceEquals(context, Active))
            {
                _Shell.ComposerController.UpdateSendButton();
            }
        }

        // Route a conversation's events to ITS tab's render target (which may not be the active tab), so a
        // background tab's turn streams into its own transcript without disturbing the visible one.
        private void OnTabEvent(TabContext context, AgentEvent agentEvent)
        {
            Dispatcher.UIThread.Post(() =>
            {
                TabContext? previous = _RenderCtx;
                _RenderCtx = context;
                try
                {
                    _Shell.Renderer.ApplyEventToUi(agentEvent);
                }
                finally
                {
                    _RenderCtx = previous;
                }
            });
        }

        // Attach a fresh conversation to a tab with a per-tab event handler kept for later unsubscription.
        internal void AttachConversation(TabContext context, ConversationService conversation)
        {
            DetachConversation(context);
            context.Conversation = conversation;
            EventHandler<AgentEvent> handler = (sender, e) => OnTabEvent(context, e);
            context.EventHandler = handler;
            conversation.Event += handler;
        }

        private void DetachConversation(TabContext context)
        {
            if (context.Conversation != null && context.EventHandler != null)
            {
                context.Conversation.Event -= context.EventHandler;
            }

            context.EventHandler = null;
        }
    }
}
