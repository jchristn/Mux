namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Runtime.InteropServices;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Agent;
    using Mux.Core.Conversation;
    using Mux.Core.Enums;
    using Mux.Core.Jobs;
    using Mux.Core.Llm;
    using Mux.Core.Models;
    using Mux.Core.Prompting;
    using Mux.Core.Sessions;
    using Mux.Core.Settings;
    using Mux.Core.Skills;
    using Mux.Core.Theming;
    using Mux.Core.Tools;
    using Mux.Core.Utility;
    using TUIKit;
    using TUIKit.Content;
    using TUIKit.Hosting;
    using TUIKit.Input;
    using TUIKit.Layout;
    using TUIKit.Modals;
    using TUIKit.Terminal;
    using TUIKit.Testing;
    using TUIKit.Theming;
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
    public sealed class MuxTuiApp : IDisposable
    {
        #region Private-Members

        private const string TranscriptRegion = "transcript";
        private const string SidebarRegion = "sidebar";
        private const string ComposerRegion = "composer";
        private readonly Pane _PinnedPrompt = new Pane("pinnedprompt");
        private bool _HasPinnedPrompt;
        private bool _PromptPinned;
        private PaneLineHandle? _CurrentPromptLine;
        private StyledText _CurrentPromptText = StyledText.Empty;
        // A render-only marker on the current prompt prefix, normalized back to the input surface by the overlay.
        // Both follow the active palette; every background and marker used this session is remembered so prompt
        // rows written under an earlier palette are still recognized (and repainted) after a switch.
        private Color _CurrentPromptMarker = TuiPalette.MarkerFor(TuiPalette.MuxInputBackground);
        private readonly HashSet<Color> _PromptBackgrounds = new HashSet<Color>();
        private readonly HashSet<Color> _PromptMarkers = new HashSet<Color>();

        private const string PromptLabelRegion = "promptlabel";
        private const string FooterRegion = "footer";
        private const string QueueRegion = "queue";
        private const int MaxQueueStripRows = 7;
        private const int MaxComposerRows = 8;
        private const string PromptText = "> ";
        private const int SidebarWidth = 24;

        // A one-column gutter kept clear between the transcript (and queue strip) on the left and the
        // right-anchored sidebar, so the two panes never butt directly against each other. The sidebar
        // stays anchored at SidebarWidth; the left panes simply reserve this extra column on their right.
        private const int SidebarGap = 1;
        private const int CollapseThreshold = 100;

        private readonly ITerminalBackend _Backend;
        private readonly TuiApplication _App;
        private readonly JobManager _JobManager;
        private readonly ApprovalPolicyEnum _ApprovalPolicy;
        private readonly SessionStore? _Store;
        private readonly bool _EnableFirstRunWizard;
        private readonly MuxBoxModal? _SplashModal;
        private readonly TimeSpan _SplashDuration;
        private readonly Mux.Core.Telemetry.UsageQueryService? _UsageQuery;
        private List<string>? _UsageFilterLabels;
        private List<Mux.Core.Sessions.SessionTag>? _UsageFilterTags;
        private List<string>? _LaunchLabels;
        private List<Mux.Core.Sessions.SessionTag>? _LaunchTags;
        private bool _LaunchMetadataSeeded;
        private readonly Mux.Core.Telemetry.PricingTable _Pricing = new Mux.Core.Telemetry.PricingTable();
        private Mux.Core.Checkpoints.CheckpointManager? _CheckpointManager;
        private readonly Mux.Core.Plugins.PluginRegistry? _PluginRegistry;
        private readonly Mux.Core.Plugins.HookRunner _HookRunner = new Mux.Core.Plugins.HookRunner();
        private string _HookWorkingDirectory;
        private readonly Action<EndpointConfig>? _OnEndpointSelected;
        private readonly Func<EndpointConfig, CancellationToken, Task<ModelLoadResult>>? _OnValidateModel;
        private readonly Action<PromptProfile>? _OnPromptProfileSelected;
        private readonly Action<MuxSettings>? _OnSettingsChanged;
        private readonly Action<string>? _OnWorkingDirectoryChanged;
        private readonly McpRuntime? _McpRuntime;
        private readonly SkillRuntime? _SkillRuntime;
        private Mux.Core.Skills.Packaging.SkillPackCatalog? _PackCatalog;
        private string _EndpointName;
        private string _Model;
        private string _EffortLabel = string.Empty;
        private string _ThinkingLabel = string.Empty;
        private readonly string _Title;
        private readonly Pane _Conversation;
        private readonly Pane _SidebarPane;
        private readonly Pane _PromptLabel;
        private readonly Pane _Footer;
        private readonly Pane _QueuePane;
        private readonly TextEditor _Composer;
        private readonly SubmitKeyResolver _SubmitResolver = new SubmitKeyResolver();
        private readonly SidebarView _Sidebar;
        private readonly MuxCommandCatalog _Catalog;
        private Layout _ExpandedLayout = null!;
        private Layout _CollapsedLayout = null!;
        private bool _HasSubmittedPrompt;
        private readonly List<ConversationMessage> _ConversationHistory = new List<ConversationMessage>();
        private readonly List<string> _PendingPrompts = new List<string>();
        private readonly List<string> _TurnJobIds = new List<string>();
        private readonly List<Task> _ProjectorTasks = new List<Task>();
        private readonly ConversationStatsAggregator _StatsAggregator = new ConversationStatsAggregator();
        private readonly object _Sync = new object();
        private readonly SemaphoreSlim _SaveGate = new SemaphoreSlim(1, 1);
        private readonly CancellationTokenSource _Cts = new CancellationTokenSource();
        private readonly PromptHistory _PromptHistory = new PromptHistory();
        private readonly MenuBar _MenuBar;
        private Job? _ActiveJob;
        private bool _TurnInFlight;
        private Mux.Core.Context.FileMentionResolver? _MentionResolver;
        private List<string> _SlashSuggestions = new List<string>();
        private int _SlashSuggestionIndex;
        private string? _SlashDismissedText;
        private string _SlashSuggestionQuery = string.Empty;
        private List<string> _MentionSuggestions = new List<string>();
        private int _MentionIndex;
        private int _MentionTokenStart = -1;
        private int _MentionDismissedAt = -1;
        private readonly LoopScheduler? _Loops;
        private string? _SkillCategoryFilter;
        private readonly Mux.Core.Processes.BackgroundProcessRegistry? _Processes;
        private readonly Mux.Core.Memory.MemoryStore? _Memory;
        private Timer? _LoopTimer;
        private string? _ActiveLoopId;
        private Mux.Core.Interaction.InteractionModeEnum _Mode = Mux.Core.Interaction.InteractionModeEnum.Normal;
        private Mux.Core.Interaction.PlanProposal? _ApprovedPlan;
        private Mux.Core.Interaction.PlanReviewDecisionEnum _ApprovedDecision;
        private Mux.Core.Interaction.PlanProposal? _PlanToSeed;
        private int _LoopTickBusy;
        // Consumes the fabric: mirrors the current conversation so a run finishing on any other surface
        // reloads this transcript automatically. On by default.
        private Mux.Core.Runs.SessionMirrorClient? _Mirror;
        private string _MirrorSession = string.Empty;
        private Mux.Core.Sessions.SessionStoreWatcher? _StoreWatcher;
        // The session currently shown in the transcript. Distinct from the (read-only) JobManager.SessionId
        // because resuming a session from /sessions changes what is displayed without reconstructing the job
        // manager; cross-surface reload must follow the displayed session, not the one the process launched with.
        private string _ActiveSessionId = string.Empty;
        private readonly object _ThinkingSync = new object();
        private PaneLineHandle? _ThinkingHandle;
        private CancellationTokenSource? _ThinkingCts;
        private ActivityIndicator? _ThinkingIndicator;
        private bool _ThinkingActive;
        private Func<string, bool>? _SlashHandler;
        private bool _ManualCollapsed;
        private bool _CollapsedApplied;
        private bool _ShowBoundaries;
        private int _ThemeIndex;
        private bool _Disposed;

        // An optional prompt submitted as the first turn once the run loop starts, then cleared. Set from
        // the CLI --prompt option (or a bare positional prompt), which also suppresses the startup splash.
        private string? _InitialPrompt;

        // Queue processing is paused while the queue-editor modal is open, so a turn finishing mid-edit
        // does not start the next prompt out from under the user. _QueueHeight and _ComposerHeight are the
        // current row counts of the queue strip and the (multi-line) composer, tracked so the layout is
        // only rebuilt when they actually change.
        private bool _QueuePaused;
        private int _QueueHeight;
        private int _ComposerHeight = 1;

        private static readonly Theme MuxTheme = CreateTheme();

        // The palettes the theme picker offers (built-ins, then custom palettes from settings). Index 0 is the
        // mux default, which keeps the terminal's own background; every other palette paints the whole screen.
        private List<ColorPalette> _Palettes = ColorPaletteCatalog.GetAll(null);
        private ColorPalette _CaretPalette = ColorPaletteCatalog.Resolve(ColorPaletteCatalog.DefaultId, null);
        private volatile ColorPalette? _PaintedPalette;
        private volatile bool _CursorBlink = true;
        private long _LastComposerInputMs;

        // The input rectangle and submitted prompts share a lighter charcoal surface so it
        // reads as a distinct input affordance regardless of the active theme; the light-grey foreground
        // (palette 7, the mux text color) keeps typed text legible against it.
        private CellStyle _InputSurface = TuiPalette.InputSurfaceFor(null);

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
            _Memory = memoryStore;
            _EnableFirstRunWizard = enableFirstRunWizard;
            _Loops = loopScheduler;
            _Processes = processRegistry;
            if (_Processes != null)
            {
                _Processes.Changed += (object? sender, EventArgs e) => RefreshSidebar();
            }

            _CheckpointManager = checkpointManager;
            _PluginRegistry = pluginRegistry;
            _UsageQuery = usageQuery;
            try { _Pricing = Mux.Core.Settings.SettingsLoader.LoadPricing(); } catch (Exception) { _Pricing = new Mux.Core.Telemetry.PricingTable(); }
            _HookWorkingDirectory = string.IsNullOrWhiteSpace(workingDirectory) ? Directory.GetCurrentDirectory() : workingDirectory;
            _Backend = backend ?? throw new ArgumentNullException(nameof(backend));
            _JobManager = jobManager ?? throw new ArgumentNullException(nameof(jobManager));
            _ApprovalPolicy = approvalPolicy;
            _Store = sessionStore;
            _ActiveSessionId = _JobManager.SessionId;

            // Watch the shared session store directly, so a turn written by ANY other surface (server-driven or
            // in-process) reloads the open conversation here — independent of the WebSocket hub, which is only a
            // best-effort accelerator. This is the reliable path: every surface shares these files.
            if (_Store != null)
            {
                Mux.Core.Sessions.SessionStoreWatcher watcher = new Mux.Core.Sessions.SessionStoreWatcher(_Store.RootDirectory);
                watcher.Changed += id =>
                {
                    SyncDiagnostics.Log("WATCH changed id=" + id + " active=" + _ActiveSessionId + " match=" + string.Equals(id, _ActiveSessionId, StringComparison.Ordinal));
                    if (string.Equals(id, _ActiveSessionId, StringComparison.Ordinal))
                    {
                        _ = ReloadMirroredSessionAsync(id);

                        // A rename on another surface (desktop, web, mobile) changes no history, so the reload above
                        // skips it; follow the pinned name into the terminal tab separately.
                        _ = SyncTerminalTitleFromStoreAsync(id);
                    }
                };
                watcher.Start();
                _StoreWatcher = watcher;
            }

            SyncDiagnostics.Log("TUI start store=" + (_Store?.RootDirectory ?? "<null>") + " launchSession=" + _JobManager.SessionId + " activeSession=" + _ActiveSessionId + " watcherOn=" + (_StoreWatcher != null));
            _OnEndpointSelected = onEndpointSelected;
            _OnValidateModel = onValidateModel;
            _OnPromptProfileSelected = onPromptProfileSelected;
            _OnSettingsChanged = onSettingsChanged;
            _OnWorkingDirectoryChanged = onWorkingDirectoryChanged;
            _McpRuntime = mcpRuntime;
            _SkillRuntime = skillRuntime;
            _InitialPrompt = string.IsNullOrWhiteSpace(initialPrompt) ? null : initialPrompt;
            _EndpointName = endpointName ?? string.Empty;
            _Model = model ?? string.Empty;
            _EffortLabel = InitialEffortLabel(_EndpointName);
            _ThinkingLabel = InitialThinkingLabel(_EndpointName);
            _ShowBoundaries = showBoundaries;
            _Title = string.IsNullOrWhiteSpace(title) ? "mux" : title;

            _App = new TuiApplication(backend);
            _App.CtrlCPolicy = CtrlCPolicy.DoubleTapToExit;
            _App.MouseCaptureEnabled = true; // always on by default; F12 hands the mouse back for native text selection
            _App.MouseTextSelectionEnabled = true; // click-drag selects within a pane; Ctrl+C copies the selection
            _App.TextCopied += OnTextCopied;
            _App.Theme = MuxTheme; // no background color; the terminal's own background shows through
            _App.AutoRenderNotifications = false;
            _App.RenderOverlay = surface =>
            {
                DrawBoundaries(surface);
                SeverityToastRenderer.Render(surface, _App.Notifications, _App.NowMilliseconds);
                ApplyPaletteFrame(surface);
            };

            BuildLayouts(1, 0);

            _Conversation = new Pane(TranscriptRegion);
            _SidebarPane = new Pane(SidebarRegion);
            _PromptLabel = new Pane(PromptLabelRegion);
            _Footer = new Pane(FooterRegion);
            _QueuePane = new Pane(QueueRegion);
            _Composer = new TextEditor { IsFocused = true, NormalStyle = _InputSurface, WordWrap = true };
            _Sidebar = new SidebarView(_SidebarPane);

            _PromptLabel.WriteLine(Text.From(PromptText).Green().Bold());

            _App.BindPane(TranscriptRegion, _Conversation);
            _App.Bind("pinnedprompt", new PinnedPromptView(_PinnedPrompt));
            _PinnedPrompt.Background = _InputSurface;
            _App.BindPane(SidebarRegion, _SidebarPane);
            _App.BindPane(PromptLabelRegion, _PromptLabel);
            _App.BindPane(FooterRegion, _Footer);
            _App.BindPane(QueueRegion, _QueuePane);
            _App.Bind(ComposerRegion, _Composer);

            // Fill every pane's blank cells with the theme background so the rectangles conform to the
            // active theme (the mux default is transparent, so this is a no-op until a theme is selected).
            ApplyPaneBackgrounds(MuxTheme);

            _Catalog = new MuxCommandCatalog();
            _Catalog.Add(new CommandDescriptor("mux.quit", "Exit", "ctrl+q", RequestQuit, "Session", new[] { "quit", "exit", "q" }));
            _Catalog.Add(new CommandDescriptor("mux.endpoint", "Endpoints / models", "ctrl+e", OpenEndpointModal, "Model", new[] { "endpoint", "endpoints", "model", "models" }));
            _Catalog.Add(new CommandDescriptor("mux.clear", "Clear transcript", "ctrl+l", ClearTranscript, "View", new[] { "clear" }));
            _Catalog.Add(new CommandDescriptor("mux.sidebar.toggle", "Toggle sidebar", "ctrl+b", ToggleSidebar, "View", new[] { "sidebar" }));
            _Catalog.Add(new CommandDescriptor("mux.save", "Save session", "ctrl+s", SaveSession, "Session", new[] { "save" }));
            _Catalog.Add(new CommandDescriptor("mux.export", "Export session", null, ExportSession, "Session", new[] { "export", "share" }));
            _Catalog.Add(new CommandDescriptor("mux.undo", "Undo last turn's changes", null, UndoLastTurn, "Session", new[] { "undo" }));
            _Catalog.Add(new CommandDescriptor("mux.redo", "Redo undone changes", null, RedoLastUndo, "Session", new[] { "redo" }));
            _Catalog.Add(new CommandDescriptor("mux.queue", "Edit queue", "ctrl+g", OpenQueueEditor, "Session", new[] { "queue", "edit queue", "pending" }));
            _Catalog.Add(new CommandDescriptor("mux.prompts", "Prompts", "ctrl+p", OpenPromptEditor, "Model", new[] { "prompts", "prompt", "system prompt" }));
            _Catalog.Add(new CommandDescriptor("mux.prompt-catalog", "Operational prompts", null, OpenPromptCatalog, "Model", new[] { "operational-prompts", "prompt-catalog", "catalog" }));
            _Catalog.Add(new CommandDescriptor("mux.mcp", "MCP servers", null, OpenMcpModal, "Model", new[] { "mcp", "mcp-servers", "mcpservers", "servers" }));
            _Catalog.Add(new CommandDescriptor("mux.skills", "Skills", null, OpenSkillsModal, "Model", new[] { "skills", "skill" }, HandleSkillsArgument));
            _Catalog.Add(new CommandDescriptor("mux.packs", "Skill packs", null, OpenPacksModal, "Model", new[] { "packs", "skill-packs" }, HandlePacksArgument));
            _Catalog.Add(new CommandDescriptor("mux.trust", "Project skill trust", null, () => HandleTrustArgument(string.Empty), "Model", new[] { "trust" }, HandleTrustArgument));
            _Catalog.Add(new CommandDescriptor("mux.plan", "Plan mode", null, () => HandlePlanArgument(string.Empty), "Session", new[] { "plan" }, HandlePlanArgument));
            _Catalog.Add(new CommandDescriptor("mux.loop", "Repeat a prompt", null, () => HandleLoopArgument(string.Empty), "Session", new[] { "loop" }, HandleLoopArgument));
            _Catalog.Add(new CommandDescriptor("mux.memory", "Memory", null, () => HandleMemoryArgument(string.Empty), "Session", new[] { "memory", "memories" }, HandleMemoryArgument));
            _Catalog.Add(new CommandDescriptor("mux.cloud", "Mux Cloud", null, () => HandleCloudArgument(string.Empty), "Session", new[] { "cloud" }, HandleCloudArgument));
            _Catalog.Add(new CommandDescriptor("mux.worktrees", "Worktrees", null, () => HandleWorktreesArgument(string.Empty), "Session", new[] { "worktrees", "worktree" }, HandleWorktreesArgument));
            _Catalog.Add(new CommandDescriptor("mux.processes", "Background processes", null, () => HandleProcessesArgument(string.Empty), "Session", new[] { "processes", "ps", "procs" }, HandleProcessesArgument));
            _Catalog.Add(new CommandDescriptor("mux.loops", "Loops", null, () => HandleLoopsArgument(string.Empty), "Session", new[] { "loops" }, HandleLoopsArgument));
            _Catalog.Add(new CommandDescriptor("mux.sessions", "Sessions", null, OpenSessionBrowser, "Session", new[] { "sessions" }));
            _Catalog.Add(new CommandDescriptor("mux.rename", "Rename session", null, () => HandleRenameArgument(string.Empty), "Session", new[] { "rename", "title" }, HandleRenameArgument));
            _Catalog.Add(new CommandDescriptor("mux.cwd", "Working directory", null, ShowWorkingDirectory, "Session", new[] { "cwd", "cd", "chdir" }, ChangeWorkingDirectory));
            _Catalog.Add(new CommandDescriptor("mux.label", "Labels", null, ShowSessionLabels, "Session", new[] { "label", "labels" }, HandleLabelArgument));
            _Catalog.Add(new CommandDescriptor("mux.tag", "Tags", null, ShowSessionTags, "Session", new[] { "tag", "tags" }, HandleTagArgument));
            _Catalog.Add(new CommandDescriptor("mux.tasks", "Tasks", null, OpenTasksModal, "View", new[] { "tasks", "task", "todo" }));
            _Catalog.Add(new CommandDescriptor("mux.usage", "Usage", null, OpenUsageView, "View", new[] { "usage", "stats", "spend" }, OpenUsageViewFiltered));
            _Catalog.Add(new CommandDescriptor("mux.effort", "Reasoning effort", null, OpenEffortSelector, "Model", new[] { "effort", "reasoning", "reasoning-effort" }));
            _Catalog.Add(new CommandDescriptor("mux.compact", "Compact conversation", null, CompactConversation, "Session", new[] { "compact", "compress", "summarize" }));
            _Catalog.Add(new CommandDescriptor("mux.settings", "Settings", null, OpenSettingsModal, "Model", new[] { "settings", "config", "preferences", "prefs" }));
            _Catalog.Add(new CommandDescriptor("mux.setup", "Setup wizard", null, OpenSetupWizard, "Model", new[] { "setup", "wizard", "onboarding", "getting-started" }));
            _Catalog.Add(new CommandDescriptor("mux.theme", "Theme", null, OpenThemeSelector, "View", new[] { "theme" }));
            _Catalog.Add(new CommandDescriptor("mux.theme.dark", "Dark mode", null, () => ApplyThemeByName("dark", persist: true), "View", new[] { "dark" }));
            _Catalog.Add(new CommandDescriptor("mux.theme.light", "Light mode", null, () => ApplyThemeByName("light", persist: true), "View", new[] { "light" }));
            _Catalog.Add(new CommandDescriptor("mux.palette", "Color palette", null, OpenThemeSelector, "View", new[] { "palette", "palettes", "colors" }));
            _Catalog.Add(new CommandDescriptor("mux.mouse", "Toggle mouse capture", "f12", ToggleMouseCapture, "View", new[] { "mouse" }));
            _Catalog.Add(new CommandDescriptor("mux.borders", "Toggle boundary lines", null, ToggleBoundaries, "View", new[] { "borders", "boundaries", "boundary", "lines" }));
            _Catalog.Add(new CommandDescriptor("mux.thinking", "Toggle thinking display", null, ToggleThinking, "View", new[] { "thinking", "think", "reasoning-display" }));
            _Catalog.Add(new CommandDescriptor("mux.menu", "Command menu", "f1", OpenCommandMenu, "Help", new[] { "menu" }));
            _Catalog.Add(new CommandDescriptor("mux.help", "Help", null, OpenCommandMenu, "Help", new[] { "help", "?" }));

            // Register user-authored custom commands (~/.mux/hooks.json) as slash commands on the same
            // catalog, so /<name> runs the external command out-of-process and surfaces its output.
            if (_PluginRegistry != null)
            {
                foreach (Mux.Core.Plugins.CustomCommandDefinition custom in _PluginRegistry.Commands)
                {
                    Mux.Core.Plugins.CustomCommandDefinition captured = custom;
                    string commandTitle = string.IsNullOrWhiteSpace(captured.Description) ? ("/" + captured.Name) : captured.Description;
                    _Catalog.Add(new CommandDescriptor(
                        "plugin." + captured.Name,
                        commandTitle,
                        null,
                        () => RunCustomCommand(captured),
                        "Plugin",
                        new[] { captured.Name }));
                }
            }

            // Apply user keybinding overrides (~/.mux/keybindings.json) before wiring the surfaces so the
            // key bindings, menu, and footer all reflect the customized chords. An unparseable chord is
            // dropped rather than allowed to crash the shell.
            _Catalog.ApplyOverrides(LoadValidatedKeybindingOverrides());
            _Catalog.ApplyTo(_App);
            _MenuBar = MenuBarBuilder.Build(_Catalog);
            _SlashHandler = new SlashCommandParser(_Catalog).TryHandle;

            // Own input via the pre-widget KeyFilter. The composer is a focusable TextEditor that would
            // otherwise consume Enter (as a newline) and every Ctrl+key (swallowing command chords) before
            // they could reach us, so we intercept here — dispatching submits, chords, and edits ourselves —
            // and forward the remaining keys to the composer. Modals and the Ctrl+C policy still run first.
            _App.KeyFilter = OnKeyFilter;

            // Bracketed paste delivers pasted content as one event rather than a stream of key presses, so
            // a multi-line paste (its embedded newlines and all) lands in the composer as a single block and
            // is sent as one prompt. InsertText normalizes CRLF/CR to LF. Without this, the paste event is
            // dropped and the text never appears.
            _App.PasteReceived += OnPaste;

            WriteHeader();
            RefreshSidebar();
            RefreshFooter();
            ApplyResponsiveLayout();

            // Restore the persisted theme (best-effort) so the shell opens in the user's chosen appearance.
            try
            {
                MuxSettings themeSettings = SettingsLoader.LoadSettings();
                _Palettes = ColorPaletteCatalog.GetAll(themeSettings.CustomPalettes);
                _CursorBlink = themeSettings.CursorBlink;
                ApplyThemeByName(ColorPaletteSettings.EffectiveTuiId(themeSettings), persist: false);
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
                    ? new MuxBoxModal("mux", MuxBanner.SplashText(Defaults.ProductVersion), "press any key to start", centered: true, blockArt: MuxBanner.WordmarkLines())
                    : new MuxBoxModal("mux", MuxBanner.SplashLines(Defaults.ProductVersion), "press any key to start", centered: true);
                _SplashDuration = splashDuration ?? TimeSpan.FromSeconds(2.5);
                _SplashModal = splash;
                _App.Modals.Push(splash);
            }

            // Fire session-start hooks in the background so a slow hook never delays the shell coming up.
            // Their output is posted into the transcript as it completes.
            if (_PluginRegistry != null && _PluginRegistry.HooksFor(Mux.Core.Plugins.HookEventEnum.SessionStart).Count > 0)
            {
                _ = FireLifecycleHooksAsync(Mux.Core.Plugins.HookEventEnum.SessionStart, "{\"event\":\"session-start\"}");
            }
        }

        #endregion

        #region Public-Members

        /// <summary>
        /// The job manager backing this shell.
        /// </summary>
        public JobManager JobManager
        {
            get => _JobManager;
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
            get => _Composer.Text;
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
            get => _Catalog;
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
                    return new List<string>(_TurnJobIds);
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
                    if (_ActiveJob != null)
                    {
                        return _ActiveJob.Id;
                    }

                    return _TurnJobIds.Count > 0 ? _TurnJobIds[_TurnJobIds.Count - 1] : null;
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
                    return _TurnInFlight;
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
                    return _PendingPrompts.Count;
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
                    return _TurnJobIds.Count;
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
                    return _CollapsedApplied;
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
            get => _SlashHandler;
            set => _SlashHandler = value;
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
                    return _EndpointName;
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
                    // Warm the starting endpoint's model on launch — the same load/validate step an endpoint
                    // switch performs — so lazily loading backends (Ollama) are pulled into memory and hosted
                    // credentials/URLs are validated before the first turn. Runs in the background and surfaces
                    // its outcome as a notice, exactly like a switch.
                    WarmInitialModel();

                    // Submit the startup prompt (if any) before entering the loop. Runs on this thread, so it
                    // is ordered ahead of any input; the echo and thinking indicator buffer into the panes and
                    // flush on the first rendered frame, exactly as a typed prompt would.
                    SubmitInitialPrompt();

                    // Mirror the current conversation so runs on other surfaces sync in automatically.
                    StartSessionMirror(_JobManager.SessionId);

                    // The splash closes by itself after a short moment; any key still closes it sooner.
                    if (_SplashModal != null)
                    {
                        MuxBoxModal splash = _SplashModal;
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
                    if (_Loops != null)
                    {
                        _LoopTimer = new Timer(_ => OnLoopTick(), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
                    }

                    // First run: with no usable endpoint and setup not yet completed, guide the user through
                    // defining an endpoint, checking connectivity, and sending a first prompt. Deferred until
                    // after the startup splash is dismissed so the wizard renders in its place, never stacked
                    // on top of it.
                    StartFirstRunWizardWhenReady();

                    await _App.RunAsync(loopCts.Token).ConfigureAwait(false);
                }
                finally
                {
                    if (_Mirror != null) { _ = _Mirror.DisposeAsync(); }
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
        /// Opens a modal reasoning-effort selector for the active endpoint. The chosen level is persisted to
        /// endpoints.json and applied to the running session so the next turn uses it.
        /// </summary>
        public void OpenEffortSelector()
        {
            EndpointConfig? active = LoadActiveEndpoint();
            ReasoningLevelEnum? current = active?.ReasoningEffort?.Level;
            int selected = TuiPresentation.EffortIndexFor(current);

            // Off sends no reasoning field; None asks the provider to turn reasoning off. Extra high and Max map
            // to the provider's highest level where it lacks them.
            string[] names = { "Off", "None", "Minimal", "Low", "Medium", "High", "Extra high", "Max" };
            List<string> labels = new List<string>();
            for (int i = 0; i < names.Length; i++)
            {
                string marker = i == selected ? "● " : "  ";
                labels.Add(marker + names[i]);
            }

            EffortSelectModal modal = new EffortSelectModal("Reasoning effort — ↑↓ then Enter to apply", labels, selected);
            _App.Modals.Push(modal);
            _ = ResolveEffortSelectorAsync(modal, active);
        }

        private async Task ResolveEffortSelectorAsync(EffortSelectModal modal, EndpointConfig? active)
        {
            object? result = await modal.Completion.ConfigureAwait(false);
            if (result is int index && index >= 0 && index <= 7)
            {
                ApplyEffort(active, index);
            }
        }

        private void ApplyEffort(EndpointConfig? active, int index)
        {
            if (active == null)
            {
                WriteNotice("No active endpoint to set reasoning effort on");
                return;
            }

            ReasoningLevelEnum? level = TuiPresentation.LevelForEffortIndex(index);
            if (level.HasValue)
            {
                ReasoningEffortConfig config = active.ReasoningEffort?.Clone() ?? new ReasoningEffortConfig();
                config.Level = level;
                active.ReasoningEffort = config;
            }
            else
            {
                active.ReasoningEffort = null;
            }

            try
            {
                List<EndpointConfig> endpoints = LoadEndpointsSafe();
                endpoints.RemoveAll(e => string.Equals(e.Name, active.Name, StringComparison.OrdinalIgnoreCase));
                endpoints.Add(active);
                SettingsLoader.SaveEndpoints(endpoints);
            }
            catch (Exception ex)
            {
                WriteNotice("Save failed: " + ex.Message);
                return;
            }

            // Rebuild the running client so the next turn uses the new effort.
            _OnEndpointSelected?.Invoke(active);
            lock (_Sync)
            {
                _EffortLabel = TuiPresentation.EffortLabelFor(active);
            }

            WriteNotice($"Reasoning effort set to {TuiPresentation.EffortDisplayName(level)}");
            RefreshSidebar();
        }

        /// <summary>
        /// Opens the global settings editor. The current <see cref="MuxSettings"/> are loaded fresh from
        /// disk, edited in the modal, then persisted to <c>settings.json</c> and applied to the running
        /// session (via the settings-changed callback) so the run-affecting values take effect on the next
        /// turn. Per-model overrides continue to live in the endpoint editor, not here.
        /// </summary>
        public void OpenSettingsModal()
        {
            MuxSettings settings;
            try
            {
                settings = SettingsLoader.LoadSettings();
            }
            catch (Exception ex)
            {
                WriteNotice("Unable to load settings: " + ex.Message);
                return;
            }

            SettingsFormModal modal = new SettingsFormModal("Settings", settings);
            _App.Modals.Push(modal);
            _ = ResolveSettingsModalAsync(modal);
        }

        private async Task ResolveSettingsModalAsync(SettingsFormModal modal)
        {
            object? result = await modal.Completion.ConfigureAwait(false);
            if (result is not MuxSettings updated)
            {
                return;
            }

            try
            {
                SettingsLoader.SaveSettings(updated);
                bool cloudEnabled = updated.Cloud.Enabled;
                updated.Cloud.Enabled = SettingsLoader.UpdateCloud(c => c.Enabled = cloudEnabled).Enabled;
            }
            catch (Exception ex)
            {
                WriteNotice("Save failed: " + ex.Message);
                return;
            }

            // Apply the run-affecting values to the live template so the next turn uses them.
            _OnSettingsChanged?.Invoke(updated);

            // Reflect the boundary-line choice immediately: it drives the layout, which is owned here rather
            // than by the agent-loop template. This mirrors ToggleBoundaries so /settings and /borders agree.
            lock (_Sync)
            {
                if (_ShowBoundaries != updated.ShowBoundaryLines)
                {
                    _ShowBoundaries = updated.ShowBoundaryLines;
                    RebuildLayoutNoLock();
                }
            }

            WriteNotice("Settings saved. Some changes apply on the next turn; concurrency and startup-only options apply on next launch.");
            RefreshFooter();
            RefreshSidebar();
        }

        private EndpointConfig? LoadActiveEndpoint()
        {
            string name;
            lock (_Sync)
            {
                name = _EndpointName;
            }

            foreach (EndpointConfig endpoint in LoadEndpointsSafe())
            {
                if (string.Equals(endpoint.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return endpoint;
                }
            }

            return null;
        }

        /// <summary>
        /// Toggles whether the model's reasoning ("thinking") is displayed for the active endpoint,
        /// persists the choice to endpoints.json, and applies it to the running session.
        /// </summary>
        public void ToggleThinking()
        {
            EndpointConfig? active = LoadActiveEndpoint();
            if (active == null)
            {
                WriteNotice("No active endpoint to toggle thinking on");
                return;
            }

            active.ShowThinking = !active.ShowThinking;

            try
            {
                List<EndpointConfig> endpoints = LoadEndpointsSafe();
                endpoints.RemoveAll(e => string.Equals(e.Name, active.Name, StringComparison.OrdinalIgnoreCase));
                endpoints.Add(active);
                SettingsLoader.SaveEndpoints(endpoints);
            }
            catch (Exception ex)
            {
                WriteNotice("Save failed: " + ex.Message);
                return;
            }

            _OnEndpointSelected?.Invoke(active);
            lock (_Sync)
            {
                _ThinkingLabel = active.ShowThinking ? "on" : "off";
            }

            WriteNotice($"Thinking display {(active.ShowThinking ? "on" : "off")} for endpoint {active.Name}");
            RefreshSidebar();
        }

        private string InitialThinkingLabel(string endpointName)
        {
            try
            {
                foreach (EndpointConfig endpoint in LoadEndpointsSafe())
                {
                    if (string.Equals(endpoint.Name, endpointName, StringComparison.OrdinalIgnoreCase))
                    {
                        return endpoint.ShowThinking ? "on" : "off";
                    }
                }
            }
            catch (Exception)
            {
                // The sidebar label is cosmetic; never fail construction over it.
            }

            return string.Empty;
        }

        private string InitialEffortLabel(string endpointName)
        {
            try
            {
                foreach (EndpointConfig endpoint in LoadEndpointsSafe())
                {
                    if (string.Equals(endpoint.Name, endpointName, StringComparison.OrdinalIgnoreCase))
                    {
                        return TuiPresentation.EffortLabelFor(endpoint);
                    }
                }
            }
            catch (Exception)
            {
                // The sidebar label is cosmetic; never fail construction over it.
            }

            return string.Empty;
        }





        /// <summary>
        /// Opens the color palette picker: every built-in and custom palette (the active one marked), then
        /// actions to create, edit, or delete a custom palette and to toggle the caret blink. The chosen palette
        /// is applied to the whole UI via <see cref="ApplyTheme"/> and saved as the shared <c>colorPalette</c>,
        /// so the desktop app and web dashboard open in it too.
        /// </summary>
        public void OpenThemeSelector()
        {
            // Pick up palettes created or deleted on another surface since this shell started.
            try
            {
                ReloadPalettes();
            }
            catch (Exception)
            {
                // Keep the palettes already loaded.
            }

            List<string> labels = new List<string>();
            List<int> paletteRows = new List<int>();
            List<ColorPalette> palettes;
            int active;
            lock (_Sync)
            {
                palettes = new List<ColorPalette>(_Palettes);
                active = _ThemeIndex;
            }

            bool anyCustom = false;
            for (int i = 0; i < palettes.Count; i++)
            {
                ColorPalette palette = palettes[i];
                anyCustom |= !palette.BuiltIn;
                string marker = i == active ? "● " : "  ";
                labels.Add(marker + TuiPresentation.PaletteLabel(palette));
                paletteRows.Add(i);
            }

            labels.Add(string.Empty);
            paletteRows.Add(-1);
            labels.Add("+ New custom palette…");
            paletteRows.Add(-2);
            if (anyCustom)
            {
                labels.Add("✎ Edit custom palette…");
                paletteRows.Add(-3);
                labels.Add("- Delete custom palette…");
                paletteRows.Add(-4);
            }

            labels.Add("  Cursor blink: " + (_CursorBlink ? "on" : "off"));
            paletteRows.Add(-5);

            WideSelectModal modal = WideSelectModal.Fit("Color palette — ↑↓ then Enter to apply", labels);
            _App.Modals.Push(modal);
            _ = ResolveThemeSelectorAsync(modal, palettes, paletteRows);
        }

        private async Task ResolveThemeSelectorAsync(WideSelectModal modal, List<ColorPalette> palettes, List<int> rows)
        {
            object? result = await modal.Completion.ConfigureAwait(false);
            if (!(result is int index) || index < 0 || index >= rows.Count)
            {
                return;
            }

            int row = rows[index];
            if (row >= 0)
            {
                ApplyThemeByName(palettes[row].Id, persist: true);
                return;
            }

            switch (row)
            {
                case -2:
                    await EditPaletteAsync(null).ConfigureAwait(false);
                    break;
                case -3:
                    {
                        ColorPalette? target = await PickCustomPaletteAsync(palettes, "Edit which palette?").ConfigureAwait(false);
                        if (target != null) await EditPaletteAsync(target).ConfigureAwait(false);
                        break;
                    }

                case -4:
                    {
                        ColorPalette? target = await PickCustomPaletteAsync(palettes, "Delete which palette?").ConfigureAwait(false);
                        if (target != null) DeleteCustomPalette(target);
                        break;
                    }

                case -5:
                    ToggleCursorBlink();
                    break;
            }
        }

        private async Task<ColorPalette?> PickCustomPaletteAsync(List<ColorPalette> palettes, string title)
        {
            List<ColorPalette> custom = palettes.FindAll(p => !p.BuiltIn);
            if (custom.Count == 0)
            {
                return null;
            }

            List<string> labels = custom.ConvertAll(p => TuiPresentation.PaletteLabel(p));
            WideSelectModal picker = WideSelectModal.Fit(title, labels);
            _App.Modals.Push(picker);
            object? chosen = await picker.Completion.ConfigureAwait(false);
            return chosen is int i && i >= 0 && i < custom.Count ? custom[i] : null;
        }

        private async Task EditPaletteAsync(ColorPalette? existing)
        {
            ColorPalette seed = existing ?? (_PaintedPalette ?? _CaretPalette);
            List<ColorPalette> custom;
            lock (_Sync)
            {
                custom = _Palettes.FindAll(p => !p.BuiltIn);
            }

            PaletteFormModal form = new PaletteFormModal(existing == null ? "New color palette" : "Edit color palette", seed, existing != null, custom);
            _App.Modals.Push(form);
            object? result = await form.Completion.ConfigureAwait(false);
            if (!(result is ColorPalette palette))
            {
                return;
            }

            try
            {
                ColorPalette saved = ColorPaletteSettings.SaveCustom(palette, activate: true);
                ReloadPalettes();
                ApplyThemeByName(saved.Id, persist: false);
                WriteNotice("Saved color palette '" + saved.Name + "' (" + saved.Id + ").");
            }
            catch (Exception ex)
            {
                WriteNotice("⚠ Could not save the palette: " + ex.Message);
            }
        }

        private void DeleteCustomPalette(ColorPalette palette)
        {
            try
            {
                string activeId;
                lock (_Sync)
                {
                    activeId = _Palettes[_ThemeIndex].Id;
                }

                if (ColorPaletteSettings.DeleteCustom(palette.Id))
                {
                    ReloadPalettes();
                    ApplyThemeByName(activeId == palette.Id ? ColorPaletteCatalog.DefaultId : activeId, persist: false);
                    WriteNotice("Deleted color palette '" + palette.Name + "'.");
                }
            }
            catch (Exception ex)
            {
                WriteNotice("⚠ Could not delete the palette: " + ex.Message);
            }
        }

        private void ReloadPalettes()
        {
            List<ColorPalette> all = ColorPaletteCatalog.GetAll(SettingsLoader.LoadSettings().CustomPalettes);
            lock (_Sync)
            {
                // Keep pointing at the active palette by id; the list may have gained or lost entries before it.
                string activeId = _Palettes[_ThemeIndex].Id;
                _Palettes = all;
                int index = all.FindIndex(p => p.Id == activeId);
                _ThemeIndex = index >= 0 ? index : Math.Min(_ThemeIndex, all.Count - 1);
            }
        }

        /// <summary>
        /// Turns the caret blink on or off and saves the choice (<c>cursorBlink</c> in settings.json).
        /// </summary>
        public void ToggleCursorBlink()
        {
            _CursorBlink = !_CursorBlink;
            try
            {
                MuxSettings settings = SettingsLoader.LoadSettings();
                settings.CursorBlink = _CursorBlink;
                SettingsLoader.SaveSettings(settings);
            }
            catch (Exception)
            {
                // Best-effort; the choice still applies for this session.
            }

            _App.Notify("Cursor blink " + (_CursorBlink ? "on" : "off"), timeoutMilliseconds: 1500);
        }

        /// <summary>
        /// Applies the palette at the given index to the application and to every bound pane. The mux default
        /// (index 0) keeps the terminal's background; every other palette paints the screen, the prompt
        /// rectangle, and the caret in its own colors. The index wraps.
        /// </summary>
        /// <param name="index">The index into the palette list; wraps if out of range.</param>
        public void ApplyTheme(int index)
        {
            lock (_Sync)
            {
                int count = _Palettes.Count;
                _ThemeIndex = ((index % count) + count) % count;
                ColorPalette palette = _Palettes[_ThemeIndex];
                bool native = string.Equals(palette.Id, ColorPaletteCatalog.DefaultId, StringComparison.Ordinal);
                Theme theme = native ? MuxTheme : TuiPalette.BuildTheme(palette);

                _CaretPalette = palette;
                _PaintedPalette = native ? null : palette;
                _InputSurface = TuiPalette.InputSurfaceFor(native ? null : palette);
                _CurrentPromptMarker = TuiPalette.MarkerFor(_InputSurface.Background);
                _PromptBackgrounds.Add(_InputSurface.Background);
                _PromptMarkers.Add(_CurrentPromptMarker);

                _App.Theme = theme;
                _Composer.NormalStyle = _InputSurface;
                _PinnedPrompt.Background = _InputSurface;
                ApplyPaneBackgrounds(theme);
                RebuildLayoutNoLock();
            }

            // Rewrite the panes so the new background repaints immediately rather than on the next content
            // change.
            RepaintPromptLabel();
            RefreshSidebar();
            RefreshFooter();
        }

        /// <summary>
        /// Applies a palette by id (any built-in or custom palette) or by a legacy theme name (<c>dark</c>,
        /// <c>light</c>, <c>highcontrast</c>) and, when requested, saves it as the shared <c>colorPalette</c>.
        /// </summary>
        /// <param name="name">The palette id or legacy theme name; unknown names fall back to the mux default.</param>
        /// <param name="persist">True to save the choice to settings.json.</param>
        public void ApplyThemeByName(string name, bool persist)
        {
            int index = IndexOfPalette(name);
            if (index < 0)
            {
                index = Math.Max(0, IndexOfPalette(ColorPaletteCatalog.FromLegacyTheme(name, fromTui: true)));
            }

            ApplyTheme(index);

            if (persist)
            {
                PersistPalette(_Palettes[_ThemeIndex].Id);
            }
        }

        private int IndexOfPalette(string? id)
        {
            string normalized = ColorPaletteCatalog.NormalizeId(id);
            lock (_Sync)
            {
                return _Palettes.FindIndex(p => p.Id == normalized);
            }
        }

        private static void PersistPalette(string id)
        {
            try
            {
                ColorPaletteSettings.SetActive(id);
            }
            catch (Exception)
            {
                // Best-effort; the palette still applies for this session.
            }
        }

        // Runs after the panes and overlays compose each frame: paints cells left at the terminal default with
        // the active palette (painted palettes only), then redraws the composer's caret in the palette's cursor
        // color, blinking unless cursorBlink is off.
        private void ApplyPaletteFrame(ISurface surface)
        {
            if (!(surface is BufferSurface buffer))
            {
                return;
            }

            ColorPalette? painted = _PaintedPalette;
            ColorPalette caret = _CaretPalette;
            if (painted != null)
            {
                TuiPalette.PaintDefaults(
                    buffer,
                    TuiPalette.ToColor(painted.Colors.Background, Color.Default),
                    TuiPalette.ToColor(painted.Colors.Text, Color.Default));
            }

            Rect? bounds = _App.GetRegionContentBounds(ComposerRegion);
            if (bounds.HasValue)
            {
                bool visible = TuiPalette.CaretVisible(_App.NowMilliseconds, Interlocked.Read(ref _LastComposerInputMs), _CursorBlink);
                TuiPalette.RestyleCaret(
                    buffer,
                    bounds.Value,
                    TuiPalette.ToColor(caret.Colors.Cursor, Color.FromPalette(2)),
                    _InputSurface.Background,
                    visible);
            }
        }

        /// <summary>
        /// The active palette's id (for example <c>mux</c>, <c>midnight</c>, or a custom id).
        /// </summary>
        public string PaletteId
        {
            get
            {
                lock (_Sync)
                {
                    return _Palettes[_ThemeIndex].Id;
                }
            }
        }

        /// <summary>
        /// The number of palettes the picker offers (built-in plus custom).
        /// </summary>
        public int PaletteCount
        {
            get
            {
                lock (_Sync)
                {
                    return _Palettes.Count;
                }
            }
        }

        /// <summary>
        /// Advances to the next palette. Retained for programmatic and test use; the interactive surface is
        /// the modal picker (<see cref="OpenThemeSelector"/>).
        /// </summary>
        public void CycleTheme()
        {
            int next;
            lock (_Sync)
            {
                next = _ThemeIndex + 1;
            }

            ApplyTheme(next);
        }

        private void ApplyPaneBackgrounds(Theme theme)
        {
            CellStyle background = theme.Text;
            _Conversation.Background = background;
            _SidebarPane.Background = _PaintedPalette != null && theme.HasStyle(Theme.SidebarRole) ? theme.GetStyle(Theme.SidebarRole) : background;
            // The prompt marker shares the composer's input surface, not the theme background, so the "> " label
            // and the composer read as one continuous input rectangle across palette switches.
            _PromptLabel.Background = _InputSurface;
            _Footer.Background = background;
        }

        private void RepaintPromptLabel()
        {
            _PromptLabel.Clear();
            _PromptLabel.WriteLine(Text.From(PromptText).Green().Bold());
        }


        /// <summary>
        /// Toggles terminal mouse capture.
        /// </summary>
        public void ToggleMouseCapture()
        {
            bool captured = _App.ToggleMouseCapture();
            _App.Notify(
                captured
                    ? "Mouse captured — drag to select within a pane, Ctrl+C to copy"
                    : "Mouse released to the terminal — drag to select across panes (native)",
                timeoutMilliseconds: 2500);
        }

        // Brief confirmation after a mouse selection is copied with Ctrl+C. The clipboard write itself is
        // handled by TUIKit (OSC 52); this just surfaces feedback so the copy is not silent.
        private void OnTextCopied(string text)
        {
            int count = text?.Length ?? 0;
            string message = count == 1 ? "Copied 1 character" : "Copied " + count + " characters";
            _App.Notify(message, timeoutMilliseconds: 1500);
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
        /// Toggles the dark-grey boundary lines on or off, rebuilds the layout so the rules get (or give
        /// back) their reserved rows, and persists the choice to <c>settings.json</c>.
        /// </summary>
        public void ToggleBoundaries()
        {
            bool enabled;
            lock (_Sync)
            {
                _ShowBoundaries = !_ShowBoundaries;
                enabled = _ShowBoundaries;
                RebuildLayoutNoLock();
            }

            PersistBoundaries(enabled);
            WriteNotice(enabled ? "Boundary lines on." : "Boundary lines off.");
            RefreshFooter();
        }

        private static void PersistBoundaries(bool enabled)
        {
            // Best-effort persistence: a save failure must never take down the interactive session, so a
            // failed write just leaves the choice in effect for this run.
            try
            {
                MuxSettings settings = SettingsLoader.LoadSettings();
                settings.ShowBoundaryLines = enabled;
                SettingsLoader.SaveSettings(settings);
            }
            catch (Exception)
            {
            }
        }

        // Paints the optional boundary rules onto the root surface after the panes render. The row/column
        // positions mirror the reserved gaps computed in BuildLayouts: a rule above the composer input, a
        // rule above the queue strip (when shown), and a vertical rule in the gutter left of the sidebar.
        private void DrawBoundaries(ISurface surface)
        {
            if (surface is BufferSurface background && !_HasSubmittedPrompt && _Composer.Text.Length == 0 && _ConversationHistory.Count == 0)
            {
                int artWidth = _CollapsedApplied ? surface.Size.Width : Math.Max(0, surface.Size.Width - SidebarWidth - SidebarGap);
                int artHeight = Math.Max(0, surface.Size.Height - _ComposerHeight - 2 - _QueueHeight - (_ShowBoundaries ? 1 : 0) - (_ShowBoundaries && _QueueHeight > 0 ? 1 : 0));
                IdleMuxArtwork.Render(background.CreateView(new Rect(0, 0, artWidth, artHeight)));
            }
            RefreshPinnedPrompt(surface);
            ShadePromptRows(surface);
            if (!_ShowBoundaries || surface == null)
            {
                return;
            }

            int width = surface.Size.Width;
            int height = surface.Size.Height;
            if (width < 2 || height < 4)
            {
                return;
            }

            int composerHeight;
            int queueHeight;
            bool collapsed;
            lock (_Sync)
            {
                composerHeight = _ComposerHeight;
                queueHeight = _QueueHeight;
                collapsed = _CollapsedApplied;
            }

            const int footerHeight = 2;
            const int inputBoundary = 1;
            int queueBoundary = queueHeight > 0 ? 1 : 0;
            int reserve = composerHeight + inputBoundary + footerHeight + queueHeight + queueBoundary;

            CellStyle style = CellStyle.Default.WithForeground(Color.FromPalette(8)); // dim / dark grey

            // 1) Horizontal rule directly above the prompt input (composer).
            DrawHorizontalRule(surface, height - composerHeight - 1, width, style);

            // 2) Horizontal rule directly above the queued-messages strip, when it is shown.
            if (queueHeight > 0)
            {
                int queueOffset = composerHeight + inputBoundary + footerHeight;
                DrawHorizontalRule(surface, height - queueOffset - queueHeight - 1, width, style);
            }

            // 3) Vertical rule in the gutter to the left of the sidebar, only when the sidebar is shown.
            if (!collapsed)
            {
                int gutterX = width - SidebarWidth - 1;
                int transcriptBottom = height - reserve - 1;
                DrawVerticalRule(surface, gutterX, transcriptBottom, style);
            }
        }

        private void RefreshPinnedPrompt(ISurface surface)
        {
            if (!_HasPinnedPrompt || !(surface is BufferSurface root)) return;
            int width = _CollapsedApplied ? surface.Size.Width : Math.Max(0, surface.Size.Width - SidebarWidth - SidebarGap);
            int reserve = _ComposerHeight + 2 + _QueueHeight + (_ShowBoundaries ? 1 : 0)
                + (_ShowBoundaries && _QueueHeight > 0 ? 1 : 0);
            int height = surface.Size.Height - reserve;
            if (width <= 0 || height <= 1) return;

            // Test the viewport without a header so the header itself cannot force the prompt offscreen.
            CellBuffer probe = new CellBuffer(width, height);
            _Conversation.Render(new BufferSurface(probe));
            bool visible = false;
            for (int y = 0; y < height && !visible; y++)
                for (int x = 0; x < width; x++)
                    if (_PromptMarkers.Contains(probe.Get(x, y).Style.Background)) { visible = true; break; }
            bool pinned = !visible;
            bool changed = _PromptPinned != pinned;
            if (changed)
            {
                lock (_Sync)
                {
                    _PromptPinned = pinned;
                    RebuildLayoutNoLock();
                }
            }
            int offset = pinned ? 1 : 0;
            if (changed)
            {
                _Conversation.Render(root.CreateView(new Rect(0, offset, width, height - offset)));
                if (pinned) new PinnedPromptView(_PinnedPrompt).Render(root.CreateView(new Rect(0, 0, width, 1)));
            }
            else if (pinned)
            {
                // Restore the pane's viewport dimensions after the probe without replacing selection highlights.
                _Conversation.Render(new BufferSurface(new CellBuffer(width, height - offset)));
            }
        }

        private void ShadePromptRows(ISurface surface)
        {
            if (!(surface is BufferSurface readable)) return;
            int width = _CollapsedApplied ? surface.Size.Width : Math.Max(0, surface.Size.Width - SidebarWidth - SidebarGap);
            int bottom = surface.Size.Height - _ComposerHeight - 2 - _QueueHeight;
            for (int y = 0; y < Math.Max(0, bottom); y++)
            {
                bool promptRow = false;
                for (int x = 0; x < width; x++)
                    if (_PromptBackgrounds.Contains(readable.Get(x, y).Style.Background) || _PromptMarkers.Contains(readable.Get(x, y).Style.Background)) { promptRow = true; break; }
                if (!promptRow) continue;
                for (int x = 0; x < width; x++)
                {
                    Cell cell = readable.Get(x, y);
                    if (!cell.IsContinuation)
                        surface.Set(x, y, Cell.Glyph(cell.Grapheme, cell.Style.WithBackground(_InputSurface.Background), cell.Width));
                }
            }
        }

        private static void DrawHorizontalRule(ISurface surface, int row, int width, CellStyle style)
        {
            if (row < 0 || row >= surface.Size.Height)
            {
                return;
            }

            surface.DrawText(0, row, new string('─', Math.Max(0, Math.Min(width, surface.Size.Width))), style);
        }

        private static void DrawVerticalRule(ISurface surface, int col, int bottomRow, CellStyle style)
        {
            if (col < 0 || col >= surface.Size.Width)
            {
                return;
            }

            int bottom = Math.Min(bottomRow, surface.Size.Height - 1);
            for (int y = 0; y <= bottom; y++)
            {
                surface.DrawText(col, y, "│", style);
            }
        }

        /// <summary>
        /// Applies the collapsed or expanded layout based on the manual toggle and the current terminal
        /// width. Idempotent; safe to call from the render loop or from tests after a resize.
        /// </summary>
        public void ApplyResponsiveLayout()
        {
            lock (_Sync)
            {
                bool shouldCollapse = _ManualCollapsed || _Backend.Size.Width < CollapseThreshold;
                if (shouldCollapse == _CollapsedApplied && _App.Layout != null)
                {
                    return;
                }

                _App.Layout = shouldCollapse ? _CollapsedLayout : _ExpandedLayout;
                _CollapsedApplied = shouldCollapse;
            }
        }

        /// <summary>
        /// Presents a tool-approval modal and resolves to a response string understood by the agent
        /// loop's approval mapping: <c>"y"</c> (approve once), <c>"n"</c> (deny), or <c>"always"</c>
        /// (approve for the session). Intended to be used as the engine's <c>PromptUserFunc</c>; it runs
        /// on the engine's worker thread and blocks that tool call until the user answers on the UI
        /// thread. Escaping the modal, or app shutdown, denies.
        /// </summary>
        /// <param name="toolCall">The tool call awaiting approval.</param>
        /// <param name="seconds">Resolved auto-approval countdown; zero disables.</param>
        /// <param name="cancellationToken">Turn cancellation.</param>
        /// <returns>The approval response string.</returns>
        public async Task<string> RequestApprovalAsync(ToolCall toolCall, int seconds = 0, CancellationToken cancellationToken = default)
        {
            string name = toolCall != null && !string.IsNullOrWhiteSpace(toolCall.Name) ? toolCall.Name : "tool";
            ToolApprovalModal modal = new ToolApprovalModal(name, seconds);

            using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(_Cts.Token, cancellationToken);
            stop.Token.ThrowIfCancellationRequested();
            _App.Modals.Push(modal);

            using (CancellationTokenRegistration registration = stop.Token.Register(() => modal.RequestClose(-1)))
            {
                object? result = await modal.Completion.ConfigureAwait(false);
                int index = result is int value ? value : -1;
                return index == 0 ? "y" : index == 2 ? "always" : "n";
            }
        }

        /// <summary>
        /// Builds a snapshot of the current session (turn jobs, histories, prompt history, metadata).
        /// </summary>
        /// <returns>The session snapshot.</returns>
        public SessionSnapshot BuildSnapshot()
        {
            // Persist under the session actually shown in the transcript, not the immutable launch id. When a
            // session started on another surface is resumed here (_ActiveSessionId points at it), a turn made in
            // it must be written back to THAT session's file so every surface watching it picks the turn up —
            // otherwise the turn lands in the terminal's original launch session and appears nowhere else.
            SessionSnapshot snapshot = SessionSnapshotBuilder.Build(
                _JobManager,
                string.IsNullOrEmpty(_ActiveSessionId) ? _JobManager.SessionId : _ActiveSessionId,
                _Title,
                _EndpointName,
                _Model,
                _PromptHistory.Snapshot(),
                DateTime.UtcNow,
                _HookWorkingDirectory);

            // The flat conversation history other surfaces read must be the FULL visible transcript. The
            // snapshot builder derives it from the focused job, but the focused job never advances past the
            // first turn, so it would persist only turn one — leaving every later terminal turn invisible to
            // other surfaces (and, with the anti-truncation reconcile, dropped entirely). _ConversationHistory
            // is the authoritative running transcript (maintained on every turn and on cross-surface reload),
            // so persist that.
            lock (_Sync)
            {
                snapshot.ConversationHistory = new List<ConversationMessage>(_ConversationHistory);
            }

            // Loops that can still fire persist with the session (null when this shell has no scheduler, which
            // keeps whatever the store holds).
            if (_Loops != null)
            {
                snapshot.Loops = _Loops.Snapshot();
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
        public void SeedLaunchMetadata(IEnumerable<string>? labels, IEnumerable<Mux.Core.Sessions.SessionTag>? tags)
        {
            _LaunchLabels = labels == null ? null : new List<string>(labels);
            _LaunchTags = tags == null ? null : new List<Mux.Core.Sessions.SessionTag>(tags);
        }

        /// <summary>
        /// Saves the current session to the injected store. No-op when no store was supplied.
        /// </summary>
        /// <returns>A task that completes when the save finishes.</returns>
        public async Task SaveSessionAsync()
        {
            if (_Store == null)
            {
                return;
            }

            SessionSnapshot snapshot = BuildSnapshot();

            // Serialize writes so a background autosave and an explicit/manual save never race on the
            // same session file (each SaveAsync is an atomic temp+move; two at once can collide). Persist
            // through the shared SessionService so the terminal uses the same anti-truncation reconcile and
            // field-preservation as the desktop and server — a save can never shorten a conversation another
            // surface extended.
            await _SaveGate.WaitAsync(_Cts.Token).ConfigureAwait(false);
            try
            {
                SyncDiagnostics.Log("SAVE begin session=" + snapshot.Id + " count=" + snapshot.ConversationHistory.Count + " store=" + _Store.RootDirectory);
                SessionSnapshot persisted = await new SessionService(_Store).PersistConversationAsync(snapshot, _Cts.Token).ConfigureAwait(false);
                SyncDiagnostics.Log("SAVE ok session=" + persisted.Id + " persistedCount=" + persisted.ConversationHistory.Count);
            }
            catch (Exception ex)
            {
                SyncDiagnostics.Log("SAVE EX session=" + snapshot.Id + " " + ex.GetType().Name + ": " + ex.Message);
                throw;
            }
            finally
            {
                _SaveGate.Release();
            }

            // The TUI drives the engine in its own process and writes the store directly, so no run flows
            // through the hub. Signal the hub that this session's transcript changed so every other surface
            // viewing it reloads — this is what carries a TUI turn to the web/desktop/editor.
            Mux.Core.Runs.SessionMirrorClient? mirror = _Mirror;
            if (mirror != null && !string.IsNullOrEmpty(snapshot.Id))
            {
                try { await mirror.NotifyTranscriptChangedAsync(snapshot.Id, _Cts.Token).ConfigureAwait(false); }
                catch (Exception) { /* best-effort cross-surface notify */ }
            }
        }

        /// <summary>
        /// Replays a resumed session into the single conversation transcript and rebuilds the prompt and
        /// conversation history. Nothing is auto-run.
        /// </summary>
        /// <param name="resume">The resumed session state. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="resume"/> is null.</exception>
        public void RestoreSession(SessionResumeResult resume)
        {
            if (resume is null) throw new ArgumentNullException(nameof(resume));

            lock (_Sync)
            {
                _Conversation.Clear();
                _PinnedPrompt.Clear();
                _HasPinnedPrompt = false;
                _PromptPinned = false;
                _CurrentPromptLine = null;
                RebuildLayoutNoLock();
                _ConversationHistory.Clear();
                _HasSubmittedPrompt = false;
                _TurnJobIds.Clear();
                _PendingPrompts.Clear();
                _QueuePaused = false;
            }

            UpdateQueueStrip();
            _PromptHistory.Restore(resume.PromptHistory);

            // The tab shows the resumed session's name if the user gave it one, and the terminal's own title if not.
            ApplySessionTitleToTerminal(resume.Title, resume.TitlePinned);

            // Flat history is the portable transcript, including notices between turns.
            bool replayFlat = resume.ConversationHistory.Count > 0;
            if (replayFlat)
            {
                ReplayConversationHistory(resume.ConversationHistory);
                StartSessionMirror(_JobManager.SessionId);
            }

            foreach (PersistedJobSnapshot job in resume.CompletedJobs)
            {
                if (!replayFlat) ReplayJob(job, interrupted: false);
            }

            foreach (PersistedJobSnapshot job in resume.InterruptedJobs)
            {
                if (!replayFlat) ReplayJob(job, interrupted: true);
                else WriteNotice("⚠ interrupted — re-run required: " + job.Prompt);
            }

            // Loops come back paused: a resumed session never starts running prompts on its own.
            if (_Loops != null)
            {
                int restored = _Loops.Restore(resume.Loops);
                if (restored > 0)
                {
                    WriteNotice("↻ " + restored + (restored == 1 ? " loop was" : " loops were") + " restored paused. /loops lists them; /loops resume <id> starts one.");
                }
            }

            RefreshSidebar();
            RefreshFooter();
        }

        private void ReplayConversationHistory(IReadOnlyList<ConversationMessage> history)
        {
            foreach (ConversationMessage message in history)
            {
                if (message.DisplayOnly)
                {
                    WriteNotice(message.Content ?? string.Empty);
                }
                else if (message.Role == RoleEnum.User && !string.IsNullOrEmpty(message.Content))
                {
                    EchoPrompt(message.Content);
                }
                else if (message.Role == RoleEnum.Assistant && !string.IsNullOrEmpty(message.Content))
                {
                    _Conversation.WriteMarkdown(message.Content, MarkdownOptions.Create());
                }

                // Preserve every message (including tool calls / tool results, which have no text to echo)
                // so the next turn continues from the full, unmodified history.
                lock (_Sync)
                {
                    _ConversationHistory.Add(message);
                }
            }
        }

        /// <summary>
        /// Awaits all in-flight turn projections, including turns dequeued while draining. Test helper
        /// that makes projected transcript content deterministic before asserting.
        /// </summary>
        /// <returns>A task that completes when the conversation is idle and no projections remain.</returns>
        public async Task DrainProjectorsAsync()
        {
            while (true)
            {
                Task[] snapshot;
                lock (_Sync)
                {
                    snapshot = _ProjectorTasks.ToArray();
                }

                await Task.WhenAll(snapshot).ConfigureAwait(false);

                lock (_Sync)
                {
                    if (!_TurnInFlight && _ProjectorTasks.Count == snapshot.Length)
                    {
                        return;
                    }
                }
            }
        }

        /// <summary>
        /// Fires the earliest due loop iteration now if the shell is idle. The run loop does this once a second;
        /// tests call it directly to drive loops deterministically.
        /// </summary>
        public void TickLoops()
        {
            OnLoopTick();
        }

        /// <summary>
        /// The number of loops a session save would persist right now, or -1 when this shell has no loop scheduler.
        /// </summary>
        /// <returns>The loop count, or -1.</returns>
        public int SnapshotLoops()
        {
            List<LoopDefinition>? loops = BuildSnapshot().Loops;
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
                return _Conversation.SnapshotPlainLines();
            }
        }

        /// <summary>
        /// Returns a plain-text snapshot of the sidebar lines. Test helper.
        /// </summary>
        /// <returns>The committed sidebar lines without styling.</returns>
        public IReadOnlyList<string> SidebarSnapshot()
        {
            return _SidebarPane.SnapshotPlainLines();
        }

        /// <summary>
        /// Returns a plain-text snapshot of the footer lines. Test helper.
        /// </summary>
        /// <returns>The committed footer lines without styling.</returns>
        public IReadOnlyList<string> FooterSnapshot()
        {
            return _Footer.SnapshotPlainLines();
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
        /// The current height of the composer region in rows (grows with multi-line input). Test helper.
        /// </summary>
        public int ComposerRowCount
        {
            get
            {
                lock (_Sync)
                {
                    return _ComposerHeight;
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
                    return _QueuePaused;
                }
            }
        }

        /// <summary>
        /// Whether the thinking indicator is currently shown (a turn is running and has not yet produced
        /// output). Test helper.
        /// </summary>
        public bool IsThinking
        {
            get
            {
                lock (_ThinkingSync)
                {
                    return _ThinkingActive;
                }
            }
        }

        /// <summary>
        /// The thinking phrase currently displayed, or null when the indicator is hidden. Test helper.
        /// </summary>
        public string? CurrentThinkingMessage
        {
            get
            {
                lock (_ThinkingSync)
                {
                    return _ThinkingIndicator?.CurrentPhrase;
                }
            }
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
                TranscriptRegion => _Conversation,
                "pinnedprompt" => _PromptPinned ? new PinnedPromptView(_PinnedPrompt) : null,
                SidebarRegion => _SidebarPane,
                FooterRegion => _Footer,
                ComposerRegion => _Composer,
                _ => (IWidget?)null
            };

            return widget == null ? string.Empty : Snapshot.RenderWidget(widget, width, height);
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            if (_Disposed) return;
            _Disposed = true;

            StopThinking();

            try
            {
                _Cts.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }

            try { _StoreWatcher?.Dispose(); } catch (Exception) { }
            try { _LoopTimer?.Dispose(); } catch (Exception) { }
            _App.KeyFilter = null;
            _App.Stop();
            _App.Dispose();
            _Cts.Dispose();
            _SaveGate.Dispose();
        }

        #endregion

        #region Private-Methods

        private void BuildLayouts(int composerHeight, int queueHeight)
        {
            int promptWidth = PromptText.Length;

            // Bottom rows, from the bottom up: composer (composerHeight) · footer (2 rows: a blank spacer
            // above the hint so the transcript never butts into the prompt area) · queue strip (queueHeight,
            // zero when empty). The transcript fills whatever remains above them. When boundary lines are on,
            // one empty row is reserved above the composer (the input rule) and one above the queue strip
            // (the queue rule); those rows carry no pane content and are painted by DrawBoundaries.
            const int footerHeight = 2;
            int inputBoundary = _ShowBoundaries ? 1 : 0;
            int queueBoundary = (_ShowBoundaries && queueHeight > 0) ? 1 : 0;
            int reserve = composerHeight + inputBoundary + footerHeight + queueHeight + queueBoundary;
            int footerOffset = composerHeight + inputBoundary;
            int queueOffset = footerOffset + footerHeight;

            LayoutBuilder expanded = Layout.Create()
                .Add(TranscriptRegion, r => r.FillWidth(0, SidebarWidth + SidebarGap).FillHeight(_PromptPinned ? 1 : 0, reserve).WithPadding(0))
                .Add(SidebarRegion, r => r.RightAnchored(0, SidebarWidth).FillHeight(0, reserve).WithPadding(0))
                .Add(FooterRegion, r => r.FillWidth().BottomAnchored(footerOffset, footerHeight).WithPadding(0))
                .Add(PromptLabelRegion, r => r.LeftAnchored(0, promptWidth).BottomAnchored(0, composerHeight).Background(_InputSurface.Background).WithPadding(0))
                .Add(ComposerRegion, r => r.FillWidth(promptWidth, 0).BottomAnchored(0, composerHeight).WithPadding(0));
            if (queueHeight > 0)
            {
                expanded.Add(QueueRegion, r => r.FillWidth(0, SidebarWidth + SidebarGap).BottomAnchored(queueOffset, queueHeight).WithPadding(0));
            }

            if (_PromptPinned) expanded.Add("pinnedprompt", r => r.FillWidth(0, SidebarWidth + SidebarGap).TopAnchored(0, 1).Background(_InputSurface.Background).WithPadding(0));
            _ExpandedLayout = expanded.Build();

            LayoutBuilder collapsed = Layout.Create()
                .Add(TranscriptRegion, r => r.FillWidth().FillHeight(_PromptPinned ? 1 : 0, reserve).WithPadding(0))
                .Add(FooterRegion, r => r.FillWidth().BottomAnchored(footerOffset, footerHeight).WithPadding(0))
                .Add(PromptLabelRegion, r => r.LeftAnchored(0, promptWidth).BottomAnchored(0, composerHeight).Background(_InputSurface.Background).WithPadding(0))
                .Add(ComposerRegion, r => r.FillWidth(promptWidth, 0).BottomAnchored(0, composerHeight).WithPadding(0));
            if (queueHeight > 0)
            {
                collapsed.Add(QueueRegion, r => r.FillWidth().BottomAnchored(queueOffset, queueHeight).WithPadding(0));
            }

            if (_PromptPinned) collapsed.Add("pinnedprompt", r => r.FillWidth().TopAnchored(0, 1).Background(_InputSurface.Background).WithPadding(0));
            _CollapsedLayout = collapsed.Build();
        }

        private static Theme CreateTheme()
        {
            CellStyle text = CellStyle.Default.WithForeground(Color.FromPalette(7));   // light grey, default background
            CellStyle accent = CellStyle.Default.WithForeground(Color.FromPalette(2)); // mux green
            CellStyle border = CellStyle.Default.WithForeground(Color.FromPalette(8)); // dim
            CellStyle muted = CellStyle.Default.WithForeground(Color.FromPalette(8));
            return new Theme("mux", text, accent, border, muted, false);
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

        private bool OnKeyFilter(KeyEvent key)
        {
            // Submit vs. insert-newline is resolved by TUIKit's SubmitKeyResolver: bare Enter submits,
            // Shift+Enter and Ctrl+J (the terminal-independent line-feed chord) insert a newline. Ctrl+J is
            // handled here rather than in the Ctrl switch below.
            SubmitDecision submit = _SubmitResolver.Resolve(key);
            if (HandleSlashCompletionKey(key, submit)) return true;
            if (_MentionSuggestions.Count > 0 && HandleMentionKey(key, submit))
            {
                return true;
            }

            // Shift+Tab cycles the turn mode: normal, auto-approve, plan.
            if (key.Code == KeyCode.Tab && (key.Modifiers & KeyModifiers.Shift) != 0)
            {
                CycleInteractionMode();
                return true;
            }

            if (submit == SubmitDecision.Submit)
            {
                OnEnter();
                return true;
            }

            if (submit == SubmitDecision.InsertNewline)
            {
                _Composer.InsertNewline();
                RefreshComposerLayout();
                return true;
            }

            // Fallback for terminals that deliver a modified Enter as a raw carriage-return or line-feed
            // character (rune 13/10) rather than a decoded key, which the resolver classifies as Ignore.
            // Alt+Enter is intercepted by Windows Terminal for the full-screen toggle and never reaches us.
            if (TuiPresentation.IsCarriageReturn(key))
            {
                _Composer.InsertNewline();
                RefreshComposerLayout();
                return true;
            }

            // Function-key and Ctrl chords. The focused composer swallows every Ctrl+key, so command
            // chords must be dispatched here rather than through the app's command router.
            if (key.Code == KeyCode.F1)
            {
                OpenCommandMenu();
                return true;
            }

            if (key.Code == KeyCode.F12)
            {
                ToggleMouseCapture();
                return true;
            }

            // Ctrl+Backspace / Alt+Backspace delete the previous word. In the enhanced keyboard protocol
            // Ctrl+Backspace arrives as a dedicated Backspace key carrying the modifier; the control-character
            // form (0x08/0x7F, and Alt+Backspace as ESC-prefixed DEL) is handled in the Character branch below
            // for terminals without that protocol.
            if (key.Code == KeyCode.Backspace && (key.Modifiers & (KeyModifiers.Ctrl | KeyModifiers.Alt)) != 0)
            {
                DeletePreviousWord();
                return true;
            }

            // Ctrl+Delete deletes the next word.
            if (key.Code == KeyCode.Delete && (key.Modifiers & (KeyModifiers.Ctrl | KeyModifiers.Alt)) != 0)
            {
                DeleteNextWord();
                return true;
            }

            // Ctrl+Left / Ctrl+Right (CSI "1;5D" / "1;5C") and Alt+Left / Alt+Right (CSI "1;3D" / "1;3C",
            // the macOS word-jump chord) move the caret one word at a time.
            if (key.Code == KeyCode.Left && (key.Modifiers & (KeyModifiers.Ctrl | KeyModifiers.Alt)) != 0)
            {
                MoveComposerWordLeft();
                return true;
            }

            if (key.Code == KeyCode.Right && (key.Modifiers & (KeyModifiers.Ctrl | KeyModifiers.Alt)) != 0)
            {
                MoveComposerWordRight();
                return true;
            }

            // Alt+Backspace (delete previous word) arrives as the DEL/BS control character carrying the Alt
            // modifier rather than a decoded Backspace key, so it is caught here ahead of the Ctrl branch.
            if (key.Code == KeyCode.Character && (key.Modifiers & KeyModifiers.Alt) != 0
                && (key.Rune == 127 || key.Rune == 8))
            {
                DeletePreviousWord();
                return true;
            }

            if (key.Code == KeyCode.Character && (key.Modifiers & KeyModifiers.Ctrl) != 0)
            {
                // Ctrl+Backspace deletes the previous word (0x7F/0x08 carrying the Ctrl modifier).
                if (key.Rune == 127 || key.Rune == 8)
                {
                    DeletePreviousWord();
                    return true;
                }

                switch (char.ToLowerInvariant((char)key.Rune))
                {
                    // Ctrl+J (insert newline) is resolved above by SubmitKeyResolver before reaching here.
                    case 'q': RequestQuit(); return true;
                    case 'l': ClearTranscript(); return true;
                    case 'b': ToggleSidebar(); return true;
                    case 's': SaveSession(); return true;
                    case 'e': OpenEndpointModal(); return true;
                    case 'g': OpenQueueEditor(); return true;
                    case 'p': OpenPromptEditor(); return true;

                    // Composer line-editing chords (readline / Claude Code / Codex parity). These do not
                    // collide with the command chords above, so they edit the prompt rather than dispatch.
                    case 'w': DeletePreviousWord(); return true;
                    case 'a': MoveComposerLineStart(); return true;
                    case 'u': DeleteToLineStart(); return true;
                    case 'k': DeleteToLineEnd(); return true;
                    case 'z': _Composer.Undo(); RefreshComposerLayout(); return true;
                    case 'y': _Composer.Redo(); RefreshComposerLayout(); return true;
                }

                // Swallow any other Ctrl+key so control codes never land in the composer as text.
                return true;
            }

            if (key.Code == KeyCode.Escape)
            {
                CancelActiveTurn();
                return true;
            }

            if (key.Code == KeyCode.Up && _Composer.CaretRow == 0 && RecallPrevious())
            {
                return true;
            }

            if (key.Code == KeyCode.Down && _Composer.CaretRow == ComposerLogicalLineCount() - 1 && RecallNext())
            {
                return true;
            }

            // Everything else is ordinary editing: forward to the composer and consume it so the app's
            // focus routing does not handle it a second time.
            _Composer.HandleKey(key);
            RefreshComposerLayout();
            return true;
        }

        private void OnPaste(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            // Insert verbatim at the caret; newlines are preserved so a pasted block stays one unit. Enter
            // still submits the whole composer, so a multi-line paste is sent to the model as a single prompt.
            _Composer.InsertText(text);
            RefreshComposerLayout();
        }

        private void OnEnter()
        {
            string prompt = _Composer.Text;
            if (string.IsNullOrWhiteSpace(prompt))
            {
                return;
            }

            _Composer.Text = string.Empty;
            RefreshComposerLayout();
            _PromptHistory.Add(prompt);

            if (prompt.TrimStart().StartsWith("/", StringComparison.Ordinal))
            {
                RouteSlash(prompt.TrimStart());
                return;
            }

            if (TryQuickRemember(prompt))
            {
                return;
            }

            EnqueueOrRun(prompt);
        }

        // "# text" saves a project memory and "#global text" a global one, without a model call. A prompt that
        // starts with "#" but has nothing after it, or a Markdown heading ("## ..."), is sent as a normal prompt.
        private bool TryQuickRemember(string prompt)
        {
            if (_Memory == null || !Mux.Core.Memory.MemoryQuickAdd.TryParse(prompt, out Mux.Core.Memory.MemoryScopeEnum scope, out string text))
            {
                return false;
            }

            try
            {
                WriteNotice("🧠 " + Mux.Core.Memory.MemoryQuickAdd.Save(_Memory, scope, text, _HookWorkingDirectory) + " /memory lists memories.");
            }
            catch (Exception ex)
            {
                WriteNotice("⚠ Could not save the memory: " + ex.Message);
            }

            return true;
        }

        private void HandleMemoryArgument(string argument)
        {
            if (_Memory == null)
            {
                WriteNotice("Memory is turned off (settings.json: memoryEnabled).");
                return;
            }

            string[] parts = (argument ?? string.Empty).Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            string verb = parts.Length > 0 ? parts[0].ToLowerInvariant() : "list";
            string rest = parts.Length > 1 ? parts[1] : string.Empty;
            try
            {
                switch (verb)
                {
                    case "list":
                        WriteMemoryList();
                        return;
                    case "show":
                    case "delete":
                    case "rm":
                    case "edit":
                        if (string.IsNullOrWhiteSpace(rest))
                        {
                            WriteNotice("⚠ Name a memory: /memory " + verb + " <name>.");
                            return;
                        }

                        Mux.Core.Memory.MemoryEntry? entry = _Memory.Get(rest, null, _HookWorkingDirectory);
                        if (entry == null)
                        {
                            WriteNotice("⚠ No memory named '" + rest + "'. /memory lists them.");
                            return;
                        }

                        if (verb == "show")
                        {
                            WriteNotice("── " + entry.Slug + " (" + TuiPresentation.ScopeLabel(entry.Scope) + ", updated " + entry.UpdatedUtc.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture) + " UTC) ──");
                            WriteNotice(entry.Description);
                            if (!string.Equals(entry.Content, entry.Description, StringComparison.Ordinal))
                            {
                                WriteNotice(entry.Content);
                            }

                            return;
                        }

                        if (verb == "edit")
                        {
                            _ = EditMemoryAsync(entry);
                            return;
                        }

                        _Memory.Delete(entry.Slug, entry.Scope, _HookWorkingDirectory);
                        WriteNotice("✓ Deleted " + TuiPresentation.ScopeLabel(entry.Scope) + " memory '" + entry.Slug + "'.");
                        return;
                    case "clear":
                        bool confirmed = rest.IndexOf("--yes", StringComparison.OrdinalIgnoreCase) >= 0;
                        Mux.Core.Memory.MemoryScopeEnum scope = rest.IndexOf("global", StringComparison.OrdinalIgnoreCase) >= 0
                            ? Mux.Core.Memory.MemoryScopeEnum.Global
                            : Mux.Core.Memory.MemoryScopeEnum.Project;
                        int count = _Memory.List(scope, _HookWorkingDirectory).Count;
                        if (count == 0)
                        {
                            WriteNotice("No " + TuiPresentation.ScopeLabel(scope) + " memories to clear.");
                            return;
                        }

                        if (!confirmed)
                        {
                            WriteNotice("⚠ This deletes " + count + " " + TuiPresentation.ScopeLabel(scope) + (count == 1 ? " memory" : " memories") + ". Confirm with /memory clear " + (scope == Mux.Core.Memory.MemoryScopeEnum.Global ? "global " : string.Empty) + "--yes");
                            return;
                        }

                        WriteNotice("✓ Cleared " + _Memory.Clear(scope, _HookWorkingDirectory) + " " + TuiPresentation.ScopeLabel(scope) + " memories.");
                        return;
                    default:
                        WriteNotice("Usage: /memory [list | show <name> | edit <name> | delete <name> | clear [global] [--yes]]. Start a prompt with # to remember a line (#global for every project).");
                        return;
                }
            }
            catch (Exception ex)
            {
                WriteNotice("⚠ Memory error: " + ex.Message);
            }
        }

        private void WriteMemoryList()
        {
            List<Mux.Core.Memory.MemoryEntry> entries = _Memory!.ListAll(_HookWorkingDirectory);
            if (entries.Count == 0)
            {
                WriteNotice("No memories yet. Start a prompt with # to remember a line, or ask the model to remember something.");
                return;
            }

            WriteNotice("Memories (" + entries.Count + "):");
            foreach (Mux.Core.Memory.MemoryEntry entry in entries)
            {
                WriteNotice("  [" + TuiPresentation.ScopeLabel(entry.Scope) + "] " + entry.Slug + ": " + TuiPresentation.Truncate(entry.Description, 90));
            }

            WriteNotice("/memory show|edit|delete <name>; /memory clear [global] --yes.");
        }

        private async Task EditMemoryAsync(Mux.Core.Memory.MemoryEntry entry)
        {
            SkillEditorModal editor = new SkillEditorModal(entry.Slug + " (memory)", entry.Content);
            _App.Modals.Push(editor);
            object? result = await editor.Completion.ConfigureAwait(false);
            if (!(result is string edited) || string.Equals(edited, entry.Content, StringComparison.Ordinal))
            {
                return;
            }

            try
            {
                _Memory!.Save(entry.Slug, entry.Description, edited, entry.Scope, _HookWorkingDirectory, out _);
                WriteNotice("✓ Saved memory '" + entry.Slug + "'.");
            }
            catch (Exception ex)
            {
                WriteNotice("⚠ Could not save the memory: " + ex.Message);
            }
        }


        /// <summary>
        /// Submits the startup <see cref="_InitialPrompt"/> as the first turn, then clears it so it runs
        /// only once. Routes through the same slash-vs-turn logic as a typed prompt. No-op when unset.
        /// </summary>
        private void SubmitInitialPrompt()
        {
            string? prompt = _InitialPrompt;
            _InitialPrompt = null;
            if (string.IsNullOrWhiteSpace(prompt))
            {
                return;
            }

            _PromptHistory.Add(prompt);

            if (prompt.TrimStart().StartsWith("/", StringComparison.Ordinal))
            {
                RouteSlash(prompt.TrimStart());
                return;
            }

            EnqueueOrRun(prompt);
        }

        private void EnqueueOrRun(string prompt)
        {
            // Fire user-prompt-submit hooks before the prompt is accepted. A blocking hook that exits
            // non-zero vetoes the submission; any hook stdout is surfaced. Only runs when such hooks exist.
            if (_PluginRegistry != null && _PluginRegistry.HooksFor(Mux.Core.Plugins.HookEventEnum.UserPromptSubmit).Count > 0)
            {
                if (!PassesPromptSubmitHooks(prompt))
                {
                    return;
                }
            }

            bool startNow;
            lock (_Sync)
            {
                _HasSubmittedPrompt = true;
                // Run immediately only when idle and the queue isn't paused for editing; otherwise the
                // prompt joins the queue and is serviced in order once the model is free again.
                if (!_TurnInFlight && !_QueuePaused)
                {
                    _TurnInFlight = true;
                    startNow = true;
                }
                else
                {
                    _PendingPrompts.Add(prompt);
                    startNow = false;
                }
            }

            if (startNow)
            {
                RunTurn(prompt);
            }
            else
            {
                // A queued prompt is shown in the strip above the composer, not echoed into the transcript;
                // it is echoed there only when it actually starts.
                UpdateQueueStrip();
                RefreshSidebar();
                RefreshFooter();
            }
        }

        private void RunTurn(string prompt)
        {
            _HasSubmittedPrompt = true;
            // Record a per-turn workspace checkpoint before the turn can mutate any files, so /undo can
            // roll the working tree back to this point. Best-effort and only active when checkpointing was
            // enabled (a git work tree); a failure here must never block the turn.
            if (_CheckpointManager != null)
            {
                try
                {
                    _CheckpointManager.RecordAsync(TuiPresentation.Truncate(prompt, 60), _Cts.Token).GetAwaiter().GetResult();
                }
                catch (Exception)
                {
                    // Checkpointing is advisory; ignore failures (e.g. transient git errors).
                }
            }

            // Echo the prompt into the transcript when the turn actually starts, so the transcript shows
            // real turns in order rather than prompts that are still waiting in the queue.
            EchoPrompt(prompt);

            // @path mentions attach the named files (or directory listings) to what the model receives; the
            // transcript keeps the prompt as typed, and the conversation history keeps what was actually sent.
            string submitted = ExpandFileMentions(prompt);

            List<ConversationMessage> seed;
            lock (_Sync)
            {
                seed = new List<ConversationMessage>(_ConversationHistory);
            }

            Job job = _JobManager
                .SubmitAsync(submitted, EffectiveApprovalPolicy(), seed, ConfigureJob, _Cts.Token)
                .GetAwaiter()
                .GetResult();

            AgentEventProjector projector = new AgentEventProjector(_Conversation);
            // Publish this turn to the hub keyed by the session actually shown (a resumed foreign session, or the
            // launch session), so live subscribers for that session — not the terminal's launch id — receive it.
            string produceSessionId = string.IsNullOrEmpty(_ActiveSessionId) ? _JobManager.SessionId : _ActiveSessionId;
            projector.EnableMirrorPublishing(produceSessionId, _EndpointName, string.Empty);
            Stopwatch stopwatch = Stopwatch.StartNew();
            long[] ttft = { -1 };
            projector.FirstTokenReceived += () => ttft[0] = stopwatch.ElapsedMilliseconds;

            // Dismiss the thinking indicator the instant the model produces output, and bring it back
            // whenever the model resumes work after a step's tool calls so a busy turn never looks stalled.
            projector.ModelResponded += StopThinking;
            projector.ModelWorking += StartThinking;

            lock (_Sync)
            {
                _ActiveJob = job;
                _TurnJobIds.Add(job.Id);
            }

            RefreshSidebar();
            RefreshFooter();

            // Show a thinking indicator beneath the echoed prompt until results begin streaming.
            StartThinking();

            Task projection = Task.Run(async () =>
            {
                try
                {
                    await projector.ProjectAsync(job.ReadEventsAsync(_Cts.Token), _Cts.Token).ConfigureAwait(false);
                }
                finally
                {
                    // Always finalize the turn — clear the in-flight job, record it, persist it, and start the
                    // next queued prompt — even if the projection loop faulted. A stuck _ActiveJob would
                    // otherwise block every subsequent cross-surface reload (the reload guard skips while a turn
                    // is in flight) and the turn would never be persisted for other surfaces to pick up.
                    long total = stopwatch.ElapsedMilliseconds;
                    OnTurnComplete(submitted, projector, total, ttft[0]);
                }
            });

            lock (_Sync)
            {
                _ProjectorTasks.Add(projection);
            }
        }

        private void OnTurnComplete(string prompt, AgentEventProjector projector, long totalMs, long ttftMs)
        {
            SyncDiagnostics.Log("TURN complete active=" + _ActiveSessionId + " answerChars=" + (projector.CapturedAssistantText?.Length ?? 0) + " completed=" + (projector.LastRunCompleted != null) + " cancelled=" + projector.WasCancelled);

            // Safety net: dismiss the indicator even if the turn produced no observable output.
            StopThinking();

            string? next;
            string? loopId;
            lock (_Sync)
            {
                loopId = _ActiveLoopId;
                _ActiveLoopId = null;

                // Record the exchange when the turn ran to completion — even if the model chose to answer
                // with nothing (keep the user prompt so the next turn has context; the empty assistant reply
                // preserves alternation). Only a cancelled/stopped turn, or one that ended with no answer AND
                // no completion (errored / timed out), is dropped, so an interrupted turn never leaves a
                // dangling user message that the next turn would batch with the new prompt.
                string? answer = projector.CapturedAssistantText;
                bool completed = projector.LastRunCompleted != null;
                if (!projector.WasCancelled && (!string.IsNullOrEmpty(answer) || completed))
                {
                    string thinking = projector.CapturedThinkingText;
                    _ConversationHistory.Add(new ConversationMessage { Role = RoleEnum.User, Content = prompt });
                    _ConversationHistory.Add(new ConversationMessage
                    {
                        Role = RoleEnum.Assistant,
                        Content = answer ?? string.Empty,
                        Reasoning = string.IsNullOrEmpty(thinking) ? null : thinking
                    });
                }

                _StatsAggregator.RecordTurn(projector.LastRunCompleted, totalMs, ttftMs);

                _ActiveJob = null;

                // Start the next queued prompt in order — unless the queue is paused for editing, in which
                // case the shell goes idle and resumes when the editor closes. Never advance the queue while
                // the app is shutting down: a turn whose projection ended because the app was disposed must not
                // dequeue and launch the next prompt (which would echo it and start a doomed turn).
                if (!_QueuePaused && !_Cts.IsCancellationRequested && _PendingPrompts.Count > 0)
                {
                    next = _PendingPrompts[0];
                    _PendingPrompts.RemoveAt(0);
                }
                else
                {
                    next = null;
                    _TurnInFlight = false;
                }
            }

            WriteEmptyTurnNoticeIfNeeded(projector);
            CompleteLoopIteration(loopId, projector);

            UpdateQueueStrip();
            RefreshSidebar();
            RefreshFooter();
            AutoSave();

            if (next != null)
            {
                RunTurn(next);
            }

            StartApprovedPlan();
        }

        // The approval policy for the next turn: auto-approve mode overrides the session's policy.
        private ApprovalPolicyEnum EffectiveApprovalPolicy()
        {
            return _Mode == Mux.Core.Interaction.InteractionModeEnum.AutoApprove ? ApprovalPolicyEnum.AutoApprove : _ApprovalPolicy;
        }

        // Applies the turn mode to a new job before it starts: plan mode, and the steps of a just-approved plan as the
        // job's task list.
        private void ConfigureJob(Job job)
        {
            job.PlanMode = _Mode == Mux.Core.Interaction.InteractionModeEnum.Plan;
            // Attribute the job's run events, hooks, and usage telemetry to the session shown in the transcript —
            // a resumed foreign session, or the launch session — not the terminal's immutable launch session id.
            job.SessionIdOverride = string.IsNullOrEmpty(_ActiveSessionId) ? _JobManager.SessionId : _ActiveSessionId;
            Mux.Core.Interaction.PlanProposal? seed;
            lock (_Sync)
            {
                seed = _PlanToSeed;
                _PlanToSeed = null;
            }

            if (seed != null && seed.Steps.Count > 0)
            {
                try
                {
                    job.TaskPlan.SetPlan(seed.ToTasks());
                }
                catch (Exception)
                {
                    // An invalid step list leaves the plan empty; the model can still call plan_tasks.
                }
            }
        }

        // After a turn in which the user approved a plan: leave plan mode (auto-approve when the user chose
        // auto-accept) and submit the plan for execution, seeding its steps as the task list.
        private void StartApprovedPlan()
        {
            Mux.Core.Interaction.PlanProposal? plan;
            Mux.Core.Interaction.PlanReviewDecisionEnum decision;
            lock (_Sync)
            {
                plan = _ApprovedPlan;
                decision = _ApprovedDecision;
                _ApprovedPlan = null;
                if (plan != null)
                {
                    _PlanToSeed = plan;
                }
            }

            if (plan == null)
            {
                return;
            }

            SetInteractionMode(decision == Mux.Core.Interaction.PlanReviewDecisionEnum.ApproveAutoAccept
                ? Mux.Core.Interaction.InteractionModeEnum.AutoApprove
                : Mux.Core.Interaction.InteractionModeEnum.Normal);
            WriteNotice("✓ Plan approved. Carrying it out" + (decision == Mux.Core.Interaction.PlanReviewDecisionEnum.ApproveAutoAccept ? " with edits auto-approved." : " with normal approvals."));
            EnqueueOrRun(plan.ToExecutionPrompt());
        }

        /// <summary>
        /// The current turn mode (normal, auto-approve, or plan).
        /// </summary>
        public Mux.Core.Interaction.InteractionModeEnum InteractionMode => _Mode;

        /// <summary>
        /// Cycles the turn mode: normal, auto-approve, plan, and back (Shift+Tab).
        /// </summary>
        public void CycleInteractionMode()
        {
            SetInteractionMode(_Mode switch
            {
                Mux.Core.Interaction.InteractionModeEnum.Normal => Mux.Core.Interaction.InteractionModeEnum.AutoApprove,
                Mux.Core.Interaction.InteractionModeEnum.AutoApprove => Mux.Core.Interaction.InteractionModeEnum.Plan,
                _ => Mux.Core.Interaction.InteractionModeEnum.Normal
            });
        }

        /// <summary>
        /// Sets the turn mode for the next turns and announces it.
        /// </summary>
        /// <param name="mode">The mode.</param>
        public void SetInteractionMode(Mux.Core.Interaction.InteractionModeEnum mode)
        {
            _Mode = mode;
            WriteNotice(mode switch
            {
                Mux.Core.Interaction.InteractionModeEnum.Plan => "Mode: plan. Turns explore read-only and end with a plan for you to approve (Shift+Tab or /plan to leave).",
                Mux.Core.Interaction.InteractionModeEnum.AutoApprove => "Mode: auto-approve. Every tool call runs without asking (Shift+Tab to change).",
                _ => "Mode: normal approvals."
            });
            RefreshSidebar();
            RefreshFooter();
        }

        // "/plan" toggles plan mode; "/plan <prompt>" enters plan mode and submits the prompt.
        private void HandlePlanArgument(string argument)
        {
            if (string.IsNullOrWhiteSpace(argument))
            {
                SetInteractionMode(_Mode == Mux.Core.Interaction.InteractionModeEnum.Plan
                    ? Mux.Core.Interaction.InteractionModeEnum.Normal
                    : Mux.Core.Interaction.InteractionModeEnum.Plan);
                return;
            }

            if (_Mode != Mux.Core.Interaction.InteractionModeEnum.Plan)
            {
                SetInteractionMode(Mux.Core.Interaction.InteractionModeEnum.Plan);
            }

            EnqueueOrRun(argument.Trim());
        }

        /// <summary>
        /// Shows an <c>ask_user</c> question: the options, plus "Other" for a typed answer. Escape dismisses it.
        /// </summary>
        /// <param name="request">The question. Must not be null.</param>
        /// <param name="cancellationToken">Closes the question when cancelled.</param>
        /// <returns>The answer.</returns>
        public async Task<Mux.Core.Interaction.AskUserResponse> AskUserAsync(Mux.Core.Interaction.AskUserRequest request, CancellationToken cancellationToken)
        {
            if (request is null) throw new ArgumentNullException(nameof(request));

            WriteNotice("? " + request.Question);
            List<string> labels = new List<string>();
            foreach (Mux.Core.Interaction.AskUserOption option in request.Options)
            {
                labels.Add(string.IsNullOrWhiteSpace(option.Description) ? option.Label : option.Label + ": " + option.Description);
            }

            const string otherLabel = "Other (type an answer)";
            labels.Add(otherLabel);
            List<string> chosen = new List<string>();
            bool other = false;
            if (request.MultiSelect)
            {
                MultiSelectModal<string> modal = new MultiSelectModal<string>(request.Question + " (Space to check, Enter to confirm)", labels, null);
                _App.Modals.Push(modal);
                object? result;
                using (CancellationTokenRegistration registration = Link(cancellationToken, () => modal.RequestClose(null)))
                {
                    result = await modal.Completion.ConfigureAwait(false);
                }

                if (result is not IReadOnlyList<int> indices)
                {
                    return Mux.Core.Interaction.AskUserResponse.Dismiss();
                }

                foreach (int index in indices)
                {
                    if (index == labels.Count - 1) other = true;
                    else if (index >= 0 && index < request.Options.Count) chosen.Add(request.Options[index].Label);
                }
            }
            else
            {
                WideSelectModal modal = WideSelectModal.Fit(request.Question, labels);
                _App.Modals.Push(modal);
                object? result;
                using (CancellationTokenRegistration registration = Link(cancellationToken, () => modal.RequestClose(-1)))
                {
                    result = await modal.Completion.ConfigureAwait(false);
                }

                int index = result is int value ? value : -1;
                if (index < 0)
                {
                    return Mux.Core.Interaction.AskUserResponse.Dismiss();
                }

                if (index == labels.Count - 1) other = true;
                else chosen.Add(request.Options[index].Label);
            }

            string? typed = null;
            if (other)
            {
                PromptModal prompt = new PromptModal(request.Question, string.Empty);
                _App.Modals.Push(prompt);
                using (CancellationTokenRegistration registration = Link(cancellationToken, () => prompt.RequestClose(null)))
                {
                    typed = await prompt.Completion.ConfigureAwait(false) as string;
                }
            }

            Mux.Core.Interaction.AskUserResponse response = new Mux.Core.Interaction.AskUserResponse { Selected = chosen, OtherText = string.IsNullOrWhiteSpace(typed) ? null : typed };
            if (chosen.Count == 0 && response.OtherText == null)
            {
                return Mux.Core.Interaction.AskUserResponse.Dismiss();
            }

            WriteNotice("  → " + string.Join(", ", chosen) + (response.OtherText != null ? (chosen.Count > 0 ? ", " : string.Empty) + response.OtherText : string.Empty));
            return response;
        }

        /// <summary>
        /// Shows a plan presented with <c>exit_plan</c> and asks the user to approve it (with or without auto-accept)
        /// or keep planning with feedback. An approval is carried out after the current turn ends.
        /// </summary>
        /// <param name="proposal">The plan. Must not be null.</param>
        /// <param name="cancellationToken">Closes the review when cancelled.</param>
        /// <returns>The review.</returns>
        public async Task<Mux.Core.Interaction.PlanReview> ReviewPlanAsync(Mux.Core.Interaction.PlanProposal proposal, CancellationToken cancellationToken)
        {
            if (proposal is null) throw new ArgumentNullException(nameof(proposal));

            WriteNotice("── Proposed plan ──");
            _Conversation.WriteMarkdown(proposal.ToText(), MarkdownOptions.Create());
            WideSelectModal modal = WideSelectModal.Fit("Approve this plan?", new List<string>
            {
                "Approve and auto-accept edits",
                "Approve (ask before edits)",
                "Keep planning (give feedback)"
            });
            _App.Modals.Push(modal);
            object? result;
            using (CancellationTokenRegistration registration = Link(cancellationToken, () => modal.RequestClose(-1)))
            {
                result = await modal.Completion.ConfigureAwait(false);
            }

            int index = result is int value ? value : -1;
            if (index == 0 || index == 1)
            {
                Mux.Core.Interaction.PlanReviewDecisionEnum decision = index == 0
                    ? Mux.Core.Interaction.PlanReviewDecisionEnum.ApproveAutoAccept
                    : Mux.Core.Interaction.PlanReviewDecisionEnum.Approve;
                lock (_Sync)
                {
                    _ApprovedPlan = proposal;
                    _ApprovedDecision = decision;
                }

                return new Mux.Core.Interaction.PlanReview { Decision = decision };
            }

            string? feedback = null;
            if (index == 2)
            {
                PromptModal prompt = new PromptModal("What should change in the plan?", string.Empty);
                _App.Modals.Push(prompt);
                using (CancellationTokenRegistration registration = Link(cancellationToken, () => prompt.RequestClose(null)))
                {
                    feedback = await prompt.Completion.ConfigureAwait(false) as string;
                }
            }

            return new Mux.Core.Interaction.PlanReview
            {
                Decision = Mux.Core.Interaction.PlanReviewDecisionEnum.KeepPlanning,
                Feedback = string.IsNullOrWhiteSpace(feedback) ? "The user did not approve the plan yet; ask what to change or refine it." : feedback!
            };
        }

        // Closes a modal when the turn is cancelled (the turn's token) or, for callers without one, when the shell
        // shuts down. A job's token is already cancelled on shutdown, so one registration covers both.
        private CancellationTokenRegistration Link(CancellationToken token, Action close)
        {
            return token.CanBeCanceled ? token.Register(close) : _Cts.Token.Register(close);
        }

        // When a turn ends with no assistant answer and no error or cancellation, the model finished
        // without a final response — commonly an empty completion after tool calls, which the agent loop
        // treats as "done" and stops on. Without this the transcript renders nothing after the last tool
        // line and the shell looks frozen even though it is idle; surface the outcome instead. When the
        // model's reasoning is hidden (THINK off), its answer may have gone only to the reasoning channel,
        // so point at that lever.
        private void WriteEmptyTurnNoticeIfNeeded(AgentEventProjector projector)
        {
            if (!string.IsNullOrEmpty(projector.CapturedAssistantText)
                || projector.RenderedError
                || projector.WasCancelled)
            {
                return;
            }

            _Conversation.WriteLine(Text.From("⚠ The model ended the turn without a final response.").Yellow());

            if (string.Equals(_ThinkingLabel, "off", StringComparison.OrdinalIgnoreCase))
            {
                _Conversation.WriteLine(Text.From(
                    "  It may have replied only in its reasoning, which is hidden while THINK is off for this endpoint — enable it and retry to see the model's steps.").Dim());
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
                queued = new List<string>(_PendingPrompts);
                paused = _QueuePaused;

                // Rows: a blank spacer, the header, then one row per queued prompt (capped).
                int desired = queued.Count == 0 ? 0 : Math.Min(queued.Count + 2, MaxQueueStripRows);
                if (desired != _QueueHeight)
                {
                    _QueueHeight = desired;
                    RebuildLayoutNoLock();
                }
            }

            RenderQueueStrip(queued, paused);
        }

        // Grows or shrinks the composer to fit its current line count (up to a cap), so Ctrl+J newlines are
        // visible as they are typed. Called after any composer edit; rebuilds the layout only on a change.
        private void RefreshComposerLayout()
        {
            Interlocked.Exchange(ref _LastComposerInputMs, _App.NowMilliseconds);
            UpdateSlashSuggestions();
            UpdateMentionSuggestions();

            int desired = Math.Clamp(ComposerLineCount(), 1, MaxComposerRows);
            lock (_Sync)
            {
                if (desired == _ComposerHeight)
                {
                    return;
                }

                _ComposerHeight = desired;
                RebuildLayoutNoLock();
            }
        }

        // Rebuilds both layout variants from the current composer/queue heights and re-applies the active
        // one. Caller must hold _Sync.
        private void RebuildLayoutNoLock()
        {
            BuildLayouts(_ComposerHeight, _QueueHeight);
            bool collapse = _ManualCollapsed || _Backend.Size.Width < CollapseThreshold;
            _App.Layout = collapse ? _CollapsedLayout : _ExpandedLayout;
            _CollapsedApplied = collapse;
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

            string hint = paused ? "paused — editing" : "CTRL-G/edit";
            _QueuePane.WriteLine(Text.From($"QUEUED ({queued.Count}) · {hint}").Yellow().Bold());

            // A spacer row and a header row, then up to MaxQueueStripRows-2 prompt rows; the last row
            // summarizes any excess.
            int promptRows = MaxQueueStripRows - 2;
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

            _QueuePane.WriteLine(Text.From($"  …and {queued.Count - (promptRows - 1)} more").Dim());
        }


        // Opens the queue editor. Processing pauses while it is open so a turn finishing mid-edit does not
        // start the next prompt; on close the edited list becomes the queue and processing resumes.
        private void OpenQueueEditor()
        {
            List<string> snapshot;
            lock (_Sync)
            {
                _QueuePaused = true;
                snapshot = new List<string>(_PendingPrompts);
            }

            UpdateQueueStrip();
            RefreshSidebar();

            QueueEditorModal modal = new QueueEditorModal(snapshot);
            _App.Modals.Push(modal);
            _ = ResolveQueueEditorAsync(modal);
        }

        // Opens the tasks viewer for the focused job's plan, letting a human inspect and annotate task
        // status and notes. Changes apply to the live plan, so they persist and show in the sidebar.
        private void OpenTasksModal()
        {
            Job? planJob;
            lock (_Sync)
            {
                planJob = _ActiveJob ?? _JobManager.FocusedJob;
            }

            Mux.Core.Tasks.TaskPlan plan = planJob?.TaskPlan ?? new Mux.Core.Tasks.TaskPlan();
            TasksModal modal = new TasksModal(plan);
            _App.Modals.Push(modal);
            _ = ResolveTasksModalAsync(modal);
        }

        private async Task ResolveTasksModalAsync(TasksModal modal)
        {
            await modal.Completion.ConfigureAwait(false);
            RefreshSidebar();
            AutoSave();
        }

        private async Task ResolveQueueEditorAsync(QueueEditorModal modal)
        {
            object? result = await modal.Completion.ConfigureAwait(false);

            string? next = null;
            lock (_Sync)
            {
                if (result is List<string> edited)
                {
                    _PendingPrompts.Clear();
                    _PendingPrompts.AddRange(edited);
                }

                _QueuePaused = false;

                // Resume: if the model is idle and prompts remain, start the next one in order.
                if (!_TurnInFlight && _PendingPrompts.Count > 0)
                {
                    _TurnInFlight = true;
                    next = _PendingPrompts[0];
                    _PendingPrompts.RemoveAt(0);
                }
            }

            UpdateQueueStrip();
            RefreshSidebar();
            RefreshFooter();

            if (next != null)
            {
                RunTurn(next);
            }
        }

        // Opens the prompt-profile editor. Empty fields are pre-filled with their built-in defaults so the
        // user sees the effective prompt; on save, a field still equal to its default is stored empty
        // (inherit), and the active profile is persisted and applied live.
        private void OpenPromptEditor()
        {
            List<PromptProfile> stored = SettingsLoader.LoadPrompts();
            if (stored.Count == 0)
            {
                stored = new List<PromptProfile> { new PromptProfile { Name = "Default", IsActive = true } };
            }

            List<PromptProfile> display = new List<PromptProfile>();
            foreach (PromptProfile p in stored)
            {
                display.Add(new PromptProfile
                {
                    Name = p.Name,
                    IsActive = p.IsActive,
                    SystemPrompt = string.IsNullOrWhiteSpace(p.SystemPrompt) ? Defaults.SystemPrompt : p.SystemPrompt,
                    ToolsDisabledPrompt = string.IsNullOrWhiteSpace(p.ToolsDisabledPrompt) ? Defaults.ToolsDisabledSystemPrompt : p.ToolsDisabledPrompt,
                    CompactionPrompt = string.IsNullOrWhiteSpace(p.CompactionPrompt) ? Defaults.CompactionSystemPrompt : p.CompactionPrompt
                });
            }

            PromptEditorModal modal = new PromptEditorModal(display);
            _App.Modals.Push(modal);
            _ = ResolvePromptEditorAsync(modal);
        }

        private void OpenPromptCatalog()
        {
            // The catalog modal applies each override in-process through PromptResolver as it is edited, so no
            // completion result needs to be persisted here.
            PromptCatalogModal modal = new PromptCatalogModal();
            _App.Modals.Push(modal);
        }

        private async Task ResolvePromptEditorAsync(PromptEditorModal modal)
        {
            object? result = await modal.Completion.ConfigureAwait(false);
            if (result is not List<PromptProfile> edited || edited.Count == 0)
            {
                return;
            }

            // Store a field that still matches its built-in default as empty, so it keeps inheriting.
            PromptProfile? active = null;
            foreach (PromptProfile p in edited)
            {
                if (p.SystemPrompt == Defaults.SystemPrompt) p.SystemPrompt = string.Empty;
                if (p.ToolsDisabledPrompt == Defaults.ToolsDisabledSystemPrompt) p.ToolsDisabledPrompt = string.Empty;
                if (p.CompactionPrompt == Defaults.CompactionSystemPrompt) p.CompactionPrompt = string.Empty;

                if (p.IsActive && active == null)
                {
                    active = p;
                }
            }

            if (active == null)
            {
                active = edited[0];
                active.IsActive = true;
            }

            SettingsLoader.SavePrompts(edited);
            _OnPromptProfileSelected?.Invoke(active);
            WriteNotice($"Prompt profile: {active.Name}");
        }

        private void CancelActiveTurn()
        {
            Job? active;
            lock (_Sync)
            {
                active = _ActiveJob;
            }

            if (active != null)
            {
                _ = _JobManager.CancelAsync(active.Id, _Cts.Token);
            }
        }

        private void StartThinking()
        {
            // TUIKit's ActivityIndicator owns the spinner-and-rotating-phrase state machine (its default
            // braille frames match mux's). Phrases are shuffled so the sequential rotation still feels
            // varied, the way mux's per-swap random pick did.
            ActivityIndicator indicator = new ActivityIndicator
            {
                Phrases = TuiPresentation.ShuffledThinkingPhrases()
            };
            CancellationTokenSource cts = new CancellationTokenSource();

            lock (_ThinkingSync)
            {
                // Idempotent: a second start while one is already running (e.g. a heartbeat arriving before
                // the prior indicator was dismissed) keeps the existing indicator rather than leaking it.
                if (_ThinkingActive)
                {
                    cts.Dispose();
                    return;
                }

                _ThinkingIndicator = indicator;
                _ThinkingActive = true;
                _ThinkingCts = cts;
                _ThinkingHandle = _Conversation.WriteLine(Text.From(indicator.CurrentLine).Dim());
            }

            _ = AnimateThinkingAsync(cts.Token);
        }

        private void StopThinking()
        {
            CancellationTokenSource? cts;
            lock (_ThinkingSync)
            {
                if (!_ThinkingActive)
                {
                    return;
                }

                _ThinkingActive = false;
                _ThinkingHandle?.Update(StyledText.Empty);
                _ThinkingHandle = null;
                _ThinkingIndicator = null;
                cts = _ThinkingCts;
                _ThinkingCts = null;
            }

            try
            {
                cts?.Cancel();
                cts?.Dispose();
            }
            catch (ObjectDisposedException)
            {
            }
        }

        private async Task AnimateThinkingAsync(CancellationToken cancellationToken)
        {
            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    await Task.Delay(130, cancellationToken).ConfigureAwait(false);

                    lock (_ThinkingSync)
                    {
                        if (!_ThinkingActive || _ThinkingHandle == null || _ThinkingIndicator == null)
                        {
                            return;
                        }

                        // The indicator advances its spinner every tick and rotates the phrase on its own
                        // schedule (default every 30 ticks ≈ four seconds).
                        _ThinkingIndicator.Tick();
                        _ThinkingHandle.Update(Text.From(_ThinkingIndicator.CurrentLine).Dim());
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
        }


        private void RouteSlash(string input)
        {
            // Built-in and custom (hooks.json) commands win; a skill with the same name is only reached when
            // neither claims the input.
            bool handled = TryHandleEndpointCommand(input) || TryHandleToastCommand(input) || (_SlashHandler != null && _SlashHandler(input));
            if (!handled && !TryInvokeSkill(input))
            {
                _Conversation.WriteLine(Text.From($"Unknown command: {input}").Yellow());
            }
        }

        private bool TryHandleEndpointCommand(string input)
        {
            string text = input.Trim();
            int space = text.IndexOfAny(new[] { ' ', '\t' });
            if (space < 0 || !text.Substring(0, space).Equals("/endpoint", StringComparison.OrdinalIgnoreCase)) return false;
            string name = text.Substring(space + 1).Trim();
            if (name.Length == 0) return false;
            foreach (EndpointConfig endpoint in LoadEndpointsSafe())
                if (endpoint.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    SwitchEndpoint(endpoint);
                    return true;
                }
            _Composer.Text = "/endpoint " + name;
            RefreshComposerLayout();
            if (_SlashSuggestions.Count == 0) WriteNotice("Endpoint not found: " + name);
            return true;
        }

        // Intentionally kept outside the catalog: diagnostic commands must not appear in menus or palettes.
        private bool TryHandleToastCommand(string input)
        {
            string trimmed = input.Trim();
            if (!trimmed.StartsWith("/toast", StringComparison.OrdinalIgnoreCase)
                || (trimmed.Length > 6 && !char.IsWhiteSpace(trimmed[6]))) return false;
            string argument = trimmed.Length > 6 ? trimmed.Substring(6).Trim() : string.Empty;
            int separator = argument.IndexOfAny(new[] { ' ', '\t' });
            string level = separator < 0 ? argument : argument.Substring(0, separator);
            string message = separator < 0 ? string.Empty : argument.Substring(separator + 1).Trim();
            if (level.Length == 0 || level == "?" || level.Equals("help", StringComparison.OrdinalIgnoreCase))
            {
                WriteNotice("Toast severities: debug (info styling), info, success, warn/warning, error.");
                WriteNotice("Usage: /toast <severity> [message]");
                return true;
            }
            NotificationSeverity severity;
            switch (level.ToLowerInvariant())
            {
                case "debug":
                case "info": severity = NotificationSeverity.Info; break;
                case "success": severity = NotificationSeverity.Success; break;
                case "warn":
                case "warning": severity = NotificationSeverity.Warning; break;
                case "error": severity = NotificationSeverity.Error; break;
                default:
                    WriteNotice("Unknown toast severity: " + level + ". Use /toast ? to list levels.");
                    return true;
            }
            _App.Notify(message.Length > 0 ? message : char.ToUpperInvariant(level[0]) + level.Substring(1).ToLowerInvariant() + " test toast", severity);
            return true;
        }

        private bool RecallPrevious()
        {
            if (_PromptHistory.TryPrevious(_Composer.Text ?? string.Empty, out string entry))
            {
                _Composer.Text = entry;
                RefreshComposerLayout();
                return true;
            }

            return false;
        }

        private bool RecallNext()
        {
            if (_PromptHistory.TryNext(out string entry))
            {
                _Composer.Text = entry;
                RefreshComposerLayout();
                return true;
            }

            return false;
        }

        // Absolute caret offset into the composer's newline-normalized text, counting each line break as a
        // single character. Word edits and word navigation work on this flat offset so they cross line
        // boundaries the same way the underlying editor's Backspace/DeleteForward do.
        private int ComposerCaretOffset(string normalized)
        {
            int row = _Composer.CaretRow;
            int col = _Composer.CaretColumn;
            string[] lines = normalized.Split('\n');
            int offset = 0;
            for (int r = 0; r < row && r < lines.Length; r++)
            {
                offset += lines[r].Length + 1;
            }

            if (row >= 0 && row < lines.Length)
            {
                offset += Math.Min(col, lines[row].Length);
            }

            return offset;
        }

        // Scans backward from an offset over a run of trailing whitespace and then the word before it,
        // returning the resulting offset. Line breaks count as whitespace, so a caret at column 0 eats the
        // break and the previous line's last word — matching Claude Code / Codex and readline's Ctrl+W.

        // Scans forward from an offset over a run of leading whitespace and then the word after it.

        // Ctrl+Backspace / Ctrl+W / Alt+Backspace: delete the word before the caret, crossing a line break
        // when the caret sits at the start of a line.
        private void DeletePreviousWord()
        {
            string text = _Composer.Text.Replace("\r\n", "\n").Replace("\r", "\n");
            int caret = ComposerCaretOffset(text);
            int target = TuiPresentation.WordStartBefore(text, caret);
            int count = caret - target;
            if (count <= 0)
            {
                count = caret > 0 ? 1 : 0;
            }

            for (int k = 0; k < count; k++)
            {
                _Composer.Backspace();
            }

            RefreshComposerLayout();
        }

        // Ctrl+Delete: delete the word after the caret, crossing a line break at the end of a line.
        private void DeleteNextWord()
        {
            string text = _Composer.Text.Replace("\r\n", "\n").Replace("\r", "\n");
            int caret = ComposerCaretOffset(text);
            int target = TuiPresentation.WordEndAfter(text, caret);
            int count = target - caret;
            if (count <= 0)
            {
                count = caret < text.Length ? 1 : 0;
            }

            for (int k = 0; k < count; k++)
            {
                _Composer.DeleteForward();
            }

            RefreshComposerLayout();
        }

        // Ctrl+Left: move the caret to the start of the previous word.
        private void MoveComposerWordLeft()
        {
            string text = _Composer.Text.Replace("\r\n", "\n").Replace("\r", "\n");
            int caret = ComposerCaretOffset(text);
            int target = TuiPresentation.WordStartBefore(text, caret);
            int steps = caret - target;
            if (steps <= 0 && caret > 0)
            {
                steps = 1;
            }

            for (int k = 0; k < steps; k++)
            {
                _Composer.MoveLeft();
            }

            RefreshComposerLayout();
        }

        // Ctrl+Right: move the caret to the end of the next word.
        private void MoveComposerWordRight()
        {
            string text = _Composer.Text.Replace("\r\n", "\n").Replace("\r", "\n");
            int caret = ComposerCaretOffset(text);
            int target = TuiPresentation.WordEndAfter(text, caret);
            int steps = target - caret;
            if (steps <= 0 && caret < text.Length)
            {
                steps = 1;
            }

            for (int k = 0; k < steps; k++)
            {
                _Composer.MoveRight();
            }

            RefreshComposerLayout();
        }

        // Ctrl+A: move the caret to the start of the current line.
        private void MoveComposerLineStart()
        {
            while (_Composer.CaretColumn > 0)
            {
                _Composer.MoveLeft();
            }

            RefreshComposerLayout();
        }

        // Ctrl+U: delete from the caret back to the start of the current line.
        private void DeleteToLineStart()
        {
            int count = _Composer.CaretColumn;
            for (int k = 0; k < count; k++)
            {
                _Composer.Backspace();
            }

            RefreshComposerLayout();
        }

        // Ctrl+K: delete from the caret to the end of the current line.
        private void DeleteToLineEnd()
        {
            _Composer.KillToEndOfLine();
            RefreshComposerLayout();
        }

        private void EchoPrompt(string prompt)
        {
            // "> <prompt>" with a leading blank line; ">" in green, the prompt in grey. A multi-line
            // prompt keeps its newlines: the first line follows the ">" marker and each subsequent line
            // is indented to align under it. The thinking indicator is shown directly beneath the prompt.
            _Conversation.WriteLine(Text.From(string.Empty));

            string[] lines = (prompt ?? string.Empty).Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');
            _PinnedPrompt.Clear();
            _PinnedPrompt.WriteLine(Text.From(PromptText + lines[0], _InputSurface));
            for (int i = 1; i < lines.Length; i++) _PinnedPrompt.WriteLine(Text.From(lines[i], _InputSurface));
            _HasPinnedPrompt = true;
            _PromptPinned = false;
            lock (_Sync) RebuildLayoutNoLock();

            _CurrentPromptLine?.Update(_CurrentPromptText);
            _CurrentPromptText = Text.From(PromptText, _InputSurface).Green().Bold().Append(Text.From(lines[0], _InputSurface));
            _CurrentPromptLine = _Conversation.WriteLine(Text.From(PromptText, _InputSurface.WithBackground(_CurrentPromptMarker)).Green().Bold()
                .Append(Text.From(lines[0], _InputSurface)));

            string indent = new string(' ', PromptText.Length);
            for (int i = 1; i < lines.Length; i++)
            {
                _Conversation.WriteLine(Text.From(indent + lines[i], _InputSurface));
            }
        }

        private void AutoSave()
        {
            if (_Store == null)
            {
                return;
            }

            _ = SaveQuietlyAsync();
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

        private void SaveSession()
        {
            if (_Store == null)
            {
                WriteNotice("Session persistence is disabled.");
                return;
            }

            _ = SaveWithNoticeAsync();
        }

        /// <summary>
        /// Exports the current session to a self-contained HTML file and a Markdown file in the working
        /// directory, then posts a notice with the paths. Server-free: it renders the in-memory snapshot
        /// directly, so it works even when session persistence is disabled.
        /// </summary>
        private void ExportSession()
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

                WriteNotice("✓ Exported session to " + htmlPath + " and " + mdPath);
            }
            catch (Exception ex)
            {
                WriteNotice("Export failed: " + ex.Message);
            }
        }

        /// <summary>
        /// Loads user keybinding overrides and drops any whose chord cannot be parsed, so a typo in
        /// keybindings.json disables that one binding rather than crashing startup. A null/empty chord is a
        /// valid "unbind" instruction and is kept.
        /// </summary>
        /// <returns>The validated override map (command id to chord, or null to unbind).</returns>
        private static Dictionary<string, string?> LoadValidatedKeybindingOverrides()
        {
            Dictionary<string, string?> raw = SettingsLoader.LoadKeybindings();
            Dictionary<string, string?> valid = new Dictionary<string, string?>(StringComparer.Ordinal);

            foreach (KeyValuePair<string, string?> entry in raw)
            {
                if (string.IsNullOrWhiteSpace(entry.Value))
                {
                    // An explicit unbind.
                    valid[entry.Key] = null;
                    continue;
                }

                try
                {
                    KeyChord.Parse(entry.Value);
                    valid[entry.Key] = entry.Value;
                }
                catch (Exception)
                {
                    // Unparseable chord: skip this override, leaving the command's built-in chord intact.
                }
            }

            return valid;
        }

        /// <summary>
        /// Runs the user-prompt-submit hooks synchronously and returns whether the prompt may proceed.
        /// Surfaces hook stdout as notices; a blocking hook that vetoes writes a warning and returns false.
        /// </summary>
        /// <param name="prompt">The submitted prompt.</param>
        /// <returns>True to accept the prompt; false when a hook vetoed it.</returns>
        private bool PassesPromptSubmitHooks(string prompt)
        {
            try
            {
                string payload = System.Text.Json.JsonSerializer.Serialize(new { @event = "user-prompt-submit", prompt });
                IReadOnlyList<Mux.Core.Plugins.HookRunResult> results = _HookRunner
                    .RunAsync(_PluginRegistry!, Mux.Core.Plugins.HookEventEnum.UserPromptSubmit, payload, _HookWorkingDirectory, _Cts.Token)
                    .GetAwaiter()
                    .GetResult();

                foreach (Mux.Core.Plugins.HookRunResult result in results)
                {
                    if (!string.IsNullOrEmpty(result.StdOut))
                    {
                        WriteNotice("[hook " + result.HookName + "] " + result.StdOut);
                    }
                }

                if (Mux.Core.Plugins.HookRunner.WasVetoed(results))
                {
                    WriteNotice("⚠ Prompt blocked by a hook.");
                    return false;
                }

                return true;
            }
            catch (OperationCanceledException)
            {
                return true;
            }
            catch (Exception)
            {
                // A hook failure must never wedge submission; accept the prompt.
                return true;
            }
        }

        private async Task FireLifecycleHooksAsync(Mux.Core.Plugins.HookEventEnum hookEvent, string payload)
        {
            if (_PluginRegistry == null)
            {
                return;
            }

            try
            {
                IReadOnlyList<Mux.Core.Plugins.HookRunResult> results = await _HookRunner
                    .RunAsync(_PluginRegistry, hookEvent, payload, _HookWorkingDirectory, _Cts.Token)
                    .ConfigureAwait(false);

                foreach (Mux.Core.Plugins.HookRunResult result in results)
                {
                    if (!result.Started)
                    {
                        PostNotice("[hook " + result.HookName + "] failed to start: " + result.StdErr);
                    }
                    else if (!string.IsNullOrEmpty(result.StdOut))
                    {
                        PostNotice("[hook " + result.HookName + "] " + result.StdOut);
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception)
            {
            }
        }

        private void RunCustomCommand(Mux.Core.Plugins.CustomCommandDefinition definition)
        {
            WriteNotice("running /" + definition.Name + "…");
            _ = RunCustomCommandAsync(definition);
        }

        private async Task RunCustomCommandAsync(Mux.Core.Plugins.CustomCommandDefinition definition)
        {
            try
            {
                Mux.Core.Plugins.HookRunResult result = await new Mux.Core.Plugins.CustomCommandRunner()
                    .RunAsync(definition, _HookWorkingDirectory, _Cts.Token)
                    .ConfigureAwait(false);

                if (!result.Started)
                {
                    PostNotice("/" + definition.Name + " failed to start: " + result.StdErr);
                    return;
                }

                if (!string.IsNullOrEmpty(result.StdOut))
                {
                    PostNotice(result.StdOut);
                }

                if (!string.IsNullOrEmpty(result.StdErr))
                {
                    PostNotice(result.StdErr);
                }

                if (result.ExitCode != 0)
                {
                    PostNotice("/" + definition.Name + " exited with code " + result.ExitCode + ".");
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                PostNotice("/" + definition.Name + " failed: " + ex.Message);
            }
        }

        /// <summary>
        /// Restores the working tree to the state before the most recent turn, if checkpointing is active.
        /// </summary>
        private void UndoLastTurn()
        {
            if (_CheckpointManager == null)
            {
                WriteNotice("Undo is unavailable (not a git repository).");
                return;
            }

            try
            {
                Mux.Core.Checkpoints.Checkpoint? restored = _CheckpointManager.UndoAsync(_Cts.Token).GetAwaiter().GetResult();
                if (restored == null)
                {
                    WriteNotice("Nothing to undo.");
                    return;
                }

                WriteNotice("✓ Undid \"" + restored.Label + "\" — working tree restored. Use /redo to reapply.");
            }
            catch (Exception ex)
            {
                WriteNotice("Undo failed: " + ex.Message);
            }
        }

        /// <summary>
        /// Re-applies the most recently undone change, if checkpointing is active.
        /// </summary>
        private void RedoLastUndo()
        {
            if (_CheckpointManager == null)
            {
                WriteNotice("Redo is unavailable (not a git repository).");
                return;
            }

            try
            {
                Mux.Core.Checkpoints.Checkpoint? restored = _CheckpointManager.RedoAsync(_Cts.Token).GetAwaiter().GetResult();
                if (restored == null)
                {
                    WriteNotice("Nothing to redo.");
                    return;
                }

                WriteNotice("✓ Redid \"" + restored.Label + "\" — working tree reapplied.");
            }
            catch (Exception ex)
            {
                WriteNotice("Redo failed: " + ex.Message);
            }
        }



        private async Task SaveWithNoticeAsync()
        {
            try
            {
                await SaveSessionAsync().ConfigureAwait(false);
                WriteNotice("✓ Session saved.");
            }
            catch (Exception ex)
            {
                WriteNotice("Save failed: " + ex.Message);
            }
        }

        // Command handler (menu / keybinding / bare "/cwd"): report the current working directory.
        private void ShowWorkingDirectory()
        {
            WriteNotice($"Working directory: {_HookWorkingDirectory}");
        }

        // Slash-argument handler ("/cwd <path>"): change the working directory for subsequent turns, or
        // report the current directory when called with no path.
        private void ChangeWorkingDirectory(string argument)
        {
            if (string.IsNullOrWhiteSpace(argument))
            {
                ShowWorkingDirectory();
                return;
            }

            Mux.Core.Utility.WorkingDirectoryResolution resolution =
                Mux.Core.Utility.WorkingDirectoryResolver.Resolve(_HookWorkingDirectory, argument);
            if (!resolution.Ok)
            {
                WriteNotice("⚠ " + resolution.Error);
                return;
            }

            ApplyWorkingDirectory(resolution.Path);
        }

        private void ApplyWorkingDirectory(string directory)
        {
            _HookWorkingDirectory = directory;

            // Re-probe git so /undo and /redo target the new directory's repository (or disable them when it
            // is not a work tree). The checkpoint history from the previous directory is intentionally dropped.
            try
            {
                Mux.Core.Checkpoints.GitCheckpointService service = new Mux.Core.Checkpoints.GitCheckpointService(directory);
                _CheckpointManager = service.IsRepositoryAsync(_Cts.Token).GetAwaiter().GetResult()
                    ? new Mux.Core.Checkpoints.CheckpointManager(service)
                    : null;
            }
            catch (Exception)
            {
                _CheckpointManager = null;
            }

            // Update the per-turn agent options: the working directory tools resolve against and the
            // re-substituted {WorkingDirectory} in the system prompt, so the next turn uses the new directory.
            _OnWorkingDirectoryChanged?.Invoke(directory);

            WriteNotice($"Working directory changed to {directory}");
        }

        // Command handlers for /label and /tag. The no-argument form lists current metadata; the argument
        // form adds/sets or (with an "rm"/"remove"/"-" prefix) removes. All work runs off the shared
        // SessionManager so normalization and dedupe match every other surface.
        private void ShowSessionLabels()
        {
            _ = ShowSessionLabelsAsync();
        }

        private void ShowSessionTags()
        {
            _ = ShowSessionTagsAsync();
        }

        private void HandleLabelArgument(string argument)
        {
            _ = HandleLabelAsync(argument ?? string.Empty);
        }

        private void HandleTagArgument(string argument)
        {
            _ = HandleTagAsync(argument ?? string.Empty);
        }

        private string ActiveSessionId()
        {
            return string.IsNullOrEmpty(_ActiveSessionId) ? _JobManager.SessionId : _ActiveSessionId;
        }

        // Ensure the active session has a file on disk before a metadata mutation loads it (a brand-new
        // session may not have been saved yet). Persisting preserves any labels/tags already stored.
        private async Task EnsureSessionPersistedAsync()
        {
            if (_Store == null) return;
            string id = ActiveSessionId();
            SessionSnapshot? existing = await _Store.LoadAsync(id, _Cts.Token).ConfigureAwait(false);
            if (existing == null)
            {
                SessionSnapshot snapshot = BuildSnapshot();
                await new SessionService(_Store).PersistConversationAsync(snapshot, _Cts.Token).ConfigureAwait(false);
            }
        }

        private async Task ShowSessionLabelsAsync()
        {
            if (_Store == null) { WriteNotice("Session persistence is disabled."); return; }

            SessionSnapshot? snapshot = await _Store.LoadAsync(ActiveSessionId(), _Cts.Token).ConfigureAwait(false);
            List<string> labels = snapshot?.Labels ?? new List<string>();
            WriteNotice("Labels: " + (labels.Count == 0 ? "(none)" : string.Join(", ", labels)));
        }

        private async Task ShowSessionTagsAsync()
        {
            if (_Store == null) { WriteNotice("Session persistence is disabled."); return; }

            SessionSnapshot? snapshot = await _Store.LoadAsync(ActiveSessionId(), _Cts.Token).ConfigureAwait(false);
            List<Mux.Core.Sessions.SessionTag> tags = snapshot?.Tags ?? new List<Mux.Core.Sessions.SessionTag>();
            WriteNotice("Tags: " + (tags.Count == 0 ? "(none)" : string.Join(", ", tags.ConvertAll(t => t.Key + ": " + t.Value))));
        }

        private async Task HandleLabelAsync(string argument)
        {
            if (_Store == null) { WriteNotice("Session persistence is disabled."); return; }

            argument = argument.Trim();
            if (argument.Length == 0) { await ShowSessionLabelsAsync().ConfigureAwait(false); return; }

            try
            {
                await EnsureSessionPersistedAsync().ConfigureAwait(false);
                Mux.Core.Sessions.SessionManager manager = new Mux.Core.Sessions.SessionManager(_Store);
                string id = ActiveSessionId();

                if (TuiPresentation.TryStripRemovePrefix(argument, out string toRemove))
                {
                    Mux.Core.Sessions.SessionInfo? info = await manager.RemoveLabelAsync(id, toRemove, _Cts.Token).ConfigureAwait(false);
                    WriteNotice(info == null ? "No active session to update." : "✓ Removed label. " + TuiPresentation.DescribeLabels(info));
                }
                else
                {
                    Mux.Core.Sessions.SessionInfo? info = await manager.AddLabelAsync(id, argument, _Cts.Token).ConfigureAwait(false);
                    WriteNotice(info == null ? "No active session to update." : "✓ Labeled. " + TuiPresentation.DescribeLabels(info));
                }
            }
            catch (ArgumentException ex)
            {
                WriteNotice("⚠  " + ex.Message.TrimEnd('.'));
            }
        }

        private async Task HandleTagAsync(string argument)
        {
            if (_Store == null) { WriteNotice("Session persistence is disabled."); return; }

            argument = argument.Trim();
            if (argument.Length == 0) { await ShowSessionTagsAsync().ConfigureAwait(false); return; }

            try
            {
                await EnsureSessionPersistedAsync().ConfigureAwait(false);
                Mux.Core.Sessions.SessionManager manager = new Mux.Core.Sessions.SessionManager(_Store);
                string id = ActiveSessionId();

                if (TuiPresentation.TryStripRemovePrefix(argument, out string keyToRemove))
                {
                    Mux.Core.Sessions.SessionInfo? info = await manager.RemoveTagAsync(id, keyToRemove, _Cts.Token).ConfigureAwait(false);
                    WriteNotice(info == null ? "No active session to update." : "✓ Removed tag. " + TuiPresentation.DescribeTags(info));
                    return;
                }

                int colon = argument.IndexOf(':');
                if (colon < 0)
                {
                    WriteNotice("⚠  Use /tag key: value (or /tag rm key)");
                    return;
                }

                string key = argument.Substring(0, colon);
                string value = argument.Substring(colon + 1);
                Mux.Core.Sessions.SessionInfo? tagged = await manager.SetTagAsync(id, key, value, _Cts.Token).ConfigureAwait(false);
                WriteNotice(tagged == null ? "No active session to update." : "✓ Tagged. " + TuiPresentation.DescribeTags(tagged));
            }
            catch (ArgumentException ex)
            {
                WriteNotice("⚠  " + ex.Message.TrimEnd('.'));
            }
        }

        // Slash-argument handler for /rename (alias /title): names the active session and shows that name in the
        // terminal tab. "/rename <name>" sets it, a bare "/rename" asks for it (filled in with the current name),
        // and "/rename --reset" drops the name and gives the tab its original title back. The name is pinned in
        // the session store, so other surfaces show it and automatic titling leaves it alone.
        private void HandleRenameArgument(string argument)
        {
            _ = HandleRenameAsync(argument ?? string.Empty);
        }

        private async Task HandleRenameAsync(string argument)
        {
            try
            {
                string title = argument.Trim();
                if (string.Equals(title, "--reset", StringComparison.OrdinalIgnoreCase))
                {
                    await ResetSessionNameAsync().ConfigureAwait(false);
                    return;
                }

                if (title.Length == 0)
                {
                    PromptModal prompt = new PromptModal("Rename session", await CurrentSessionNameAsync().ConfigureAwait(false));
                    _App.Modals.Push(prompt);
                    object? entered = await prompt.Completion.ConfigureAwait(false);
                    title = (entered as string ?? string.Empty).Trim();
                    if (title.Length == 0)
                    {
                        return;
                    }
                }

                if (_Store == null)
                {
                    _App.SetTerminalTitle(title);
                    WriteNotice($"✓ Terminal title set to \"{_App.TerminalTitle}\". Session persistence is disabled, so the session itself is not renamed.");
                    return;
                }

                await EnsureSessionPersistedAsync().ConfigureAwait(false);
                SessionInfo? updated = await new SessionManager(_Store).RenameAsync(ActiveSessionId(), title, _Cts.Token).ConfigureAwait(false);
                if (updated == null)
                {
                    WriteNotice("⚠  Rename failed: the session could not be loaded.");
                    return;
                }

                _App.SetTerminalTitle(updated.Title);
                WriteNotice($"✓ Renamed to \"{updated.Title}\".");
            }
            catch (OperationCanceledException)
            {
                // Shutting down.
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                WriteNotice("⚠  Rename failed: " + ex.Message.TrimEnd('.'));
            }
        }

        // The name the bare /rename prompt starts from: the tab title if Mux set one, else the session's pinned name.
        // An automatic title is not offered, since it is not a name the user chose.
        private async Task<string> CurrentSessionNameAsync()
        {
            string? shown = _App.TerminalTitle;
            if (!string.IsNullOrEmpty(shown) || _Store == null)
            {
                return shown ?? string.Empty;
            }

            SessionSnapshot? snapshot = await _Store.LoadAsync(ActiveSessionId(), _Cts.Token).ConfigureAwait(false);
            return snapshot != null && snapshot.TitlePinned ? snapshot.Title : string.Empty;
        }

        private async Task ResetSessionNameAsync()
        {
            if (_Store != null)
            {
                await new SessionManager(_Store).SetTitlePinnedAsync(ActiveSessionId(), false, _Cts.Token).ConfigureAwait(false);
            }

            _App.SetTerminalTitle(null);
            WriteNotice("✓ Session name cleared. The terminal tab shows its original title again.");
        }

        // Shows a session's name in the terminal tab when the user pinned one, and the terminal's own title when not.
        private void ApplySessionTitleToTerminal(string title, bool pinned)
        {
            string? desired = pinned && !string.IsNullOrWhiteSpace(title) ? title : null;
            if (!string.Equals(_App.TerminalTitle, desired, StringComparison.Ordinal))
            {
                _App.SetTerminalTitle(desired);
            }
        }

        private async Task SyncTerminalTitleFromStoreAsync(string sessionId)
        {
            if (_Store == null)
            {
                return;
            }

            SessionSnapshot? snapshot;
            try
            {
                snapshot = await _Store.LoadAsync(sessionId, _Cts.Token).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // A file mid-replace or a shutdown: the next change event brings the title in line.
                return;
            }

            if (snapshot != null && string.Equals(sessionId, ActiveSessionId(), StringComparison.Ordinal))
            {
                ApplySessionTitleToTerminal(snapshot.Title, snapshot.TitlePinned);
            }
        }

        // The widest a session title may render in the /sessions browser before it is truncated.
        private const int SessionTitleColumnMax = 72;

        private void OpenSessionBrowser()
        {
            if (_Store == null)
            {
                _App.Modals.Push(new MessageModal("Sessions", "Session persistence is disabled.", new List<string> { "OK" }));
                return;
            }

            IReadOnlyList<SessionSnapshot> loaded = _Store.ListAsync(_Cts.Token).GetAwaiter().GetResult();
            if (loaded.Count == 0)
            {
                _App.Modals.Push(new MessageModal("Sessions", "No saved sessions.", new List<string> { "OK" }));
                return;
            }

            // Sort newest-updated first (falling back to creation time) so a session just created on any
            // surface appears at the top — matching the Desktop sidebar and Web dashboard ordering. The store
            // enumerates files in arbitrary filesystem order, which otherwise buries a new session mid-list.
            List<SessionSnapshot> sessions = new List<SessionSnapshot>(loaded);
            sessions.Sort((a, b) =>
            {
                int byUpdated = b.UpdatedUtc.CompareTo(a.UpdatedUtc);
                return byUpdated != 0 ? byUpdated : b.CreatedUtc.CompareTo(a.CreatedUtc);
            });

            // Title / last-updated / model / id, each column on one vertical axis. Titles are capped so a single
            // very long one cannot push the other columns off-screen; the modal sizes to the widest row.
            List<IReadOnlyList<string>> rows = new List<IReadOnlyList<string>>();
            foreach (SessionSnapshot session in sessions)
            {
                string title = string.IsNullOrWhiteSpace(session.Title) ? session.Id : session.Title;
                DateTime updated = session.UpdatedUtc == default ? session.CreatedUtc : session.UpdatedUtc;
                rows.Add(new[]
                {
                    TuiPresentation.Truncate(title.Replace('\n', ' ').Trim(), SessionTitleColumnMax),
                    updated == default ? string.Empty : updated.ToLocalTime().ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture),
                    session.Model ?? string.Empty,
                    session.Id,
                });
            }

            IReadOnlyList<string> labels = ColumnFormatter.Format(rows, 3);
            WideSelectModal modal = WideSelectModal.Fit("Sessions — select to manage", labels);
            _App.Modals.Push(modal);
            _ = ResolveSessionBrowserAsync(modal, sessions);
        }

        private async Task ResolveSessionBrowserAsync(WideSelectModal modal, IReadOnlyList<SessionSnapshot> sessions)
        {
            object? result = await modal.Completion.ConfigureAwait(false);
            int index = result is int value ? value : -1;
            if (index < 0 || index >= sessions.Count)
            {
                return;
            }

            await ShowSessionActionsAsync(sessions[index]).ConfigureAwait(false);
        }

        // The action menu shown after picking a session in the browser. Backed by the shared
        // Mux.Core.Sessions.SessionManager so the TUI offers the same verbs (resume/rename/duplicate/
        // export/delete) as the Desktop and Web surfaces over the one on-disk session store.
        private async Task ShowSessionActionsAsync(SessionSnapshot session)
        {
            if (_Store == null)
            {
                return;
            }

            string label = string.IsNullOrWhiteSpace(session.Title) ? session.Id : session.Title;
            List<string> actions = new List<string> { "Resume", "Rename", "Duplicate", "Export (Markdown)", "Export (HTML)", "Delete", "Edit labels", "Edit tags" };
            WideSelectModal actionModal = WideSelectModal.Fit($"Session: {label}", actions);
            _App.Modals.Push(actionModal);
            object? actionResult = await actionModal.Completion.ConfigureAwait(false);
            if (!(actionResult is int action) || action < 0)
            {
                return;
            }

            SessionManager manager = new SessionManager(_Store);
            switch (action)
            {
                case 0:
                    RestoreSession(SessionResumeService.Resume(session));
                    // The displayed conversation is now this session — point live cross-surface sync at it so a
                    // turn added elsewhere reloads here (the read-only JobManager.SessionId cannot change).
                    _ActiveSessionId = session.Id;
                    StartSessionMirror(session.Id);
                    break;
                case 1:
                    await RenameSessionAsync(manager, session).ConfigureAwait(false);
                    break;
                case 2:
                    SessionInfo? copy = await manager.DuplicateAsync(session.Id, _Cts.Token).ConfigureAwait(false);
                    WriteNotice(copy == null ? "Duplicate failed." : $"Duplicated to \"{copy.Title}\".");
                    break;
                case 3:
                    await ExportSessionAsync(manager, session, "md").ConfigureAwait(false);
                    break;
                case 4:
                    await ExportSessionAsync(manager, session, "html").ConfigureAwait(false);
                    break;
                case 5:
                    await DeleteSessionAsync(manager, session, label).ConfigureAwait(false);
                    break;
                case 6:
                    await EditSessionLabelsAsync(manager, session).ConfigureAwait(false);
                    break;
                case 7:
                    await EditSessionTagsAsync(manager, session).ConfigureAwait(false);
                    break;
            }
        }

        // Browsed-session label editor: prompts for a comma-separated label set and replaces the session's
        // labels with it (adds the new ones, removes any dropped), so a non-active session can be managed too.
        private async Task EditSessionLabelsAsync(SessionManager manager, SessionSnapshot session)
        {
            SessionSnapshot? current = await _Store!.LoadAsync(session.Id, _Cts.Token).ConfigureAwait(false);
            string existing = current == null ? string.Empty : string.Join(", ", current.Labels);
            PromptModal prompt = new PromptModal("Labels (comma-separated)", existing);
            _App.Modals.Push(prompt);
            object? entered = await prompt.Completion.ConfigureAwait(false);
            if (!(entered is string text))
            {
                return;
            }

            List<string> desired = new List<string>();
            foreach (string part in text.Split(','))
            {
                if (Mux.Core.Sessions.SessionMetadataNormalizer.TryNormalizeLabel(part, out string normalized, out _)
                    && !desired.Exists(l => string.Equals(l, normalized, StringComparison.OrdinalIgnoreCase)))
                {
                    desired.Add(normalized);
                }
            }

            // Remove labels no longer desired, then add the rest.
            if (current != null)
            {
                foreach (string label in new List<string>(current.Labels))
                {
                    if (!desired.Exists(l => string.Equals(l, label, StringComparison.OrdinalIgnoreCase)))
                    {
                        await manager.RemoveLabelAsync(session.Id, label, _Cts.Token).ConfigureAwait(false);
                    }
                }
            }

            foreach (string label in desired)
            {
                await manager.AddLabelAsync(session.Id, label, _Cts.Token).ConfigureAwait(false);
            }

            WriteNotice("✓ Labels updated: " + (desired.Count == 0 ? "(none)" : string.Join(", ", desired)));
        }

        // Browsed-session tag editor: prompts for a comma-separated key:value set and replaces the session's
        // tags with it.
        private async Task EditSessionTagsAsync(SessionManager manager, SessionSnapshot session)
        {
            SessionSnapshot? current = await _Store!.LoadAsync(session.Id, _Cts.Token).ConfigureAwait(false);
            string existing = current == null ? string.Empty : string.Join(", ", current.Tags.ConvertAll(t => t.Key + ": " + t.Value));
            PromptModal prompt = new PromptModal("Tags (key: value, comma-separated)", existing);
            _App.Modals.Push(prompt);
            object? entered = await prompt.Completion.ConfigureAwait(false);
            if (!(entered is string text))
            {
                return;
            }

            List<Mux.Core.Sessions.SessionTag> desired = new List<Mux.Core.Sessions.SessionTag>();
            foreach (string part in text.Split(','))
            {
                if (Mux.Core.Sessions.SessionMetadataNormalizer.TryParseTag(part, out Mux.Core.Sessions.SessionTag? tag, out _) && tag != null
                    && !desired.Exists(t => string.Equals(t.Key, tag.Key, StringComparison.OrdinalIgnoreCase)))
                {
                    desired.Add(tag);
                }
            }

            if (current != null)
            {
                foreach (Mux.Core.Sessions.SessionTag tag in new List<Mux.Core.Sessions.SessionTag>(current.Tags))
                {
                    if (!desired.Exists(t => string.Equals(t.Key, tag.Key, StringComparison.OrdinalIgnoreCase)))
                    {
                        await manager.RemoveTagAsync(session.Id, tag.Key, _Cts.Token).ConfigureAwait(false);
                    }
                }
            }

            foreach (Mux.Core.Sessions.SessionTag tag in desired)
            {
                await manager.SetTagAsync(session.Id, tag.Key, tag.Value, _Cts.Token).ConfigureAwait(false);
            }

            WriteNotice("✓ Tags updated: " + (desired.Count == 0 ? "(none)" : string.Join(", ", desired.ConvertAll(t => t.Key + ": " + t.Value))));
        }

        private async Task RenameSessionAsync(SessionManager manager, SessionSnapshot session)
        {
            PromptModal prompt = new PromptModal("Rename session", string.IsNullOrWhiteSpace(session.Title) ? session.Id : session.Title);
            _App.Modals.Push(prompt);
            object? entered = await prompt.Completion.ConfigureAwait(false);
            string title = (entered as string ?? string.Empty).Trim();
            if (title.Length == 0)
            {
                return;
            }

            SessionInfo? updated = await manager.RenameAsync(session.Id, title, _Cts.Token).ConfigureAwait(false);
            if (updated != null && string.Equals(session.Id, ActiveSessionId(), StringComparison.Ordinal))
            {
                _App.SetTerminalTitle(updated.Title);
            }

            WriteNotice(updated == null ? "Rename failed." : $"Renamed to \"{updated.Title}\".");
        }

        private async Task ExportSessionAsync(SessionManager manager, SessionSnapshot session, string format)
        {
            string? rendered = await manager.ExportAsync(session.Id, format, _Cts.Token).ConfigureAwait(false);
            if (rendered == null)
            {
                WriteNotice("Export failed.");
                return;
            }

            string ext = string.Equals(format, "html", StringComparison.OrdinalIgnoreCase) ? "html" : "md";
            string baseName = TuiPresentation.SanitizeFileStem(string.IsNullOrWhiteSpace(session.Title) ? session.Id : session.Title);
            if (string.IsNullOrEmpty(baseName))
            {
                baseName = session.Id;
            }

            string path = Path.Combine(_HookWorkingDirectory, baseName + "." + ext);
            try
            {
                await File.WriteAllTextAsync(path, rendered, _Cts.Token).ConfigureAwait(false);
                WriteNotice($"Exported to {path}");
            }
            catch (Exception ex)
            {
                WriteNotice("Export write failed: " + ex.Message);
            }
        }

        private async Task DeleteSessionAsync(SessionManager manager, SessionSnapshot session, string label)
        {
            MessageModal confirm = new MessageModal("Delete session", $"Delete \"{label}\"? This cannot be undone.", new List<string> { "Delete", "Cancel" });
            _App.Modals.Push(confirm);
            object? confirmResult = await confirm.Completion.ConfigureAwait(false);
            if (!(confirmResult is int c) || c != 0)
            {
                return;
            }

            bool deleted = await manager.DeleteAsync(session.Id, _Cts.Token).ConfigureAwait(false);
            WriteNotice(deleted ? $"Deleted \"{label}\"." : "Delete failed.");
        }

        private void ReplayJob(PersistedJobSnapshot job, bool interrupted)
        {
            string label = string.IsNullOrWhiteSpace(job.Title) ? job.Prompt : job.Title;
            _Conversation.WriteLine(Text.From($"« resumed: {label} »").Dim());

            foreach (ConversationMessage message in job.ConversationHistory)
            {
                if (message.DisplayOnly)
                {
                    WriteNotice(message.Content ?? string.Empty);
                }
                else if (message.Role == RoleEnum.User && !string.IsNullOrEmpty(message.Content))
                {
                    EchoPrompt(message.Content);
                    lock (_Sync)
                    {
                        _ConversationHistory.Add(new ConversationMessage { Role = RoleEnum.User, Content = message.Content });
                    }
                }
                else if (message.Role == RoleEnum.Assistant && !string.IsNullOrEmpty(message.Content))
                {
                    _Conversation.WriteMarkdown(message.Content, MarkdownOptions.Create());
                    lock (_Sync)
                    {
                        _ConversationHistory.Add(new ConversationMessage { Role = RoleEnum.Assistant, Content = message.Content });
                    }
                }
            }

            if (interrupted)
            {
                _Conversation.WriteLine(Text.From("⚠ interrupted — re-run required").Yellow());
            }

            // Re-point the cross-surface mirror at the resumed conversation.
            StartSessionMirror(_JobManager.SessionId);
        }

        private void WriteNotice(string text)
        {
            // Multi-line notices (for example MCP connection diagnostics) are written one line at a time so each
            // detail line renders on its own row.
            string[] lines = (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            foreach (string line in lines)
            {
                _Conversation.WriteLine(Text.From(line).Dim());
            }
        }

        /// <summary>
        /// Writes a dim background notice — for example an MCP server connection result — into the transcript.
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

        private void OpenCommandMenu()
        {
            List<CommandDescriptor> commands = new List<CommandDescriptor>();
            List<IReadOnlyList<string>> rows = new List<IReadOnlyList<string>>();
            foreach (CommandDescriptor descriptor in _Catalog.Commands)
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
            WideSelectModal modal = new WideSelectModal("Commands — ↑↓ then Enter to run", labels, commandMenuWidth);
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
                TuiPresentation.CenterMessage("Exit mux?"),
                new List<string> { "Exit", "Cancel" });
            _App.Modals.Push(modal);
            _ = ResolveQuitAsync(modal);
        }

        // MessageModal draws its message left-aligned in a box that is at least 28 columns wide, so a short
        // prompt looks left-shifted; pad it so it renders centered.

        private async Task ResolveQuitAsync(MessageModal modal)
        {
            object? result = await modal.Completion.ConfigureAwait(false);
            if (result is int index && index == 0)
            {
                _App.RequestStop();
            }
        }


        private void OpenEndpointModal()
        {
            List<EndpointConfig> endpoints = LoadEndpointsSafe();
            List<string> options = new List<string>();
            List<EndpointMenuAction> actions = new List<EndpointMenuAction>();

            foreach (EndpointConfig endpoint in endpoints)
            {
                string marker = string.Equals(endpoint.Name, _EndpointName, StringComparison.OrdinalIgnoreCase) ? "● " : "  ";
                options.Add($"{marker}{endpoint.Name}  ({endpoint.AdapterType} · {endpoint.Model})");
                actions.Add(EndpointMenuAction.Switch);
            }

            // A blank separator row sets the configured models apart from the management actions below.
            if (endpoints.Count > 0)
            {
                options.Add(string.Empty);
                actions.Add(EndpointMenuAction.None);
            }

            options.Add("+ Add endpoint…");
            actions.Add(EndpointMenuAction.Add);
            if (endpoints.Count > 0)
            {
                options.Add("✎ Edit endpoint…");
                actions.Add(EndpointMenuAction.Edit);
                options.Add("- Remove endpoint…");
                actions.Add(EndpointMenuAction.Remove);
            }

            if (endpoints.Count > 0)
            {
                options.Add("⬇ Import models from an endpoint…");
                actions.Add(EndpointMenuAction.ImportModels);
            }

            options.Add("⬇ Import from Ollama…");
            actions.Add(EndpointMenuAction.Import);

            EndpointSelectModal modal = new EndpointSelectModal("Endpoints / models", options, endpoints.Count);
            _App.Modals.Push(modal);
            _ = ResolveEndpointModalAsync(modal, endpoints, actions);
        }

        private async Task ResolveEndpointModalAsync(EndpointSelectModal modal, List<EndpointConfig> endpoints, List<EndpointMenuAction> actions)
        {
            object? result = await modal.Completion.ConfigureAwait(false);
            if (!(result is EndpointModalResult choice))
            {
                return;
            }

            // The + shortcut opens the new-endpoint form whichever row is highlighted.
            if (choice.Activation == EndpointModalActivationEnum.Add)
            {
                await AddEndpointFormAsync().ConfigureAwait(false);
                return;
            }

            int index = choice.Index;
            if (index < 0 || index >= actions.Count)
            {
                return;
            }

            // The e/d/Delete shortcuts act on the highlighted endpoint directly, skipping the "which
            // endpoint?" picker the management rows use.
            if (choice.Activation == EndpointModalActivationEnum.Edit)
            {
                if (index < endpoints.Count)
                {
                    await EditEndpointAsync(endpoints[index]).ConfigureAwait(false);
                }

                return;
            }

            if (choice.Activation == EndpointModalActivationEnum.Remove)
            {
                if (index < endpoints.Count)
                {
                    await RemoveEndpointConfirmAsync(endpoints[index]).ConfigureAwait(false);
                }

                return;
            }

            if (choice.Activation == EndpointModalActivationEnum.Validate)
            {
                if (index < endpoints.Count)
                {
                    await ValidateEndpointAsync(endpoints[index]).ConfigureAwait(false);
                }

                return;
            }

            switch (actions[index])
            {
                case EndpointMenuAction.Switch:
                    SwitchEndpoint(endpoints[index]);
                    break;
                case EndpointMenuAction.Add:
                    await AddEndpointFormAsync().ConfigureAwait(false);
                    break;
                case EndpointMenuAction.Edit:
                    await EditEndpointFormAsync(endpoints).ConfigureAwait(false);
                    break;
                case EndpointMenuAction.Remove:
                    await RemoveEndpointAsync(endpoints).ConfigureAwait(false);
                    break;
                case EndpointMenuAction.Import:
                    await ImportFromOllamaAsync().ConfigureAwait(false);
                    break;
                case EndpointMenuAction.ImportModels:
                    await ImportModelsFromEndpointAsync(endpoints).ConfigureAwait(false);
                    break;
                case EndpointMenuAction.None:
                default:
                    break;
            }
        }

        // Probe the highlighted endpoint's model on demand (the 'v' shortcut in the endpoints list) and present
        // the outcome in a result window — success, a reachable-but-failed validation, or an unreachable error.
        private async Task ValidateEndpointAsync(EndpointConfig endpoint)
        {
            if (_OnValidateModel == null)
            {
                _App.Modals.Push(new MuxBoxModal("Endpoint validation", new List<string> { "Model validation is not available." }));
                return;
            }

            string label = string.IsNullOrWhiteSpace(endpoint.Model) ? endpoint.Name : endpoint.Model;
            WriteNotice($"Validating endpoint {endpoint.Name} ({label})…");

            ModelLoadResult result;
            try
            {
                result = await _OnValidateModel(endpoint, _Cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                result = ModelLoadResult.Fail(ex.Message);
            }

            _App.Modals.Push(new MuxBoxModal($"Validate: {endpoint.Name}", TuiPresentation.BuildValidationLines(endpoint, result)));
        }



        private void SwitchEndpoint(EndpointConfig endpoint)
        {
            bool changed = !string.Equals(_EndpointName, endpoint.Name, StringComparison.OrdinalIgnoreCase);
            _OnEndpointSelected?.Invoke(endpoint);
            lock (_Sync)
            {
                _EndpointName = endpoint.Name;
                _Model = endpoint.Model;
                _EffortLabel = TuiPresentation.EffortLabelFor(endpoint);
                _ThinkingLabel = endpoint.ShowThinking ? "on" : "off";
            }

            if (changed)
            {
                ConversationMessage notice = ConversationMessage.ModelSwitch(endpoint.Name, endpoint.Model);
                lock (_Sync) _ConversationHistory.Add(notice);
                WriteNotice(notice.Content!);
                _ = SaveSessionAsync();
            }
            RefreshFooter();
            RefreshSidebar();

            ValidateSwitchedModel(endpoint);
        }

        // Warm the active endpoint's model once at startup, mirroring what an endpoint switch does. Resolves
        // the active endpoint from config by name and defers to the shared validate/warm path.
        private void WarmInitialModel()
        {
            if (_OnValidateModel == null)
            {
                return;
            }

            EndpointConfig? active = LoadActiveEndpoint();
            if (active != null)
            {
                ValidateSwitchedModel(active);
            }
        }

        // After an endpoint switch, load/validate the newly selected model in the background — for lazily
        // loading backends (Ollama) this warms the model into memory; for hosted providers it confirms the
        // model, URL, and credentials are usable before the next turn. The outcome is surfaced as a notice.
        private void ValidateSwitchedModel(EndpointConfig endpoint)
        {
            if (_OnValidateModel == null)
            {
                return;
            }

            string label = string.IsNullOrWhiteSpace(endpoint.Model) ? endpoint.Name : endpoint.Model;
            WriteNotice($"Loading model {label} on endpoint {endpoint.Name}");

            _ = Task.Run(async () =>
            {
                try
                {
                    ModelLoadResult result = await _OnValidateModel(endpoint, _Cts.Token).ConfigureAwait(false);
                    if (result.Success)
                    {
                        PostNotice($"Model {label} loaded successfully on endpoint {endpoint.Name}");
                    }
                    else
                    {
                        PostNotice($"Unable to load model {label} on endpoint {endpoint.Name}: {result.Error}");
                    }
                }
                catch (OperationCanceledException)
                {
                }
                catch (Exception ex)
                {
                    PostNotice($"Unable to load model {label} on endpoint {endpoint.Name}: {ex.Message}");
                }
            });
        }

        private async Task AddEndpointFormAsync()
        {
            EndpointFormModal modal = new EndpointFormModal("Add endpoint");
            _App.Modals.Push(modal);
            object? result = await modal.Completion.ConfigureAwait(false);
            if (result is EndpointConfig endpoint)
            {
                SaveEndpoint(endpoint, isNew: true, previousName: null);

                // Make the newly added endpoint active so the very next turn uses its adapter, URL, and
                // model — otherwise a freshly added endpoint looks ignored until it is switched to.
                SwitchEndpoint(endpoint);
            }
        }

        /// <summary>
        /// Opens the first-run setup wizard on demand (the <c>/setup</c> command). Guides the user through
        /// defining an endpoint, checking connectivity, and sending a first prompt. Safe to call at any time.
        /// </summary>
        public void OpenSetupWizard()
        {
            _ = RunFirstRunWizardAsync();
        }

        // Schedules the first-run wizard. When the startup splash is showing, it waits for the user to dismiss
        // the splash and only then launches the wizard, so the wizard replaces the splash rather than stacking
        // over it. With no splash it launches on the next frame.
        private void StartFirstRunWizardWhenReady()
        {
            if (!_EnableFirstRunWizard)
            {
                return;
            }

            if (_SplashModal != null)
            {
                _ = WaitForSplashThenStartWizardAsync();
            }
            else
            {
                _App.Post(MaybeStartFirstRunWizard);
            }
        }

        private async Task WaitForSplashThenStartWizardAsync()
        {
            try
            {
                await _SplashModal!.Completion.ConfigureAwait(false);
            }
            catch (Exception)
            {
                // If the splash faults or is cancelled, still offer the wizard.
            }

            // Marshal back onto the loop thread to push the wizard's first modal on the next frame.
            _App.Post(MaybeStartFirstRunWizard);
        }

        // Shows the first-run wizard automatically when there is no usable endpoint and setup has not been
        // completed. Best-effort and non-fatal: any failure to read state simply skips the auto-prompt.
        private void MaybeStartFirstRunWizard()
        {
            // Off unless the real launcher opted in, so test harnesses that drive the run loop are never
            // interrupted by an onboarding modal.
            if (!_EnableFirstRunWizard)
            {
                return;
            }

            try
            {
                MuxSettings settings = SettingsLoader.LoadSettings();
                if (Mux.Core.Setup.SetupState.NeedsSetup(LoadEndpointsSafe(), settings.SetupCompleted))
                {
                    _ = RunFirstRunWizardAsync();
                }
            }
            catch (Exception)
            {
                // A settings/endpoints read failure must not block startup; the user can run /setup manually.
            }
        }

        // Runs the guided first-run wizard: welcome, define an endpoint (reusing the endpoint form), validate
        // connectivity (reusing the model probe), then hand off to the composer for the first message. Records
        // SetupCompleted when the user finishes or explicitly skips, so it never nags again; a mid-wizard
        // cancel leaves the flag unset so an unconfigured user is offered it again next launch.
        private async Task RunFirstRunWizardAsync()
        {
            WideSelectModal intro = WideSelectModal.Fit(
                "Welcome to mux — set up your first endpoint now?",
                new List<string> { "Set up now", "Skip for now" });
            _App.Modals.Push(intro);
            object? introResult = await intro.Completion.ConfigureAwait(false);
            int choice = introResult is int c ? c : -1;
            if (choice != 0)
            {
                // Skipped (or dismissed): remember it so the wizard does not reappear; /setup re-runs it.
                MarkSetupComplete();
                WriteNotice("Setup skipped — run /setup any time to configure an endpoint.");
                return;
            }

            EndpointFormModal form = new EndpointFormModal("Setup — define your first endpoint");
            _App.Modals.Push(form);
            object? formResult = await form.Completion.ConfigureAwait(false);
            if (formResult is not EndpointConfig endpoint)
            {
                WriteNotice("Setup cancelled — run /setup any time to finish.");
                return;
            }

            SaveEndpoint(endpoint, isNew: true, previousName: null);
            SwitchEndpoint(endpoint);

            if (_OnValidateModel != null)
            {
                WriteNotice($"Checking connectivity to {endpoint.Name}…");
                ModelLoadResult result;
                try
                {
                    result = await _OnValidateModel(endpoint, _Cts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception ex)
                {
                    result = ModelLoadResult.Fail(ex.Message);
                }

                MuxBoxModal check = new MuxBoxModal("Setup — connectivity", TuiPresentation.BuildValidationLines(endpoint, result), "Enter to continue");
                _App.Modals.Push(check);
                await check.Completion.ConfigureAwait(false);
            }

            List<string> finish = new List<string>
            {
                "✓ You're all set.",
                string.Empty,
                "Type your first message in the box below and press Enter to send it.",
                "Re-run this wizard any time with /setup.",
            };
            MuxBoxModal done = new MuxBoxModal("Setup complete", finish, "Enter to start");
            _App.Modals.Push(done);
            await done.Completion.ConfigureAwait(false);

            MarkSetupComplete();
        }

        // Persists SetupCompleted = true so the wizard is not shown automatically again. Best-effort: a save
        // failure surfaces as a notice but never interrupts the session.
        private void MarkSetupComplete()
        {
            try
            {
                MuxSettings settings = SettingsLoader.LoadSettings();
                if (!settings.SetupCompleted)
                {
                    settings.SetupCompleted = true;
                    SettingsLoader.SaveSettings(settings);
                }
            }
            catch (Exception ex)
            {
                WriteNotice("Could not save setup state: " + ex.Message);
            }
        }

        private async Task EditEndpointFormAsync(List<EndpointConfig> endpoints)
        {
            List<string> names = new List<string>();
            foreach (EndpointConfig endpoint in endpoints)
            {
                names.Add(endpoint.Name);
            }

            WideSelectModal pick = WideSelectModal.Fit("Edit which endpoint?", names);
            _App.Modals.Push(pick);
            object? pickResult = await pick.Completion.ConfigureAwait(false);
            int pickIndex = pickResult is int p ? p : -1;
            if (pickIndex < 0 || pickIndex >= endpoints.Count)
            {
                return;
            }

            await EditEndpointAsync(endpoints[pickIndex]).ConfigureAwait(false);
        }

        private async Task EditEndpointAsync(EndpointConfig original)
        {
            EndpointFormModal modal = new EndpointFormModal($"Edit {original.Name}", original);
            _App.Modals.Push(modal);
            object? result = await modal.Completion.ConfigureAwait(false);
            if (result is EndpointConfig edited)
            {
                SaveEndpoint(edited, isNew: false, previousName: original.Name);

                // Keep the running session consistent if the active endpoint was edited.
                bool editingActive;
                lock (_Sync)
                {
                    editingActive = string.Equals(original.Name, _EndpointName, StringComparison.OrdinalIgnoreCase);
                }

                if (editingActive)
                {
                    SwitchEndpoint(edited);
                }
            }
        }

        private void SaveEndpoint(EndpointConfig endpoint, bool isNew, string? previousName)
        {
            List<EndpointConfig> endpoints = LoadEndpointsSafe();
            endpoints.RemoveAll(e => string.Equals(e.Name, endpoint.Name, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrEmpty(previousName) && !string.Equals(previousName, endpoint.Name, StringComparison.OrdinalIgnoreCase))
            {
                endpoints.RemoveAll(e => string.Equals(e.Name, previousName, StringComparison.OrdinalIgnoreCase));
            }

            // Enforce a single default: when this endpoint is marked default, demote every other one so the
            // saved list has exactly one, regardless of position (LoadEndpoints keeps the first default it
            // finds and would otherwise demote this appended entry on the next load).
            if (endpoint.IsDefault)
            {
                foreach (EndpointConfig other in endpoints)
                {
                    other.IsDefault = false;
                }
            }

            endpoints.Add(endpoint);
            try
            {
                SettingsLoader.SaveEndpoints(endpoints);
                WriteNotice(isNew
                    ? $"Saved endpoint {endpoint.Name}."
                    : $"Updated endpoint {endpoint.Name}.");
            }
            catch (Exception ex)
            {
                WriteNotice("Save failed: " + ex.Message);
            }
        }

        private async Task RemoveEndpointAsync(List<EndpointConfig> endpoints)
        {
            List<string> names = new List<string>();
            foreach (EndpointConfig endpoint in endpoints)
            {
                names.Add(endpoint.Name);
            }

            WideSelectModal pick = WideSelectModal.Fit("Remove which endpoint?", names);
            _App.Modals.Push(pick);
            object? pickResult = await pick.Completion.ConfigureAwait(false);
            int pickIndex = pickResult is int p ? p : -1;
            if (pickIndex < 0 || pickIndex >= endpoints.Count)
            {
                return;
            }

            await RemoveEndpointConfirmAsync(endpoints[pickIndex]).ConfigureAwait(false);
        }

        private async Task RemoveEndpointConfirmAsync(EndpointConfig endpoint)
        {
            string name = endpoint.Name;
            MessageModal confirm = new MessageModal("Remove endpoint", $"Remove '{name}'?", new List<string> { "Remove", "Cancel" });
            _App.Modals.Push(confirm);
            object? confirmResult = await confirm.Completion.ConfigureAwait(false);
            if (!(confirmResult is int c) || c != 0)
            {
                return;
            }

            List<EndpointConfig> current = LoadEndpointsSafe();
            current.RemoveAll(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));
            try
            {
                SettingsLoader.SaveEndpoints(current);
                WriteNotice($"Removed endpoint {name}.");
            }
            catch (Exception ex)
            {
                WriteNotice("Remove failed: " + ex.Message);
            }
        }

        private async Task ImportFromOllamaAsync()
        {
            // Ask for the Ollama base URL to import completion models from.
            PromptModal urlPrompt = new PromptModal("Import from Ollama — base URL", "http://localhost:11434");
            _App.Modals.Push(urlPrompt);
            object? urlResult = await urlPrompt.Completion.ConfigureAwait(false);
            string entered = (urlResult as string ?? string.Empty).Trim();
            if (entered.Length == 0)
            {
                return;
            }

            string normalized = OllamaModelLister.NormalizeBaseUrl(entered);

            // Pull the installed models from the endpoint.
            WriteNotice($"Querying Ollama at {normalized}…");
            List<string> models;
            try
            {
                models = await OllamaModelLister
                    .ListModelsAsync(normalized, LoadIgnoreCertSafe(), _Cts.Token)
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                WriteNotice($"Ollama import failed: {ex.Message}");
                return;
            }

            if (models.Count == 0)
            {
                WriteNotice($"No models found at {normalized}.");
                return;
            }

            // Only offer model+endpoint combinations that are not already configured.
            List<EndpointConfig> existing = LoadEndpointsSafe();
            HashSet<string> alreadyImported = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (EndpointConfig endpoint in existing)
            {
                if (endpoint.AdapterType == AdapterTypeEnum.Ollama
                    && string.Equals(OllamaModelLister.NormalizeBaseUrl(endpoint.BaseUrl), normalized, StringComparison.OrdinalIgnoreCase))
                {
                    alreadyImported.Add(endpoint.Model);
                }
            }

            List<string> candidates = new List<string>();
            foreach (string model in models)
            {
                if (!alreadyImported.Contains(model))
                {
                    candidates.Add(model);
                }
            }

            int skipped = models.Count - candidates.Count;
            if (candidates.Count == 0)
            {
                WriteNotice($"All {models.Count} model(s) at {normalized} are already imported.");
                return;
            }

            string title = skipped > 0
                ? $"Import from {normalized} ({skipped} already imported)"
                : $"Import from {normalized}";
            MultiSelectModal<string> picker = new MultiSelectModal<string>(title, candidates)
            {
                FooterHint = "⚠ COMPLETION models only · Space toggle · a all · Enter import · Esc cancel"
            };
            _App.Modals.Push(picker);
            object? pickResult = await picker.Completion.ConfigureAwait(false);
            if (!(pickResult is IReadOnlyList<int> chosen) || chosen.Count == 0)
            {
                return;
            }

            // Add an endpoint per selected model, skipping any combination that already exists and giving
            // each a name unique among the configured endpoints.
            List<EndpointConfig> current = LoadEndpointsSafe();
            HashSet<string> takenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (EndpointConfig endpoint in current)
            {
                takenNames.Add(endpoint.Name);
            }

            int added = 0;
            foreach (int index in chosen)
            {
                if (index < 0 || index >= candidates.Count)
                {
                    continue;
                }

                string model = candidates[index];
                bool exists = current.Exists(e =>
                    e.AdapterType == AdapterTypeEnum.Ollama
                    && string.Equals(OllamaModelLister.NormalizeBaseUrl(e.BaseUrl), normalized, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(e.Model, model, StringComparison.OrdinalIgnoreCase));
                if (exists)
                {
                    continue;
                }

                string name = TuiPresentation.UniqueEndpointName(model, takenNames);
                takenNames.Add(name);
                current.Add(new EndpointConfig
                {
                    Name = name,
                    AdapterType = AdapterTypeEnum.Ollama,
                    BaseUrl = normalized,
                    Model = model
                });
                added++;
            }

            if (added == 0)
            {
                WriteNotice("Nothing to import — the selected models are already configured.");
                return;
            }

            try
            {
                SettingsLoader.SaveEndpoints(current);
                WriteNotice($"Imported {added} model(s) from {normalized}.");
            }
            catch (Exception ex)
            {
                WriteNotice("Import save failed: " + ex.Message);
            }
        }


        // Asks a configured endpoint's backend which models its credentials can use (OpenAI, Anthropic, Gemini,
        // Bedrock, Azure OpenAI, xAI, Ollama, Ollama Cloud, OpenAI-compatible lists) and adds the chosen ones as
        // copies of that endpoint, keeping its adapter, URL, credentials, region, and project.
        private async Task ImportModelsFromEndpointAsync(List<EndpointConfig> endpoints)
        {
            if (endpoints.Count == 0)
            {
                return;
            }

            List<string> labels = endpoints.ConvertAll(e => $"{e.Name}  ({AdapterTypeEnumExtensions.ToKebab(e.AdapterType)} · {e.Model})");
            WideSelectModal sourcePicker = WideSelectModal.Fit("Import models from which endpoint?", labels);
            _App.Modals.Push(sourcePicker);
            object? sourceResult = await sourcePicker.Completion.ConfigureAwait(false);
            if (!(sourceResult is int sourceIndex) || sourceIndex < 0 || sourceIndex >= endpoints.Count)
            {
                return;
            }

            EndpointConfig source = endpoints[sourceIndex];
            WriteNotice($"Asking {source.Name} for its models…");
            EndpointModelListResult listing;
            try
            {
                listing = await EndpointModelLister.ListModelsAsync(source, LoadIgnoreCertSafe(), _Cts.Token).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                WriteNotice("Model listing failed: " + ex.Message);
                return;
            }

            if (!listing.Success)
            {
                WriteNotice($"⚠ {source.Name} did not list its models: {listing.ErrorMessage}");
                return;
            }

            List<EndpointConfig> existing = LoadEndpointsSafe();
            List<string> candidates = listing.Models.FindAll(m => !EndpointModelImport.IsConfigured(source, m, existing));
            if (candidates.Count == 0)
            {
                WriteNotice($"All {listing.Models.Count} model(s) on {source.Name} are already configured.");
                return;
            }

            MultiSelectModal<string> picker = new MultiSelectModal<string>($"Import from {source.Name} ({candidates.Count} new)", candidates)
            {
                FooterHint = "Space toggle · a all · Enter import · Esc cancel"
            };
            _App.Modals.Push(picker);
            object? pickResult = await picker.Completion.ConfigureAwait(false);
            if (!(pickResult is IReadOnlyList<int> chosen) || chosen.Count == 0)
            {
                return;
            }

            List<string> models = new List<string>();
            foreach (int index in chosen)
            {
                if (index >= 0 && index < candidates.Count) models.Add(candidates[index]);
            }

            try
            {
                List<EndpointConfig> current = LoadEndpointsSafe();
                List<EndpointConfig> created = EndpointModelImport.CreateEndpoints(source, models, current);
                current.AddRange(created);
                SettingsLoader.SaveEndpoints(current);
                WriteNotice($"Added {created.Count} endpoint(s) from {source.Name}.");
            }
            catch (Exception ex)
            {
                WriteNotice("Import save failed: " + ex.Message);
            }
        }

        private static bool LoadIgnoreCertSafe()
        {
            try
            {
                return SettingsLoader.LoadSettings().IgnoreCertErrors;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static List<EndpointConfig> LoadEndpointsSafe()
        {
            try
            {
                return SettingsLoader.LoadEndpoints();
            }
            catch (Exception)
            {
                return new List<EndpointConfig>();
            }
        }


        private void OpenMcpModal()
        {
            List<McpServerConfig> servers = LoadMcpServersSafe();
            Dictionary<string, McpServerStatus> statusByName = new Dictionary<string, McpServerStatus>(StringComparer.OrdinalIgnoreCase);
            if (_McpRuntime != null)
            {
                foreach (McpServerStatus status in _McpRuntime.GetStatus())
                {
                    statusByName[status.Name] = status;
                }
            }

            List<string> options = new List<string>();
            List<McpMenuAction> actions = new List<McpMenuAction>();

            foreach (McpServerConfig server in servers)
            {
                string detail = server.Transport == McpTransportTypeEnum.Http
                    ? server.Url
                    : server.Command;

                // Prefix each server with a connectivity glyph and append its live status when known.
                string glyph = "·";
                string state = string.Empty;
                if (_McpRuntime != null)
                {
                    if (statusByName.TryGetValue(server.Name, out McpServerStatus? status) && status.Connected)
                    {
                        glyph = "●";
                        state = $" · online, {status.ToolCount} tool{(status.ToolCount == 1 ? string.Empty : "s")}";
                    }
                    else
                    {
                        glyph = "○";
                        string? cause = statusByName.TryGetValue(server.Name, out McpServerStatus? failed) ? TuiPresentation.FirstLine(failed.Error) : null;
                        state = string.IsNullOrEmpty(cause) ? " · offline" : " · offline: " + TuiPresentation.Truncate(TuiPresentation.StripServerPrefix(cause!), 48);
                    }
                }

                options.Add($"{glyph} {server.Name}  ({server.Transport} · {detail}{state})");
                actions.Add(McpMenuAction.Edit);
            }

            // A blank separator row sets the configured servers apart from the management actions below.
            if (servers.Count > 0)
            {
                options.Add(string.Empty);
                actions.Add(McpMenuAction.None);
            }

            // Remember the add/remove row indices so '+'/'-' can jump straight to them (the row prefixes
            // advertise those keys, so a bare keypress must work, not only Enter on the row).
            Dictionary<char, int> hotkeys = new Dictionary<char, int>();
            hotkeys['+'] = options.Count;
            options.Add("+ Add MCP server…");
            actions.Add(McpMenuAction.Add);
            if (servers.Count > 0)
            {
                hotkeys['-'] = options.Count;
                options.Add("- Remove MCP server…");
                actions.Add(McpMenuAction.Remove);
            }

            bool anyErrors = false;
            foreach (McpServerStatus status in statusByName.Values)
            {
                if (!status.Connected && !string.IsNullOrWhiteSpace(status.Error)) anyErrors = true;
            }

            if (anyErrors)
            {
                hotkeys['?'] = options.Count;
                options.Add("? Show connection errors");
                actions.Add(McpMenuAction.Details);
            }

            // At least 25% wider than TUIKit's default select width (46) so server rows render with room, and
            // wider still when a server row (name, transport, status) needs it.
            const string mcpTitle = "MCP servers — Enter edit · +/- add/remove";
            int mcpModalWidth = Math.Max(58, WideSelectModal.FitWidth(mcpTitle, options));
            WideSelectModal modal = new WideSelectModal(mcpTitle, options, mcpModalWidth, hotkeys);
            _App.Modals.Push(modal);
            _ = ResolveMcpModalAsync(modal, servers, actions);
        }

        private async Task ResolveMcpModalAsync(WideSelectModal modal, List<McpServerConfig> servers, List<McpMenuAction> actions)
        {
            object? result = await modal.Completion.ConfigureAwait(false);
            int index = result is int value ? value : -1;
            if (index < 0 || index >= actions.Count)
            {
                return;
            }

            switch (actions[index])
            {
                case McpMenuAction.Edit:
                    await EditMcpFormAsync(servers[index]).ConfigureAwait(false);
                    break;
                case McpMenuAction.Add:
                    await AddMcpFormAsync().ConfigureAwait(false);
                    break;
                case McpMenuAction.Remove:
                    await RemoveMcpAsync(servers).ConfigureAwait(false);
                    break;
                case McpMenuAction.Details:
                    WriteMcpErrorDetails();
                    break;
                case McpMenuAction.None:
                default:
                    break;
            }
        }

        // Writes the full connection diagnosis of every offline MCP server into the transcript.
        private void WriteMcpErrorDetails()
        {
            if (_McpRuntime == null)
            {
                return;
            }

            bool any = false;
            foreach (McpServerStatus status in _McpRuntime.GetStatus())
            {
                if (status.Connected || string.IsNullOrWhiteSpace(status.Error))
                {
                    continue;
                }

                any = true;
                WriteNotice("⚠ MCP server " + status.Name + ":");
                WriteNotice(status.Error!);
            }

            if (!any)
            {
                WriteNotice("No MCP connection errors.");
            }
        }


        // "Failed to connect to HTTP MCP server 'x' at URL: connection refused" becomes "connection refused" for the
        // compact menu row; the full text is one keypress away.

        private async Task AddMcpFormAsync()
        {
            McpServerFormModal modal = new McpServerFormModal("Add MCP server");
            _App.Modals.Push(modal);
            object? result = await modal.Completion.ConfigureAwait(false);
            if (result is McpServerConfig server)
            {
                SaveMcpServer(server, previousName: null);
            }
        }

        private async Task EditMcpFormAsync(McpServerConfig original)
        {
            McpServerFormModal modal = new McpServerFormModal($"Edit {original.Name}", original);
            _App.Modals.Push(modal);
            object? result = await modal.Completion.ConfigureAwait(false);
            if (result is McpServerConfig edited)
            {
                SaveMcpServer(edited, previousName: original.Name);
            }
        }

        private void SaveMcpServer(McpServerConfig server, string? previousName)
        {
            List<McpServerConfig> servers = LoadMcpServersSafe();
            servers.RemoveAll(s => string.Equals(s.Name, server.Name, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrEmpty(previousName) && !string.Equals(previousName, server.Name, StringComparison.OrdinalIgnoreCase))
            {
                servers.RemoveAll(s => string.Equals(s.Name, previousName, StringComparison.OrdinalIgnoreCase));
            }

            servers.Add(server);
            try
            {
                SettingsLoader.SaveMcpServers(servers);
                RefreshMcpRuntime();
                WriteNotice(string.IsNullOrEmpty(previousName)
                    ? $"Saved MCP server {server.Name}. Connecting…"
                    : $"Updated MCP server {server.Name}. Reconnecting…");
            }
            catch (Exception ex)
            {
                WriteNotice("Save failed: " + ex.Message);
            }
        }

        private void RefreshMcpRuntime()
        {
            // Apply the new configuration to the live session: reconnect servers and rediscover tools so the
            // change takes effect on the next turn without a restart. Null when MCP is not wired (e.g. tests).
            _McpRuntime?.RequestRefresh();
        }

        private async Task RemoveMcpAsync(List<McpServerConfig> servers)
        {
            List<string> names = new List<string>();
            foreach (McpServerConfig server in servers)
            {
                names.Add(server.Name);
            }

            WideSelectModal pick = WideSelectModal.Fit("Remove which MCP server?", names);
            _App.Modals.Push(pick);
            object? pickResult = await pick.Completion.ConfigureAwait(false);
            int pickIndex = pickResult is int p ? p : -1;
            if (pickIndex < 0 || pickIndex >= servers.Count)
            {
                return;
            }

            string name = servers[pickIndex].Name;
            MessageModal confirm = new MessageModal("Remove MCP server", $"Remove '{name}'?", new List<string> { "Remove", "Cancel" });
            _App.Modals.Push(confirm);
            object? confirmResult = await confirm.Completion.ConfigureAwait(false);
            if (!(confirmResult is int c) || c != 0)
            {
                return;
            }

            List<McpServerConfig> current = LoadMcpServersSafe();
            current.RemoveAll(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
            try
            {
                SettingsLoader.SaveMcpServers(current);
                RefreshMcpRuntime();
                WriteNotice($"Removed MCP server {name}. Reconnecting…");
            }
            catch (Exception ex)
            {
                WriteNotice("Remove failed: " + ex.Message);
            }
        }

        private static List<McpServerConfig> LoadMcpServersSafe()
        {
            try
            {
                return SettingsLoader.LoadMcpServers();
            }
            catch (Exception)
            {
                return new List<McpServerConfig>();
            }
        }

        private void OpenSkillsModal()
        {
            if (_SkillRuntime == null)
            {
                WriteNotice("Skills are disabled (settings.json: skillsEnabled).");
                return;
            }

            List<SkillStatus> statuses = _SkillRuntime.GetStatus();
            if (!string.IsNullOrEmpty(_SkillCategoryFilter))
            {
                statuses = statuses.FindAll(s => string.Equals(s.Category, _SkillCategoryFilter, StringComparison.Ordinal));
            }

            List<string> options = new List<string>();
            List<SkillMenuAction> actions = new List<SkillMenuAction>();

            int enabledCount = 0;
            int invalidCount = 0;
            foreach (SkillStatus status in statuses)
            {
                if (status.Valid && status.Enabled) enabledCount++;
                if (!status.Valid) invalidCount++;

                string glyph = !status.Valid ? "⚠" : (status.Enabled ? "●" : "○");
                string tags = status.Tags.Count > 0 ? "  [" + string.Join(", ", status.Tags) + "]" : string.Empty;
                string plural = status.CommandCount == 1 ? string.Empty : "s";
                options.Add($"{glyph} {status.Title}  · {status.Category}{(status.CategoryOverridden ? "*" : string.Empty)}  ({status.CommandCount} command{plural}){tags}{SlashCollisionNote(status.Name)}");
                actions.Add(SkillMenuAction.Manage);
            }

            // Project skills (checked into the repository) are listed read-only after the user library, with
            // their trust state, so the inventory explains why a repository skill is or is not available.
            List<SkillStatus> projectStatuses = new List<SkillStatus>();
            foreach (SkillStatus status in _SkillRuntime.GetStatus(_HookWorkingDirectory))
            {
                if (status.Scope == "project")
                {
                    projectStatuses.Add(status);
                }
            }

            if (projectStatuses.Count > 0)
            {
                options.Add(string.Empty);
                actions.Add(SkillMenuAction.None);
                foreach (SkillStatus status in projectStatuses)
                {
                    string glyph = !status.Valid ? "⚠" : (status.CommandsBlocked ? "⊘" : (status.Enabled ? "●" : "○"));
                    string note = status.CommandsBlocked ? "  blocked until trusted" : (status.ShadowsUserSkill ? "  overrides user skill" : string.Empty);
                    options.Add($"{glyph} {status.Title}  [project]{note}{SlashCollisionNote(status.Name)}");
                    actions.Add(SkillMenuAction.ProjectInfo);
                    statuses.Add(status);
                }

                options.Add("⚑ Trust this project's skills…");
                actions.Add(SkillMenuAction.Trust);
            }

            if (statuses.Count > 0)
            {
                options.Add(string.Empty);
                actions.Add(SkillMenuAction.None);
            }

            options.Add("▾ Filter by category…");
            actions.Add(SkillMenuAction.Filter);
            if (!string.IsNullOrEmpty(_SkillCategoryFilter))
            {
                options.Add("✕ Show every category");
                actions.Add(SkillMenuAction.ClearFilter);
            }

            options.Add("+ New skill…");
            actions.Add(SkillMenuAction.New);
            options.Add("⬇ Import skill…");
            actions.Add(SkillMenuAction.Import);
            options.Add("▣ Skill packs…");
            actions.Add(SkillMenuAction.Packs);
            options.Add("↻ Reload skills");
            actions.Add(SkillMenuAction.Reload);

            string title = statuses.Count == 0
                ? "Skills — none yet"
                : $"Skills — {statuses.Count} ({enabledCount} on, {invalidCount} invalid)";
            if (!string.IsNullOrEmpty(_SkillCategoryFilter))
            {
                title += " · category " + _SkillCategoryFilter;
            }
            WideSelectModal modal = WideSelectModal.Fit(title, options);
            _App.Modals.Push(modal);
            _ = ResolveSkillsModalAsync(modal, statuses, actions);
        }

        private async Task ResolveSkillsModalAsync(WideSelectModal modal, List<SkillStatus> statuses, List<SkillMenuAction> actions)
        {
            object? result = await modal.Completion.ConfigureAwait(false);
            int index = result is int value ? value : -1;
            if (index < 0 || index >= actions.Count)
            {
                return;
            }

            switch (actions[index])
            {
                case SkillMenuAction.Manage:
                    await ManageSkillAsync(statuses[index]).ConfigureAwait(false);
                    break;
                case SkillMenuAction.ProjectInfo:
                    ShowProjectSkillInfo(TuiPresentation.StatusForRow(statuses, actions, index));
                    break;
                case SkillMenuAction.Trust:
                    await ChooseProjectTrustAsync().ConfigureAwait(false);
                    break;
                case SkillMenuAction.New:
                    await NewSkillWizardAsync().ConfigureAwait(false);
                    break;
                case SkillMenuAction.Import:
                    await ImportSkillAsync().ConfigureAwait(false);
                    break;
                case SkillMenuAction.Filter:
                    await PickSkillCategoryFilterAsync().ConfigureAwait(false);
                    break;
                case SkillMenuAction.ClearFilter:
                    _SkillCategoryFilter = null;
                    OpenSkillsModal();
                    break;
                case SkillMenuAction.Packs:
                    OpenPacksModal();
                    break;
                case SkillMenuAction.Reload:
                    _SkillRuntime?.RequestRefresh();
                    WriteNotice("Re-scanning skills…");
                    break;
                case SkillMenuAction.None:
                default:
                    break;
            }
        }

        // A skill whose name matches a built-in or custom command cannot be invoked by name, because commands
        // win. The inventory says so rather than letting "/name" silently run something else.
        private string SlashCollisionNote(string skillName)
        {
            foreach (CommandDescriptor descriptor in _Catalog.Commands)
            {
                if (descriptor.MatchesSlash(skillName))
                {
                    return $"  (/{skillName} runs the '{descriptor.Title}' command)";
                }
            }

            return string.Empty;
        }


        private void ShowProjectSkillInfo(SkillStatus status)
        {
            string root = SkillRuntime.ResolveProjectRoot(_HookWorkingDirectory) ?? _HookWorkingDirectory;
            WriteNotice($"Project skill '{status.Name}' ({status.Title}) from {root}");
            WriteNotice(status.CommandsBlocked
                ? "  Its commands are blocked until you trust this project: /trust all (or /trust playbooks to keep it blocked)."
                : $"  {status.CommandCount} command(s); edit it in the repository. Invoke it with /{status.Name}{(status.ArgumentHint.Length > 0 ? " " + status.ArgumentHint : string.Empty)}.");
            if (!status.Valid && status.Error != null)
            {
                WriteNotice("  ⚠ " + status.Error);
            }

            foreach (string warning in status.Warnings)
            {
                WriteNotice("  note: " + warning);
            }
        }

        private async Task ChooseProjectTrustAsync()
        {
            List<string> options = new List<string>
            {
                "Trust all project skills (allow their commands to run)",
                "Trust playbooks only (keep skills with commands blocked)",
                "Ignore this project's skills",
                "Forget the decision"
            };

            WideSelectModal modal = WideSelectModal.Fit("Trust this project's skills?", options);
            _App.Modals.Push(modal);
            object? result = await modal.Completion.ConfigureAwait(false);
            int index = result is int value ? value : -1;
            string[] levels = { "all", "playbooks", "ignore", "reset" };
            if (index >= 0 && index < levels.Length)
            {
                HandleTrustArgument(levels[index]);
            }
        }

        // Slash-argument handler ("/trust [all|playbooks|ignore|reset]"): record a trust decision for the
        // project containing the working directory, or report the current one when called bare.
        private void HandleLoopArgument(string argument)
        {
            if (_Loops == null)
            {
                WriteNotice("Loops are not available in this shell.");
                return;
            }

            if (string.IsNullOrWhiteSpace(argument))
            {
                WriteNotice(LoopCommand.Usage);
                WriteLoopList();
                return;
            }

            if (!LoopCommand.TryParse(argument, out LoopCommand? command, out string error) || command == null)
            {
                WriteNotice("⚠ " + error);
                return;
            }

            LoopDefinition loop;
            try
            {
                loop = _Loops.Create(command.Prompt, command.Interval, command.MaxIterations);
            }
            catch (ArgumentException ex)
            {
                WriteNotice("⚠ " + ex.Message.Split(" (Parameter")[0]);
                return;
            }

            string pacing = loop.IsSelfPaced
                ? "self-paced (the model schedules each next run with schedule_next, or stops)"
                : "every " + LoopCommand.FormatInterval(TimeSpan.FromSeconds(loop.IntervalSeconds!.Value));
            string capped = command.MaxIterations.HasValue && command.MaxIterations.Value > loop.MaxIterations
                ? " (lowered to the loopMaxIterations setting)"
                : string.Empty;
            WriteNotice("✓ Loop " + loop.Id + " created: " + pacing + ", at most " + loop.MaxIterations + " iterations" + capped + ". It starts when the shell is idle. /loops lists loops; /loops cancel " + loop.Id + " stops it.");
            AutoSave();
            RefreshSidebar();
            OnLoopTick();
        }

        private void HandleLoopsArgument(string argument)
        {
            if (_Loops == null)
            {
                WriteNotice("Loops are not available in this shell.");
                return;
            }

            string[] parts = (argument ?? string.Empty).Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            string verb = parts.Length > 0 ? parts[0].ToLowerInvariant() : "list";
            string target = parts.Length > 1 ? parts[1] : string.Empty;
            if (verb == "list")
            {
                WriteLoopList();
                return;
            }

            if (verb != "cancel" && verb != "stop" && verb != "pause" && verb != "resume")
            {
                WriteNotice("Usage: /loops [list | cancel <id|all> | pause <id> | resume <id>]");
                return;
            }

            if (string.IsNullOrWhiteSpace(target))
            {
                WriteNotice("⚠ Name a loop: /loops " + verb + " <id>" + (verb == "pause" || verb == "resume" ? string.Empty : " (or all)") + ".");
                return;
            }

            bool changed;
            string done;
            if ((verb == "cancel" || verb == "stop") && string.Equals(target, "all", StringComparison.OrdinalIgnoreCase))
            {
                int count = _Loops.CancelAll();
                changed = count > 0;
                done = count == 1 ? "Stopped 1 loop." : "Stopped " + count + " loops.";
            }
            else
            {
                LoopDefinition? loop = _Loops.Get(target);
                if (loop == null)
                {
                    WriteNotice("⚠ No loop has the id '" + target + "'. /loops lists them.");
                    return;
                }

                switch (verb)
                {
                    case "pause":
                        changed = _Loops.Pause(loop.Id);
                        done = changed ? "Paused loop " + loop.Id + "." : "Loop " + loop.Id + " is " + loop.Status.ToString().ToLowerInvariant() + " and cannot be paused now.";
                        break;
                    case "resume":
                        changed = _Loops.Resume(loop.Id);
                        done = changed ? "Resumed loop " + loop.Id + "." : "Loop " + loop.Id + " is " + loop.Status.ToString().ToLowerInvariant() + ", not paused.";
                        break;
                    default:
                        changed = _Loops.Cancel(loop.Id);
                        done = changed
                            ? "Stopped loop " + loop.Id + (loop.Status == LoopStatusEnum.Running ? "; the running iteration finishes first." : ".")
                            : "Loop " + loop.Id + " has already ended.";
                        break;
                }
            }

            WriteNotice((changed ? "✓ " : "⚠ ") + done);
            if (changed)
            {
                AutoSave();
                RefreshSidebar();
                OnLoopTick();
            }
        }

        private void WriteLoopList()
        {
            if (_Loops == null)
            {
                return;
            }

            IReadOnlyList<LoopDefinition> loops = _Loops.List();
            if (loops.Count == 0)
            {
                WriteNotice("No loops. Start one with /loop 5m <prompt> (fixed interval) or /loop <prompt> (self-paced).");
                return;
            }

            DateTime now = _Loops.UtcNow;
            WriteNotice("Loops (id, pacing, iterations, state, prompt):");
            foreach (LoopDefinition loop in loops)
            {
                string line = "  " + LoopScheduler.Describe(loop, now);
                if (!string.IsNullOrEmpty(loop.StatusReason) && loop.Status != LoopStatusEnum.Scheduled && loop.Status != LoopStatusEnum.Running)
                {
                    line += "  (" + loop.StatusReason + ")";
                }

                WriteNotice(line);
            }
        }

        // "/cloud [status | login | logout | remote-approval on|off]": connect this machine to Mux Cloud so the cloud
        // dashboard and mobile app can use it from anywhere. The tray agent runs the tunnel; this shows and changes it.
        private void HandleCloudArgument(string argument)
        {
            string[] parts = (argument ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            string verb = parts.Length > 0 ? parts[0].ToLowerInvariant() : "status";
            switch (verb)
            {
                case "status":
                    _ = ShowCloudStatusAsync();
                    return;
                case "login":
                    MuxSettings current = SettingsLoader.LoadSettings();
                    CloudLoginModal modal = new CloudLoginModal(current.Cloud.ServerUrl, current.Cloud.MachineName ?? Mux.Core.Cloud.CloudMachineInfo.Hostname(), current.Cloud.AccountEmail ?? (parts.Length > 1 ? parts[1] : string.Empty));
                    _App.Modals.Push(modal);
                    _ = ResolveCloudLoginAsync(modal);
                    return;
                case "logout":
                    _ = CloudLogoutAsync();
                    return;
                case "remote-approval":
                    string value = parts.Length > 1 ? parts[1].ToLowerInvariant() : string.Empty;
                    if (value != "on" && value != "off")
                    {
                        WriteNotice("Usage: /cloud remote-approval on|off");
                        return;
                    }

                    MuxSettings settings = SettingsLoader.LoadSettings();
                    settings.Cloud.AllowRemoteToolApproval = value == "on";
                    SettingsLoader.SaveSettings(settings);
                    WriteNotice(value == "on"
                        ? "✓ Remote tool approval is on: users signed in to Mux Cloud can approve tools on this machine."
                        : "✓ Remote tool approval is off: runs started through Mux Cloud deny tools that would edit files or run commands.");
                    return;
                default:
                    WriteNotice("Usage: /cloud [status | login | logout | remote-approval on|off]");
                    return;
            }
        }

        private async Task ShowCloudStatusAsync()
        {
            Mux.Core.Cloud.CloudStatus status = await Mux.Core.Cloud.CloudHubStatusClient.GetOrOfflineAsync(_Cts.Token).ConfigureAwait(false);
            using System.IO.StringWriter text = new System.IO.StringWriter();
            Mux.Cli.Commands.CloudCommand.WriteStatus(status, text, "/cloud login", "/cloud remote-approval off");
            foreach (string line in text.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                WriteNotice(line.TrimEnd('\r'));
            }

        }

        private async Task CloudLogoutAsync()
        {
            WriteNotice("Signing this machine out of Mux Cloud…");
            try
            {
                bool confirmed = await Mux.Core.Cloud.CloudAccountService.LogoutAsync(_Cts.Token).ConfigureAwait(false);
                WriteNotice((confirmed ? "✓ " : "⚠ ") + Mux.Core.Cloud.CloudAccountService.LogoutMessage(confirmed));
            }
            catch (OperationCanceledException)
            {
            }
        }

        private async Task ResolveCloudLoginAsync(CloudLoginModal modal)
        {
            object? result = await modal.Completion.ConfigureAwait(false);
            if (result is not CloudLoginInput input)
            {
                return;
            }

            WriteNotice("Signing in to Mux Cloud…");
            try
            {
                CloudSettings saved = await Mux.Core.Cloud.CloudAccountService.LoginAsync(input.Email, input.Password, string.IsNullOrWhiteSpace(input.ServerUrl) ? null : input.ServerUrl, string.IsNullOrWhiteSpace(input.MachineName) ? null : input.MachineName, _Cts.Token).ConfigureAwait(false);
                WriteNotice("✓ Signed in as " + saved.AccountEmail + ". This machine is \"" + saved.MachineName + "\".");
                Mux.Core.Startup.AgentLauncher.EnsureRunning();
                await Task.Delay(1500, _Cts.Token).ConfigureAwait(false);
                await ShowCloudStatusAsync().ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is Mux.Core.Cloud.CloudEnrollmentException || ex is ArgumentException)
            {
                string server = string.IsNullOrWhiteSpace(input.ServerUrl) ? SettingsLoader.LoadSettings().Cloud.ServerUrl : input.ServerUrl;
                WriteNotice("⚠ " + Mux.Core.Cloud.CloudSignup.ErrorMessage(ex, server));
            }
            catch (OperationCanceledException)
            {
            }
        }

        // "/worktrees [list | prune | remove <name> [--force] [--keep-branch]]": the git worktrees isolated subagents
        // and jobs left behind because they changed something.
        private void HandleWorktreesArgument(string argument)
        {
            _ = HandleWorktreesAsync(argument ?? string.Empty);
        }

        private async Task HandleWorktreesAsync(string argument)
        {
            string[] parts = argument.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            string verb = parts.Length > 0 ? parts[0].ToLowerInvariant() : "list";
            Mux.Core.Worktrees.WorktreeManager manager = new Mux.Core.Worktrees.WorktreeManager();
            try
            {
                switch (verb)
                {
                    case "list":
                        IReadOnlyList<Mux.Core.Worktrees.WorktreeInfo> worktrees = await manager.ListAsync(_HookWorkingDirectory, _Cts.Token).ConfigureAwait(false);
                        if (worktrees.Count == 0)
                        {
                            WriteNotice("No mux worktrees. Isolated subagents and jobs leave one only when they changed something.");
                            return;
                        }

                        WriteNotice("Worktrees (name, branch, state, path):");
                        foreach (Mux.Core.Worktrees.WorktreeInfo info in worktrees)
                        {
                            WriteNotice("  " + Mux.Cli.Commands.WorktreeCommand.Describe(info));
                        }

                        WriteNotice("Merge a branch with git merge <branch>; /worktrees remove <name> discards one; /worktrees prune removes the unchanged ones.");
                        return;
                    case "prune":
                        IReadOnlyList<string> pruned = await manager.PruneAsync(_HookWorkingDirectory, _Cts.Token).ConfigureAwait(false);
                        WriteNotice(pruned.Count == 0 ? "Nothing to prune." : "✓ Pruned " + string.Join(", ", pruned) + ".");
                        return;
                    case "remove":
                    case "rm":
                        string target = parts.Length > 1 && !parts[1].StartsWith("--", StringComparison.Ordinal) ? parts[1] : string.Empty;
                        if (target.Length == 0)
                        {
                            WriteNotice("⚠ Name a worktree: /worktrees remove <name> [--force] [--keep-branch].");
                            return;
                        }

                        bool force = Array.IndexOf(parts, "--force") >= 0;
                        bool keepBranch = Array.IndexOf(parts, "--keep-branch") >= 0;
                        Mux.Core.Worktrees.WorktreeInfo removed = await manager.RemoveAsync(_HookWorkingDirectory, target, force, keepBranch, _Cts.Token).ConfigureAwait(false);
                        WriteNotice("✓ Removed worktree " + removed.Name + (keepBranch ? " (kept branch " + removed.Branch + ")." : " and branch " + removed.Branch + "."));
                        return;
                    default:
                        WriteNotice("Usage: /worktrees [list | prune | remove <name> [--force] [--keep-branch]]");
                        return;
                }
            }
            catch (InvalidOperationException ex)
            {
                WriteNotice("⚠ " + ex.Message);
            }
        }

        private void HandleProcessesArgument(string argument)
        {
            if (_Processes == null)
            {
                WriteNotice("Background processes are not available in this shell.");
                return;
            }

            string[] parts = (argument ?? string.Empty).Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            string verb = parts.Length > 0 ? parts[0].ToLowerInvariant() : "list";
            string target = parts.Length > 1 ? parts[1] : string.Empty;
            switch (verb)
            {
                case "list":
                    WriteProcessList();
                    return;
                case "clear":
                    int removed = _Processes.RemoveExited();
                    WriteNotice(removed == 0 ? "No exited processes to clear." : "✓ Cleared " + removed + (removed == 1 ? " exited process." : " exited processes."));
                    return;
                case "stop":
                case "kill":
                case "output":
                case "tail":
                    break;
                default:
                    WriteNotice("Usage: /processes [list | output <id> | stop <id|all> | clear]");
                    return;
            }

            if (string.IsNullOrWhiteSpace(target))
            {
                WriteNotice("⚠ Name a process: /processes " + verb + " <id>" + (verb == "stop" || verb == "kill" ? " (or all)" : string.Empty) + ".");
                return;
            }

            if ((verb == "stop" || verb == "kill") && string.Equals(target, "all", StringComparison.OrdinalIgnoreCase))
            {
                int stopped = _Processes.StopAll();
                WriteNotice(stopped == 0 ? "No running processes." : "✓ Stopped " + stopped + (stopped == 1 ? " process." : " processes."));
                return;
            }

            Mux.Core.Processes.BackgroundProcessInfo? info = _Processes.Get(target);
            if (info == null)
            {
                WriteNotice("⚠ No background process has the id '" + target + "'. /processes lists them.");
                return;
            }

            if (verb == "output" || verb == "tail")
            {
                string tail = _Processes.Tail(info.Id, 4000) ?? string.Empty;
                WriteNotice("── " + info.Id + " " + info.Command + " (last output) ──");
                WriteNotice(string.IsNullOrWhiteSpace(tail) ? "(no output yet)" : tail.TrimEnd());
                return;
            }

            if (!info.Running)
            {
                WriteNotice("Process " + info.Id + " already exited" + (info.ExitCode.HasValue ? " with code " + info.ExitCode.Value : string.Empty) + ".");
                return;
            }

            _ = StopProcessAsync(info.Id);
        }

        private async Task StopProcessAsync(string id)
        {
            try
            {
                Mux.Core.Processes.BackgroundProcessOutput output = await _Processes!.StopAsync(id, _Cts.Token).ConfigureAwait(false);
                WriteNotice("✓ Stopped " + id + (output.ExitCode.HasValue ? " (exit " + output.ExitCode.Value + ")" : string.Empty) + ".");
            }
            catch (Exception ex)
            {
                WriteNotice("⚠ Could not stop " + id + ": " + ex.Message);
            }
        }

        private void WriteProcessList()
        {
            IReadOnlyList<Mux.Core.Processes.BackgroundProcessInfo> processes = _Processes!.List();
            if (processes.Count == 0)
            {
                WriteNotice("No background processes. The model starts them with process_start (dev servers, watchers, docker compose up).");
                return;
            }

            WriteNotice("Background processes (id, state, pid, command):");
            foreach (Mux.Core.Processes.BackgroundProcessInfo info in processes)
            {
                string state = info.Running
                    ? "running"
                    : (info.StoppedByUser ? "stopped" : "exited " + (info.ExitCode?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "?"));
                string label = string.IsNullOrEmpty(info.Name) ? string.Empty : " [" + info.Name + "]";
                WriteNotice("  " + info.Id + "  " + state + "  pid " + info.ProcessId + "  " + TuiPresentation.Truncate(info.Command, 70) + label);
            }

            WriteNotice("/processes output <id> shows recent output; /processes stop <id|all> stops; /processes clear removes exited ones.");
        }

        private List<string> BuildProcessLines()
        {
            List<string> lines = new List<string>();
            if (_Processes == null)
            {
                return lines;
            }

            foreach (Mux.Core.Processes.BackgroundProcessInfo info in _Processes.List())
            {
                lines.Add(SidebarView.FormatProcessLine(info));
            }

            return lines;
        }

        private List<string> BuildLoopLines()
        {
            List<string> lines = new List<string>();
            if (_Loops == null)
            {
                return lines;
            }

            DateTime now = _Loops.UtcNow;
            foreach (LoopDefinition loop in _Loops.Snapshot())
            {
                lines.Add(SidebarView.FormatLoopLine(loop, now));
            }

            return lines;
        }

        // Fires the earliest due loop iteration when the shell is idle (no turn running, nothing queued, queue not
        // paused for editing), so loop turns never interleave with typed prompts. Runs on a timer thread; the busy
        // flag keeps ticks from overlapping.
        private void OnLoopTick()
        {
            LoopScheduler? loops = _Loops;
            if (loops == null || _Disposed || _Cts.IsCancellationRequested)
            {
                return;
            }

            if (Interlocked.Exchange(ref _LoopTickBusy, 1) == 1)
            {
                return;
            }

            try
            {
                LoopDefinition? started = null;
                lock (_Sync)
                {
                    if (!_TurnInFlight && !_QueuePaused && _PendingPrompts.Count == 0)
                    {
                        foreach (LoopDefinition due in loops.GetDue())
                        {
                            started = loops.TryBegin(due.Id);
                            if (started != null)
                            {
                                _TurnInFlight = true;
                                _ActiveLoopId = started.Id;
                                break;
                            }
                        }
                    }
                }

                if (started == null)
                {
                    if (loops.HasLiveLoops())
                    {
                        RefreshSidebar();
                    }

                    return;
                }

                string prompt = loops.BuildIterationPrompt(started);
                if (_PluginRegistry != null && _PluginRegistry.HooksFor(Mux.Core.Plugins.HookEventEnum.UserPromptSubmit).Count > 0 && !PassesPromptSubmitHooks(prompt))
                {
                    lock (_Sync)
                    {
                        _TurnInFlight = false;
                        _ActiveLoopId = null;
                    }

                    loops.Complete(started.Id, failed: true);
                    WriteNotice("⚠ Loop " + started.Id + " paused: a user-prompt-submit hook blocked its prompt.");
                    RefreshSidebar();
                    return;
                }

                WriteNotice("↻ Loop " + started.Id + ", iteration " + started.IterationCount + " of at most " + started.MaxIterations);
                RunTurn(prompt);
            }
            catch (Exception ex)
            {
                WriteNotice("⚠ Loop tick failed: " + ex.Message);
            }
            finally
            {
                Interlocked.Exchange(ref _LoopTickBusy, 0);
            }
        }

        // Reports a finished loop iteration to the scheduler and tells the user what happens next. A turn that was
        // cancelled, or that ended with neither an answer nor a completion, counts as failed and pauses the loop.
        private void CompleteLoopIteration(string? loopId, AgentEventProjector projector)
        {
            if (_Loops == null || string.IsNullOrEmpty(loopId))
            {
                return;
            }

            bool failed = projector.WasCancelled || (projector.LastRunCompleted == null && string.IsNullOrEmpty(projector.CapturedAssistantText));
            LoopDefinition? loop = _Loops.Complete(loopId, failed);
            if (loop == null)
            {
                return;
            }

            switch (loop.Status)
            {
                case LoopStatusEnum.Scheduled:
                    string wait = loop.NextFireUtc.HasValue ? LoopCommand.FormatInterval(loop.NextFireUtc.Value - _Loops.UtcNow) : "0s";
                    WriteNotice("↻ Loop " + loop.Id + ": next iteration in " + wait + (loop.IsSelfPaced && !string.IsNullOrEmpty(loop.LastReason) ? " (" + loop.LastReason + ")" : string.Empty) + ".");
                    break;
                case LoopStatusEnum.Paused:
                    WriteNotice("⏸ Loop " + loop.Id + " paused: " + loop.StatusReason + ".");
                    break;
                case LoopStatusEnum.Completed:
                    WriteNotice("✓ Loop " + loop.Id + " finished: " + loop.StatusReason + ".");
                    break;
                default:
                    WriteNotice("■ Loop " + loop.Id + " stopped: " + loop.StatusReason + ".");
                    break;
            }
        }

        private void HandleTrustArgument(string argument)
        {
            if (_SkillRuntime == null)
            {
                WriteNotice("Skills are disabled (settings.json: skillsEnabled).");
                return;
            }

            string root = SkillRuntime.ResolveProjectRoot(_HookWorkingDirectory) ?? _HookWorkingDirectory;
            if (string.IsNullOrWhiteSpace(argument))
            {
                SkillCatalogView? view = _SkillRuntime.GetView(_HookWorkingDirectory);
                string level = view == null ? "unknown" : ProjectTrustStore.ToWireName(view.TrustLevel);
                WriteNotice($"Project skill trust for {root}: {level}. Use /trust all, /trust playbooks, /trust ignore, or /trust reset.");
                return;
            }

            if (!ProjectTrustStore.TryParseLevel(argument, out Mux.Core.Enums.ProjectTrustLevelEnum parsed))
            {
                WriteNotice($"⚠ Unknown trust level '{argument}'. Use all, playbooks, ignore, or reset.");
                return;
            }

            try
            {
                string recorded = _SkillRuntime.SetProjectTrust(_HookWorkingDirectory, parsed);
                WriteNotice($"Project skill trust for {recorded} set to {ProjectTrustStore.ToWireName(parsed)}.");
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException || ex is System.IO.IOException || ex is UnauthorizedAccessException)
            {
                WriteNotice("⚠ Could not record trust: " + ex.Message);
            }
        }

        // Expands "/<skill> args" into the skill's instructions and submits it as a normal turn. Returns false
        // when no usable, user-invocable skill has that name, so the caller can report an unknown command.
        private bool TryInvokeSkill(string input)
        {
            if (_SkillRuntime == null || !SkillInvocationExpander.TryParse(input, out string name, out string arguments))
            {
                return false;
            }

            if (!_SkillRuntime.TryGetSkill(name, _HookWorkingDirectory, out Skill skill) || !skill.Manifest.UserInvocable)
            {
                return false;
            }

            SkillInvocation invocation = SkillInvocationExpander.Expand(skill, arguments);
            WriteNotice(arguments.Length > 0 ? $"Running skill /{name} {arguments}" : $"Running skill /{name}");
            EnqueueOrRun(invocation.Prompt);
            return true;
        }

        private async Task ManageSkillAsync(SkillStatus status)
        {
            List<string> actions = new List<string>
            {
                "View",
                "Edit",
                status.Enabled ? "Disable" : "Enable",
                "Duplicate",
                "Remove",
                "Set category… (now " + status.Category + (status.CategoryOverridden ? ", overridden" : string.Empty) + ")"
            };

            WideSelectModal pick = WideSelectModal.Fit($"{status.Title} — action", actions);
            _App.Modals.Push(pick);
            object? result = await pick.Completion.ConfigureAwait(false);
            int index = result is int value ? value : -1;
            if (index < 0)
            {
                return;
            }

            switch (index)
            {
                case 0:
                    ViewSkill(status);
                    break;
                case 1:
                    await EditSkillAsync(status).ConfigureAwait(false);
                    break;
                case 2:
                    ToggleSkill(status);
                    break;
                case 3:
                    await DuplicateSkillAsync(status).ConfigureAwait(false);
                    break;
                case 4:
                    await RemoveSkillAsync(status).ConfigureAwait(false);
                    break;
                case 5:
                    await SetSkillCategoryAsync(status).ConfigureAwait(false);
                    break;
                default:
                    break;
            }
        }

        // Lists the categories that have skills, with counts, and reopens the inventory filtered to the choice.
        private async Task PickSkillCategoryFilterAsync()
        {
            List<SkillCategoryCount> counts = CountSkillCategories();
            if (counts.Count == 0)
            {
                WriteNotice("No skills to filter.");
                return;
            }

            List<string> options = counts.ConvertAll(c => c.Category + "  (" + c.Count + ")");
            WideSelectModal pick = WideSelectModal.Fit("Filter skills by category", options);
            _App.Modals.Push(pick);
            object? result = await pick.Completion.ConfigureAwait(false);
            int index = result is int value ? value : -1;
            if (index < 0 || index >= counts.Count)
            {
                return;
            }

            _SkillCategoryFilter = counts[index].Category;
            OpenSkillsModal();
        }

        private List<SkillCategoryCount> CountSkillCategories()
        {
            Dictionary<string, int> map = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (SkillStatus status in _SkillRuntime?.GetStatus() ?? new List<SkillStatus>())
            {
                map[status.Category] = map.TryGetValue(status.Category, out int n) ? n + 1 : 1;
            }

            List<SkillCategoryCount> counts = new List<SkillCategoryCount>();
            foreach (KeyValuePair<string, int> pair in map)
            {
                counts.Add(new SkillCategoryCount { Category = pair.Key, Count = pair.Value, Known = SkillCategories.IsKnown(pair.Key) });
            }

            counts.Sort((SkillCategoryCount a, SkillCategoryCount b) => SkillCategories.Order(a.Category) != SkillCategories.Order(b.Category)
                ? SkillCategories.Order(a.Category).CompareTo(SkillCategories.Order(b.Category))
                : string.CompareOrdinal(a.Category, b.Category));
            return counts;
        }

        // Offers the canonical categories, a custom value, and clearing the override. The override is stored in
        // skills.json; SKILL.md is never rewritten.
        private async Task SetSkillCategoryAsync(SkillStatus status)
        {
            List<string> options = new List<string>();
            foreach (string known in SkillCategories.Known)
            {
                options.Add(known + (string.Equals(known, status.Category, StringComparison.Ordinal) ? "  ✓" : string.Empty));
            }

            options.Add("Custom…");
            options.Add("Clear override (use the SKILL.md category)");
            WideSelectModal pick = WideSelectModal.Fit(status.Title + " · category", options);
            _App.Modals.Push(pick);
            object? result = await pick.Completion.ConfigureAwait(false);
            int index = result is int value ? value : -1;
            if (index < 0)
            {
                return;
            }

            string? category;
            if (index < SkillCategories.Known.Count)
            {
                category = SkillCategories.Known[index];
            }
            else if (index == SkillCategories.Known.Count)
            {
                PromptModal prompt = new PromptModal("Category for " + status.Name + " (kebab-case)", status.Category);
                _App.Modals.Push(prompt);
                object? typed = await prompt.Completion.ConfigureAwait(false);
                if (!(typed is string text) || string.IsNullOrWhiteSpace(text))
                {
                    return;
                }

                category = text;
            }
            else
            {
                category = null;
            }

            ApplySkillCategory(status.Name, category);
        }

        private void ApplySkillCategory(string name, string? category)
        {
            if (_SkillRuntime == null)
            {
                WriteNotice("Skills are disabled (settings.json: skillsEnabled).");
                return;
            }

            try
            {
                string? stored = new SkillManager(_SkillRuntime.SkillsDirectory).SetCategory(name, category);
                _SkillRuntime.RequestRefresh();
                WriteNotice(stored == null ? $"✓ Cleared the category override for {name}." : $"✓ {name} is now in category {stored}.");
            }
            catch (ArgumentException ex)
            {
                WriteNotice("⚠ " + ex.Message.Split(" (Parameter")[0]);
            }
        }

        // "/skills" with arguments: "category <name> [<category>|--clear]" sets or clears a category, "filter <category>"
        // opens the inventory filtered, and anything else opens the inventory.
        /// <summary>
        /// The skill packs <c>/packs</c> installs from. Defaults to the packs embedded in mux; tests set their own.
        /// </summary>
        public Mux.Core.Skills.Packaging.SkillPackCatalog PackCatalog
        {
            get => _PackCatalog ?? Mux.Core.Skills.Packaging.SkillPackCatalog.Embedded;
            set => _PackCatalog = value;
        }

        // "/packs [list | show <pack> | install <pack> [skill] [--force] | remove <pack> [skill] [--force]]".
        private void HandlePacksArgument(string argument)
        {
            if (_SkillRuntime == null)
            {
                WriteNotice("Skills are disabled (settings.json: skillsEnabled).");
                return;
            }

            Mux.Core.Skills.Packaging.SkillPackInstaller installer = new Mux.Core.Skills.Packaging.SkillPackInstaller(_SkillRuntime.SkillsDirectory, PackCatalog);
            List<string> lines = SkillPackPresenter.Execute(installer, argument, out bool changed);
            foreach (string line in lines)
            {
                WriteNotice(line);
            }

            if (changed)
            {
                _SkillRuntime.RequestRefresh();
            }
        }

        private void OpenPacksModal()
        {
            if (_SkillRuntime == null)
            {
                WriteNotice("Skills are disabled (settings.json: skillsEnabled).");
                return;
            }

            Mux.Core.Skills.Packaging.SkillPackInstaller installer = new Mux.Core.Skills.Packaging.SkillPackInstaller(_SkillRuntime.SkillsDirectory, PackCatalog);
            if (installer.Catalog.Packs.Count == 0)
            {
                WriteNotice("No skill packs are bundled with this build.");
                return;
            }

            List<string> options = new List<string>();
            foreach (Mux.Core.Skills.Packaging.SkillPack pack in installer.Catalog.Packs)
            {
                options.Add(pack.Id + "  " + installer.InstalledCount(pack.Id) + "/" + pack.Skills.Count + "  " + pack.Title);
            }

            WideSelectModal modal = WideSelectModal.Fit("Skill packs (installed/total)", options);
            _App.Modals.Push(modal);
            _ = ResolvePacksModalAsync(modal, installer);
        }

        private async Task ResolvePacksModalAsync(WideSelectModal modal, Mux.Core.Skills.Packaging.SkillPackInstaller installer)
        {
            object? result = await modal.Completion.ConfigureAwait(false);
            int index = result is int value ? value : -1;
            if (index >= 0 && index < installer.Catalog.Packs.Count)
            {
                OpenPackModal(installer, installer.Catalog.Packs[index]);
            }
        }

        private void OpenPackModal(Mux.Core.Skills.Packaging.SkillPackInstaller installer, Mux.Core.Skills.Packaging.SkillPack pack)
        {
            List<string> options = new List<string> { "↓ Install every skill in " + pack.Id, "✕ Remove this pack's installed skills" };
            foreach (Mux.Core.Skills.Packaging.BundledSkill skill in pack.Skills)
            {
                options.Add((installer.IsInstalled(pack.Id, skill.Id) ? "[x] " : "[ ] ") + skill.Id);
            }

            WideSelectModal modal = WideSelectModal.Fit(pack.Title + ": select a skill to install or remove it", options);
            _App.Modals.Push(modal);
            _ = ResolvePackModalAsync(modal, installer, pack);
        }

        private async Task ResolvePackModalAsync(WideSelectModal modal, Mux.Core.Skills.Packaging.SkillPackInstaller installer, Mux.Core.Skills.Packaging.SkillPack pack)
        {
            object? result = await modal.Completion.ConfigureAwait(false);
            int index = result is int value ? value : -1;
            if (index < 0)
            {
                return;
            }

            string argument;
            if (index == 0)
            {
                argument = "install " + pack.Id;
            }
            else if (index == 1)
            {
                argument = "remove " + pack.Id;
            }
            else if (index - 2 < pack.Skills.Count)
            {
                string skillId = pack.Skills[index - 2].Id;
                argument = (installer.IsInstalled(pack.Id, skillId) ? "remove " : "install ") + pack.Id + " " + skillId;
            }
            else
            {
                return;
            }

            HandlePacksArgument(argument);
            OpenPackModal(installer, pack);
        }

        private void HandleSkillsArgument(string argument)
        {
            string[] parts = (argument ?? string.Empty).Trim().Split(' ', 3, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length == 0)
            {
                OpenSkillsModal();
                return;
            }

            string verb = parts[0].ToLowerInvariant();
            if (verb == "filter" || verb == "categories")
            {
                _SkillCategoryFilter = parts.Length > 1 ? SkillCategories.Normalize(parts[1]) : null;
                if (verb == "categories" || _SkillCategoryFilter == null)
                {
                    List<SkillCategoryCount> counts = CountSkillCategories();
                    WriteNotice(counts.Count == 0 ? "No skills." : "Skill categories: " + string.Join(", ", counts.ConvertAll(c => c.Category + " (" + c.Count + ")")));
                    if (verb == "categories") return;
                }

                OpenSkillsModal();
                return;
            }

            if (verb == "pack" || verb == "packs")
            {
                HandlePacksArgument(parts.Length > 1 ? string.Join(' ', parts, 1, parts.Length - 1) : string.Empty);
                return;
            }

            if (verb != "category")
            {
                WriteNotice("Usage: /skills [category <name> [<category>|--clear] | filter <category> | categories]");
                return;
            }

            if (parts.Length < 2)
            {
                WriteNotice("Usage: /skills category <name> [<category>|--clear]");
                return;
            }

            string name = parts[1];
            SkillStatus? status = _SkillRuntime?.GetStatus().Find(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
            if (status == null)
            {
                WriteNotice("⚠ No skill named '" + name + "'.");
                return;
            }

            if (parts.Length < 3)
            {
                WriteNotice(status.Name + ": " + status.Category + (status.CategoryOverridden ? " (override)" : string.Empty));
                return;
            }

            ApplySkillCategory(status.Name, string.Equals(parts[2], "--clear", StringComparison.OrdinalIgnoreCase) ? null : parts[2]);
        }

        private async Task EditSkillAsync(SkillStatus status)
        {
            string path = Path.Combine(_SkillRuntime!.SkillsDirectory, status.Name, "SKILL.md");
            string original;
            try
            {
                original = File.ReadAllText(path);
            }
            catch (Exception ex)
            {
                WriteNotice("Could not open skill for editing: " + ex.Message);
                return;
            }

            SkillEditorModal editor = new SkillEditorModal(status.Name + " — SKILL.md", original);
            _App.Modals.Push(editor);
            object? result = await editor.Completion.ConfigureAwait(false);
            if (!(result is string edited) || string.Equals(edited, original, StringComparison.Ordinal))
            {
                return;
            }

            try
            {
                File.WriteAllText(path, edited);
                _SkillRuntime.RequestRefresh();

                Skill reloaded = new SkillLoader(_SkillRuntime.SkillsDirectory).Load(Path.Combine(_SkillRuntime.SkillsDirectory, status.Name));
                if (reloaded.IsValid)
                {
                    WriteNotice($"Saved {status.Name}.");
                }
                else
                {
                    string reason = reloaded.Validation.Errors.Count > 0 ? reloaded.Validation.Errors[0] : "unknown error";
                    WriteNotice($"Saved {status.Name}, but it is now invalid: {reason}");
                }
            }
            catch (Exception ex)
            {
                WriteNotice("Save failed: " + ex.Message);
            }
        }

        private void ViewSkill(SkillStatus status)
        {
            string path = Path.Combine(_SkillRuntime!.SkillsDirectory, status.Name, "SKILL.md");
            string markdown;
            try
            {
                markdown = TuiPresentation.SkillMarkdownForDisplay(File.ReadAllText(path));
            }
            catch (Exception ex)
            {
                markdown = "Could not read SKILL.md: " + ex.Message;
            }

            if (!status.Valid && status.Error != null)
            {
                markdown = "> ⚠ " + status.Error + "\n\n" + markdown;
            }

            _App.Modals.Push(new MarkdownBoxModal(status.Name, markdown));
        }


        private void ToggleSkill(SkillStatus status)
        {
            try
            {
                new SkillManager(_SkillRuntime!.SkillsDirectory).SetEnabled(status.Name, !status.Enabled);
                _SkillRuntime.RequestRefresh();
                WriteNotice($"{(status.Enabled ? "Disabled" : "Enabled")} skill {status.Name}.");
            }
            catch (Exception ex)
            {
                WriteNotice("Skill update failed: " + ex.Message);
            }
        }

        private async Task DuplicateSkillAsync(SkillStatus status)
        {
            PromptModal prompt = new PromptModal("Duplicate as (new id)", status.Name + "-copy");
            _App.Modals.Push(prompt);
            object? result = await prompt.Completion.ConfigureAwait(false);
            string newId = (result as string ?? string.Empty).Trim();
            if (newId.Length == 0)
            {
                return;
            }

            try
            {
                string sourceDir = Path.Combine(_SkillRuntime!.SkillsDirectory, status.Name);
                new SkillManager(_SkillRuntime.SkillsDirectory).Import(sourceDir, newId);
                _SkillRuntime.RequestRefresh();
                WriteNotice($"Duplicated {status.Name} to {newId}.");
            }
            catch (Exception ex)
            {
                WriteNotice("Duplicate failed: " + ex.Message);
            }
        }

        private async Task RemoveSkillAsync(SkillStatus status)
        {
            MessageModal confirm = new MessageModal("Remove skill", $"Remove '{status.Name}' and its files?", new List<string> { "Remove", "Cancel" });
            _App.Modals.Push(confirm);
            object? result = await confirm.Completion.ConfigureAwait(false);
            if (!(result is int c) || c != 0)
            {
                return;
            }

            try
            {
                new SkillManager(_SkillRuntime!.SkillsDirectory).Remove(status.Name);
                _SkillRuntime.RequestRefresh();
                WriteNotice($"Removed skill {status.Name}.");
            }
            catch (Exception ex)
            {
                WriteNotice("Remove failed: " + ex.Message);
            }
        }

        private async Task NewSkillWizardAsync()
        {
            SkillManager manager = new SkillManager(_SkillRuntime!.SkillsDirectory);

            PromptModal idPrompt = new PromptModal("New skill — id (lowercase-hyphenated)", string.Empty);
            _App.Modals.Push(idPrompt);
            string id = ((await idPrompt.Completion.ConfigureAwait(false)) as string ?? string.Empty).Trim();
            if (id.Length == 0)
            {
                return;
            }

            if (!SkillManager.IsValidId(id))
            {
                WriteNotice($"'{id}' is not a valid skill id (use lowercase and hyphens).");
                return;
            }

            if (manager.Exists(id))
            {
                WriteNotice($"A skill named '{id}' already exists.");
                return;
            }

            PromptModal titlePrompt = new PromptModal("New skill — title", id);
            _App.Modals.Push(titlePrompt);
            string skillTitle = ((await titlePrompt.Completion.ConfigureAwait(false)) as string ?? string.Empty).Trim();

            PromptModal descPrompt = new PromptModal("New skill — description", string.Empty);
            _App.Modals.Push(descPrompt);
            string description = ((await descPrompt.Completion.ConfigureAwait(false)) as string ?? string.Empty).Trim();

            WideSelectModal mutatingPick = WideSelectModal.Fit("New skill — behavior", new List<string> { "Read-only (no writes)", "Mutating (writes; needs approval)" });
            _App.Modals.Push(mutatingPick);
            object? mutatingResult = await mutatingPick.Completion.ConfigureAwait(false);
            int mutatingIndex = mutatingResult is int m ? m : 0;
            if (mutatingIndex < 0)
            {
                return;
            }

            List<string> interpreters = new List<string> { "pwsh", "bash", "python", "node", "sh", "dotnet-script" };
            WideSelectModal interpreterPick = WideSelectModal.Fit("New skill — interpreter", interpreters);
            _App.Modals.Push(interpreterPick);
            object? interpreterResult = await interpreterPick.Completion.ConfigureAwait(false);
            int interpreterIndex = interpreterResult is int i ? i : -1;
            if (interpreterIndex < 0 || interpreterIndex >= interpreters.Count)
            {
                return;
            }

            SkillScaffold scaffold = new SkillScaffold
            {
                Id = id,
                Title = skillTitle,
                Description = description,
                Mutating = mutatingIndex == 1,
                Interpreter = interpreters[interpreterIndex]
            };

            try
            {
                string dir = manager.Create(scaffold);
                _SkillRuntime.RequestRefresh();
                WriteNotice($"Created skill {id}. Edit {Path.Combine(dir, "SKILL.md")} to build it out.");
            }
            catch (Exception ex)
            {
                WriteNotice("Create failed: " + ex.Message);
            }
        }

        private async Task ImportSkillAsync()
        {
            PromptModal prompt = new PromptModal("Import skill — source directory path", string.Empty);
            _App.Modals.Push(prompt);
            object? result = await prompt.Completion.ConfigureAwait(false);
            string path = (result as string ?? string.Empty).Trim();
            if (path.Length == 0)
            {
                return;
            }

            try
            {
                string id = new SkillManager(_SkillRuntime!.SkillsDirectory).Import(path, null);
                _SkillRuntime.RequestRefresh();
                WriteNotice($"Imported skill {id}.");
            }
            catch (Exception ex)
            {
                WriteNotice("Import failed: " + ex.Message);
            }
        }


        // The number of visual (wrapped) rows the composer occupies at its current render width, so the
        // composer grows to fit wrapped text rather than letting it run off the right edge.
        private int ComposerLineCount()
        {
            return _Composer.VisualLineCount(ComposerWidth());
        }

        // The composer's render width: the terminal width less the prompt label column.
        private int ComposerWidth()
        {
            return Math.Max(1, _Backend.Size.Width - PromptText.Length);
        }

        // The number of logical lines (newline-separated) in the composer, used for history recall so Down at
        // the last typed line steps into history regardless of soft wrapping.
        private int ComposerLogicalLineCount()
        {
            string text = _Composer.Text;
            int lines = 1;
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] == '\n')
                {
                    lines++;
                }
            }

            return lines;
        }

        private void ClearTranscript()
        {
            _Conversation.Clear();
            _PinnedPrompt.Clear();
            _HasPinnedPrompt = false;
            _PromptPinned = false;
            _CurrentPromptLine = null;
            RebuildLayoutNoLock();
        }

        private void CompactConversation()
        {
            _ = CompactConversationAsync();
        }

        private async Task CompactConversationAsync()
        {
            List<ConversationMessage> snapshot;
            lock (_Sync)
            {
                snapshot = new List<ConversationMessage>(_ConversationHistory);
            }

            if (snapshot.Count == 0)
            {
                PostNotice("There is nothing to compact yet.");
                return;
            }

            EndpointConfig? endpoint = LoadActiveEndpoint();
            if (endpoint == null)
            {
                PostNotice("No endpoint is configured to compact with.");
                return;
            }

            MuxSettings settings = SettingsLoader.LoadSettings();
            string compactionPrompt = SettingsLoader.GetActivePromptProfile().CompactionPrompt ?? string.Empty;

            PostNotice("Compacting the conversation…");

            CompactionResult result = await ConversationCompactor.CompactAsync(
                snapshot,
                endpoint,
                compactionPrompt,
                settings.CompactionPreserveTurns,
                settings.IgnoreCertErrors,
                CancellationToken.None).ConfigureAwait(false);

            if (!result.Compacted || result.History == null)
            {
                PostNotice(result.Message);
                return;
            }

            lock (_Sync)
            {
                _ConversationHistory.Clear();
                _ConversationHistory.AddRange(result.History);
            }

            RedrawTranscriptFromHistory(result.History);
            PostNotice(result.Message);
        }

        // Point the cross-surface mirror at a session (on by default). When a run for it finishes on another
        // surface, the transcript reloads from the shared store. Best-effort.
        private void StartSessionMirror(string? sessionId)
        {
            string target = sessionId ?? string.Empty;
            if (string.Equals(target, _MirrorSession, StringComparison.Ordinal))
            {
                return;
            }

            _MirrorSession = target;
            Mux.Core.Runs.SessionMirrorClient? previous = _Mirror;
            _Mirror = null;
            if (previous != null)
            {
                _ = previous.DisposeAsync();
            }

            if (string.IsNullOrEmpty(target) || _Store == null)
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
            _Mirror = client;
            _ = client.StartAsync(target, CancellationToken.None);
        }

        // A run for the mirrored session finished (possibly elsewhere). Reload from the shared store and redraw
        // — unless it's our own in-flight turn, or the store has nothing new (our own just-finished run).
        private async Task ReloadMirroredSessionAsync(string sessionId)
        {
            if (_ActiveJob != null || _Store == null || !string.Equals(_ActiveSessionId, sessionId, StringComparison.Ordinal))
            {
                return;
            }

            List<ConversationMessage> shownHistory;
            lock (_Sync)
            {
                shownHistory = new List<ConversationMessage>(_ConversationHistory);
            }

            // The producer publishes run_completed slightly BEFORE it finishes persisting the turn, so a single
            // read can be stale. Poll the shared store until it holds a conversation that DIFFERS from what we're
            // showing, or give up. Comparing content (not just a longer count) also catches a turn another
            // surface replaced rather than appended (a divergent reconcile keeps the same length), while an
            // identical store — our own just-persisted turn — is correctly skipped.
            SessionSnapshot? snapshot = null;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                await Task.Delay(350).ConfigureAwait(false);
                if (_ActiveJob != null || !string.Equals(_ActiveSessionId, sessionId, StringComparison.Ordinal))
                {
                    return;
                }

                SessionSnapshot? candidate;
                try { candidate = await _Store.LoadAsync(sessionId, _Cts.Token).ConfigureAwait(false); }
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
            _App.Post(() =>
            {
                lock (_Sync)
                {
                    _ConversationHistory.Clear();
                    _ConversationHistory.AddRange(reloaded);
                }

                RedrawTranscriptFromHistory(reloaded);
            });
        }

        // Compares two conversation histories by length and per-message role + content, so a reload triggers on
        // any real change — a turn appended, or one replaced by another surface — but not on an identical store
        // (our own just-persisted turn).

        private void RedrawTranscriptFromHistory(List<ConversationMessage> history)
        {
            _Conversation.Clear();
            _PinnedPrompt.Clear();
            _HasPinnedPrompt = false;
            _PromptPinned = false;
            _CurrentPromptLine = null;
            RebuildLayoutNoLock();
            WriteHeader();
            foreach (ConversationMessage message in history)
            {
                if (message.DisplayOnly)
                {
                    WriteNotice(message.Content ?? string.Empty);
                }
                else if (message.Role == RoleEnum.User && !string.IsNullOrEmpty(message.Content))
                {
                    EchoPrompt(message.Content!);
                }
                else if (message.Role == RoleEnum.Assistant && !string.IsNullOrEmpty(message.Content))
                {
                    _Conversation.WriteMarkdown(message.Content!, MarkdownOptions.Create());
                }
                else if (message.Role == RoleEnum.System && !string.IsNullOrEmpty(message.Content)
                    && message.Content!.StartsWith(ConversationCompactor.SummaryPrefix, StringComparison.Ordinal))
                {
                    WriteNotice("« earlier conversation summarized to save context »");
                }
            }
        }

        private void SetFooterHint(StyledText hint)
        {
            // A blank spacer line sits above the hint (the footer region is two rows) so the transcript
            // never butts directly into the prompt area.
            _Footer.Clear();
            _Footer.WriteLine(Text.From(string.Empty));
            _Footer.WriteLine(hint);
        }

        private void RefreshFooter()
        {
            if (_SlashSuggestions.Count > 0)
            {
                StyledText hint = Text.From("/ ").Green().Bold();
                int start = Math.Max(0, _SlashSuggestionIndex - 2);
                for (int i = start; i < Math.Min(start + 5, _SlashSuggestions.Count); i++)
                    hint = hint.Append(i == _SlashSuggestionIndex ? Text.From("[" + _SlashSuggestions[i] + "] ").Green().Bold() : Text.From(_SlashSuggestions[i] + " ").Dim());
                SetFooterHint(hint.Append(Text.From("↑/↓ choose · Tab complete · Esc dismiss").Dim()));
                return;
            }
            if (_MentionSuggestions.Count > 0)
            {
                SetFooterHint(BuildMentionHint());
                return;
            }

            SetFooterHint(BuildFooterHint(_Mode));
        }

        // Keys while @ suggestions are showing: Tab (or Enter) accepts the highlighted path, Up and Down move the
        // highlight, Esc dismisses the list for this mention. Enter submits as usual when the typed path already
        // matches the highlighted suggestion exactly.
        private bool HandleMentionKey(KeyEvent key, SubmitDecision submit)
        {
            if (key.Code == KeyCode.Tab || submit == SubmitDecision.Submit)
            {
                if (submit == SubmitDecision.Submit && MentionQueryMatchesSelection())
                {
                    ClearMentionSuggestions();
                    return false;
                }

                AcceptMention();
                return true;
            }

            if (key.Code == KeyCode.Escape)
            {
                _MentionDismissedAt = _MentionTokenStart;
                ClearMentionSuggestions();
                return true;
            }

            if (key.Code == KeyCode.Up || key.Code == KeyCode.Down)
            {
                int count = _MentionSuggestions.Count;
                _MentionIndex = (_MentionIndex + (key.Code == KeyCode.Down ? 1 : count - 1)) % count;
                RefreshFooter();
                return true;
            }

            return false;
        }

        private void UpdateSlashSuggestions()
        {
            string text = _Composer.Text ?? string.Empty;
            if (text != _SlashSuggestionQuery)
            {
                _SlashSuggestionQuery = text;
                _SlashSuggestionIndex = 0;
                _SlashDismissedText = null;
            }
            List<string> aliases = new List<string>();
            foreach (CommandDescriptor command in _Catalog.Commands) aliases.AddRange(command.SlashAliases);
            _SlashSuggestions = _SlashDismissedText == text ? new List<string>()
                : Mux.Core.Interaction.SlashCommandCompletion.Match(text, ComposerCaretOffset(text), aliases);
            if (_SlashDismissedText != text && text.StartsWith("/endpoint ", StringComparison.OrdinalIgnoreCase))
            {
                List<string> names = new List<string>();
                foreach (EndpointConfig endpoint in LoadEndpointsSafe()) names.Add(endpoint.Name);
                _SlashSuggestions = Mux.Core.Interaction.SlashCommandCompletion.MatchArgument(text, ComposerCaretOffset(text), "endpoint", names);
            }
            if (_SlashSuggestionIndex >= _SlashSuggestions.Count) _SlashSuggestionIndex = 0;
            RefreshFooter();
        }

        private bool HandleSlashCompletionKey(KeyEvent key, SubmitDecision submit)
        {
            if (_SlashSuggestions.Count == 0 || key.Modifiers != KeyModifiers.None) return false;
            if (submit == SubmitDecision.Submit && _Composer.Text.Trim().Equals("/endpoint", StringComparison.OrdinalIgnoreCase)) return false;
            if (key.Code == KeyCode.Escape)
            {
                _SlashDismissedText = _Composer.Text;
                _SlashSuggestions.Clear();
                RefreshFooter();
                return true;
            }
            if (key.Code == KeyCode.Up || key.Code == KeyCode.Down)
            {
                _SlashSuggestionIndex = (_SlashSuggestionIndex + (key.Code == KeyCode.Down ? 1 : _SlashSuggestions.Count - 1)) % _SlashSuggestions.Count;
                RefreshFooter();
                return true;
            }
            string selected = _SlashSuggestions[_SlashSuggestionIndex];
            if (key.Code == KeyCode.Tab || (submit == SubmitDecision.Submit && !string.Equals(_Composer.Text, selected, StringComparison.OrdinalIgnoreCase)))
            {
                _Composer.Text = selected + " ";
                RefreshComposerLayout();
                return true;
            }
            return false;
        }

        private bool MentionQueryMatchesSelection()
        {
            string text = _Composer.Text.Replace("\r\n", "\n").Replace("\r", "\n");
            string before = text.Substring(0, Math.Min(ComposerCaretOffset(text), text.Length));
            return Mux.Core.Context.FileMentionResolver.TryGetActiveToken(before, out _, out string query)
                && string.Equals(query, _MentionSuggestions[_MentionIndex], StringComparison.Ordinal);
        }

        private void AcceptMention()
        {
            string text = _Composer.Text.Replace("\r\n", "\n").Replace("\r", "\n");
            int caret = Math.Min(ComposerCaretOffset(text), text.Length);
            if (!Mux.Core.Context.FileMentionResolver.TryGetActiveToken(text.Substring(0, caret), out int start, out _))
            {
                ClearMentionSuggestions();
                return;
            }

            string chosen = _MentionSuggestions[Math.Clamp(_MentionIndex, 0, _MentionSuggestions.Count - 1)];
            for (int i = 0; i < caret - start; i++)
            {
                _Composer.Backspace();
            }

            // A directory stays open so its contents are offered next; a file ends the mention with a space.
            bool directory = chosen.EndsWith("/", StringComparison.Ordinal);
            _Composer.InsertText(Mux.Core.Context.FileMentionResolver.FormatMention(chosen) + (directory ? string.Empty : " "));
            RefreshComposerLayout();
        }

        private void UpdateMentionSuggestions()
        {
            string text = _Composer.Text.Replace("\r\n", "\n").Replace("\r", "\n");
            string before = text.Substring(0, Math.Min(ComposerCaretOffset(text), text.Length));
            if (!Mux.Core.Context.FileMentionResolver.TryGetActiveToken(before, out int start, out string query))
            {
                _MentionDismissedAt = -1;
                ClearMentionSuggestions();
                return;
            }

            if (start == _MentionDismissedAt)
            {
                return;
            }

            List<string> suggestions;
            try
            {
                suggestions = GetMentionResolver().Complete(query, 6);
            }
            catch (Exception)
            {
                suggestions = new List<string>();
            }

            bool hadSuggestions = _MentionSuggestions.Count > 0;
            _MentionSuggestions = suggestions;
            _MentionTokenStart = start;
            if (_MentionIndex >= suggestions.Count) _MentionIndex = 0;
            if (suggestions.Count > 0 || hadSuggestions)
            {
                RefreshFooter();
            }
        }

        private void ClearMentionSuggestions()
        {
            if (_MentionSuggestions.Count == 0)
            {
                return;
            }

            _MentionSuggestions = new List<string>();
            _MentionIndex = 0;
            _MentionTokenStart = -1;
            RefreshFooter();
        }

        private Mux.Core.Context.FileMentionResolver GetMentionResolver()
        {
            Mux.Core.Context.FileMentionResolver? resolver = _MentionResolver;
            if (resolver == null || !string.Equals(resolver.WorkingDirectory, Path.GetFullPath(_HookWorkingDirectory).TrimEnd(Path.DirectorySeparatorChar), StringComparison.Ordinal))
            {
                resolver = new Mux.Core.Context.FileMentionResolver(_HookWorkingDirectory, LoadFileMentionBudget());
                _MentionResolver = resolver;
            }

            return resolver;
        }

        private static int LoadFileMentionBudget()
        {
            try
            {
                return SettingsLoader.LoadSettings().FileMentionMaxBytes;
            }
            catch (Exception)
            {
                return Mux.Core.Context.FileMentionResolver.DefaultMaxBytes;
            }
        }

        // Resolves @path mentions and reports what was attached; returns the text to send to the model.
        private string ExpandFileMentions(string prompt)
        {
            if (string.IsNullOrEmpty(prompt) || prompt.IndexOf('@') < 0)
            {
                return prompt ?? string.Empty;
            }

            try
            {
                Mux.Core.Context.FileMentionResolver resolver = new Mux.Core.Context.FileMentionResolver(_HookWorkingDirectory, LoadFileMentionBudget());
                Mux.Core.Context.FileMentionResult result = resolver.ResolveAsync(prompt, _Cts.Token).GetAwaiter().GetResult();
                foreach (string line in Mux.Core.Context.FileMentionResolver.Describe(result))
                {
                    WriteNotice((line.StartsWith("Attached ", StringComparison.Ordinal) ? "📎 " : "⚠ ") + line);
                }

                return result.Prompt;
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                WriteNotice("⚠ Could not attach @ mentions: " + ex.Message);
                return prompt;
            }
        }

        private StyledText BuildMentionHint()
        {
            StyledText hint = Text.From(new string(' ', PromptText.Length) + "@ ").Green().Bold();
            for (int i = 0; i < _MentionSuggestions.Count; i++)
            {
                if (i > 0) hint = hint.Append(Text.From("  ").Dim());
                hint = i == _MentionIndex
                    ? hint.Append(Text.From("[" + _MentionSuggestions[i] + "]").Green().Bold())
                    : hint.Append(Text.From(_MentionSuggestions[i]).Dim());
            }

            return hint.Append(Text.From("   Tab accept · ↑↓ choose · Esc dismiss").Dim());
        }

        private static StyledText BuildFooterHint(Mux.Core.Interaction.InteractionModeEnum mode)
        {
            // The chords are terminal-independent (Ctrl/F1/Esc work everywhere), so the hint is stable
            // across platforms; only the modifier labels adapt (e.g. Alt renders as OPTION on macOS).
            // Each hint draws its key chord in the accent color and its label dimmed — the same treatment
            // Armor's shortcut bar uses — with a two-space gap between hints instead of a divider glyph.
            string ctrl = ModifierLabel(KeyModifiers.Ctrl);
            // Indent by the prompt-marker width so the hint aligns under the composer's typed text (which
            // begins after the "> " marker) rather than under the marker itself.
            StyledText hint = Text.From(new string(' ', PromptText.Length));
            if (mode == Mux.Core.Interaction.InteractionModeEnum.Plan)
            {
                hint = hint.Append(Text.From("PLAN MODE (read-only) ").Yellow().Bold());
            }
            else if (mode == Mux.Core.Interaction.InteractionModeEnum.AutoApprove)
            {
                hint = hint.Append(Text.From("AUTO-APPROVE ").Yellow().Bold());
            }

            hint = hint.Append(Text.From("Type a prompt and press ENTER").Dim());
            hint = AppendFooterHint(hint, ctrl + "+J", "newline");
            hint = AppendFooterHint(hint, "Shift+Tab", "mode");
            hint = AppendFooterHint(hint, "F1", "help");
            hint = AppendFooterHint(hint, "F12", "mouse");
            hint = AppendFooterHint(hint, "Esc", "cancel");
            hint = AppendFooterHint(hint, ctrl + "-Q", "quit");
            return hint;
        }

        // Appends "  <chord> <label>" to the footer hint, the chord in the accent color and the label
        // dimmed. Two spaces separate hints; a single space separates a chord from its label (the color
        // change keeps the two readable without a divider glyph), matching Armor's shortcut bar.
        private static StyledText AppendFooterHint(StyledText hint, string chord, string label)
        {
            return hint
                .Append(Text.From("  ").Dim())
                .Append(Text.From(chord).Green().Bold())
                .Append(Text.From(" " + label).Dim());
        }

        private static string ModifierLabel(KeyModifiers modifier)
        {
            bool isMac = RuntimeInformation.IsOSPlatform(OSPlatform.OSX);
            switch (modifier)
            {
                case KeyModifiers.Ctrl: return "CTRL";
                case KeyModifiers.Alt: return isMac ? "OPTION" : "ALT";
                case KeyModifiers.Super: return isMac ? "CMD" : "SUPER";
                case KeyModifiers.Shift: return "SHIFT";
                default: return string.Empty;
            }
        }

        private void OpenUsageView()
        {
            _UsageFilterLabels = null;
            _UsageFilterTags = null;

            if (_UsageQuery == null)
            {
                _App.Modals.Push(new MuxBoxModal("Usage", BuildUsageLines(), "Enter / Esc to close", centered: false));
                return;
            }

            // The paged charts modal queries per range through this provider (it handles its own errors), so
            // the view stays a pure renderer and switching range re-queries without reopening.
            PushUsageCharts();
        }

        // Slash-argument handler: "/usage label <label>" or "/usage tag <key:value>" opens the usage charts
        // scoped to a label or tag. Any other (or empty) argument opens the unfiltered view.
        private void OpenUsageViewFiltered(string argument)
        {
            _UsageFilterLabels = null;
            _UsageFilterTags = null;

            string text = (argument ?? string.Empty).Trim();
            if (text.Length > 0)
            {
                int space = text.IndexOf(' ');
                string keyword = (space < 0 ? text : text.Substring(0, space)).ToLowerInvariant();
                string rest = space < 0 ? string.Empty : text.Substring(space + 1).Trim();

                if (keyword == "label" && rest.Length > 0
                    && Mux.Core.Sessions.SessionMetadataNormalizer.TryNormalizeLabel(rest, out string label, out _))
                {
                    _UsageFilterLabels = new List<string> { label };
                }
                else if (keyword == "tag" && rest.Length > 0
                    && Mux.Core.Sessions.SessionMetadataNormalizer.TryParseTag(rest, out Mux.Core.Sessions.SessionTag? tag, out _) && tag != null)
                {
                    _UsageFilterTags = new List<Mux.Core.Sessions.SessionTag> { tag };
                }
                else
                {
                    WriteNotice("⚠  Use /usage label <label> or /usage tag <key: value>");
                    return;
                }
            }

            if (_UsageQuery == null)
            {
                _App.Modals.Push(new MuxBoxModal("Usage", BuildUsageLines(), "Enter / Esc to close", centered: false));
                return;
            }

            PushUsageCharts();
        }

        // The paged charts modal queries per range, per dimension, and per drill-down bucket through these providers
        // (it handles their errors), so the view stays a pure renderer. The /usage label or tag filter is captured
        // here and applied to every query.
        private void PushUsageCharts()
        {
            UsageChartQueries queries = new UsageChartQueries(_UsageQuery!, _UsageFilterLabels, _UsageFilterTags, _Cts.Token);
            _App.Modals.Push(new UsageChartsModal("Usage", queries.Load, Mux.Core.Telemetry.UsageRange.Day, queries.LoadDimension, queries.LoadCalls));
        }

        private List<string> BuildUsageLines()
        {
            List<string> lines = new List<string>();
            if (_UsageQuery == null)
            {
                lines.Add("Usage telemetry is disabled.");
                lines.Add("Enable it with telemetry.enabled in settings.json.");
                return lines;
            }

            try
            {
                long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                long day = 24L * 60L * 60L * 1000L;
                Mux.Core.Telemetry.UsageSummary today = _UsageQuery.GetSummaryAsync(WindowFilter(now, day), _Cts.Token).GetAwaiter().GetResult();
                Mux.Core.Telemetry.UsageSummary week = _UsageQuery.GetSummaryAsync(WindowFilter(now, 7L * day), _Cts.Token).GetAwaiter().GetResult();
                List<Mux.Core.Telemetry.UsageBreakdownRow> topModels = _UsageQuery.GetBreakdownAsync("model", WindowFilter(now, 7L * day), _Cts.Token).GetAwaiter().GetResult();

                lines.Add("Last 24 hours");
                AddSummaryLines(lines, today.Metrics);
                lines.Add(string.Empty);
                lines.Add("Last 7 days");
                AddSummaryLines(lines, week.Metrics);

                if (topModels.Count > 0)
                {
                    lines.Add(string.Empty);
                    lines.Add("Top models (7d) by cost");
                    int shown = 0;
                    foreach (Mux.Core.Telemetry.UsageBreakdownRow row in topModels)
                    {
                        if (shown >= 5)
                        {
                            break;
                        }

                        shown++;
                        lines.Add("  " + row.Value + "   " + UsdShort(row.Metrics.CostUsd) + "   " + TokShort(row.Metrics.TotalTokens) + " tok");
                    }
                }

                lines.Add(string.Empty);
                lines.Add("Reads the shared usage database (all mux instances).");
            }
            catch (Exception ex)
            {
                lines.Clear();
                lines.Add("Failed to read usage telemetry:");
                lines.Add(ex.Message);
            }

            return lines;
        }

        private static void AddSummaryLines(List<string> lines, Mux.Core.Telemetry.UsageMetrics m)
        {
            lines.Add("  Tokens   " + TokShort(m.TotalTokens) + "  (in " + TokShort(m.InputTokens) + " / out " + TokShort(m.OutputTokens) + ")");
            lines.Add("  Cost     " + UsdShort(m.CostUsd));
            lines.Add("  Calls    " + m.Calls + "   Errors " + m.Errors);
            lines.Add("  TTFT     avg " + MsShort(m.AvgTtftMs) + "   p95 " + MsShort(m.P95TtftMs));
            lines.Add("  Latency  avg " + MsShort(m.AvgTotalMs) + "   p95 " + MsShort(m.P95TotalMs));
            lines.Add("  Speed    " + m.AvgTokensPerSec.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " tok/s");
        }

        private static Mux.Core.Telemetry.UsageFilter WindowFilter(long nowMs, long spanMs)
        {
            return new Mux.Core.Telemetry.UsageFilter { FromUnixMs = nowMs - spanMs, ToUnixMs = nowMs };
        }

        private static string TokShort(long n)
        {
            if (n >= 1_000_000)
            {
                return (n / 1_000_000.0).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "M";
            }

            if (n >= 1000)
            {
                return (n / 1000.0).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "k";
            }

            return n.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        private static string UsdShort(double cost)
        {
            if (cost <= 0)
            {
                return "$0";
            }

            if (cost < 0.01)
            {
                return "$" + cost.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture);
            }

            return "$" + cost.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        }

        private static string MsShort(double ms)
        {
            if (ms <= 0)
            {
                return "—";
            }

            if (ms >= 1000)
            {
                return (ms / 1000.0).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "s";
            }

            return Math.Round(ms).ToString(System.Globalization.CultureInfo.InvariantCulture) + "ms";
        }

        private void RefreshSidebar()
        {
            string model;
            string effortLabel;
            string thinkingLabel;
            ConversationStats stats;
            lock (_Sync)
            {
                model = _Model;
                effortLabel = _EffortLabel;
                thinkingLabel = _ThinkingLabel;
                stats = CloneStatsNoLock();
            }

            _Sidebar.EffortLabel = effortLabel;
            _Sidebar.ThinkingLabel = thinkingLabel;
            _Sidebar.LoopLines = BuildLoopLines();
            _Sidebar.ProcessLines = BuildProcessLines();
            _Sidebar.Refresh(model, stats);
        }

        private ConversationStats CloneStatsNoLock()
        {
            Job? planJob = _ActiveJob ?? _JobManager.FocusedJob;
            int taskTotal = 0;
            int taskCompleted = 0;
            if (planJob != null)
            {
                Mux.Core.Tasks.TaskPlan plan = planJob.TaskPlan;
                taskTotal = plan.TotalCount;
                taskCompleted = plan.CompletedCount;
            }

            ConversationStats stats = _StatsAggregator.Snapshot(taskTotal, taskCompleted, _Pricing, _Model);
            stats.Busy = _TurnInFlight;
            stats.Queued = _PendingPrompts.Count;
            return stats;
        }

        private void WriteHeader()
        {
            _Conversation.WriteLine(Text.From("mux v" + Defaults.ProductVersion).Cyan().Bold());
            _Conversation.WriteLine(Text.From(Mux.Core.Utility.WelcomeQuips.Next()).Green().Bold());
        }

        #endregion
    }
}
