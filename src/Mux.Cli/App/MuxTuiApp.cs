namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Conversation;
    using Mux.Core.Enums;
    using Mux.Core.Jobs;
    using Mux.Core.Llm;
    using Mux.Core.Models;
    using Mux.Core.Sessions;
    using Mux.Core.Settings;
    using Mux.Core.Skills;
    using Mux.Core.Tools;
    using Mux.Localization;
    using TUIKit;
    using TUIKit.Content;
    using TUIKit.Hosting;
    using TUIKit.Input;
    using TUIKit.Layout;
    using TUIKit.Modals;
    using TUIKit.Terminal;
    using TUIKit.Testing;
    using TUIKit.Widgets;

    /// <summary>
    /// The TUIKit-hosted interactive shell for mux. Presents a single continuous conversation: the user
    /// types a prompt and it runs, one turn at a time. Prompts entered while a turn is running are queued
    /// and serviced in order; the pending queue is shown in a strip above the composer (not echoed into the
    /// transcript until each prompt starts) and can be edited, reordered, or trimmed in a modal (Ctrl+G)
    /// that pauses processing while open. One transcript <see cref="Pane"/> holds the whole conversation; a
    /// sidebar shows the active endpoint and per-turn / session telemetry; the bottom row is a green
    /// <c>mux&gt;</c> prompt and the composer. The terminal backend is injected so the shell can be driven
    /// headlessly in tests.
    /// </summary>
    public sealed class MuxTuiApp : IDisposable, ITuiShell
    {
        #region Private-Members

        private readonly TuiApplication _App;
        private readonly TuiContext _Context;
        private readonly TuiControllers _Controllers = new TuiControllers();
        private readonly object _Sync = new object();
        private readonly CancellationTokenSource _Cts = new CancellationTokenSource();
        private readonly Pane _QueuePane = new Pane(TuiLayoutMetrics.QueueRegion);
        private readonly SidebarView _Sidebar;
        private readonly MenuBar _MenuBar;
        private readonly TimeSpan _SplashDuration;
        private readonly Mux.Core.Telemetry.PricingTable _Pricing = new Mux.Core.Telemetry.PricingTable();
        private Layout _ExpandedLayout = null!;
        private Layout _CollapsedLayout = null!;
        private Timer? _LoopTimer;
        private Mux.Core.Sessions.SessionStoreWatcher? _StoreWatcher;
        private bool _ManualCollapsed;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="MuxTuiApp"/> class.
        /// </summary>
        /// <param name="backend">The terminal backend (console for production, headless for tests). Must not be null.</param>
        /// <param name="jobManager">The job manager that runs submitted prompts. Must not be null.</param>
        /// <param name="title">A short session title shown in the sidebar.</param>
        /// <param name="approvalPolicy">The approval policy applied to runs.</param>
        /// <param name="sessionStore">Optional session store; when supplied, the session autosaves at turn boundaries and can be saved/browsed. Null disables persistence.</param>
        /// <param name="endpointName">The effective endpoint name (shown in the sidebar, recorded in sessions).</param>
        /// <param name="model">The effective model (recorded in sessions).</param>
        /// <param name="onEndpointSelected">Optional callback invoked when the user switches endpoints, so the caller can apply it to future runs. Null disables live switching.</param>
        /// <param name="onValidateModel">Optional callback invoked (in the background) after an endpoint switch to load/validate the newly selected model. Returns the load outcome so the shell can surface a notice. Null disables the model-load probe.</param>
        /// <param name="onPromptProfileSelected">Optional callback invoked when the user applies a prompt profile, so the caller can substitute placeholders and apply it to future runs. Null disables live prompt switching.</param>
        /// <param name="onSettingsChanged">Optional callback invoked when the user saves global settings, so the caller can apply the run-affecting values (iteration cap, token budget, compaction, context tuning) to future runs. Null disables live settings application; the change is still persisted.</param>
        /// <param name="onWorkingDirectoryChanged">Optional callback invoked when the user changes the working directory with <c>/cwd</c>, so the caller can point future runs' tools at the new directory and re-substitute <c>{WorkingDirectory}</c> in the system prompt. Null disables live working-directory changes.</param>
        /// <param name="showSplash">When true, opens the startup splash modal.</param>
        /// <param name="showBoundaries">When true, the shell starts with the dark-grey boundary lines drawn (toggle with <c>/borders</c>).</param>
        /// <param name="mcpRuntime">Optional MCP runtime used to show per-server connectivity in the MCP manager and to trigger a reconnect after edits. Null disables live MCP status.</param>
        /// <param name="skillRuntime">Optional skills runtime used to show skill status in the skills manager and to trigger a re-scan after edits. Null disables the skills manager.</param>
        /// <param name="initialPrompt">Optional prompt submitted as the first turn once the run loop starts. Null or whitespace submits nothing.</param>
        /// <param name="checkpointManager">Optional per-turn git checkpoint manager enabling <c>/undo</c> and <c>/redo</c>. Null disables undo/redo (for example outside a git repository).</param>
        /// <param name="pluginRegistry">Optional plugin registry supplying event hooks and custom slash commands. Null disables the plugin surface.</param>
        /// <param name="workingDirectory">The working directory used for hooks, custom commands, and session export. Null uses the process current directory.</param>
        /// <param name="usageQuery">Optional usage-telemetry query service backing the <c>/usage</c> view. Null disables it (the command reports telemetry unavailable).</param>
        /// <param name="enableFirstRunWizard">When true, the first-run setup wizard is offered on launch if no endpoint is configured and setup has not been completed. Off by default so test harnesses driving the run loop are not interrupted; the production launcher opts in.</param>
        /// <param name="splashDuration">How long the startup splash stays up before it closes by itself; any key closes it sooner. Defaults to 2.5 seconds.</param>
        /// <param name="loopScheduler">Optional scheduler for recurring prompts (<c>/loop</c>, <c>/loops</c>). Null disables loops.</param>
        /// <param name="memoryStore">Optional persistent memory store enabling <c>#</c> quick-add and <c>/memory</c>. Null disables both.</param>
        /// <param name="processRegistry">Optional registry of background processes started by the model (<c>/processes</c>). Null hides the command. The caller owns and disposes it.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="backend"/> or <paramref name="jobManager"/> is null.</exception>
        public MuxTuiApp(
            ITerminalBackend backend,
            JobManager jobManager,
            string title,
            ApprovalPolicyEnum approvalPolicy,
            SessionStore? sessionStore = null,
            string endpointName = "",
            string model = "",
            Action<EndpointConfig>? onEndpointSelected = null,
            Func<EndpointConfig, CancellationToken, Task<ModelLoadResult>>? onValidateModel = null,
            Action<PromptProfile>? onPromptProfileSelected = null,
            Action<MuxSettings>? onSettingsChanged = null,
            Action<string>? onWorkingDirectoryChanged = null,
            bool showSplash = false,
            bool showBoundaries = false,
            McpRuntime? mcpRuntime = null,
            SkillRuntime? skillRuntime = null,
            string? initialPrompt = null,
            Mux.Core.Checkpoints.CheckpointManager? checkpointManager = null,
            Mux.Core.Plugins.PluginRegistry? pluginRegistry = null,
            string? workingDirectory = null,
            Mux.Core.Telemetry.UsageQueryService? usageQuery = null,
            bool enableFirstRunWizard = false,
            LoopScheduler? loopScheduler = null,
            TimeSpan? splashDuration = null,
            Mux.Core.Processes.BackgroundProcessRegistry? processRegistry = null,
            Mux.Core.Memory.MemoryStore? memoryStore = null)
        {
            _Context = new TuiContext(
                backend ?? throw new ArgumentNullException(nameof(backend)),
                jobManager ?? throw new ArgumentNullException(nameof(jobManager)));
            CreateControllers();

            _Context.Memory = memoryStore;
            _Context.EnableFirstRunWizard = enableFirstRunWizard;
            _Context.Loops = loopScheduler;
            _Context.Processes = processRegistry;
            if (_Context.Processes != null)
            {
                _Context.Processes.Changed += (object? sender, EventArgs e) => RefreshSidebar();
            }

            _Context.CheckpointManager = checkpointManager;
            _Context.PluginRegistry = pluginRegistry;
            _Context.UsageQuery = usageQuery;
            try { _Pricing = Mux.Core.Settings.SettingsLoader.LoadPricing(); } catch (Exception) { _Pricing = new Mux.Core.Telemetry.PricingTable(); }
            _Context.HookWorkingDirectory = string.IsNullOrWhiteSpace(workingDirectory) ? Directory.GetCurrentDirectory() : workingDirectory;
            _Context.ApprovalPolicy = approvalPolicy;
            _Context.Store = sessionStore;
            _Context.ActiveSessionId = _Context.JobManager.SessionId;

            // Watch the shared session store directly, so a turn written by ANY other surface (server-driven or
            // in-process) reloads the open conversation here, independent of the WebSocket hub, which is only a
            // best-effort accelerator. This is the reliable path: every surface shares these files.
            if (_Context.Store != null)
            {
                Mux.Core.Sessions.SessionStoreWatcher watcher = new Mux.Core.Sessions.SessionStoreWatcher(_Context.Store.RootDirectory);
                watcher.Changed += id =>
                {
                    SyncDiagnostics.Log("WATCH changed id=" + id + " active=" + _Context.ActiveSessionId + " match=" + string.Equals(id, _Context.ActiveSessionId, StringComparison.Ordinal)); // i18n: ignore
                    if (string.Equals(id, _Context.ActiveSessionId, StringComparison.Ordinal))
                    {
                        _ = _Controllers.Session.ReloadMirroredSessionAsync(id);

                        // A rename on another surface (desktop, web, mobile) changes no history, so the reload above
                        // skips it; follow the pinned name into the terminal tab separately.
                        _ = _Controllers.SessionMetadata.SyncTerminalTitleFromStoreAsync(id);
                    }
                };
                watcher.Start();
                _StoreWatcher = watcher;
            }

            SyncDiagnostics.Log("TUI start store=" + (_Context.Store?.RootDirectory ?? "<null>") + " launchSession=" + _Context.JobManager.SessionId + " activeSession=" + _Context.ActiveSessionId + " watcherOn=" + (_StoreWatcher != null)); // i18n: ignore
            _Context.OnEndpointSelected = onEndpointSelected;
            _Context.OnValidateModel = onValidateModel;
            _Context.OnPromptProfileSelected = onPromptProfileSelected;
            _Context.OnSettingsChanged = onSettingsChanged;
            _Context.OnWorkingDirectoryChanged = onWorkingDirectoryChanged;
            _Context.McpRuntime = mcpRuntime;
            _Context.SkillRuntime = skillRuntime;
            _Context.InitialPrompt = string.IsNullOrWhiteSpace(initialPrompt) ? null : initialPrompt;
            _Context.EndpointName = endpointName ?? string.Empty;
            _Context.Model = model ?? string.Empty;
            _Context.EffortLabel = _Controllers.ModelSettings.InitialEffortLabel(_Context.EndpointName);
            _Context.ThinkingLabel = _Controllers.ModelSettings.InitialThinkingLabel(_Context.EndpointName);
            _Context.ShowBoundaries = showBoundaries;
            _Context.Title = string.IsNullOrWhiteSpace(title) ? "mux" : title;

            _App = new TuiApplication(backend);
            _App.CtrlCPolicy = CtrlCPolicy.DoubleTapToExit;
            _App.MouseCaptureEnabled = true; // always on by default; F12 hands the mouse back for native text selection
            _App.MouseTextSelectionEnabled = true; // click-drag selects within a pane; Ctrl+C copies the selection
            _App.TextCopied += _Controllers.Theme.OnTextCopied;
            _App.Theme = TuiThemeController.MuxTheme; // no background color; the terminal's own background shows through
            _App.AutoRenderNotifications = false;
            _App.RenderOverlay = surface =>
            {
                _Controllers.Theme.DrawBoundaries(surface);
                SeverityToastRenderer.Render(surface, _App.Notifications, _App.NowMilliseconds);
                _Controllers.Theme.ApplyPaletteFrame(surface);
            };

            BuildLayouts(1, 0);

            _Sidebar = new SidebarView(_Context.SidebarPane);

            _Context.PromptLabel.WriteLine(Text.From(TuiLayoutMetrics.PromptText).Green().Bold());

            _App.BindPane(TuiLayoutMetrics.TranscriptRegion, _Context.Conversation);
            _App.Bind("pinnedprompt", new PinnedPromptView(_Context.PinnedPrompt));
            _Context.PinnedPrompt.Background = _Context.InputSurface;
            _App.BindPane(TuiLayoutMetrics.SidebarRegion, _Context.SidebarPane);
            _App.BindPane(TuiLayoutMetrics.PromptLabelRegion, _Context.PromptLabel);
            _App.Bind(TuiLayoutMetrics.FooterRegion, new FooterView(_Context, _Controllers));
            _App.BindPane(TuiLayoutMetrics.QueueRegion, _QueuePane);
            _App.Bind(TuiLayoutMetrics.ComposerRegion, _Context.Composer);

            // Fill every pane's blank cells with the theme background so the rectangles conform to the
            // active theme (the mux default is transparent, so this is a no-op until a theme is selected).
            _Controllers.Theme.ApplyPaneBackgrounds(TuiThemeController.MuxTheme);

            TuiCommandCatalogBuilder.Register(_Context.Catalog, this, _Controllers, _Context.PluginRegistry);

            // Apply user keybinding overrides (~/.mux/keybindings.json) before wiring the surfaces so the
            // key bindings, menu, and footer all reflect the customized chords. An unparseable chord is
            // dropped rather than allowed to crash the shell.
            _Context.Catalog.ApplyOverrides(TuiCommandCatalogBuilder.LoadValidatedKeybindingOverrides());
            _Context.Catalog.ApplyTo(_App);
            _MenuBar = MenuBarBuilder.Build(_Context.Catalog);
            _Context.SlashHandler = new SlashCommandParser(_Context.Catalog).TryHandle;

            // Own input via the pre-widget KeyFilter. The composer (a focusable TextEditor) would otherwise consume
            // Enter and every Ctrl+key before they reached us, so we dispatch submits, chords, and edits ourselves
            // and forward the remaining keys to the composer. Modals and the Ctrl+C policy still run first.
            _App.KeyFilter = _Controllers.Composer.OnKeyFilter;

            // Bracketed paste delivers pasted content as one event rather than a stream of key presses, so
            // a multi-line paste (its embedded newlines and all) lands in the composer as a single block and
            // is sent as one prompt. InsertText normalizes CRLF/CR to LF. Without this, the paste event is
            // dropped and the text never appears.
            _App.PasteReceived += _Controllers.Composer.OnPaste;

            WriteHeader();
            RefreshSidebar();
            _Controllers.Completion.RefreshFooter();
            ApplyResponsiveLayout();

            // Restore the persisted theme (best-effort) so the shell opens in the user's chosen appearance.
            try
            {
                MuxSettings themeSettings = SettingsLoader.LoadSettings();
                _Controllers.Theme.RestorePersisted(themeSettings);
            }
            catch (Exception)
            {
                // Keep the default theme on any settings read failure.
            }

            if (showSplash)
            {
                // Terminal.app draws block glyphs from the font with gaps between rows; there the wordmark is drawn
                // as filled cells above the splash text instead.
                MuxBoxModal splash = Mux.Core.Branding.BlockArt.TerminalMode() == Mux.Core.Branding.BlockArtMode.Cells
                    ? new MuxBoxModal("mux", MuxBanner.SplashText(Defaults.ProductVersion), Loc.T("tui.app.pressAnyKey"), centered: true, blockArt: MuxBanner.WordmarkLines())
                    : new MuxBoxModal("mux", MuxBanner.SplashLines(Defaults.ProductVersion), Loc.T("tui.app.pressAnyKey"), centered: true);
                _SplashDuration = splashDuration ?? TimeSpan.FromSeconds(2.5);
                _Context.SplashModal = splash;
                _App.Modals.Push(splash);
            }

            // Fire session-start hooks in the background so a slow hook never delays the shell coming up.
            // Their output is posted into the transcript as it completes.
            if (_Context.PluginRegistry != null && _Context.PluginRegistry.HooksFor(Mux.Core.Plugins.HookEventEnum.SessionStart).Count > 0)
            {
                _ = _Controllers.Hooks.FireLifecycleHooksAsync(Mux.Core.Plugins.HookEventEnum.SessionStart, "{\"event\":\"session-start\"}");
            }
        }

        #endregion

        #region Public-Members

        /// <summary>
        /// The job manager backing this shell.
        /// </summary>
        public JobManager JobManager
        {
            get => _Context.JobManager;
        }

        /// <summary>
        /// The title Mux has given the terminal tab (the active session's pinned name, set with /rename), or null
        /// when the terminal shows its own title.
        /// </summary>
        public string? TerminalTitle
        {
            get => _App.TerminalTitle;
        }

        /// <summary>
        /// The current composer text.
        /// </summary>
        public string ComposerText
        {
            get => _Context.Composer.Text;
        }

        /// <summary>
        /// The text of the current mouse selection (empty when nothing is selected). Test/inspection accessor
        /// over the host's selection layer.
        /// </summary>
        public string SelectedText
        {
            get => _App.GetSelectedText();
        }

        /// <summary>
        /// Whether a mouse text selection currently exists.
        /// </summary>
        public bool HasSelection
        {
            get => _App.HasTextSelection;
        }

        /// <summary>
        /// The command catalog wired to this shell.
        /// </summary>
        public MuxCommandCatalog Catalog
        {
            get => _Context.Catalog;
        }

        /// <summary>
        /// The ids of the turn jobs run so far, in order. Each conversation turn is executed as one job.
        /// </summary>
        public IReadOnlyList<string> JobIds
        {
            get
            {
                lock (_Sync)
                {
                    return new List<string>(_Context.TurnJobIds);
                }
            }
        }

        /// <summary>
        /// The id of the currently running turn's job, or the most recently run turn's job when idle;
        /// null before the first turn.
        /// </summary>
        public string? FocusedJobId
        {
            get
            {
                lock (_Sync)
                {
                    if (_Context.ActiveJob != null)
                    {
                        return _Context.ActiveJob.Id;
                    }

                    return _Context.TurnJobIds.Count > 0 ? _Context.TurnJobIds[_Context.TurnJobIds.Count - 1] : null;
                }
            }
        }

        /// <summary>
        /// Whether a turn is currently running.
        /// </summary>
        public bool IsBusy
        {
            get
            {
                lock (_Sync)
                {
                    return _Context.TurnInFlight;
                }
            }
        }

        /// <summary>
        /// The number of prompts queued behind the running turn.
        /// </summary>
        public int QueuedCount
        {
            get
            {
                lock (_Sync)
                {
                    return _Context.PendingPrompts.Count;
                }
            }
        }

        /// <summary>
        /// The number of turns started this session.
        /// </summary>
        public int TurnCount
        {
            get
            {
                lock (_Sync)
                {
                    return _Context.TurnJobIds.Count;
                }
            }
        }

        /// <summary>
        /// Whether the sidebar is currently collapsed (manually or by the responsive width rule).
        /// </summary>
        public bool IsSidebarCollapsed
        {
            get
            {
                lock (_Sync)
                {
                    return _Context.CollapsedApplied;
                }
            }
        }

        /// <summary>
        /// The active theme's name (e.g. "mux", "Dark", "Light", "HighContrast").
        /// </summary>
        public string ThemeName
        {
            get => _App.Theme.Name;
        }

        /// <summary>
        /// Whether mouse capture is currently enabled.
        /// </summary>
        public bool IsMouseCaptureEnabled
        {
            get => _App.MouseCaptureEnabled;
        }

        /// <summary>
        /// Handler invoked for a composer submission that begins with <c>/</c>. Returns true when the
        /// input was handled as a command (so it is not submitted as a prompt).
        /// </summary>
        public Func<string, bool>? SlashHandler
        {
            get => _Context.SlashHandler;
            set => _Context.SlashHandler = value;
        }

        /// <summary>
        /// The catalog-derived menu bar (menus grouped by command category, items wired to command
        /// handlers).
        /// </summary>
        public MenuBar MenuBar
        {
            get => _MenuBar;
        }

        /// <summary>
        /// The name of the currently active endpoint (updated when the user switches).
        /// </summary>
        public string ActiveEndpointName
        {
            get
            {
                lock (_Sync)
                {
                    return _Context.EndpointName;
                }
            }
        }

        /// <summary>
        /// Whether a modal (approval, sessions, message, …) is currently active and trapping input.
        /// </summary>
        public bool IsModalActive
        {
            get => _App.Modals.IsActive;
        }

        /// <summary>
        /// The number of active modals on the stack.
        /// </summary>
        public int ModalCount
        {
            get => _App.Modals.Count;
        }

        /// <summary>
        /// The current height of the composer region in rows (grows with multi-line input). Test helper.
        /// </summary>
        public int ComposerRowCount
        {
            get
            {
                lock (_Sync)
                {
                    return _Context.ComposerHeight;
                }
            }
        }

        /// <summary>
        /// Whether queue processing is currently paused (the queue editor is open). Test helper.
        /// </summary>
        public bool IsQueuePaused
        {
            get
            {
                lock (_Sync)
                {
                    return _Context.QueuePaused;
                }
            }
        }

        /// <summary>
        /// The skill packs <c>/packs</c> installs from. Defaults to the packs embedded in mux; tests set their own.
        /// </summary>
        public Mux.Core.Skills.Packaging.SkillPackCatalog PackCatalog
        {
            get => _Controllers.SkillPacks.PackCatalog;
            set => _Controllers.SkillPacks.PackCatalog = value;
        }

        /// <summary>
        /// Whether the thinking indicator is currently shown (a turn is running and has not yet produced
        /// output). Test helper.
        /// </summary>
        public bool IsThinking
        {
            get => _Controllers.Thinking.IsThinking;
        }

        /// <summary>
        /// The thinking phrase currently displayed, or null when the indicator is hidden. Test helper.
        /// </summary>
        public string? CurrentThinkingMessage
        {
            get => _Controllers.Thinking.CurrentThinkingMessage;
        }

        /// <summary>
        /// The current turn mode (normal, auto-approve, or plan).
        /// </summary>
        public Mux.Core.Interaction.InteractionModeEnum InteractionMode
        {
            get => _Controllers.Turns.InteractionMode;
        }

        /// <summary>
        /// The active palette's id (for example <c>mux</c>, <c>midnight</c>, or a custom id).
        /// </summary>
        public string PaletteId
        {
            get => _Controllers.Theme.PaletteId;
        }

        /// <summary>
        /// The number of palettes the picker offers (built-in plus custom).
        /// </summary>
        public int PaletteCount
        {
            get => _Controllers.Theme.PaletteCount;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Starts the terminal session without entering the run loop. Used by tests that pump input and
        /// render frames manually; production callers use <see cref="RunAsync"/>.
        /// </summary>
        public void Start()
        {
            _App.Start();
        }

        /// <summary>
        /// Reads and dispatches one batch of pending input.
        /// </summary>
        public void PumpInputOnce()
        {
            _App.PumpInputOnce();
        }

        /// <summary>
        /// Composes and emits one frame.
        /// </summary>
        public void RenderOnce()
        {
            _App.RenderOnce();
        }

        /// <summary>The shell's collaborators, for tests.</summary>
        internal TuiControllers Controllers => _Controllers;

        /// <summary>
        /// A copy of the last composed frame (after the palette and caret pass), for tests.
        /// </summary>
        /// <returns>The frame, or null when nothing has rendered.</returns>
        internal CellBuffer? CaptureFrame()
        {
            return _App.CaptureFrame();
        }

        /// <summary>
        /// Requests that the run loop exit at the next opportunity.
        /// </summary>
        public void RequestStop()
        {
            _App.RequestStop();
        }

        /// <summary>
        /// Runs the interactive input and render loop until the user quits or the token is cancelled,
        /// while a background monitor keeps the layout responsive to terminal-size changes.
        /// </summary>
        /// <param name="cancellationToken">A token used to stop the loop.</param>
        /// <returns>A task that completes when the loop exits.</returns>
        public async Task RunAsync(CancellationToken cancellationToken)
        {
            using (CancellationTokenSource loopCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _Cts.Token))
            {
                Task monitor = MonitorResponsiveAsync(loopCts.Token);
                try
                {
                    // Warm the starting endpoint's model on launch, the same load/validate step an endpoint
                    // switch performs, so lazily loading backends (Ollama) are pulled into memory and hosted
                    // credentials/URLs are validated before the first turn. Runs in the background and surfaces
                    // its outcome as a notice, exactly like a switch.
                    _Controllers.Endpoints.WarmInitialModel();

                    // Submit the startup prompt (if any) before entering the loop. Runs on this thread, so it
                    // is ordered ahead of any input; the echo and thinking indicator buffer into the panes and
                    // flush on the first rendered frame, exactly as a typed prompt would.
                    _Controllers.Turns.SubmitInitialPrompt();

                    // Mirror the current conversation so runs on other surfaces sync in automatically, and follow
                    // configuration changes made anywhere (endpoints, prompts, MCP servers).
                    _Controllers.Session.StartSessionMirror(_Context.JobManager.SessionId);
                    _Controllers.ConfigWatch.Start();

                    // The splash closes by itself after a short moment; any key still closes it sooner.
                    if (_Context.SplashModal != null)
                    {
                        MuxBoxModal splash = _Context.SplashModal;
                        _ = Task.Delay(_SplashDuration, loopCts.Token).ContinueWith(
                            (Task delay) =>
                            {
                                if (delay.IsCanceled) return;
                                _App.Post(() =>
                                {
                                    // TUIKit only prunes closed modals after input, so remove it here.
                                    splash.Dismiss();
                                    _App.Modals.RemoveClosed();
                                });
                            },
                            TaskScheduler.Default);
                    }

                    // Check once a second for due loop iterations (and keep the sidebar countdown current).
                    if (_Context.Loops != null)
                    {
                        _LoopTimer = new Timer(_ => _Controllers.Loops.OnLoopTick(), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
                    }

                    // First run: with no usable endpoint and setup not yet completed, guide the user through
                    // defining an endpoint, checking connectivity, and sending a first prompt. Deferred until
                    // after the startup splash is dismissed so the wizard renders in its place, never stacked
                    // on top of it.
                    _Controllers.Wizard.StartFirstRunWizardWhenReady();

                    await _App.RunAsync(loopCts.Token).ConfigureAwait(false);
                }
                finally
                {
                    if (_Context.Mirror != null) { _ = _Context.Mirror.DisposeAsync(); }
                    loopCts.Cancel();
                    try
                    {
                        await monitor.ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                    }
                }
            }
        }

        /// <summary>
        /// Toggles the manual sidebar collapse and re-applies the responsive layout.
        /// </summary>
        public void ToggleSidebar()
        {
            lock (_Sync)
            {
                _ManualCollapsed = !_ManualCollapsed;
            }

            ApplyResponsiveLayout();
        }

        /// <summary>
        /// Applies the collapsed or expanded layout based on the manual toggle and the current terminal
        /// width. Idempotent; safe to call from the render loop or from tests after a resize.
        /// </summary>
        public void ApplyResponsiveLayout()
        {
            lock (_Sync)
            {
                bool shouldCollapse = _ManualCollapsed || _Context.Backend.Size.Width < TuiLayoutMetrics.CollapseThreshold;
                if (shouldCollapse == _Context.CollapsedApplied && _App.Layout != null)
                {
                    return;
                }

                _App.Layout = shouldCollapse ? _CollapsedLayout : _ExpandedLayout;
                _Context.CollapsedApplied = shouldCollapse;
            }
        }

        /// <summary>
        /// Writes a dim background notice, for example an MCP server connection result, into the transcript.
        /// Safe to call from a background thread; the conversation view serializes writes with the render loop,
        /// the same path the streaming agent projector uses.
        /// </summary>
        /// <param name="text">The notice text. Ignored when null or empty.</param>
        public void PostNotice(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            WriteNotice(text);
        }

        /// <summary>
        /// The number of loops a session save would persist right now, or -1 when this shell has no loop scheduler.
        /// </summary>
        /// <returns>The loop count, or -1.</returns>
        public int SnapshotLoops()
        {
            List<LoopDefinition>? loops = _Controllers.Session.BuildSnapshot().Loops;
            return loops == null ? -1 : loops.Count;
        }

        /// <summary>
        /// Returns a plain-text snapshot of the conversation transcript. Test helper.
        /// </summary>
        /// <returns>The committed transcript lines without styling.</returns>
        public IReadOnlyList<string> TranscriptSnapshot()
        {
            lock (_Sync)
            {
                return _Context.Conversation.SnapshotPlainLines();
            }
        }

        /// <summary>
        /// Returns a plain-text snapshot of the sidebar lines. Test helper.
        /// </summary>
        /// <returns>The committed sidebar lines without styling.</returns>
        public IReadOnlyList<string> SidebarSnapshot()
        {
            return _Context.SidebarPane.SnapshotPlainLines();
        }

        /// <summary>
        /// Returns a plain-text snapshot of the footer lines. Test helper.
        /// </summary>
        /// <returns>The committed footer lines without styling.</returns>
        public IReadOnlyList<string> FooterSnapshot()
        {
            return _Context.Footer.SnapshotPlainLines();
        }

        /// <summary>
        /// Returns a plain-text snapshot of the queue strip above the composer. Test helper.
        /// </summary>
        /// <returns>The committed queue-strip lines without styling.</returns>
        public IReadOnlyList<string> QueueStripSnapshot()
        {
            return _QueuePane.SnapshotPlainLines();
        }

        /// <summary>
        /// Renders a single region's widget into a fresh cell buffer of the given size and returns its
        /// text grid (via TUIKit's own render path). Deterministic golden-snapshot helper for tests.
        /// Unknown region ids or non-positive dimensions return an empty string.
        /// </summary>
        /// <param name="regionId">One of the shell region ids (transcript/sidebar/composer/footer).</param>
        /// <param name="width">The capture width in cells.</param>
        /// <param name="height">The capture height in cells.</param>
        /// <returns>The rendered grid as newline-separated rows.</returns>
        public string RenderRegion(string regionId, int width, int height)
        {
            if (width <= 0 || height <= 0)
            {
                return string.Empty;
            }

            IWidget? widget = regionId switch
            {
                TuiLayoutMetrics.TranscriptRegion => _Context.Conversation,
                "pinnedprompt" => _Context.PromptPinned ? new PinnedPromptView(_Context.PinnedPrompt) : null,
                TuiLayoutMetrics.SidebarRegion => _Context.SidebarPane,
                TuiLayoutMetrics.FooterRegion => new FooterView(_Context, _Controllers),
                TuiLayoutMetrics.ComposerRegion => _Context.Composer,
                _ => (IWidget?)null
            };

            return widget == null ? string.Empty : Snapshot.RenderWidget(widget, width, height);
        }

        /// <summary>
        /// Fires the earliest due loop iteration now if the shell is idle. The run loop does this once a second;
        /// tests call it directly to drive loops deterministically.
        /// </summary>
        public void TickLoops()
        {
            _Controllers.Loops.TickLoops();
        }

        /// <summary>
        /// Builds a snapshot of the current session (turn jobs, histories, prompt history, metadata).
        /// </summary>
        /// <returns>The session snapshot.</returns>
        public SessionSnapshot BuildSnapshot()
        {
            return _Controllers.Session.BuildSnapshot();
        }

        /// <summary>
        /// Seeds labels/tags supplied at launch (<c>mux --label &lt;text&gt; --tag &lt;key:value&gt;</c>). They are
        /// applied to the session once, on the first snapshot persisted.
        /// </summary>
        /// <param name="labels">Normalized labels to seed, or null.</param>
        /// <param name="tags">Normalized tags to seed, or null.</param>
        public void SeedLaunchMetadata(IEnumerable<string>? labels, IEnumerable<Mux.Core.Sessions.SessionTag>? tags)
        {
            _Controllers.Session.SeedLaunchMetadata(labels, tags);
        }

        /// <summary>
        /// Saves the current session to the injected store. No-op when no store was supplied.
        /// </summary>
        /// <returns>A task that completes when the save finishes.</returns>
        public Task SaveSessionAsync()
        {
            return _Controllers.Session.SaveSessionAsync();
        }

        /// <summary>
        /// Replays a resumed session into the single conversation transcript and rebuilds the prompt and
        /// conversation history. Nothing is auto-run.
        /// </summary>
        /// <param name="resume">The resumed session state. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="resume"/> is null.</exception>
        public void RestoreSession(SessionResumeResult resume)
        {
            _Controllers.Session.RestoreSession(resume);
        }

        /// <summary>
        /// Presents a tool-approval modal and resolves to a response string understood by the agent
        /// loop's approval mapping (<see cref="Mux.Core.Approvals.ApprovalResponseParser"/>): approve once, deny,
        /// always this session, or always for the tool or a pattern (saved as a rule). Intended to be used as the engine's <c>PromptUserFunc</c>; it runs
        /// on the engine's worker thread and blocks that tool call until the user answers on the UI
        /// thread. Escaping the modal, or app shutdown, denies.
        /// </summary>
        /// <param name="toolCall">The tool call awaiting approval.</param>
        /// <param name="seconds">Resolved auto-approval countdown; zero disables.</param>
        /// <param name="cancellationToken">Turn cancellation.</param>
        /// <returns>The approval response string.</returns>
        public Task<string> RequestApprovalAsync(ToolCall toolCall, int seconds = 0, CancellationToken cancellationToken = default)
        {
            return _Controllers.Turns.RequestApprovalAsync(toolCall, seconds, cancellationToken);
        }

        /// <summary>
        /// Awaits all in-flight turn projections, including turns dequeued while draining. Test helper
        /// that makes projected transcript content deterministic before asserting.
        /// </summary>
        /// <returns>A task that completes when the conversation is idle and no projections remain.</returns>
        public Task DrainProjectorsAsync()
        {
            return _Controllers.Turns.DrainProjectorsAsync();
        }

        /// <summary>
        /// Cycles the turn mode: normal, auto-approve, plan, and back (Shift+Tab).
        /// </summary>
        public void CycleInteractionMode()
        {
            _Controllers.Turns.CycleInteractionMode();
        }

        /// <summary>
        /// Sets the turn mode for the next turns and announces it.
        /// </summary>
        /// <param name="mode">The mode.</param>
        public void SetInteractionMode(Mux.Core.Interaction.InteractionModeEnum mode)
        {
            _Controllers.Turns.SetInteractionMode(mode);
        }

        /// <summary>
        /// Shows an <c>ask_user</c> question: the options, plus "Other" for a typed answer. Escape dismisses it.
        /// </summary>
        /// <param name="request">The question. Must not be null.</param>
        /// <param name="cancellationToken">Closes the question when cancelled.</param>
        /// <returns>The answer.</returns>
        public Task<Mux.Core.Interaction.AskUserResponse> AskUserAsync(Mux.Core.Interaction.AskUserRequest request, CancellationToken cancellationToken)
        {
            return _Controllers.Turns.AskUserAsync(request, cancellationToken);
        }

        /// <summary>
        /// Shows a plan presented with <c>exit_plan</c> and asks the user to approve it (with or without auto-accept)
        /// or keep planning with feedback. An approval is carried out after the current turn ends.
        /// </summary>
        /// <param name="proposal">The plan. Must not be null.</param>
        /// <param name="cancellationToken">Closes the review when cancelled.</param>
        /// <returns>The review.</returns>
        public Task<Mux.Core.Interaction.PlanReview> ReviewPlanAsync(Mux.Core.Interaction.PlanProposal proposal, CancellationToken cancellationToken)
        {
            return _Controllers.Turns.ReviewPlanAsync(proposal, cancellationToken);
        }

        /// <summary>
        /// Opens a modal reasoning-effort selector for the active endpoint. The chosen level is persisted to
        /// endpoints.json and applied to the running session so the next turn uses it.
        /// </summary>
        public void OpenEffortSelector()
        {
            _Controllers.ModelSettings.OpenEffortSelector();
        }

        /// <summary>
        /// Opens the global settings editor. The current <see cref="MuxSettings"/> are loaded fresh from
        /// disk, edited in the modal, then persisted to <c>settings.json</c> and applied to the running
        /// session (via the settings-changed callback) so the run-affecting values take effect on the next
        /// turn. Per-model overrides continue to live in the endpoint editor, not here.
        /// </summary>
        public void OpenSettingsModal()
        {
            _Controllers.ModelSettings.OpenSettingsModal();
        }

        /// <summary>
        /// Toggles whether the model's reasoning ("thinking") is displayed for the active endpoint,
        /// persists the choice to endpoints.json, and applies it to the running session.
        /// </summary>
        public void ToggleThinking()
        {
            _Controllers.ModelSettings.ToggleThinking();
        }

        /// <summary>
        /// Opens the color palette picker: every built-in and custom palette (the active one marked), then
        /// actions to create, edit, or delete a custom palette and to toggle the caret blink. The chosen palette
        /// is applied to the whole UI via <see cref="ApplyTheme"/> and saved as the shared <c>colorPalette</c>,
        /// so the desktop app and web dashboard open in it too.
        /// </summary>
        public void OpenThemeSelector()
        {
            _Controllers.Theme.OpenThemeSelector();
        }

        /// <summary>
        /// Turns the caret blink on or off and saves the choice (<c>cursorBlink</c> in settings.json).
        /// </summary>
        public void ToggleCursorBlink()
        {
            _Controllers.Theme.ToggleCursorBlink();
        }

        /// <summary>
        /// Applies the palette at the given index to the application and to every bound pane. The mux default
        /// (index 0) keeps the terminal's background; every other palette paints the screen, the prompt
        /// rectangle, and the caret in its own colors. The index wraps.
        /// </summary>
        /// <param name="index">The index into the palette list; wraps if out of range.</param>
        public void ApplyTheme(int index)
        {
            _Controllers.Theme.ApplyTheme(index);
        }

        /// <summary>
        /// Applies a palette by id (any built-in or custom palette) or by a legacy theme name (<c>dark</c>,
        /// <c>light</c>, <c>highcontrast</c>) and, when requested, saves it as the shared <c>colorPalette</c>.
        /// </summary>
        /// <param name="name">The palette id or legacy theme name; unknown names fall back to the mux default.</param>
        /// <param name="persist">True to save the choice to settings.json.</param>
        public void ApplyThemeByName(string name, bool persist)
        {
            _Controllers.Theme.ApplyThemeByName(name, persist);
        }

        /// <summary>
        /// Advances to the next palette. Retained for programmatic and test use; the interactive surface is
        /// the modal picker (<see cref="OpenThemeSelector"/>).
        /// </summary>
        public void CycleTheme()
        {
            _Controllers.Theme.CycleTheme();
        }

        /// <summary>
        /// Toggles terminal mouse capture.
        /// </summary>
        public void ToggleMouseCapture()
        {
            _Controllers.Theme.ToggleMouseCapture();
        }

        /// <summary>
        /// Toggles the dark-grey boundary lines on or off, rebuilds the layout so the rules get (or give
        /// back) their reserved rows, and persists the choice to <c>settings.json</c>.
        /// </summary>
        public void ToggleBoundaries()
        {
            _Controllers.Theme.ToggleBoundaries();
        }

        /// <summary>
        /// Opens the first-run setup wizard on demand (the <c>/setup</c> command). Guides the user through
        /// defining an endpoint, checking connectivity, and sending a first prompt. Safe to call at any time.
        /// </summary>
        public void OpenSetupWizard()
        {
            _Controllers.Wizard.OpenSetupWizard();
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            if (_Context.Disposed) return;
            _Context.Disposed = true;

            _Controllers.Thinking.StopThinking();

            try
            {
                _Cts.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }

            try { _StoreWatcher?.Dispose(); } catch (Exception) { }
            _Controllers.ConfigWatch.Dispose();
            try { _LoopTimer?.Dispose(); } catch (Exception) { }
            _App.KeyFilter = null;
            _App.Stop();
            _App.Dispose();
            _Cts.Dispose();
            _Context.SaveGate.Dispose();
        }

        #endregion

        #region ITuiShell

        /// <inheritdoc/>
        TuiApplication ITuiShell.App => _App;

        /// <inheritdoc/>
        object ITuiShell.Sync => _Sync;

        /// <inheritdoc/>
        CancellationToken ITuiShell.ShutdownToken => _Cts.Token;

        /// <inheritdoc/>
        void ITuiShell.WriteNotice(string text) => WriteNotice(text);

        /// <inheritdoc/>
        void ITuiShell.WriteHeader() => WriteHeader();

        /// <inheritdoc/>
        void ITuiShell.RefreshSidebar() => RefreshSidebar();

        /// <inheritdoc/>
        void ITuiShell.RefreshFooter() => _Controllers.Completion.RefreshFooter();

        /// <inheritdoc/>
        void ITuiShell.RebuildLayoutNoLock() => RebuildLayoutNoLock();

        /// <inheritdoc/>
        void ITuiShell.RefreshComposerLayout() => RefreshComposerLayout();

        /// <inheritdoc/>
        void ITuiShell.UpdateQueueStrip() => UpdateQueueStrip();

        /// <inheritdoc/>
        void ITuiShell.OpenCommandMenu() => OpenCommandMenu();

        /// <inheritdoc/>
        void ITuiShell.RequestQuit() => RequestQuit();

        #endregion

        #region Private-Methods

        private void CreateControllers()
        {
            _Controllers.ModelSettings = new TuiModelSettingsController(this, _Context, _Controllers);
            _Controllers.Theme = new TuiThemeController(this, _Context, _Controllers);
            _Controllers.Turns = new TuiTurnRunner(this, _Context, _Controllers);
            _Controllers.Thinking = new TuiThinkingIndicator(_Context);
            _Controllers.Session = new TuiSessionController(this, _Context, _Controllers);
            _Controllers.SessionMetadata = new TuiSessionMetadataCommands(this, _Context, _Controllers);
            _Controllers.SessionBrowser = new TuiSessionBrowser(this, _Context, _Controllers);
            _Controllers.Composer = new TuiComposerController(this, _Context, _Controllers);
            _Controllers.Completion = new TuiCompletionController(this, _Context, _Controllers);
            _Controllers.Memory = new TuiMemoryCommands(this, _Context);
            _Controllers.Hooks = new TuiPluginHooks(this, _Context);
            _Controllers.Endpoints = new TuiEndpointController(this, _Context, _Controllers);
            _Controllers.Wizard = new TuiFirstRunWizard(this, _Context, _Controllers);
            _Controllers.Mcp = new TuiMcpController(this, _Context);
            _Controllers.Skills = new TuiSkillsController(this, _Context, _Controllers);
            _Controllers.SkillPacks = new TuiSkillPacksController(this, _Context);
            _Controllers.Loops = new TuiLoopsController(this, _Context, _Controllers);
            _Controllers.Cloud = new TuiCloudCommands(this);
            _Controllers.Processes = new TuiProcessesController(this, _Context);
            _Controllers.Usage = new TuiUsageView(this, _Context);
            _Controllers.ConfigWatch = new TuiConfigWatch(this, _Context, _Controllers);
        }

        private void BuildLayouts(int composerHeight, int queueHeight)
        {
            int promptWidth = TuiLayoutMetrics.PromptText.Length;

            // Bottom rows, from the bottom up: composer (composerHeight) · footer (2 rows: a blank spacer
            // above the hint so the transcript never butts into the prompt area) · queue strip (queueHeight,
            // zero when empty). The transcript fills whatever remains above them. When boundary lines are on,
            // one empty row is reserved above the composer (the input rule) and one above the queue strip
            // (the queue rule); those rows carry no pane content and are painted by DrawBoundaries.
            const int footerHeight = 2;
            int inputBoundary = _Context.ShowBoundaries ? 1 : 0;
            int queueBoundary = (_Context.ShowBoundaries && queueHeight > 0) ? 1 : 0;
            int reserve = composerHeight + inputBoundary + footerHeight + queueHeight + queueBoundary;
            int footerOffset = composerHeight + inputBoundary;
            int queueOffset = footerOffset + footerHeight;

            LayoutBuilder expanded = Layout.Create()
                .Add(TuiLayoutMetrics.TranscriptRegion, r => r.FillWidth(0, TuiLayoutMetrics.SidebarWidth + TuiLayoutMetrics.SidebarGap).FillHeight(_Context.PromptPinned ? 1 : 0, reserve).WithPadding(0))
                .Add(TuiLayoutMetrics.SidebarRegion, r => r.RightAnchored(0, TuiLayoutMetrics.SidebarWidth).FillHeight(0, reserve).WithPadding(0))
                .Add(TuiLayoutMetrics.FooterRegion, r => r.FillWidth().BottomAnchored(footerOffset, footerHeight).WithPadding(0))
                .Add(TuiLayoutMetrics.PromptLabelRegion, r => r.LeftAnchored(0, promptWidth).BottomAnchored(0, composerHeight).Background(_Context.InputSurface.Background).WithPadding(0))
                .Add(TuiLayoutMetrics.ComposerRegion, r => r.FillWidth(promptWidth, 0).BottomAnchored(0, composerHeight).WithPadding(0));
            if (queueHeight > 0)
            {
                expanded.Add(TuiLayoutMetrics.QueueRegion, r => r.FillWidth(0, TuiLayoutMetrics.SidebarWidth + TuiLayoutMetrics.SidebarGap).BottomAnchored(queueOffset, queueHeight).WithPadding(0));
            }

            if (_Context.PromptPinned) expanded.Add("pinnedprompt", r => r.FillWidth(0, TuiLayoutMetrics.SidebarWidth + TuiLayoutMetrics.SidebarGap).TopAnchored(0, 1).Background(_Context.InputSurface.Background).WithPadding(0));
            _ExpandedLayout = expanded.Build();

            LayoutBuilder collapsed = Layout.Create()
                .Add(TuiLayoutMetrics.TranscriptRegion, r => r.FillWidth().FillHeight(_Context.PromptPinned ? 1 : 0, reserve).WithPadding(0))
                .Add(TuiLayoutMetrics.FooterRegion, r => r.FillWidth().BottomAnchored(footerOffset, footerHeight).WithPadding(0))
                .Add(TuiLayoutMetrics.PromptLabelRegion, r => r.LeftAnchored(0, promptWidth).BottomAnchored(0, composerHeight).Background(_Context.InputSurface.Background).WithPadding(0))
                .Add(TuiLayoutMetrics.ComposerRegion, r => r.FillWidth(promptWidth, 0).BottomAnchored(0, composerHeight).WithPadding(0));
            if (queueHeight > 0)
            {
                collapsed.Add(TuiLayoutMetrics.QueueRegion, r => r.FillWidth().BottomAnchored(queueOffset, queueHeight).WithPadding(0));
            }

            if (_Context.PromptPinned) collapsed.Add("pinnedprompt", r => r.FillWidth().TopAnchored(0, 1).Background(_Context.InputSurface.Background).WithPadding(0));
            _CollapsedLayout = collapsed.Build();
        }

        private async Task MonitorResponsiveAsync(CancellationToken cancellationToken)
        {
            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    ApplyResponsiveLayout();
                    await Task.Delay(150, cancellationToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
            }
        }

        // Renders the pending-prompt strip above the composer and resizes it to fit, so an empty queue
        // takes no space and a growing queue pushes the transcript up. Called whenever the queue changes.
        private void UpdateQueueStrip()
        {
            List<string> queued;
            bool paused;
            lock (_Sync)
            {
                queued = new List<string>(_Context.PendingPrompts);
                paused = _Context.QueuePaused;

                // Rows: a blank spacer, the header, then one row per queued prompt (capped).
                int desired = queued.Count == 0 ? 0 : Math.Min(queued.Count + 2, TuiLayoutMetrics.MaxQueueStripRows);
                if (desired != _Context.QueueHeight)
                {
                    _Context.QueueHeight = desired;
                    RebuildLayoutNoLock();
                }
            }

            RenderQueueStrip(queued, paused);
        }

        // Grows or shrinks the composer to fit its current line count (up to a cap), so Ctrl+J newlines are
        // visible as they are typed. Called after any composer edit; rebuilds the layout only on a change.
        private void RefreshComposerLayout()
        {
            _Controllers.Theme.NoteComposerInput(_App.NowMilliseconds);
            _Controllers.Completion.UpdateSlashSuggestions();
            _Controllers.Completion.UpdateMentionSuggestions();

            int desired = Math.Clamp(_Controllers.Composer.ComposerLineCount(), 1, TuiLayoutMetrics.MaxComposerRows);
            lock (_Sync)
            {
                if (desired == _Context.ComposerHeight)
                {
                    return;
                }

                _Context.ComposerHeight = desired;
                RebuildLayoutNoLock();
            }
        }

        // Rebuilds both layout variants from the current composer/queue heights and re-applies the active
        // one. Caller must hold _Sync.
        private void RebuildLayoutNoLock()
        {
            BuildLayouts(_Context.ComposerHeight, _Context.QueueHeight);
            bool collapse = _ManualCollapsed || _Context.Backend.Size.Width < TuiLayoutMetrics.CollapseThreshold;
            _App.Layout = collapse ? _CollapsedLayout : _ExpandedLayout;
            _Context.CollapsedApplied = collapse;
        }

        private void RenderQueueStrip(List<string> queued, bool paused)
        {
            _QueuePane.Clear();
            if (queued.Count == 0)
            {
                return;
            }

            // A blank spacer above the header so the transcript never butts into the queue strip.
            _QueuePane.WriteLine(Text.From(string.Empty));

            _QueuePane.WriteLine(Text.From(Loc.Plural("tui.queue.stripHeader", queued.Count, Loc.T(paused ? "tui.queue.stripPaused" : "tui.queue.stripEditHint"))).Yellow().Bold());

            // A spacer row and a header row, then up to MaxQueueStripRows-2 prompt rows; the last row
            // summarizes any excess.
            int promptRows = TuiLayoutMetrics.MaxQueueStripRows - 2;
            if (queued.Count <= promptRows)
            {
                for (int i = 0; i < queued.Count; i++)
                {
                    _QueuePane.WriteLine(Text.From($"  {i + 1}. {TuiPresentation.PromptPreview(queued[i])}").Dim());
                }

                return;
            }

            for (int i = 0; i < promptRows - 1; i++)
            {
                _QueuePane.WriteLine(Text.From($"  {i + 1}. {TuiPresentation.PromptPreview(queued[i])}").Dim());
            }

            _QueuePane.WriteLine(Text.From(Loc.Plural("tui.queue.stripMore", queued.Count - (promptRows - 1))).Dim());
        }

        private void WriteNotice(string text)
        {
            // Multi-line notices (for example MCP connection diagnostics) are written one line at a time so each
            // detail line renders on its own row.
            string[] lines = (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            foreach (string line in lines)
            {
                _Context.Conversation.WriteLine(Text.From(line).Dim());
            }
        }

        private void OpenCommandMenu()
        {
            List<CommandDescriptor> commands = new List<CommandDescriptor>();
            List<IReadOnlyList<string>> rows = new List<IReadOnlyList<string>>();
            foreach (CommandDescriptor descriptor in _Context.Catalog.Commands)
            {
                // The menu-openers (F1 / help) would just reopen the menu from within itself, so omit them.
                if (string.Equals(descriptor.Id, "mux.menu", StringComparison.Ordinal)
                    || string.Equals(descriptor.Id, "mux.help", StringComparison.Ordinal))
                {
                    continue;
                }

                commands.Add(descriptor);
                string chord = string.IsNullOrEmpty(descriptor.Chord) ? string.Empty : descriptor.Chord;
                string alias = descriptor.SlashAliases.Count > 0
                    ? "/" + string.Join(" /", descriptor.SlashAliases)
                    : string.Empty;
                rows.Add(new[] { descriptor.Title, chord, alias });
            }

            if (commands.Count == 0)
            {
                return;
            }

            // Align the title / chord / slash columns each on a single vertical axis across every row.
            IReadOnlyList<string> labels = ColumnFormatter.Format(rows, 2);

            // Size the modal to the widest formatted row so the aligned title / chord / slash columns are
            // never clipped (long command titles used to overrun a fixed width). The modal clamps this down
            // to the terminal width when it renders, so an over-wide value is safe on a narrow terminal.
            int commandMenuWidth = 46;
            foreach (string label in labels)
            {
                if (label.Length > commandMenuWidth)
                {
                    commandMenuWidth = label.Length;
                }
            }

            commandMenuWidth += 2; // a little breathing room inside the box
            WideSelectModal modal = new WideSelectModal(Loc.T("tui.app.commandMenuTitle"), labels, commandMenuWidth);
            _App.Modals.Push(modal);
            _ = ResolveCommandMenuAsync(modal, commands);
        }

        private async Task ResolveCommandMenuAsync(WideSelectModal modal, List<CommandDescriptor> commands)
        {
            object? result = await modal.Completion.ConfigureAwait(false);
            int index = result is int value ? value : -1;
            if (index >= 0 && index < commands.Count)
            {
                commands[index].Handler();
            }
        }

        private void RequestQuit()
        {
            MessageModal modal = new MessageModal(
                string.Empty,
                TuiPresentation.CenterMessage(Loc.T("tui.app.exitConfirm")),
                new List<string> { Loc.T("tui.app.exit"), Loc.T("tui.app.cancel") });
            _App.Modals.Push(modal);
            _ = ResolveQuitAsync(modal);
        }

        private async Task ResolveQuitAsync(MessageModal modal)
        {
            object? result = await modal.Completion.ConfigureAwait(false);
            if (result is int index && index == 0)
            {
                _App.RequestStop();
            }
        }

        private void RefreshSidebar()
        {
            string model;
            string effortLabel;
            string thinkingLabel;
            ConversationStats stats;
            lock (_Sync)
            {
                model = _Context.Model;
                effortLabel = _Context.EffortLabel;
                thinkingLabel = _Context.ThinkingLabel;
                stats = CloneStatsNoLock();
            }

            _Sidebar.EffortLabel = effortLabel;
            _Sidebar.ThinkingLabel = thinkingLabel;
            _Sidebar.LoopLines = _Controllers.Loops.BuildLoopLines();
            _Sidebar.ProcessLines = _Controllers.Processes.BuildProcessLines();
            _Sidebar.Refresh(model, stats);
        }

        private ConversationStats CloneStatsNoLock()
        {
            Job? planJob = _Context.ActiveJob ?? _Context.JobManager.FocusedJob;
            int taskTotal = 0;
            int taskCompleted = 0;
            if (planJob != null)
            {
                Mux.Core.Tasks.TaskPlan plan = planJob.TaskPlan;
                taskTotal = plan.TotalCount;
                taskCompleted = plan.CompletedCount;
            }

            ConversationStats stats = _Context.StatsAggregator.Snapshot(taskTotal, taskCompleted, _Pricing, _Context.Model);
            stats.Busy = _Context.TurnInFlight;
            stats.Queued = _Context.PendingPrompts.Count;
            stats.Steering = _Context.ActiveJob?.Steering.PendingCount ?? 0;
            return stats;
        }

        private void WriteHeader()
        {
            _Context.Conversation.WriteLine(Text.From("mux v" + Defaults.ProductVersion).Cyan().Bold()); // i18n: ignore
            _Context.Conversation.WriteLine(Text.From(Mux.Core.Utility.WelcomeQuips.Next()).Green().Bold());
        }

        #endregion
    }
}
