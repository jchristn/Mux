namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Enums;
    using Mux.Core.Jobs;
    using Mux.Core.Llm;
    using Mux.Core.Models;
    using Mux.Core.Sessions;
    using Mux.Core.Settings;
    using Mux.Core.Skills;
    using Mux.Core.Tools;
    using TUIKit;
    using TUIKit.Content;
    using TUIKit.Hosting;
    using TUIKit.Terminal;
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
        private readonly TuiLayoutController _Layout;
        private readonly TuiQueueStrip _QueueStrip;
        private readonly TuiCommandMenu _CommandMenu;
        private readonly TuiRunLoop _RunLoop;
        private readonly TuiSessionStoreWatch _StoreWatch;
        private readonly TuiShellInspector _Inspector;
        private readonly TuiSidebarController _Sidebar;
        private readonly MenuBar _MenuBar;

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
            _Controllers.CreateAll(this, _Context);
            _Layout = new TuiLayoutController(this, _Context, _Controllers);
            _QueueStrip = new TuiQueueStrip(this, _Context);
            _CommandMenu = new TuiCommandMenu(this, _Context);
            _RunLoop = new TuiRunLoop(this, _Context, _Controllers, _Layout);
            _StoreWatch = new TuiSessionStoreWatch(_Context, _Controllers);
            _Inspector = new TuiShellInspector(this, _Context, _Controllers);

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
            Mux.Core.Telemetry.PricingTable pricing;
            try { pricing = Mux.Core.Settings.SettingsLoader.LoadPricing(); } catch (Exception) { pricing = new Mux.Core.Telemetry.PricingTable(); }
            _Context.HookWorkingDirectory = string.IsNullOrWhiteSpace(workingDirectory) ? Directory.GetCurrentDirectory() : workingDirectory;
            _Context.ApprovalPolicy = approvalPolicy;
            _Context.Store = sessionStore;
            _Context.ActiveSessionId = _Context.JobManager.SessionId;

            _StoreWatch.Start();

            SyncDiagnostics.Log("TUI start store=" + (_Context.Store?.RootDirectory ?? "<null>") + " launchSession=" + _Context.JobManager.SessionId + " activeSession=" + _Context.ActiveSessionId + " watcherOn=" + _StoreWatch.IsWatching); // i18n: ignore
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

            _App = TuiAppAssembly.CreateApplication(backend, _Controllers);

            _Layout.BuildLayouts(1, 0);
            _Sidebar = new TuiSidebarController(this, _Context, _Controllers, pricing);

            TuiAppAssembly.BindRegions(_App, _Context, _Controllers, _QueueStrip);

            _MenuBar = TuiAppAssembly.BindCommandsAndInput(_App, this, _Context, _Controllers);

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
                _RunLoop.ShowSplash(splashDuration);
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
        public JobManager JobManager => _Context.JobManager;

        /// <summary>
        /// The title Mux has given the terminal tab (the active session's pinned name, set with /rename), or null
        /// when the terminal shows its own title.
        /// </summary>
        public string? TerminalTitle => _App.TerminalTitle;

        /// <summary>
        /// The current composer text.
        /// </summary>
        public string ComposerText => _Context.Composer.Text;

        /// <summary>
        /// The text of the current mouse selection (empty when nothing is selected). Test/inspection accessor
        /// over the host's selection layer.
        /// </summary>
        public string SelectedText => _App.GetSelectedText();

        /// <summary>
        /// Whether a mouse text selection currently exists.
        /// </summary>
        public bool HasSelection => _App.HasTextSelection;

        /// <summary>
        /// The command catalog wired to this shell.
        /// </summary>
        public MuxCommandCatalog Catalog => _Context.Catalog;

        /// <summary>
        /// The ids of the turn jobs run so far, in order. Each conversation turn is executed as one job.
        /// </summary>
        public IReadOnlyList<string> JobIds => _Inspector.JobIds;

        /// <summary>
        /// The id of the currently running turn's job, or the most recently run turn's job when idle;
        /// null before the first turn.
        /// </summary>
        public string? FocusedJobId => _Inspector.FocusedJobId;

        /// <summary>
        /// Whether a turn is currently running.
        /// </summary>
        public bool IsBusy => _Inspector.IsBusy;

        /// <summary>
        /// The number of prompts queued behind the running turn.
        /// </summary>
        public int QueuedCount => _Inspector.QueuedCount;

        /// <summary>
        /// The number of turns started this session.
        /// </summary>
        public int TurnCount => _Inspector.TurnCount;

        /// <summary>
        /// Whether the sidebar is currently collapsed (manually or by the responsive width rule).
        /// </summary>
        public bool IsSidebarCollapsed => _Inspector.IsSidebarCollapsed;

        /// <summary>
        /// The active theme's name (e.g. "mux", "Dark", "Light", "HighContrast").
        /// </summary>
        public string ThemeName => _App.Theme.Name;

        /// <summary>
        /// Whether mouse capture is currently enabled.
        /// </summary>
        public bool IsMouseCaptureEnabled => _App.MouseCaptureEnabled;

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
        public MenuBar MenuBar => _MenuBar;

        /// <summary>
        /// The name of the currently active endpoint (updated when the user switches).
        /// </summary>
        public string ActiveEndpointName => _Inspector.ActiveEndpointName;

        /// <summary>
        /// Whether a modal (approval, sessions, message, …) is currently active and trapping input.
        /// </summary>
        public bool IsModalActive => _App.Modals.IsActive;

        /// <summary>
        /// The number of active modals on the stack.
        /// </summary>
        public int ModalCount => _App.Modals.Count;

        /// <summary>
        /// The current height of the composer region in rows (grows with multi-line input). Test helper.
        /// </summary>
        public int ComposerRowCount => _Inspector.ComposerRowCount;

        /// <summary>
        /// Whether queue processing is currently paused (the queue editor is open). Test helper.
        /// </summary>
        public bool IsQueuePaused => _Inspector.IsQueuePaused;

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
        public bool IsThinking => _Controllers.Thinking.IsThinking;

        /// <summary>
        /// The thinking phrase currently displayed, or null when the indicator is hidden. Test helper.
        /// </summary>
        public string? CurrentThinkingMessage => _Controllers.Thinking.CurrentThinkingMessage;

        /// <summary>
        /// The current turn mode (normal, auto-approve, or plan).
        /// </summary>
        public Mux.Core.Interaction.InteractionModeEnum InteractionMode => _Controllers.Turns.InteractionMode;

        /// <summary>
        /// The active palette's id (for example <c>mux</c>, <c>midnight</c>, or a custom id).
        /// </summary>
        public string PaletteId => _Controllers.Theme.PaletteId;

        /// <summary>
        /// The number of palettes the picker offers (built-in plus custom).
        /// </summary>
        public int PaletteCount => _Controllers.Theme.PaletteCount;

        #endregion

        #region Public-Methods

        /// <summary>
        /// Starts the terminal session without entering the run loop. Used by tests that pump input and
        /// render frames manually; production callers use <see cref="RunAsync"/>.
        /// </summary>
        public void Start() => _App.Start();

        /// <summary>
        /// Reads and dispatches one batch of pending input.
        /// </summary>
        public void PumpInputOnce() => _App.PumpInputOnce();

        /// <summary>
        /// Composes and emits one frame.
        /// </summary>
        public void RenderOnce() => _App.RenderOnce();

        /// <summary>The shell's collaborators, for tests.</summary>
        internal TuiControllers Controllers => _Controllers;

        /// <summary>
        /// A copy of the last composed frame (after the palette and caret pass), for tests.
        /// </summary>
        /// <returns>The frame, or null when nothing has rendered.</returns>
        internal CellBuffer? CaptureFrame() => _App.CaptureFrame();

        /// <summary>
        /// Requests that the run loop exit at the next opportunity.
        /// </summary>
        public void RequestStop() => _App.RequestStop();

        /// <summary>
        /// Runs the interactive input and render loop until the user quits or the token is cancelled,
        /// while a background monitor keeps the layout responsive to terminal-size changes.
        /// </summary>
        /// <param name="cancellationToken">A token used to stop the loop.</param>
        /// <returns>A task that completes when the loop exits.</returns>
        public Task RunAsync(CancellationToken cancellationToken) => _RunLoop.RunAsync(cancellationToken);

        /// <summary>
        /// Toggles the manual sidebar collapse and re-applies the responsive layout.
        /// </summary>
        public void ToggleSidebar() => _Layout.ToggleSidebar();

        /// <summary>
        /// Applies the collapsed or expanded layout based on the manual toggle and the current terminal
        /// width. Idempotent; safe to call from the render loop or from tests after a resize.
        /// </summary>
        public void ApplyResponsiveLayout() => _Layout.ApplyResponsiveLayout();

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
        public IReadOnlyList<string> TranscriptSnapshot() => _Inspector.TranscriptSnapshot();

        /// <summary>
        /// Returns a plain-text snapshot of the sidebar lines. Test helper.
        /// </summary>
        /// <returns>The committed sidebar lines without styling.</returns>
        public IReadOnlyList<string> SidebarSnapshot() => _Inspector.SidebarSnapshot();

        /// <summary>
        /// Returns a plain-text snapshot of the footer lines. Test helper.
        /// </summary>
        /// <returns>The committed footer lines without styling.</returns>
        public IReadOnlyList<string> FooterSnapshot() => _Inspector.FooterSnapshot();

        /// <summary>
        /// Returns a plain-text snapshot of the queue strip above the composer. Test helper.
        /// </summary>
        /// <returns>The committed queue-strip lines without styling.</returns>
        public IReadOnlyList<string> QueueStripSnapshot() => _QueueStrip.Pane.SnapshotPlainLines();

        /// <summary>
        /// Renders a single region's widget into a fresh cell buffer of the given size and returns its
        /// text grid (via TUIKit's own render path). Deterministic golden-snapshot helper for tests.
        /// Unknown region ids or non-positive dimensions return an empty string.
        /// </summary>
        /// <param name="regionId">One of the shell region ids (transcript/sidebar/composer/footer).</param>
        /// <param name="width">The capture width in cells.</param>
        /// <param name="height">The capture height in cells.</param>
        /// <returns>The rendered grid as newline-separated rows.</returns>
        public string RenderRegion(string regionId, int width, int height) => _Inspector.RenderRegion(regionId, width, height);

        /// <summary>
        /// Fires the earliest due loop iteration now if the shell is idle. The run loop does this once a second;
        /// tests call it directly to drive loops deterministically.
        /// </summary>
        public void TickLoops() => _Controllers.Loops.TickLoops();

        /// <summary>
        /// Builds a snapshot of the current session (turn jobs, histories, prompt history, metadata).
        /// </summary>
        /// <returns>The session snapshot.</returns>
        public SessionSnapshot BuildSnapshot() => _Controllers.Session.BuildSnapshot();

        /// <summary>
        /// Seeds labels/tags supplied at launch (<c>mux --label &lt;text&gt; --tag &lt;key:value&gt;</c>). They are
        /// applied to the session once, on the first snapshot persisted.
        /// </summary>
        /// <param name="labels">Normalized labels to seed, or null.</param>
        /// <param name="tags">Normalized tags to seed, or null.</param>
        public void SeedLaunchMetadata(IEnumerable<string>? labels, IEnumerable<Mux.Core.Sessions.SessionTag>? tags) => _Controllers.Session.SeedLaunchMetadata(labels, tags);

        /// <summary>
        /// Saves the current session to the injected store. No-op when no store was supplied.
        /// </summary>
        /// <returns>A task that completes when the save finishes.</returns>
        public Task SaveSessionAsync() => _Controllers.Session.SaveSessionAsync();

        /// <summary>
        /// Replays a resumed session into the single conversation transcript and rebuilds the prompt and
        /// conversation history. Nothing is auto-run.
        /// </summary>
        /// <param name="resume">The resumed session state. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="resume"/> is null.</exception>
        public void RestoreSession(SessionResumeResult resume) => _Controllers.Session.RestoreSession(resume);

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
        public Task DrainProjectorsAsync() => _Controllers.Turns.DrainProjectorsAsync();

        /// <summary>
        /// Cycles the turn mode: normal, auto-approve, plan, and back (Shift+Tab).
        /// </summary>
        public void CycleInteractionMode() => _Controllers.Turns.CycleInteractionMode();

        /// <summary>
        /// Sets the turn mode for the next turns and announces it.
        /// </summary>
        /// <param name="mode">The mode.</param>
        public void SetInteractionMode(Mux.Core.Interaction.InteractionModeEnum mode) => _Controllers.Turns.SetInteractionMode(mode);

        /// <summary>
        /// Shows an <c>ask_user</c> question: the options, plus "Other" for a typed answer. Escape dismisses it.
        /// </summary>
        /// <param name="request">The question. Must not be null.</param>
        /// <param name="cancellationToken">Closes the question when cancelled.</param>
        /// <returns>The answer.</returns>
        public Task<Mux.Core.Interaction.AskUserResponse> AskUserAsync(Mux.Core.Interaction.AskUserRequest request, CancellationToken cancellationToken) => _Controllers.Turns.AskUserAsync(request, cancellationToken);

        /// <summary>
        /// Shows a plan presented with <c>exit_plan</c> and asks the user to approve it (with or without auto-accept)
        /// or keep planning with feedback. An approval is carried out after the current turn ends.
        /// </summary>
        /// <param name="proposal">The plan. Must not be null.</param>
        /// <param name="cancellationToken">Closes the review when cancelled.</param>
        /// <returns>The review.</returns>
        public Task<Mux.Core.Interaction.PlanReview> ReviewPlanAsync(Mux.Core.Interaction.PlanProposal proposal, CancellationToken cancellationToken) => _Controllers.Turns.ReviewPlanAsync(proposal, cancellationToken);

        /// <summary>
        /// Opens a modal reasoning-effort selector for the active endpoint. The chosen level is persisted to
        /// endpoints.json and applied to the running session so the next turn uses it.
        /// </summary>
        public void OpenEffortSelector() => _Controllers.ModelSettings.OpenEffortSelector();

        /// <summary>
        /// Opens the global settings editor. The current <see cref="MuxSettings"/> are loaded fresh from
        /// disk, edited in the modal, then persisted to <c>settings.json</c> and applied to the running
        /// session (via the settings-changed callback) so the run-affecting values take effect on the next
        /// turn. Per-model overrides continue to live in the endpoint editor, not here.
        /// </summary>
        public void OpenSettingsModal() => _Controllers.ModelSettings.OpenSettingsModal();

        /// <summary>
        /// Toggles whether the model's reasoning ("thinking") is displayed for the active endpoint,
        /// persists the choice to endpoints.json, and applies it to the running session.
        /// </summary>
        public void ToggleThinking() => _Controllers.ModelSettings.ToggleThinking();

        /// <summary>
        /// Opens the color palette picker: every built-in and custom palette (the active one marked), then
        /// actions to create, edit, or delete a custom palette and to toggle the caret blink. The chosen palette
        /// is applied to the whole UI via <see cref="ApplyTheme"/> and saved as the shared <c>colorPalette</c>,
        /// so the desktop app and web dashboard open in it too.
        /// </summary>
        public void OpenThemeSelector() => _Controllers.Theme.OpenThemeSelector();

        /// <summary>
        /// Turns the caret blink on or off and saves the choice (<c>cursorBlink</c> in settings.json).
        /// </summary>
        public void ToggleCursorBlink() => _Controllers.Theme.ToggleCursorBlink();

        /// <summary>
        /// Applies the palette at the given index to the application and to every bound pane. The mux default
        /// (index 0) keeps the terminal's background; every other palette paints the screen, the prompt
        /// rectangle, and the caret in its own colors. The index wraps.
        /// </summary>
        /// <param name="index">The index into the palette list; wraps if out of range.</param>
        public void ApplyTheme(int index) => _Controllers.Theme.ApplyTheme(index);

        /// <summary>
        /// Applies a palette by id (any built-in or custom palette) or by a legacy theme name (<c>dark</c>,
        /// <c>light</c>, <c>highcontrast</c>) and, when requested, saves it as the shared <c>colorPalette</c>.
        /// </summary>
        /// <param name="name">The palette id or legacy theme name; unknown names fall back to the mux default.</param>
        /// <param name="persist">True to save the choice to settings.json.</param>
        public void ApplyThemeByName(string name, bool persist) => _Controllers.Theme.ApplyThemeByName(name, persist);

        /// <summary>
        /// Advances to the next palette. Retained for programmatic and test use; the interactive surface is
        /// the modal picker (<see cref="OpenThemeSelector"/>).
        /// </summary>
        public void CycleTheme() => _Controllers.Theme.CycleTheme();

        /// <summary>
        /// Toggles terminal mouse capture.
        /// </summary>
        public void ToggleMouseCapture() => _Controllers.Theme.ToggleMouseCapture();

        /// <summary>
        /// Toggles the dark-grey boundary lines on or off, rebuilds the layout so the rules get (or give
        /// back) their reserved rows, and persists the choice to <c>settings.json</c>.
        /// </summary>
        public void ToggleBoundaries() => _Controllers.Theme.ToggleBoundaries();

        /// <summary>
        /// Opens the first-run setup wizard on demand (the <c>/setup</c> command). Guides the user through
        /// defining an endpoint, checking connectivity, and sending a first prompt. Safe to call at any time.
        /// </summary>
        public void OpenSetupWizard() => _Controllers.Wizard.OpenSetupWizard();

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

            _StoreWatch.Dispose();
            _Controllers.ConfigWatch.Dispose();
            _RunLoop.StopLoopTimer();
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
        void ITuiShell.RebuildLayoutNoLock() => _Layout.RebuildLayoutNoLock();

        /// <inheritdoc/>
        void ITuiShell.RefreshComposerLayout() => _Layout.RefreshComposerLayout();

        /// <inheritdoc/>
        void ITuiShell.UpdateQueueStrip() => _QueueStrip.Update();

        /// <inheritdoc/>
        void ITuiShell.OpenCommandMenu() => _CommandMenu.OpenCommandMenu();

        /// <inheritdoc/>
        void ITuiShell.RequestQuit() => _CommandMenu.RequestQuit();

        #endregion

        #region Private-Methods


        private void RefreshSidebar() => _Sidebar.Refresh();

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

        private void WriteHeader()
        {
            _Context.Conversation.WriteLine(Text.From("mux v" + Defaults.ProductVersion).Cyan().Bold()); // i18n: ignore
            _Context.Conversation.WriteLine(Text.From(Mux.Core.Utility.WelcomeQuips.Next()).Green().Bold());
        }

        #endregion
    }
}
