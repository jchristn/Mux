namespace Mux.Desktop.Shell
{
    using System;
    using System.Collections.Generic;
    using Avalonia;
    using Avalonia.Controls;
    using Avalonia.Input;
    using Avalonia.Layout;
    using Avalonia.Media;
    using Avalonia.Threading;
    using Mux.Core.Agent;
    using Mux.Core.Conversation;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Tasks;
    using Mux.Desktop.Conversation;
    using Mux.Desktop.Views;

    /// <summary>
    /// Renders the transcript of the current render target: user and assistant bubbles (streamed text, then
    /// Markdown), the collapsible Thinking section, tool cards, per-turn metrics, task plans, notices, the pending
    /// indicator with its rotating phrases, and the empty-state overlay.
    /// </summary>
    internal sealed class TranscriptRenderer
    {
        private readonly MainWindow _Shell;
        private static readonly Dictionary<string, ToolCardView> _EmptyToolCards = new Dictionary<string, ToolCardView>(StringComparer.Ordinal);

        private TabContext? Ctx
        {
            get => _Shell.TabsController.Ctx;
        }

        private TextBlock? StreamingBlock { get => Ctx?.StreamingBlock; set { if (Ctx != null) { Ctx.StreamingBlock = value; } } }
        private Border? AssistantBorder { get => Ctx?.AssistantBorder; set { if (Ctx != null) { Ctx.AssistantBorder = value; } } }
        private Border? AssistantContentHost { get => Ctx?.AssistantContentHost; set { if (Ctx != null) { Ctx.AssistantContentHost = value; } } }
        private StackPanel? TaskPlanBody { get => Ctx?.TaskPlanBody; set { if (Ctx != null) { Ctx.TaskPlanBody = value; } } }
        private CollapsibleSection? ThinkingSection { get => Ctx?.ThinkingSection; set { if (Ctx != null) { Ctx.ThinkingSection = value; } } }
        private TextBlock? ThinkingText { get => Ctx?.ThinkingText; set { if (Ctx != null) { Ctx.ThinkingText = value; } } }
        private Border? PendingBubble { get => Ctx?.PendingBubble; set { if (Ctx != null) { Ctx.PendingBubble = value; } } }
        private TextBlock? PendingText { get => Ctx?.PendingText; set { if (Ctx != null) { Ctx.PendingText = value; } } }
        private DispatcherTimer? QuipTimer { get => Ctx?.QuipTimer; set { if (Ctx != null) { Ctx.QuipTimer = value; } } }
        private int QuipIndex { get => Ctx?.QuipIndex ?? 0; set { if (Ctx != null) { Ctx.QuipIndex = value; } } }
        private Dictionary<string, ToolCardView> ToolCards { get => Ctx?.ToolCards ?? _EmptyToolCards; }

        /// <summary>
        /// Instantiate the collaborator for a shell window.
        /// </summary>
        /// <param name="shell">The owning main window. Required.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="shell"/> is null.</exception>
        internal TranscriptRenderer(MainWindow shell)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
        }

        // Scroll the transcript to the bottom after the next layout pass. Calling ScrollToEnd synchronously
        // right after appending/growing content scrolls to the stale extent (the new content has not been
        // measured yet), so streaming text appears to stop following; posting at Background priority runs the
        // scroll after layout so it tracks the growing content.
        internal void ScrollTranscriptToEnd()
        {
            if (!_Shell.TabsController.RenderingActive)
            {
                return;
            }

            Dispatcher.UIThread.Post(() => _Shell.LayoutBuilder.TranscriptScroll.ScrollToEnd(), DispatcherPriority.Background);
        }

        internal void ApplyEventToUi(AgentEvent agentEvent)
        {
            switch (agentEvent)
            {
                case AssistantThinkingEvent thinking:
                    EnsureThinkingSection();
                    if (ThinkingText != null)
                    {
                        ThinkingText.Text += thinking.Text;
                    }
                    ScrollTranscriptToEnd();
                    break;
                case AssistantTextEvent text:
                    StopPendingIndicator();
                    EnsureAssistantBubble();
                    if (StreamingBlock != null)
                    {
                        StreamingBlock.Text += text.Text;
                    }
                    ScrollTranscriptToEnd();
                    break;
                case ContextCompactedEvent compacted:
                    AddNotice("🗜 " + string.Format(_Shell.L("main.contextCompacted"), compacted.MessagesBefore, compacted.MessagesAfter), isError: false);
                    break;
                case TaskPlanUpdatedEvent plan:
                    RenderTaskPlan(plan);
                    break;
                case RunSteeredEvent steered:
                    AddNotice(string.Format(System.Globalization.CultureInfo.CurrentCulture, _Shell.L("main.steered"), steered.Text), isError: false);
                    break;
                case VerifyStartedEvent verifyStarted:
                    AddNotice(string.Format(_Shell.L("main.verifyStarted"), verifyStarted.Command, verifyStarted.Attempt), isError: false);
                    break;
                case RouteSelectedEvent routeSelected:
                    AddNotice(Mux.Desktop.Routing.RoutingEditorModel.RouteNotice(routeSelected), isError: false);
                    break;
                case SpendStatusEvent spendStatus when !String.IsNullOrEmpty(spendStatus.UnpricedModel):
                    AddNotice(Mux.Desktop.Routing.RoutingEditorModel.SpendNotice(spendStatus) ?? String.Empty, isError: false);
                    break;
                case VerifyCompletedEvent verifyCompleted:
                    AddNotice(DesktopVerifyText.Completed(verifyCompleted), isError: !verifyCompleted.Passed);
                    break;
                case ToolCallProposedEvent proposed:
                    StopPendingIndicator();
                    AddToolCard(proposed.ToolCall);
                    break;
                case ToolCallCompletedEvent completed:
                    CompleteToolCard(completed);
                    break;
                case ErrorEvent error:
                    StopPendingIndicator();
                    AddNotice(_Shell.L("main.errorPrefix") + error.Message, isError: true);
                    break;
                case RunCompletedEvent runCompleted:
                    _Shell.TabsController.LastEstimatedTokens = runCompleted.FinalEstimatedTokens;
                    FinalizeAssistantBubble();
                    AddTurnInfo(runCompleted);
                    _Shell.ModelController.UpdateContextIndicator();
                    break;
                default:
                    break;
            }
        }

        private void AddToolCard(ToolCall toolCall)
        {
            ToolCardView card = new ToolCardView(toolCall, _Shell.ActiveTheme);
            if (!string.IsNullOrEmpty(toolCall.Id))
            {
                ToolCards[toolCall.Id] = card;
            }

            _Shell.TabsController.Transcript.Children.Add(card.Root);
            ScrollTranscriptToEnd();
            UpdateEmptyState();
        }

        private void CompleteToolCard(ToolCallCompletedEvent completed)
        {
            if (!string.IsNullOrEmpty(completed.ToolCallId) && ToolCards.TryGetValue(completed.ToolCallId, out ToolCardView? card) && card != null)
            {
                card.Complete(completed.Result.Success, completed.ElapsedMs, completed.Result.Content);
            }
            else
            {
                AddNotice((completed.Result.Success ? "✓ " : "✗ ") + completed.ToolName + "  (" + completed.ElapsedMs + " ms)", isError: !completed.Result.Success);
            }
        }

        private void AddTurnInfo(RunCompletedEvent completed)
        {
            TurnInfo turn = new TurnInfo
            {
                TotalMs = _Shell.TabsController.TurnStopwatch != null ? _Shell.TabsController.TurnStopwatch.ElapsedMilliseconds : completed.DurationMs,
                TtftMs = completed.FirstModelCallTtftMs,
                StreamingMs = completed.ModelStreamingMs,
                InputTokens = completed.InputTokens,
                OutputTokens = completed.OutputTokens,
                TotalTokens = completed.TotalTokens,
                Steps = completed.IterationsCompleted,
                ModelCalls = completed.ModelCallCount,
                ToolCalls = completed.ToolCallCount,
                Errors = completed.ErrorCount,
                ContextTokens = completed.FinalEstimatedTokens,
                Status = completed.Status
            };
            string details = turn.BuildDetails(_Shell.L("main.turnInfo.tip"), _Shell.L("main.turnInfo.more"));

            // A real button, not a bare TextBlock: a TextBlock is hit-testable only over its glyphs and has no click
            // or keyboard behavior, so the details were reachable only by hovering precisely. The button opens a
            // flyout with selectable (copyable) details on click, Enter, or Space, and keeps the hover tooltip.
            SelectableTextBlock detailText = new SelectableTextBlock
            {
                Text = details,
                Foreground = _Shell.ActiveTheme.Text,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 460
            };
            Button info = new Button
            {
                Content = new TextBlock { Text = turn.BuildSummary(Mux.Localization.Loc.Current), Foreground = _Shell.ActiveTheme.Muted, FontSize = 11 },
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(4, 1, 4, 1),
                MinHeight = 0,
                Margin = new Thickness(0, -4, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Left,
                Cursor = new Cursor(StandardCursorType.Hand),
                Focusable = true,
                Flyout = new Flyout { Content = detailText, Placement = PlacementMode.BottomEdgeAlignedLeft }
            };
            ToolTip.SetTip(info, details);
            Avalonia.Automation.AutomationProperties.SetName(info, turn.BuildSummary(Mux.Localization.Loc.Current));

            _Shell.TabsController.Transcript.Children.Add(info);
            ScrollTranscriptToEnd();
        }

        internal void ResetStreamingState()
        {
            StopPendingIndicator();
            StreamingBlock = null;
            AssistantBorder = null;
            ThinkingSection = null;
            ThinkingText = null;
            TaskPlanBody = null;
            ToolCards.Clear();
        }

        internal void StartPendingIndicator()
        {
            PendingText = new TextBlock { Text = "✳ " + ThinkingPhrases.At(0), Foreground = _Shell.ActiveTheme.Muted, FontStyle = FontStyle.Italic, TextWrapping = TextWrapping.Wrap };
            PendingBubble = new Border
            {
                Background = _Shell.ActiveTheme.AssistantBubble,
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14, 10, 14, 10),
                Margin = new Thickness(0, 0, 60, 0),
                HorizontalAlignment = HorizontalAlignment.Left,
                Child = PendingText
            };
            _Shell.TabsController.Transcript.Children.Add(PendingBubble);
            ScrollTranscriptToEnd();

            QuipIndex = 0;
            QuipTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.2) };
            QuipTimer.Tick += OnQuipTick;
            QuipTimer.Start();
        }

        private void OnQuipTick(object? sender, EventArgs e)
        {
            QuipIndex++;
            if (PendingText != null)
            {
                PendingText.Text = "✳ " + ThinkingPhrases.At(QuipIndex);
            }
        }

        internal void StopPendingIndicator()
        {
            if (QuipTimer != null)
            {
                QuipTimer.Stop();
                QuipTimer.Tick -= OnQuipTick;
                QuipTimer = null;
            }

            if (PendingBubble != null)
            {
                _Shell.TabsController.Transcript.Children.Remove(PendingBubble);
                PendingBubble = null;
                PendingText = null;
            }
        }

        private void EnsureThinkingSection()
        {
            if (ThinkingSection != null)
            {
                return;
            }

            ThinkingText = new TextBlock { Text = string.Empty, Foreground = _Shell.ActiveTheme.Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Cascadia Mono,Consolas,Menlo,monospace") };
            ThinkingSection = new CollapsibleSection("💭 " + _Shell.L("main.thinking"), _Shell.ActiveTheme, expanded: _Shell.ThemeController.AutoExpandThinking);
            ThinkingSection.Body.Children.Add(ThinkingText);

            int index = PendingBubble != null ? _Shell.TabsController.Transcript.Children.IndexOf(PendingBubble) : _Shell.TabsController.Transcript.Children.Count;
            if (index < 0)
            {
                index = _Shell.TabsController.Transcript.Children.Count;
            }

            _Shell.TabsController.Transcript.Children.Insert(index, ThinkingSection.Root);
        }

        private void EnsureAssistantBubble()
        {
            if (StreamingBlock != null)
            {
                return;
            }

            StreamingBlock = AddAssistantBubble();
        }

        internal void RenderPersistedMessage(ConversationMessage message)
        {
            if (message.DisplayOnly)
            {
                AddNotice(message.Content ?? string.Empty, isError: false);
            }
            else if (message.Role == RoleEnum.User && !string.IsNullOrEmpty(message.Content))
            {
                AddUserBubble(message.Content!);
            }
            else if (message.Role == RoleEnum.Assistant && !string.IsNullOrEmpty(message.Content))
            {
                if (!string.IsNullOrEmpty(message.Reasoning))
                {
                    AddPersistedThinkingSection(message.Reasoning!);
                }

                AddAssistantMarkdownBubble(message.Content!);
            }
            else if (message.Role == RoleEnum.System && !string.IsNullOrEmpty(message.Content)
                && message.Content!.StartsWith(ConversationCompactor.SummaryPrefix, StringComparison.Ordinal))
            {
                AddNotice("🗜 " + _Shell.L("main.earlierSummarized"), isError: false);
            }
        }

        // Renders a collapsible "💭 Thinking" section above a persisted assistant bubble, so reasoning captured
        // during the turn survives a reload and a cross-surface open, matching the live streaming disclosure.
        private void AddPersistedThinkingSection(string reasoning)
        {
            TextBlock text = new TextBlock
            {
                Text = reasoning,
                Foreground = _Shell.ActiveTheme.Muted,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                FontFamily = new FontFamily("Cascadia Mono,Consolas,Menlo,monospace")
            };
            CollapsibleSection section = new CollapsibleSection("💭 " + _Shell.L("main.thinking"), _Shell.ActiveTheme, expanded: _Shell.ThemeController.AutoExpandThinking);
            section.Body.Children.Add(text);
            _Shell.TabsController.Transcript.Children.Add(section.Root);
        }

        internal void AddUserBubble(string text)
        {
            SelectableTextBlock content = new SelectableTextBlock { Text = text, Foreground = _Shell.ActiveTheme.Text, TextWrapping = TextWrapping.Wrap };
            Border bubble = new Border
            {
                Background = _Shell.ActiveTheme.UserBubble,
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14, 10, 14, 10),
                Margin = new Thickness(60, 0, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Right,
                MaxWidth = 640,
                Child = content
            };
            _Shell.TabsController.Transcript.Children.Add(bubble);
            ScrollTranscriptToEnd();
        }

        private TextBlock AddAssistantBubble()
        {
            SelectableTextBlock content = new SelectableTextBlock { Text = string.Empty, Foreground = _Shell.ActiveTheme.Text, TextWrapping = TextWrapping.Wrap };
            Border host = new Border { Child = content };
            AssistantContentHost = host;
            // Read this bubble's own text block (not the shared StreamingBlock field, which points at the
            // latest turn) so the copy button always copies THIS response, even after later turns run.
            Border bubble = NewAssistantBorder(host, () => content.Text ?? string.Empty);
            AssistantBorder = bubble;
            _Shell.TabsController.Transcript.Children.Add(bubble);
            ScrollTranscriptToEnd();
            return content;
        }

        private void AddAssistantMarkdownBubble(string content)
        {
            Control body;
            try
            {
                body = MarkdownRenderer.Render(content, _Shell.ActiveTheme);
            }
            catch (Exception)
            {
                body = new SelectableTextBlock { Text = content, Foreground = _Shell.ActiveTheme.Text, TextWrapping = TextWrapping.Wrap };
            }

            _Shell.TabsController.Transcript.Children.Add(NewAssistantBorder(new Border { Child = body }, () => content));
            ScrollTranscriptToEnd();
        }

        private Border NewAssistantBorder(Control content, Func<string> rawTextProvider)
        {
            Button copy = CopyButton.Create(rawTextProvider, _Shell.ActiveTheme, _Shell);
            copy.HorizontalAlignment = HorizontalAlignment.Right;
            copy.VerticalAlignment = VerticalAlignment.Bottom;
            copy.Margin = new Thickness(6, 0, 0, 0);

            // Put the copy icon in its own column so it sits beside the text, bottom-aligned, and never
            // overlaps the last line of the response.
            Grid layout = new Grid();
            layout.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            layout.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
            Grid.SetColumn(content, 0);
            Grid.SetColumn(copy, 1);
            layout.Children.Add(content);
            layout.Children.Add(copy);

            return new Border
            {
                Background = _Shell.ActiveTheme.AssistantBubble,
                BorderBrush = _Shell.ActiveTheme.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14, 10, 14, 10),
                Margin = new Thickness(0, 0, 60, 0),
                HorizontalAlignment = HorizontalAlignment.Left,
                Child = layout
            };
        }

        // Replace the streamed plain-text block with rendered Markdown once the answer is complete.
        internal void FinalizeAssistantBubble()
        {
            if (AssistantContentHost != null && StreamingBlock != null)
            {
                try
                {
                    // Replace only the content (not the whole bubble) so the copy icon stays in place.
                    AssistantContentHost.Child = MarkdownRenderer.Render(StreamingBlock.Text, _Shell.ActiveTheme);
                }
                catch (Exception)
                {
                    // Keep the raw, already-selectable streamed text if Markdown rendering ever fails.
                }
            }

            AssistantBorder = null;
            AssistantContentHost = null;
            StreamingBlock = null;
        }

        internal void AddNotice(string text, bool isError)
        {
            _Shell.TabsController.Transcript.Children.Add(new TextBlock
            {
                Text = text,
                Foreground = isError ? _Shell.ActiveTheme.Error : _Shell.ActiveTheme.Muted,
                FontSize = 12,
                FontFamily = new FontFamily("Cascadia Mono,Consolas,Menlo,monospace"),
                TextWrapping = TextWrapping.Wrap
            });
            ScrollTranscriptToEnd();
            UpdateEmptyState();
        }

        private void RenderTaskPlan(TaskPlanUpdatedEvent plan)
        {
            if (TaskPlanBody == null)
            {
                TaskPlanBody = new StackPanel { Spacing = 3 };
                Border host = new Border
                {
                    Background = _Shell.ActiveTheme.SurfaceAlt,
                    BorderBrush = _Shell.ActiveTheme.Border,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(14, 10, 14, 10),
                    Margin = new Thickness(0, 0, 60, 0),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Child = TaskPlanBody
                };
                _Shell.TabsController.Transcript.Children.Add(host);
            }

            TaskPlanBody.Children.Clear();
            TaskPlanBody.Children.Add(new TextBlock
            {
                Text = "📋 " + string.Format(_Shell.L("main.tasks"), plan.CompletedCount, plan.TotalCount),
                FontWeight = FontWeight.SemiBold,
                Foreground = _Shell.ActiveTheme.Text,
                Margin = new Thickness(0, 0, 0, 2)
            });

            foreach (AgentTask task in plan.Tasks)
            {
                StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                row.Children.Add(new TextBlock { Text = MainWindowText.TaskGlyph(task.Status), Foreground = TaskColor(task.Status), Width = 16, VerticalAlignment = VerticalAlignment.Top });
                row.Children.Add(new TextBlock { Text = task.Title, Foreground = task.Status == AgentTaskStatusEnum.Completed ? _Shell.ActiveTheme.Muted : _Shell.ActiveTheme.Text, TextWrapping = TextWrapping.Wrap });
                TaskPlanBody.Children.Add(row);
            }

            ScrollTranscriptToEnd();
        }

        private IBrush TaskColor(AgentTaskStatusEnum status)
        {
            switch (status)
            {
                case AgentTaskStatusEnum.Completed:
                    return _Shell.ActiveTheme.Success;
                case AgentTaskStatusEnum.Failed:
                    return _Shell.ActiveTheme.Error;
                case AgentTaskStatusEnum.InProgress:
                    return _Shell.ActiveTheme.Accent;
                default:
                    return _Shell.ActiveTheme.Muted;
            }
        }

        internal void UpdateEmptyState()
        {
            // The empty-state overlay tracks the VISIBLE tab; a background tab's event must not toggle it.
            if (!_Shell.TabsController.RenderingActive)
            {
                return;
            }

            StackPanel visible = _Shell.TabsController.Active?.Transcript ?? _Shell.TabsController.DefaultTranscript;
            bool empty = visible.Children.Count == 0;
            if (empty && !_Shell.LayoutBuilder.EmptyState.IsVisible)
            {
                _ = _Shell.Overview.PopulateOverviewAsync();
            }

            _Shell.LayoutBuilder.EmptyState.IsVisible = empty;
        }
    }
}
