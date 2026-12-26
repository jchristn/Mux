namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Conversation;
    using Mux.Core.Enums;
    using Mux.Core.Jobs;
    using Mux.Core.Llm;
    using Mux.Core.Models;
    using Mux.Core.Prompting;
    using Mux.Core.Sessions;
    using Mux.Core.Skills;
    using Mux.Core.Tools;
    using TUIKit;
    using TUIKit.Content;
    using TUIKit.Terminal;
    using TUIKit.Widgets;

    /// <summary>
    /// The state the interactive shell (<see cref="MuxTuiApp"/>) shares with its collaborators: the injected
    /// services, the shared panes and composer, and the conversation, queue, and layout state. Mutable members
    /// that a turn can change concurrently are guarded by the shell's sync object (<see cref="ITuiShell.Sync"/>),
    /// exactly as they were when they were fields of the shell.
    /// </summary>
    internal sealed class TuiContext
    {
        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiContext"/> class and creates the shared panes,
        /// composer, and command catalog.
        /// </summary>
        /// <param name="backend">The terminal backend. Must not be null.</param>
        /// <param name="jobManager">The job manager that runs submitted prompts. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        internal TuiContext(ITerminalBackend backend, JobManager jobManager)
        {
            Backend = backend ?? throw new ArgumentNullException(nameof(backend));
            JobManager = jobManager ?? throw new ArgumentNullException(nameof(jobManager));
            Conversation = new Pane(TuiLayoutMetrics.TranscriptRegion);
            Conversation.TailFollow.ShowIndicator = false; // FooterView draws the "Jump to bottom" control instead
            SidebarPane = new Pane(TuiLayoutMetrics.SidebarRegion);
            PromptLabel = new Pane(TuiLayoutMetrics.PromptLabelRegion);
            Footer = new Pane(TuiLayoutMetrics.FooterRegion);
            Composer = new TextEditor { IsFocused = true, NormalStyle = InputSurface, WordWrap = true };
        }

        #endregion

        #region Services

        /// <summary>The terminal backend (console for production, headless for tests).</summary>
        internal ITerminalBackend Backend { get; }

        /// <summary>The job manager that runs submitted prompts.</summary>
        internal JobManager JobManager { get; }

        /// <summary>The approval policy applied to runs.</summary>
        internal ApprovalPolicyEnum ApprovalPolicy { get; set; }

        /// <summary>The session store, or null when persistence is disabled.</summary>
        internal SessionStore? Store { get; set; }

        /// <summary>Whether the first-run setup wizard may be offered on launch.</summary>
        internal bool EnableFirstRunWizard { get; set; }

        /// <summary>The startup splash modal, or null when no splash was shown.</summary>
        internal MuxBoxModal? SplashModal { get; set; }

        /// <summary>The usage-telemetry query service backing <c>/usage</c>, or null when unavailable.</summary>
        internal Mux.Core.Telemetry.UsageQueryService? UsageQuery { get; set; }

        /// <summary>The per-turn git checkpoint manager enabling <c>/undo</c> and <c>/redo</c>, or null.</summary>
        internal Mux.Core.Checkpoints.CheckpointManager? CheckpointManager { get; set; }

        /// <summary>The last turn this shell started (typed prompt and conversation length at its start), or null. Lets
        /// <c>/retry</c> rerun a turn that was cancelled or failed and never reached the conversation.</summary>
        internal Mux.Core.Checkpoints.TurnMarker? LastTurn { get; set; }

        /// <summary>The plugin registry supplying hooks and custom commands, or null.</summary>
        internal Mux.Core.Plugins.PluginRegistry? PluginRegistry { get; set; }

        /// <summary>The working directory used for hooks, custom commands, mentions, and session export.</summary>
        internal string HookWorkingDirectory { get; set; } = string.Empty;

        /// <summary>Invoked when the user switches endpoints, or null.</summary>
        internal Action<EndpointConfig>? OnEndpointSelected { get; set; }

        /// <summary>Invoked in the background to load or validate a newly selected model, or null.</summary>
        internal Func<EndpointConfig, CancellationToken, Task<ModelLoadResult>>? OnValidateModel { get; set; }

        /// <summary>Invoked when the user applies a prompt profile, or null.</summary>
        internal Action<PromptProfile>? OnPromptProfileSelected { get; set; }

        /// <summary>Invoked when the user saves global settings, or null.</summary>
        internal Action<MuxSettings>? OnSettingsChanged { get; set; }

        /// <summary>Invoked when the user changes the working directory, or null.</summary>
        internal Action<string>? OnWorkingDirectoryChanged { get; set; }

        /// <summary>The MCP server configuration the runtime was last refreshed for, or null when not known.</summary>
        internal string? McpServersSnapshot { get; set; }

        /// <summary>The MCP runtime, or null when live MCP status is disabled.</summary>
        internal McpRuntime? McpRuntime { get; set; }

        /// <summary>The skills runtime, or null when the skills manager is disabled.</summary>
        internal SkillRuntime? SkillRuntime { get; set; }

        /// <summary>The scheduler for recurring prompts, or null when loops are disabled.</summary>
        internal LoopScheduler? Loops { get; set; }

        /// <summary>The registry of background processes, or null when the command is hidden.</summary>
        internal Mux.Core.Processes.BackgroundProcessRegistry? Processes { get; set; }

        /// <summary>The persistent memory store, or null when memory is disabled.</summary>
        internal Mux.Core.Memory.MemoryStore? Memory { get; set; }

        /// <summary>
        /// Consumes the fabric: mirrors the current conversation so a run finishing on any other surface reloads
        /// this transcript automatically. Null until the run loop starts it.
        /// </summary>
        internal Mux.Core.Runs.SessionMirrorClient? Mirror { get; set; }

        /// <summary>Serializes session saves.</summary>
        internal SemaphoreSlim SaveGate { get; } = new SemaphoreSlim(1, 1);

        #endregion

        #region Widgets

        /// <summary>The transcript pane holding the whole conversation.</summary>
        internal Pane Conversation { get; }

        /// <summary>The sidebar pane.</summary>
        internal Pane SidebarPane { get; }

        /// <summary>The green prompt label left of the composer.</summary>
        internal Pane PromptLabel { get; }

        /// <summary>The footer hint pane.</summary>
        internal Pane Footer { get; }

        /// <summary>The one-row header that pins the current prompt while it is scrolled out of view.</summary>
        internal Pane PinnedPrompt { get; } = new Pane("pinnedprompt");

        /// <summary>The composer.</summary>
        internal TextEditor Composer { get; }

        /// <summary>The command catalog wired to the shell.</summary>
        internal MuxCommandCatalog Catalog { get; } = new MuxCommandCatalog();

        /// <summary>Handler invoked for a composer submission that begins with <c>/</c>, or null.</summary>
        internal Func<string, bool>? SlashHandler { get; set; }

        /// <summary>The submitted prompts' input surface style; follows the active palette.</summary>
        internal CellStyle InputSurface { get; set; } = TuiPalette.InputSurfaceFor(null);

        #endregion

        #region Conversation-State

        /// <summary>A short session title shown in the sidebar.</summary>
        internal string Title { get; set; } = string.Empty;

        /// <summary>The active endpoint name.</summary>
        internal string EndpointName { get; set; } = string.Empty;

        /// <summary>The id of the active endpoint in <c>endpoints.json</c>, or null until it is known.</summary>
        internal string? EndpointId { get; set; }

        /// <summary>The active model.</summary>
        internal string Model { get; set; } = string.Empty;

        /// <summary>The reasoning-effort label shown in the sidebar.</summary>
        internal string EffortLabel { get; set; } = string.Empty;

        /// <summary>The thinking-display label shown in the sidebar.</summary>
        internal string ThinkingLabel { get; set; } = string.Empty;

        /// <summary>
        /// The session currently shown in the transcript. Distinct from the (read-only) JobManager.SessionId
        /// because resuming a session from /sessions changes what is displayed without reconstructing the job
        /// manager; cross-surface reload must follow the displayed session, not the one the process launched with.
        /// </summary>
        internal string ActiveSessionId { get; set; } = string.Empty;

        /// <summary>The conversation so far, replayed into each turn.</summary>
        internal List<ConversationMessage> ConversationHistory { get; } = new List<ConversationMessage>();

        /// <summary>Prompts queued behind the running turn.</summary>
        internal List<string> PendingPrompts { get; } = new List<string>();

        /// <summary>The ids of the turn jobs run so far, in order.</summary>
        internal List<string> TurnJobIds { get; } = new List<string>();

        /// <summary>Aggregated per-turn statistics for the sidebar.</summary>
        internal ConversationStatsAggregator StatsAggregator { get; } = new ConversationStatsAggregator();

        /// <summary>Submitted prompts for history recall.</summary>
        internal PromptHistory PromptHistory { get; } = new PromptHistory();

        /// <summary>The running turn's job, or null when idle.</summary>
        internal Job? ActiveJob { get; set; }

        /// <summary>Whether a turn is running.</summary>
        internal bool TurnInFlight { get; set; }

        /// <summary>Whether a prompt has been submitted this session.</summary>
        internal bool HasSubmittedPrompt { get; set; }

        /// <summary>The loop whose iteration is running, or null.</summary>
        internal string? ActiveLoopId { get; set; }

        /// <summary>The interaction mode (normal, plan, and so on).</summary>
        internal Mux.Core.Interaction.InteractionModeEnum Mode { get; set; } = Mux.Core.Interaction.InteractionModeEnum.Normal;

        /// <summary>
        /// An optional prompt submitted as the first turn once the run loop starts, then cleared. Set from the CLI
        /// --prompt option (or a bare positional prompt), which also suppresses the startup splash.
        /// </summary>
        internal string? InitialPrompt { get; set; }

        /// <summary>
        /// Whether queue processing is paused because the queue-editor modal is open, so a turn finishing mid-edit
        /// does not start the next prompt out from under the user.
        /// </summary>
        internal bool QueuePaused { get; set; }

        /// <summary>Whether the shell has been disposed.</summary>
        internal bool Disposed { get; set; }

        #endregion

        #region Layout-State

        /// <summary>Whether a prompt row has been written that can be pinned.</summary>
        internal bool HasPinnedPrompt { get; set; }

        /// <summary>Whether the pinned-prompt header is currently shown.</summary>
        internal bool PromptPinned { get; set; }

        /// <summary>The transcript line of the current prompt, or null.</summary>
        internal PaneLineHandle? CurrentPromptLine { get; set; }

        /// <summary>
        /// A render-only marker on the current prompt prefix, normalized back to the input surface by the overlay.
        /// Follows the active palette.
        /// </summary>
        internal Color CurrentPromptMarker { get; set; } = TuiPalette.MarkerFor(TuiPalette.MuxInputBackground);

        /// <summary>Whether the sidebar is currently collapsed.</summary>
        internal bool CollapsedApplied { get; set; }

        /// <summary>Whether boundary lines are drawn.</summary>
        internal bool ShowBoundaries { get; set; }

        /// <summary>The current row count of the queue strip; the layout is rebuilt only when it changes.</summary>
        internal int QueueHeight { get; set; }

        /// <summary>The current row count of the composer; the layout is rebuilt only when it changes.</summary>
        internal int ComposerHeight { get; set; } = 1;

        #endregion
    }
}
