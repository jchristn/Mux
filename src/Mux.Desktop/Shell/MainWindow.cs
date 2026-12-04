namespace Mux.Desktop.Shell
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Avalonia.Controls;
    using Avalonia.Input;
    using Avalonia.Interactivity;
    using Avalonia.Media;
    using Avalonia.Threading;
    using Mux.Core.Models;
    using Mux.Core.Sessions;
    using Mux.Core.Settings;
    using Mux.Core.Skills;
    using Mux.Core.Telemetry;
    using Mux.Core.Theming;
    using Mux.Core.Tools;
    using Mux.Desktop.Conversation;
    using Mux.Desktop.I18n;
    using Mux.Desktop.Services;
    using Mux.Desktop.Views;

    /// <summary>
    /// The chat shell: a conversation sidebar, a header with a model picker, theme toggle, settings, and
    /// About, a streaming transcript (collapsible Thinking panel and tool cards, response bubbles, per-turn
    /// metrics, wait-state quips), and a composer. Colors follow the active <see cref="AppTheme"/> (mux-green
    /// accent, light or dark). Sending drives the mux agent in-process through <see cref="AgentLoopTurnRunner"/>.
    /// The window composes one collaborator per concern (layout, tabs, model picker, composer, turns, slash
    /// commands, transcript, persistence, theme and locale, menus, overview, and window launching) and keeps
    /// construction, the tool runtimes, global key dispatch, and the layout rebuild.
    /// </summary>
    public sealed class MainWindow : Window
    {
        private readonly IUsageRecorder _UsageRecorder;
        private McpRuntime? _Mcp;
        private Mux.Core.Processes.BackgroundProcessRegistry? _Processes;
        private string? _RebuildReopenId;

        // Effective command chords (catalog defaults layered with the user's keybindings.json overrides),
        // resolved on every global key press so bound chords dispatch the same commands the TUI runs. Reloaded
        // whenever the keybindings editor closes so a rebind takes effect without a restart.
        private KeybindingEditorModel _Keybindings = new KeybindingEditorModel(null);

        internal ILocalizationService Localization { get; }
        internal IThreadService ThreadService { get; }
        internal SessionStore Store { get; }
        internal string ConfigDirectory { get; }
        internal UsageQueryService? UsageQuery { get; }
        internal SkillRuntime? Skills { get; private set; }
        internal AppTheme ActiveTheme { get; private set; } = AppTheme.Current;
        internal AgentLoopTurnRunner FallbackRunner { get; }

        internal MainWindowLayoutBuilder LayoutBuilder { get; }
        internal ConversationTabsController TabsController { get; }
        internal ModelPickerController ModelController { get; }
        internal ComposerController ComposerController { get; }
        internal TurnController TurnController { get; }
        internal DesktopSlashCommandRouter SlashRouter { get; }
        internal TranscriptRenderer Renderer { get; }
        internal ThreadPersistenceController PersistenceController { get; }
        internal ThemeLocaleController ThemeController { get; }
        internal ConfigWatchController ConfigWatch { get; }
        internal NativeMenuBuilder MenuBuilder { get; }
        internal OverviewPanel Overview { get; }
        internal WindowLauncher WindowLauncher { get; }

        /// <summary>
        /// Instantiate the chat shell.
        /// </summary>
        /// <param name="localization">Localization service. Required.</param>
        /// <param name="threads">Thread service. Required.</param>
        /// <param name="store">Session store. Required.</param>
        /// <param name="usageRecorder">Usage recorder for the turn runner. Required (may be a no-op).</param>
        /// <param name="usageQuery">Usage query service for per-conversation statistics; null when telemetry is disabled.</param>
        /// <param name="configDirectory">Active mux config directory. Required.</param>
        /// <exception cref="ArgumentNullException">Thrown when a required argument is null.</exception>
        public MainWindow(
            ILocalizationService localization,
            IThreadService threads,
            SessionStore store,
            IUsageRecorder usageRecorder,
            UsageQueryService? usageQuery,
            string configDirectory)
        {
            ArgumentNullException.ThrowIfNull(localization);
            ArgumentNullException.ThrowIfNull(threads);
            ArgumentNullException.ThrowIfNull(store);
            ArgumentNullException.ThrowIfNull(usageRecorder);
            ArgumentNullException.ThrowIfNull(configDirectory);

            LayoutBuilder = new MainWindowLayoutBuilder(this);
            TabsController = new ConversationTabsController(this);
            ModelController = new ModelPickerController(this);
            ComposerController = new ComposerController(this);
            TurnController = new TurnController(this);
            SlashRouter = new DesktopSlashCommandRouter(this);
            Renderer = new TranscriptRenderer(this);
            PersistenceController = new ThreadPersistenceController(this);
            ThemeController = new ThemeLocaleController(this);
            ConfigWatch = new ConfigWatchController(this);
            MenuBuilder = new NativeMenuBuilder(this);
            Overview = new OverviewPanel(this);
            WindowLauncher = new WindowLauncher(this);

            Localization = localization;
            ThreadService = threads;
            Store = store;
            ConfigDirectory = configDirectory;
            UsageQuery = usageQuery;
            _UsageRecorder = usageRecorder;
            FallbackRunner = CreateRunner();

            Title = "mux";
            Icon = IconResources.LoadWindowIcon();
            Width = 1120;
            Height = 760;
            MinWidth = 820;
            MinHeight = 520;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            ComposerController.PromptHistory.Load(new PromptHistoryStore(configDirectory).Load());

            // Apply the persisted theme + view + locale preferences before the first layout so there is no
            // flash of the default and the sidebar opens in its remembered state and language.
            DesktopPreferences prefs = new DesktopPreferencesStore(configDirectory).Load();
            LayoutBuilder.SidebarCollapsed = prefs.SidebarCollapsed;
            ThemeController.AutoExpandThinking = prefs.AutoExpandThinking;
            ThemeController.LocaleCode = string.IsNullOrEmpty(prefs.LocaleCode) ? Mux.Localization.LocaleResolver.Resolve(SettingsLoader.LoadSettings().Locale) : prefs.LocaleCode;
            Localization.SetActiveLocale(ThemeController.LocaleCode);
            ThemeController.LocaleCode = Localization.CurrentLocale;
            FlowDirection = Localization.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            // The shared colorPalette (settings.json) wins; before one is chosen, the desktop's own theme mode
            // maps onto the equivalent palette.
            string? sharedPalette = null;
            try
            {
                sharedPalette = SettingsLoader.LoadSettings().ColorPalette;
            }
            catch (Exception)
            {
                // Fall back to the desktop preference.
            }

            ThemeController.ApplyThemeForMode(sharedPalette ?? ColorPaletteCatalog.FromLegacyTheme(prefs.ThemeMode, fromTui: false));
            ActiveTheme = AppTheme.Current;

            Background = ActiveTheme.Surface;
            Content = LayoutBuilder.BuildLayout();
            ModelController.PopulateModelPicker();

            // macOS shows a global menu bar; give it real menus instead of Avalonia's empty default.
            if (OperatingSystem.IsMacOS())
            {
                MenuBuilder.InstallNativeMenus();
            }

            // Start the MCP + skills runtimes so the desktop model can call MCP tools and use skills (TUI
            // parity); the runner reads their live state per turn. Done after the layout so connection notices
            // can be written into the transcript.
            InitializeToolRuntimes();

            ReloadKeybindings();
            AddHandler(InputElement.KeyDownEvent, OnGlobalKeyDown, RoutingStrategies.Tunnel);

            // Probe for a git work tree in the background so the undo/redo buttons appear immediately in a
            // repository (they stay disabled until the first per-turn checkpoint is recorded).
            _ = TurnController.EnsureCheckpointManagerAsync();
        }

        // Build a fresh per-tab runner sharing the app-wide approval handler, usage recorder, and live
        // MCP/skills runtimes. Each tab owns one so concurrent turns don't clash on endpoint/session state.
        internal AgentLoopTurnRunner CreateRunner()
        {
            AgentLoopTurnRunner runner = new AgentLoopTurnRunner(ConfigDirectory, toolCall => TurnController.ApproveToolAsync(toolCall, 0, default), _UsageRecorder) { InteractiveApprovalPrompt = TurnController.ApproveToolAsync };
            runner.Mcp = _Mcp;
            runner.Skills = Skills;
            runner.Processes = EnsureProcessRegistry();
            runner.AskUserHandler = TurnController.AskUserAsync;
            runner.ReviewPlanHandler = TurnController.ReviewPlanAsync;
            // The runner publishes every turn to the hub itself (best-effort) so desktop runs are mirrorable
            // live on any surface; no per-runner wiring is needed here.
            return runner;
        }

        // Every live runner: the fallback (used when no tab is active) plus one per open tab.
        private IEnumerable<AgentLoopTurnRunner> AllRunners()
        {
            yield return FallbackRunner;
            foreach (TabContext tab in TabsController.Contexts.Values)
            {
                yield return tab.Runner;
            }
        }

        // Starts the shared MCP + skills runtimes (both refresh in the background). The turn runner reads their
        // current tools per turn, so a newly connected server or re-scanned skill applies to the next turn.
        private void InitializeToolRuntimes()
        {
            MuxSettings settings;
            try { settings = SettingsLoader.LoadSettings(); }
            catch (Exception) { settings = new MuxSettings(); }

            try
            {
                _Mcp = new McpRuntime(
                    SettingsLoader.LoadMcpServers,
                    () => { },
                    TimeSpan.FromSeconds(30),
                    onNotice: message => Dispatcher.UIThread.Post(() => Renderer.AddNotice(message, isError: false)));
                _Mcp.Start();
                foreach (AgentLoopTurnRunner runner in AllRunners())
                {
                    runner.Mcp = _Mcp;
                }
            }
            catch (Exception)
            {
                // MCP is best-effort; the app works without it.
            }

            if (settings.SkillsEnabled)
            {
                try
                {
                    string skillsDirectory = SettingsLoader.ResolveSkillsDirectory(settings);
                    Skills = SkillRuntime.FromSettings(settings, () => { });
                    Skills.Start();
                    foreach (AgentLoopTurnRunner runner in AllRunners())
                    {
                        runner.Skills = Skills;
                    }
                }
                catch (Exception)
                {
                    // Skills are best-effort.
                }
            }
        }

        /// <inheritdoc/>
        protected override void OnClosed(EventArgs e)
        {
            base.OnClosed(e);
            try { if (PersistenceController.Mirror != null) { _ = PersistenceController.Mirror.DisposeAsync(); } } catch (Exception) { }
            try { if (PersistenceController.SessionsMirror != null) { _ = PersistenceController.SessionsMirror.DisposeAsync(); } } catch (Exception) { }
            try { PersistenceController.StoreWatcher?.Dispose(); } catch (Exception) { }
            try { ConfigWatch.Dispose(); } catch (Exception) { }
            try { _Mcp?.Dispose(); } catch (Exception) { }
            try { Skills?.Dispose(); } catch (Exception) { }
            try { _Processes?.Dispose(); } catch (Exception) { }
        }

        // One registry for the whole app: background processes started from any tab are listed and stopped
        // together, and closing the window kills them all.
        internal Mux.Core.Processes.BackgroundProcessRegistry EnsureProcessRegistry()
        {
            if (_Processes == null)
            {
                MuxSettings settings = SettingsLoader.LoadSettings();
                _Processes = new Mux.Core.Processes.BackgroundProcessRegistry(settings.BackgroundProcessMaxConcurrent, settings.BackgroundProcessOutputBytes);
            }

            return _Processes;
        }

        private void OnGlobalKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Handled)
            {
                return;
            }

            // Ctrl+K opens the command palette. It is not a rebindable catalog command (it is the desktop's
            // fixed "how do I find everything" affordance), so it stays hardcoded ahead of catalog dispatch.
            if (e.Key == Key.K && (e.KeyModifiers & KeyModifiers.Control) != 0)
            {
                e.Handled = true;
                WindowLauncher.OpenCommandPalette();
                return;
            }

            // Resolve the pressed chord against the effective keybindings and run the matching command. A press
            // that forms no chord (a bare modifier) or matches nothing falls through untouched so ordinary
            // typing and the composer's own gestures (Enter, Ctrl+Enter, Up/Down history) are never swallowed.
            string? chord = KeyChordFormat.Format(e.KeyModifiers, e.Key);
            if (chord != null && DispatchKeybinding(chord))
            {
                e.Handled = true;
            }
        }

        // Rebuilds the effective-keybinding model from keybindings.json. Best-effort: a missing or unreadable
        // file leaves the catalog defaults in place.
        internal void ReloadKeybindings()
        {
            try
            {
                _Keybindings = new KeybindingEditorModel(SettingsLoader.LoadKeybindings());
            }
            catch (Exception)
            {
                _Keybindings = new KeybindingEditorModel(null);
            }
        }

        // Maps a chord to its bound catalog command and runs the desktop equivalent. Returns false when the
        // chord is unbound or the command has no desktop action (for example the TUI-only mouse-capture toggle),
        // so the key press is left for other handlers. Kept in sync with the slash-command dispatcher.
        private bool DispatchKeybinding(string chord)
        {
            string? id = _Keybindings.CommandForChord(chord);
            if (id == null)
            {
                return false;
            }

            switch (id)
            {
                case "mux.quit": Close(); return true;
                case "mux.save": PersistenceController.SaveCurrentSession(); return true;
                case "mux.export": _ = PersistenceController.ExportCurrentAsync(); return true;
                case "mux.undo": _ = TurnController.UndoLastTurnAsync(); return true;
                case "mux.redo": _ = TurnController.RedoLastUndoAsync(); return true;
                case "mux.compact": _ = TurnController.CompactCurrentAsync(); return true;
                case "mux.endpoint": WindowLauncher.OpenEndpointsWindow(); return true;
                case "mux.prompts": WindowLauncher.OpenPromptsWindow(); return true;
                case "mux.mcp": WindowLauncher.OpenMcpServersWindow(); return true;
                case "mux.skills": WindowLauncher.OpenSkillsWindow(); return true;
                case "mux.effort": ModelController.OpenEffortPicker(); return true;
                case "mux.settings": WindowLauncher.OpenSettingsWindow(); return true;
                case "mux.clear": TabsController.ClearActiveConversation(); return true;
                case "mux.sidebar.toggle": LayoutBuilder.ToggleSidebarCollapse(); return true;
                case "mux.usage": WindowLauncher.OpenUsageWindow(); return true;
                case "mux.theme": ThemeController.SetThemeMode(ActiveTheme.IsDark ? ColorPaletteCatalog.LightId : ColorPaletteCatalog.DefaultId); return true;
                case "mux.theme.dark": ThemeController.SetThemeMode(ColorPaletteCatalog.DefaultId); return true;
                case "mux.theme.light": ThemeController.SetThemeMode(ColorPaletteCatalog.LightId); return true;
                case "mux.palette": ThemeController.OpenPaletteEditor(); return true;
                case "mux.menu": WindowLauncher.OpenCommandPalette(); return true;
                case "mux.help": SlashRouter.ShowHelpMenu(); return true;
                default:
                    // A bound command with no desktop action (mux.queue, mux.mouse, mux.borders, mux.tasks,
                    // mux.sessions, …). Leave the key unhandled rather than swallowing it to no effect.
                    return false;
            }
        }

        /// <summary>
        /// Load the thread list once the window is shown.
        /// </summary>
        /// <param name="e">The event data.</param>
        protected override void OnOpened(EventArgs e)
        {
            base.OnOpened(e);
            _ = PersistenceController.LoadThreadsAsync();
            PersistenceController.StartSessionsWatch();
            PersistenceController.StartStoreWatch();
            ConfigWatch.Start();

            // Land the caret in the composer immediately so the user can start typing without clicking in.
            Dispatcher.UIThread.Post(() => LayoutBuilder.Composer?.Focus(), DispatcherPriority.Input);

            // Show the About view as a brief startup splash; it closes by itself after 2.5 seconds (or on a click).
            // The first-run setup wizard (offered when there is no usable endpoint and setup has not been completed
            // or dismissed) waits for the splash so the two never stack. Deferred so both have this window as owner.
            Dispatcher.UIThread.Post(WindowLauncher.ShowStartupSplash, DispatcherPriority.Background);
        }

        // Resolve a localized string for the active locale. Called during layout builds, so a locale change
        // followed by RebuildContent() re-reads every label in the new language. Tooltips (including the long
        // help tooltips) are localized too, so the whole interface follows the selected language.
        internal string L(string key)
        {
            return Localization.Get(key);
        }

        /// <summary>
        /// Opens the About window. Used by the macOS application menu.
        /// </summary>
        public void ShowAboutWindow()
        {
            WindowLauncher.OpenAboutWindow();
        }

        /// <summary>
        /// Opens the Settings window. Used by the macOS application menu.
        /// </summary>
        public void ShowSettingsWindow()
        {
            WindowLauncher.OpenSettingsWindow();
        }

        internal async Task NewChatAsync()
        {
            try
            {
                ThreadSummary created = await ThreadService.CreateAsync(null, ModelController.SelectedEndpointName(), ModelController.SelectedModel(), CancellationToken.None);
                await TabsController.OpenThreadAsync(created.Id);
            }
            catch (Exception)
            {
                // Best-effort.
            }
        }

        internal void RebuildContent()
        {
            ActiveTheme = AppTheme.Current;
            // Tab panels belong to the old visual tree and theme; drop every tab context (cancelling any
            // in-flight turns; rare mid-turn theme/locale changes) and re-open the previously active thread.
            _RebuildReopenId = TabsController.Active?.Id;
            TabsController.ClearAllTabs();
            Background = ActiveTheme.Surface;
            Content = LayoutBuilder.BuildLayout();
            ModelController.PopulateModelPicker();
            _ = RefreshAfterRebuild();
        }

        private async Task RefreshAfterRebuild()
        {
            await PersistenceController.LoadThreadsAsync();
            if (!string.IsNullOrEmpty(_RebuildReopenId))
            {
                await TabsController.OpenThreadAsync(_RebuildReopenId!);
            }
            else
            {
                Renderer.UpdateEmptyState();
            }
        }

        internal string DisplayTitle(ThreadSummary? summary)
        {
            return summary == null ? L("main.untitled") : DisplayTitle(summary.Title);
        }

        internal string DisplayTitle(string? title)
        {
            if (string.IsNullOrWhiteSpace(title) || string.Equals(title, SessionTitleHelper.DefaultTitle, StringComparison.Ordinal))
            {
                return L("main.untitled");
            }

            return title!;
        }
    }
}
