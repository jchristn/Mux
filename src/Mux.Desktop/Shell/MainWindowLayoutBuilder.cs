namespace Mux.Desktop.Shell
{
    using System;
    using Avalonia;
    using Avalonia.Controls;
    using Avalonia.Controls.Primitives;
    using Avalonia.Controls.Templates;
    using Avalonia.Input;
    using Avalonia.Interactivity;
    using Avalonia.Layout;
    using Avalonia.Media;
    using Avalonia.Threading;
    using Mux.Core.Models;
    using Mux.Core.Utility;
    using Mux.Desktop.I18n;
    using Mux.Desktop.Services;
    using Mux.Desktop.Views;
    using Mux.Localization;

    /// <summary>
    /// Builds the main window layout: the sidebar (navigation, conversation list, Manage drawer), the header (title,
    /// undo/redo, context indicator, model and language pickers, theme toggle, View menu), the composer, and the
    /// transcript area. Owns the shared controls it creates so the other collaborators can update them.
    /// </summary>
    internal sealed class MainWindowLayoutBuilder
    {
        private readonly MainWindow _Shell;
        private ColumnDefinition? _SidebarColumn;
        private Border? _SidebarHost;
        private bool _ManageOpen;
        private bool _ConversationsOpen = true;

        internal StackPanel ThreadListPanel { get; private set; } = null!;
        internal ComboBox ModelPicker { get; private set; } = null!;
        internal TextBlock ModelStatus { get; private set; } = null!;
        internal TextBlock ContextIndicator { get; private set; } = null!;
        internal TextBlock TitleText { get; private set; } = null!;
        internal ScrollViewer TranscriptScroll { get; private set; } = null!;
        internal StackPanel EmptyState { get; private set; } = null!;
        internal StackPanel OverviewHost { get; private set; } = null!;
        internal TextBlock QuipText { get; private set; } = null!;
        internal TextBox Composer { get; private set; } = null!;
        internal StackPanel SlashCompletionPanel { get; private set; } = null!;
        internal Button SendButton { get; private set; } = null!;

        /// <summary>"Send now": sends the composer text into the running turn (steering). Visible only while busy.</summary>
        internal Button SendNowButton { get; private set; } = null!;
        internal Button UndoButton { get; private set; } = null!;
        internal Button RedoButton { get; private set; } = null!;
        internal Button RetryButton { get; private set; } = null!;
        internal bool SidebarCollapsed { get; set; }

        /// <summary>
        /// Instantiate the collaborator for a shell window.
        /// </summary>
        /// <param name="shell">The owning main window. Required.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="shell"/> is null.</exception>
        internal MainWindowLayoutBuilder(MainWindow shell)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
        }

        internal Control BuildLayout()
        {
            _SidebarColumn = new ColumnDefinition(new GridLength(SidebarCollapsed ? 56 : 280));
            Grid root = new Grid();
            root.ColumnDefinitions.Add(_SidebarColumn);
            root.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));

            Control sidebar = BuildSidebar();
            Grid.SetColumn(sidebar, 0);
            root.Children.Add(sidebar);

            Control chat = BuildChatColumn();
            Grid.SetColumn(chat, 1);
            root.Children.Add(chat);

            return root;
        }

        private Control BuildSidebar()
        {
            _SidebarHost = new Border { Background = _Shell.ActiveTheme.SurfaceAlt };
            _SidebarHost.Child = BuildSidebarContent();
            return _SidebarHost;
        }

        private Control BuildSidebarContent()
        {
            DockPanel panel = new DockPanel { Margin = new Thickness(8) };
            bool expanded = !SidebarCollapsed;
            bool conversationsExpanded = expanded && _ConversationsOpen;

            StackPanel top = new StackPanel { Spacing = 2 };
            top.Children.Add(NavItem(SidebarCollapsed ? "»" : "«", null, SidebarCollapsed ? _Shell.L("main.nav.expand.tip") : _Shell.L("main.nav.collapse.tip"), ToggleSidebarCollapse, accent: false));
            if (expanded)
            {
                // New + a compact refresh icon that reloads the saved-conversation list.
                DockPanel newRow = new DockPanel();
                Button refreshThreads = HeaderGlyphButton("⟳", _Shell.L("main.nav.refresh.tip"));
                refreshThreads.Foreground = _Shell.ActiveTheme.Text;
                refreshThreads.Click += (sender, args) => _ = _Shell.PersistenceController.LoadThreadsAsync();
                DockPanel.SetDock(refreshThreads, Dock.Right);
                newRow.Children.Add(refreshThreads);
                newRow.Children.Add(NavItem("＋", _Shell.L(StringKeys.New), _Shell.L("main.nav.new.tip"), () => _ = _Shell.NewChatAsync(), accent: true));
                top.Children.Add(newRow);
            }
            else
            {
                top.Children.Add(NavItem("＋", null, _Shell.L("main.nav.new.tip"), () => _ = _Shell.NewChatAsync(), accent: true));
            }
            if (!conversationsExpanded)
            {
                top.Children.Add(NavItem("🗂", _Shell.L(StringKeys.Conversations), _Shell.L("main.nav.conversations.tip"), ToggleConversations, accent: false, chevron: "▸"));
            }

            DockPanel.SetDock(top, Dock.Top);
            panel.Children.Add(top);

            StackPanel bottom = new StackPanel { Spacing = 2 };
            bottom.Children.Add(NavItem("📊", _Shell.L(StringKeys.NavUsage), _Shell.L("main.nav.usage.tip"), _Shell.WindowLauncher.OpenUsageWindow, accent: false));
            if (_ManageOpen && expanded)
            {
                StackPanel manageGroup = new StackPanel { Spacing = 2 };
                manageGroup.Children.Add(NavItem("🛠", _Shell.L("sidebar.manage"), _Shell.L("main.nav.manage.hide.tip"), ToggleManage, accent: false, chevron: "▾"));
                manageGroup.Children.Add(ManageDrawerItem("🔌", _Shell.L(StringKeys.NavEndpoints), _Shell.L("main.nav.endpoints.tip"), _Shell.WindowLauncher.OpenEndpointsWindow));
                manageGroup.Children.Add(ManageDrawerItem("🧩", _Shell.L(StringKeys.NavMcp), _Shell.L("main.nav.mcp.tip"), _Shell.WindowLauncher.OpenMcpServersWindow));
                manageGroup.Children.Add(ManageDrawerItem("📝", _Shell.L(StringKeys.NavPrompts), _Shell.L("main.nav.prompts.tip"), _Shell.WindowLauncher.OpenPromptsWindow));
                manageGroup.Children.Add(ManageDrawerItem("✨", _Shell.L(StringKeys.NavSkills), _Shell.L("main.nav.skills.tip"), _Shell.WindowLauncher.OpenSkillsWindow));
                manageGroup.Children.Add(ManageDrawerItem("🤖", _Shell.L(StringKeys.NavSubagents), _Shell.L("main.nav.subagents.tip"), _Shell.WindowLauncher.OpenSubagentsWindow));
                manageGroup.Children.Add(ManageDrawerItem("💲", _Shell.L(StringKeys.NavPricing), _Shell.L("main.nav.pricing.tip"), _Shell.WindowLauncher.OpenPricingWindow));
                manageGroup.Children.Add(ManageDrawerItem("🔎", _Shell.L("sidebar.search"), _Shell.L("main.nav.search.tip"), _Shell.WindowLauncher.OpenSearchProvidersWindow));
                manageGroup.Children.Add(ManageDrawerItem("🧰", _Shell.L("sidebar.plugins"), _Shell.L("main.nav.plugins.tip"), _Shell.WindowLauncher.OpenPluginsWindow));
                manageGroup.Children.Add(ManageDrawerItem("🌐", _Shell.L("sidebar.localServer"), _Shell.L("main.nav.localServer.tip"), _Shell.WindowLauncher.OpenLocalServerWindow));
                manageGroup.Children.Add(ManageDrawerItem("☁", _Shell.L("sidebar.muxCloud"), _Shell.L("main.nav.muxCloud.tip"), _Shell.WindowLauncher.OpenMuxCloudWindow));
                manageGroup.Children.Add(ManageDrawerItem("🛡", _Shell.L("sidebar.permissions"), _Shell.L("main.nav.permissions.tip"), _Shell.WindowLauncher.OpenApprovalRulesWindow));
                manageGroup.Children.Add(ManageDrawerItem("🔀", _Shell.L("sidebar.routing"), _Shell.L("main.nav.routing.tip"), _Shell.WindowLauncher.OpenRoutingWindow));
                manageGroup.Children.Add(ManageDrawerItem("⌨", _Shell.L(StringKeys.NavKeybindings), _Shell.L("main.nav.keybindings.tip"), _Shell.WindowLauncher.OpenKeybindingsWindow));
                bottom.Children.Add(HighlightBlock(manageGroup));
            }
            else
            {
                bottom.Children.Add(NavItem("🛠", _Shell.L("sidebar.manage"), _Shell.L("main.nav.manage.show.tip"), ToggleManage, accent: false, chevron: "▸"));
            }

            bottom.Children.Add(NavItem("⚙", _Shell.L(StringKeys.NavSettings), _Shell.L("main.nav.settings.tip"), _Shell.WindowLauncher.OpenSettingsWindow, accent: false));
            bottom.Children.Add(NavItem("ⓘ", _Shell.L(StringKeys.AboutHelp), _Shell.L("main.nav.about.tip"), _Shell.WindowLauncher.OpenAboutWindow, accent: false));
            DockPanel.SetDock(bottom, Dock.Bottom);
            panel.Children.Add(bottom);

            if (conversationsExpanded)
            {
                DockPanel conversations = new DockPanel();
                Button conversationsToggle = NavItem("🗂", _Shell.L(StringKeys.Conversations), _Shell.L("main.nav.conversations.hide.tip"), ToggleConversations, accent: false, chevron: "▾");
                DockPanel.SetDock(conversationsToggle, Dock.Top);
                conversations.Children.Add(conversationsToggle);

                Button bulkDelete = new Button
                {
                    Content = "🗑   " + _Shell.L("sidebar.deleteMultiple"),
                    Foreground = _Shell.ActiveTheme.Error,
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Padding = new Thickness(18, 4, 10, 4),
                    FontSize = 12
                };
                bulkDelete.Tip(_Shell.L("main.bulkDelete.tip"));
                bulkDelete.Click += (sender, args) => _ = _Shell.PersistenceController.OpenBulkDeleteAsync();
                DockPanel.SetDock(bulkDelete, Dock.Top);
                conversations.Children.Add(bulkDelete);

                conversations.Children.Add(BuildThreadListControl());
                panel.Children.Add(HighlightBlock(conversations));
            }
            else
            {
                panel.Children.Add(new Panel());
            }

            return panel;
        }

        private Border HighlightBlock(Control child)
        {
            return new Border
            {
                Background = _Shell.ActiveTheme.Surface,
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(0, 2, 0, 2),
                Margin = new Thickness(0, 2, 0, 2),
                Child = child
            };
        }

        private Control BuildThreadListControl()
        {
            // Conversations render as buttons styled exactly like the Manage drawer items, so their hover and
            // selection highlighting match, rather than a ListBox's distinct item chrome.
            ThreadListPanel = new StackPanel { Spacing = 1, Margin = new Thickness(0, 4, 0, 0) };
            _ = _Shell.PersistenceController.LoadThreadsAsync();
            return new ScrollViewer { Classes = { Mux.Desktop.Styling.MuxThemeStyles.GutterClass }, Content = ThreadListPanel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        }

        internal Button ConversationButton(ThreadSummary item)
        {
            bool selected = string.Equals(item.Id, _Shell.TabsController.CurrentThreadId, StringComparison.Ordinal);
            Button button = new Button
            {
                Content = new TextBlock { Text = _Shell.DisplayTitle(item), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center },
                Tag = item.Id,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Background = selected ? _Shell.ActiveTheme.AccentButton : Brushes.Transparent,
                Foreground = selected ? _Shell.ActiveTheme.AccentText : _Shell.ActiveTheme.Muted,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(18, 4, 10, 4),
                FontSize = 13
            };
            button.Tip(_Shell.L("main.conversation.tip"));

            ContextMenu menu = new ContextMenu();
            MenuItem rename = new MenuItem { Header = _Shell.L("thread.rename") };
            rename.Click += (sender, args) => _ = _Shell.PersistenceController.RenameThreadAsync(item.Id, item.Title);
            menu.Items.Add(rename);
            MenuItem export = new MenuItem { Header = _Shell.L("thread.export") };
            export.Click += (sender, args) => _ = _Shell.PersistenceController.ExportThreadAsync(item.Id, _Shell.DisplayTitle(item));
            menu.Items.Add(export);
            MenuItem labels = new MenuItem { Header = _Shell.L("thread.labels") };
            labels.Click += (sender, args) => _ = _Shell.PersistenceController.EditThreadLabelsAsync(item);
            menu.Items.Add(labels);
            MenuItem tags = new MenuItem { Header = _Shell.L("thread.tags") };
            tags.Click += (sender, args) => _ = _Shell.PersistenceController.EditThreadTagsAsync(item);
            menu.Items.Add(tags);
            menu.Items.Add(new Separator());
            MenuItem delete = new MenuItem { Header = _Shell.L("act.delete"), Foreground = _Shell.ActiveTheme.Error };
            delete.Click += (sender, args) => _ = _Shell.PersistenceController.DeleteThreadAsync(item.Id, _Shell.DisplayTitle(item));
            menu.Items.Add(delete);
            button.ContextMenu = menu;

            button.Click += (sender, args) =>
            {
                if (!string.Equals(item.Id, _Shell.TabsController.CurrentThreadId, StringComparison.Ordinal))
                {
                    _ = _Shell.TabsController.OpenThreadAsync(item.Id);
                }
            };
            return button;
        }

        internal void RefreshThreadSelection()
        {
            if (ThreadListPanel == null)
            {
                return;
            }

            foreach (Control child in ThreadListPanel.Children)
            {
                if (child is Button button && button.Tag is string id)
                {
                    bool selected = string.Equals(id, _Shell.TabsController.CurrentThreadId, StringComparison.Ordinal);
                    button.Background = selected ? _Shell.ActiveTheme.AccentButton : Brushes.Transparent;
                    button.Foreground = selected ? _Shell.ActiveTheme.AccentText : _Shell.ActiveTheme.Muted;
                }
            }
        }

        // A consistent nav row: a fixed-width, centre-aligned icon slot (so every icon shares one horizontal
        // centrepoint) followed by the label and an optional chevron sitting just after it (not a cavern).
        private Control BuildNavContent(string icon, string? label, string? chevron)
        {
            if (SidebarCollapsed || string.IsNullOrEmpty(label))
            {
                return new TextBlock { Text = icon, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            }

            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(new TextBlock { Text = icon, Width = 22, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
            if (!string.IsNullOrEmpty(chevron))
            {
                row.Children.Add(new TextBlock { Text = chevron, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.65 });
            }

            return row;
        }

        private Button NavItem(string icon, string? label, string tooltip, Action onClick, bool accent, string? chevron = null)
        {
            Button button = new Button
            {
                Content = BuildNavContent(icon, label, chevron),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = SidebarCollapsed ? HorizontalAlignment.Center : HorizontalAlignment.Left,
                Background = accent ? _Shell.ActiveTheme.AccentButton : Brushes.Transparent,
                Foreground = accent ? _Shell.ActiveTheme.AccentText : _Shell.ActiveTheme.Text,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 2)
            };
            button.Tip(tooltip);
            // Accessible name: the visible label when present, else the tooltip (collapsed icon-only rail).
            Avalonia.Automation.AutomationProperties.SetName(button, string.IsNullOrEmpty(label) ? tooltip : label);
            button.Click += (sender, args) => onClick();
            return button;
        }

        private Button ManageDrawerItem(string icon, string label, string tooltip, Action onClick)
        {
            Button button = new Button
            {
                Content = BuildNavContent(icon, label, null),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Background = Brushes.Transparent,
                Foreground = _Shell.ActiveTheme.Muted,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(18, 6, 10, 6),
                Margin = new Thickness(0, 0, 0, 1),
                FontSize = 13
            };
            button.Tip(tooltip);
            button.Click += (sender, args) => onClick();
            return button;
        }

        private void ToggleManage()
        {
            if (SidebarCollapsed)
            {
                SidebarCollapsed = false;
                _ManageOpen = true;
                if (_SidebarColumn != null)
                {
                    _SidebarColumn.Width = new GridLength(280);
                }
            }
            else
            {
                _ManageOpen = !_ManageOpen;
            }

            // Accordion: only one section is expanded at a time.
            if (_ManageOpen)
            {
                _ConversationsOpen = false;
            }

            if (_SidebarHost != null)
            {
                _SidebarHost.Child = BuildSidebarContent();
            }
        }

        internal void ToggleSidebarCollapse()
        {
            SidebarCollapsed = !SidebarCollapsed;
            if (_SidebarColumn != null)
            {
                _SidebarColumn.Width = new GridLength(SidebarCollapsed ? 56 : 280);
            }

            if (_SidebarHost != null)
            {
                _SidebarHost.Child = BuildSidebarContent();
            }

            _Shell.ThemeController.SavePreferences();
        }

        private void ToggleConversations()
        {
            if (SidebarCollapsed)
            {
                SidebarCollapsed = false;
                _ConversationsOpen = true;
                if (_SidebarColumn != null)
                {
                    _SidebarColumn.Width = new GridLength(280);
                }
            }
            else
            {
                _ConversationsOpen = !_ConversationsOpen;
            }

            // Accordion: only one section is expanded at a time.
            if (_ConversationsOpen)
            {
                _ManageOpen = false;
            }

            if (_SidebarHost != null)
            {
                _SidebarHost.Child = BuildSidebarContent();
            }
        }

        private MenuFlyout BuildViewFlyout()
        {
            MenuFlyout flyout = new MenuFlyout();

            MenuItem sidebar = new MenuItem { Header = MainWindowText.ViewItemHeader(_Shell.L("main.viewCollapseSidebar"), SidebarCollapsed) };
            sidebar.Click += (sender, args) =>
            {
                ToggleSidebarCollapse();
                sidebar.Header = MainWindowText.ViewItemHeader(_Shell.L("main.viewCollapseSidebar"), SidebarCollapsed);
            };
            flyout.Items.Add(sidebar);

            MenuItem thinking = new MenuItem { Header = MainWindowText.ViewItemHeader(_Shell.L("main.viewAutoExpandThinking"), _Shell.ThemeController.AutoExpandThinking) };
            thinking.Click += (sender, args) =>
            {
                _Shell.ThemeController.AutoExpandThinking = !_Shell.ThemeController.AutoExpandThinking;
                _Shell.ThemeController.SavePreferences();
                thinking.Header = MainWindowText.ViewItemHeader(_Shell.L("main.viewAutoExpandThinking"), _Shell.ThemeController.AutoExpandThinking);
            };
            flyout.Items.Add(thinking);

            // Refresh the checkmarks each time the menu opens so they stay correct even when the sidebar was
            // toggled elsewhere (the « » rail button), not just through this menu.
            flyout.Opened += (sender, args) =>
            {
                sidebar.Header = MainWindowText.ViewItemHeader(_Shell.L("main.viewCollapseSidebar"), SidebarCollapsed);
                thinking.Header = MainWindowText.ViewItemHeader(_Shell.L("main.viewAutoExpandThinking"), _Shell.ThemeController.AutoExpandThinking);
            };

            return flyout;
        }

        private Button HeaderGlyphButton(string glyph, string tip)
        {
            Button button = new Button
            {
                Content = glyph,
                Background = Brushes.Transparent,
                Foreground = _Shell.ActiveTheme.Text,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(6, 4, 6, 4),
                FontSize = 15,
                VerticalAlignment = VerticalAlignment.Center
            };
            button.Tip(tip);
            // Icon-only button: expose the (localized) tooltip as its accessible name for screen readers.
            Avalonia.Automation.AutomationProperties.SetName(button, tip);
            return button;
        }

        private Control BuildChatColumn()
        {
            DockPanel column = new DockPanel();
            column.Children.Add(BuildHeader());
            column.Children.Add(_Shell.TabsController.BuildTabStrip());
            column.Children.Add(BuildComposer());
            column.Children.Add(BuildTranscriptArea());
            return column;
        }

        internal Control BuildHeader()
        {
            DockPanel header = new DockPanel { Height = 56, Margin = new Thickness(20, 0, 16, 0) };

            TitleText = new TextBlock { Text = _Shell.DisplayTitle(_Shell.TabsController.CurrentTitle), FontWeight = FontWeight.SemiBold, FontSize = 15, Foreground = _Shell.ActiveTheme.Text, VerticalAlignment = VerticalAlignment.Center };
            if (string.IsNullOrEmpty(_Shell.TabsController.CurrentThreadId))
            {
                TitleText.Text = "mux";
            }
            TitleText.Tip(_Shell.L("main.title.tip"));
            DockPanel.SetDock(TitleText, Dock.Left);
            header.Children.Add(TitleText);

            StackPanel right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };

            UndoButton = HeaderGlyphButton("↶", _Shell.L("main.nav.undo.tip"));
            UndoButton.Click += async (sender, args) => await _Shell.TurnController.UndoLastTurnAsync();
            right.Children.Add(UndoButton);

            RedoButton = HeaderGlyphButton("↷", _Shell.L("main.nav.redo.tip"));
            RedoButton.Click += async (sender, args) => await _Shell.TurnController.RedoLastUndoAsync();
            right.Children.Add(RedoButton);

            RetryButton = HeaderGlyphButton("↻", _Shell.L("main.nav.retry.tip"));
            RetryButton.Click += async (sender, args) => await _Shell.TurnController.Rewind.RetryAsync(string.Empty);
            right.Children.Add(RetryButton);
            _Shell.TurnController.UpdateUndoRedoButtons();

            ContextIndicator = new TextBlock { Text = string.Empty, FontSize = 12, Foreground = _Shell.ActiveTheme.Muted, VerticalAlignment = VerticalAlignment.Center };
            right.Children.Add(ContextIndicator);
            _Shell.ModelController.UpdateContextIndicator();

            ModelStatus = new TextBlock { Text = string.Empty, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            ModelStatus.Tip(_Shell.L("main.modelStatus.tip"));
            right.Children.Add(ModelStatus);

            ModelPicker = new ComboBox { MinWidth = 200, BorderBrush = _Shell.ActiveTheme.Border };
            ModelPicker.Tip(_Shell.L("main.modelPicker.tip"));
            ModelPicker.ItemTemplate = new FuncDataTemplate<EndpointConfig>(
                (item, scope) => new TextBlock { Text = item != null ? item.Name : string.Empty },
                supportsRecycling: false);
            ModelPicker.SelectionChanged += _Shell.ModelController.OnModelSelected;
            right.Children.Add(ModelPicker);

            ComboBox languagePicker = new ComboBox { MinWidth = 120, BorderBrush = _Shell.ActiveTheme.Border, VerticalAlignment = VerticalAlignment.Center };
            languagePicker.Tip(Loc.T("main.language.tip", _Shell.L(StringKeys.LangLabel)));
            languagePicker.ItemsSource = _Shell.Localization.SupportedLocales;
            languagePicker.ItemTemplate = new FuncDataTemplate<LocaleInfo>(
                (item, scope) => new TextBlock { Text = item != null ? item.NativeName : string.Empty },
                supportsRecycling: false);
            languagePicker.SelectedItem = _Shell.ThemeController.CurrentLocaleInfo();
            languagePicker.SelectionChanged += _Shell.ThemeController.OnLocaleSelected;
            right.Children.Add(languagePicker);

            Button themeToggle = new Button
            {
                Content = _Shell.ActiveTheme.IsDark ? "☀" : "🌙",
                Background = Brushes.Transparent,
                Foreground = _Shell.ActiveTheme.Text,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(6, 4, 6, 4),
                FontSize = 15,
                VerticalAlignment = VerticalAlignment.Center
            };
            themeToggle.Tip(_Shell.ActiveTheme.IsDark ? _Shell.L("main.nav.theme.light.tip") : _Shell.L("main.nav.theme.dark.tip"));
            themeToggle.Click += (sender, args) => _Shell.ThemeController.SetThemeMode(_Shell.ActiveTheme.IsDark ? "light" : "dark");
            right.Children.Add(themeToggle);

            Button viewMenu = HeaderGlyphButton("☰", _Shell.L("main.nav.viewMenu.tip"));
            viewMenu.Flyout = BuildViewFlyout();
            right.Children.Add(viewMenu);

            DockPanel.SetDock(right, Dock.Right);
            header.Children.Add(right);

            Border framed = new Border { BorderBrush = _Shell.ActiveTheme.Border, BorderThickness = new Thickness(0, 0, 0, 1), Child = header };
            DockPanel.SetDock(framed, Dock.Top);
            return framed;
        }

        private Control BuildComposer()
        {
            SlashCompletionPanel = new StackPanel { Spacing = 2, IsVisible = false, Margin = new Thickness(0, 0, 0, 8) };
            Composer = new TextBox
            {
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                MaxHeight = 160,
                PlaceholderText = _Shell.L(StringKeys.ComposerPlaceholder),
                VerticalContentAlignment = VerticalAlignment.Center,
                Foreground = _Shell.ActiveTheme.Text,
                BorderBrush = _Shell.ActiveTheme.Border
            };
            Composer.Tip(_Shell.L("main.composer.tip"));
            // Handle keys on the tunnel route so this runs BEFORE the TextBox's own Enter handling; otherwise
            // the TextBox inserts a newline and marks the event handled before we ever see plain Enter.
            Composer.AddHandler(InputElement.KeyDownEvent, _Shell.ComposerController.OnComposerKeyDown, RoutingStrategies.Tunnel);
            // Any manual edit ends history navigation so the next Up starts from the edited draft.
            Composer.TextChanged += (sender, args) =>
            {
                if (!_Shell.ComposerController.SuppressHistoryReset)
                {
                    _Shell.ComposerController.PromptHistory.ResetCursor();
                }
                Dispatcher.UIThread.Post(_Shell.ComposerController.UpdateSlashCompletions, DispatcherPriority.Input);
            };
            Composer.PropertyChanged += (sender, args) =>
            {
                if (args.Property == TextBox.CaretIndexProperty) _Shell.ComposerController.UpdateSlashCompletions();
            };
            Composer.LostFocus += (sender, args) => SlashCompletionPanel.IsVisible = false;

            SendButton = AccentButton(_Shell.L(StringKeys.Send));
            SendButton.Tip(_Shell.L("main.send.tip"));
            SendButton.VerticalAlignment = VerticalAlignment.Bottom;
            SendButton.Padding = new Thickness(18, 8, 18, 8);
            SendButton.Margin = new Thickness(8, 0, 0, 0);
            SendButton.Click += _Shell.ComposerController.OnSend;

            SendNowButton = AccentButton(_Shell.L("main.sendNow"));
            SendNowButton.Tip(_Shell.L("main.sendNow.tip"));
            SendNowButton.VerticalAlignment = VerticalAlignment.Bottom;
            SendNowButton.Padding = new Thickness(14, 8, 14, 8);
            SendNowButton.Margin = new Thickness(8, 0, 0, 0);
            SendNowButton.IsVisible = false;
            SendNowButton.Click += (sender, args) => _ = _Shell.TurnController.SendNowAsync();

            DockPanel bar = new DockPanel();
            DockPanel.SetDock(SendButton, Dock.Right);
            bar.Children.Add(SendButton);
            DockPanel.SetDock(SendNowButton, Dock.Right);
            bar.Children.Add(SendNowButton);
            bar.Children.Add(Composer);

            TextBlock disclaimer = new TextBlock
            {
                Text = _Shell.L("main.disclaimer"),
                Foreground = _Shell.ActiveTheme.Muted,
                FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 8, 0, 0)
            };

            StackPanel stack = new StackPanel { Margin = new Thickness(20, 12, 20, 12) };
            stack.Children.Add(SlashCompletionPanel);
            stack.Children.Add(bar);
            stack.Children.Add(disclaimer);

            Border framed = new Border { BorderBrush = _Shell.ActiveTheme.Border, BorderThickness = new Thickness(0, 1, 0, 0), Child = stack };
            DockPanel.SetDock(framed, Dock.Bottom);
            return framed;
        }

        private Control BuildTranscriptArea()
        {
            EmptyState = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Spacing = 8 };
            QuipText = new TextBlock
            {
                Text = WelcomeQuips.Next(),
                FontSize = 40,
                FontWeight = FontWeight.Bold,
                Foreground = _Shell.ActiveTheme.Text,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 640,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            EmptyState.Children.Add(QuipText);
            EmptyState.Children.Add(new TextBlock
            {
                Text = _Shell.L("workspace.emptySecondary"),
                Foreground = _Shell.ActiveTheme.Muted,
                MaxWidth = 420,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            });

            OverviewHost = new StackPanel { Spacing = 12, Margin = new Thickness(0, 18, 0, 0), HorizontalAlignment = HorizontalAlignment.Center, MinWidth = 520 };
            EmptyState.Children.Add(OverviewHost);
            _ = _Shell.Overview.PopulateOverviewAsync();

            // The scroll shows the active tab's transcript once a thread opens; until then, the empty default.
            _Shell.TabsController.DefaultTranscript.Children.Clear();
            TranscriptScroll = new ScrollViewer { Classes = { Mux.Desktop.Styling.MuxThemeStyles.GutterClass }, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = _Shell.TabsController.DefaultTranscript };

            Grid area = new Grid();
            area.Children.Add(TranscriptScroll);
            area.Children.Add(EmptyState);
            return area;
        }

        private Button AccentButton(string text)
        {
            return new Button
            {
                Content = text,
                Background = _Shell.ActiveTheme.AccentButton,
                Foreground = _Shell.ActiveTheme.AccentText,
                Padding = new Thickness(10, 8, 10, 8)
            };
        }
    }
}
