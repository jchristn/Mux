namespace Mux.Cli.App
{
    using System;

    /// <summary>
    /// The collaborators of the interactive shell (<see cref="MuxTuiApp"/>), so they can call each other. The shell
    /// creates every collaborator in its constructor before any of them is used.
    /// </summary>
    internal sealed class TuiControllers
    {
        #region Private-Members

        private TuiModelSettingsController? _ModelSettings;
        private TuiThemeController? _Theme;
        private TuiTurnRunner? _Turns;
        private TuiThinkingIndicator? _Thinking;
        private TuiSessionController? _Session;
        private TuiSessionMetadataCommands? _SessionMetadata;
        private TuiSessionBrowser? _SessionBrowser;
        private TuiComposerController? _Composer;
        private TuiCompletionController? _Completion;
        private TuiMemoryCommands? _Memory;
        private TuiPluginHooks? _Hooks;
        private TuiEndpointController? _Endpoints;
        private TuiFirstRunWizard? _Wizard;
        private TuiMcpController? _Mcp;
        private TuiSkillsController? _Skills;
        private TuiSkillPacksController? _SkillPacks;
        private TuiLoopsController? _Loops;
        private TuiCloudCommands? _Cloud;
        private TuiProcessesController? _Processes;
        private TuiUsageView? _Usage;
        private TuiConfigWatch? _ConfigWatch;

        #endregion

        #region Internal-Members

        /// <summary>Reasoning effort, thinking display, settings, and prompts.</summary>
        /// <exception cref="InvalidOperationException">Thrown when read before the shell assigned it.</exception>
        internal TuiModelSettingsController ModelSettings
        {
            get => _ModelSettings ?? throw new InvalidOperationException("ModelSettings has not been created.");
            set => _ModelSettings = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>Palettes, themes, and frame overlays.</summary>
        /// <exception cref="InvalidOperationException">Thrown when read before the shell assigned it.</exception>
        internal TuiThemeController Theme
        {
            get => _Theme ?? throw new InvalidOperationException("Theme has not been created.");
            set => _Theme = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>Turn execution, queueing, plan mode, and interactive prompts.</summary>
        /// <exception cref="InvalidOperationException">Thrown when read before the shell assigned it.</exception>
        internal TuiTurnRunner Turns
        {
            get => _Turns ?? throw new InvalidOperationException("Turns has not been created.");
            set => _Turns = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>The thinking indicator.</summary>
        /// <exception cref="InvalidOperationException">Thrown when read before the shell assigned it.</exception>
        internal TuiThinkingIndicator Thinking
        {
            get => _Thinking ?? throw new InvalidOperationException("Thinking has not been created.");
            set => _Thinking = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>Session persistence, undo and redo, compaction, and the session mirror.</summary>
        /// <exception cref="InvalidOperationException">Thrown when read before the shell assigned it.</exception>
        internal TuiSessionController Session
        {
            get => _Session ?? throw new InvalidOperationException("Session has not been created.");
            set => _Session = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>Working directory, labels, tags, and session naming.</summary>
        /// <exception cref="InvalidOperationException">Thrown when read before the shell assigned it.</exception>
        internal TuiSessionMetadataCommands SessionMetadata
        {
            get => _SessionMetadata ?? throw new InvalidOperationException("SessionMetadata has not been created.");
            set => _SessionMetadata = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>The session browser.</summary>
        /// <exception cref="InvalidOperationException">Thrown when read before the shell assigned it.</exception>
        internal TuiSessionBrowser SessionBrowser
        {
            get => _SessionBrowser ?? throw new InvalidOperationException("SessionBrowser has not been created.");
            set => _SessionBrowser = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>Composer input and slash routing.</summary>
        /// <exception cref="InvalidOperationException">Thrown when read before the shell assigned it.</exception>
        internal TuiComposerController Composer
        {
            get => _Composer ?? throw new InvalidOperationException("Composer has not been created.");
            set => _Composer = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>Mention and slash completion and the footer hint.</summary>
        /// <exception cref="InvalidOperationException">Thrown when read before the shell assigned it.</exception>
        internal TuiCompletionController Completion
        {
            get => _Completion ?? throw new InvalidOperationException("Completion has not been created.");
            set => _Completion = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>Memory commands.</summary>
        /// <exception cref="InvalidOperationException">Thrown when read before the shell assigned it.</exception>
        internal TuiMemoryCommands Memory
        {
            get => _Memory ?? throw new InvalidOperationException("Memory has not been created.");
            set => _Memory = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>Plugin hooks and custom commands.</summary>
        /// <exception cref="InvalidOperationException">Thrown when read before the shell assigned it.</exception>
        internal TuiPluginHooks Hooks
        {
            get => _Hooks ?? throw new InvalidOperationException("Hooks has not been created.");
            set => _Hooks = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>Endpoint management.</summary>
        /// <exception cref="InvalidOperationException">Thrown when read before the shell assigned it.</exception>
        internal TuiEndpointController Endpoints
        {
            get => _Endpoints ?? throw new InvalidOperationException("Endpoints has not been created.");
            set => _Endpoints = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>The first-run setup wizard.</summary>
        /// <exception cref="InvalidOperationException">Thrown when read before the shell assigned it.</exception>
        internal TuiFirstRunWizard Wizard
        {
            get => _Wizard ?? throw new InvalidOperationException("Wizard has not been created.");
            set => _Wizard = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>The MCP server manager.</summary>
        /// <exception cref="InvalidOperationException">Thrown when read before the shell assigned it.</exception>
        internal TuiMcpController Mcp
        {
            get => _Mcp ?? throw new InvalidOperationException("Mcp has not been created.");
            set => _Mcp = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>The skills manager.</summary>
        /// <exception cref="InvalidOperationException">Thrown when read before the shell assigned it.</exception>
        internal TuiSkillsController Skills
        {
            get => _Skills ?? throw new InvalidOperationException("Skills has not been created.");
            set => _Skills = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>Skill packs.</summary>
        /// <exception cref="InvalidOperationException">Thrown when read before the shell assigned it.</exception>
        internal TuiSkillPacksController SkillPacks
        {
            get => _SkillPacks ?? throw new InvalidOperationException("SkillPacks has not been created.");
            set => _SkillPacks = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>Recurring prompts.</summary>
        /// <exception cref="InvalidOperationException">Thrown when read before the shell assigned it.</exception>
        internal TuiLoopsController Loops
        {
            get => _Loops ?? throw new InvalidOperationException("Loops has not been created.");
            set => _Loops = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>Mux Cloud commands.</summary>
        /// <exception cref="InvalidOperationException">Thrown when read before the shell assigned it.</exception>
        internal TuiCloudCommands Cloud
        {
            get => _Cloud ?? throw new InvalidOperationException("Cloud has not been created.");
            set => _Cloud = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>Worktrees and background processes.</summary>
        /// <exception cref="InvalidOperationException">Thrown when read before the shell assigned it.</exception>
        internal TuiProcessesController Processes
        {
            get => _Processes ?? throw new InvalidOperationException("Processes has not been created.");
            set => _Processes = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>The usage view.</summary>
        /// <exception cref="InvalidOperationException">Thrown when read before the shell assigned it.</exception>
        internal TuiUsageView Usage
        {
            get => _Usage ?? throw new InvalidOperationException("Usage has not been created.");
            set => _Usage = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>The configuration-change subscription (P2.14).</summary>
        /// <exception cref="InvalidOperationException">Thrown when read before the shell assigned it.</exception>
        internal TuiConfigWatch ConfigWatch
        {
            get => _ConfigWatch ?? throw new InvalidOperationException("ConfigWatch has not been created.");
            set => _ConfigWatch = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>
        /// Creates every collaborator. The shell calls this once, before any collaborator is used.
        /// </summary>
        /// <param name="shell">The shell surface. Must not be null.</param>
        /// <param name="context">The state shared by the shell and its collaborators. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        internal void CreateAll(ITuiShell shell, TuiContext context)
        {
            ModelSettings = new TuiModelSettingsController(shell, context, this);
            Theme = new TuiThemeController(shell, context, this);
            Turns = new TuiTurnRunner(shell, context, this);
            Thinking = new TuiThinkingIndicator(context);
            Session = new TuiSessionController(shell, context, this);
            SessionMetadata = new TuiSessionMetadataCommands(shell, context, this);
            SessionBrowser = new TuiSessionBrowser(shell, context, this);
            Composer = new TuiComposerController(shell, context, this);
            Completion = new TuiCompletionController(shell, context, this);
            Memory = new TuiMemoryCommands(shell, context);
            Hooks = new TuiPluginHooks(shell, context);
            Endpoints = new TuiEndpointController(shell, context, this);
            Wizard = new TuiFirstRunWizard(shell, context, this);
            Mcp = new TuiMcpController(shell, context);
            Skills = new TuiSkillsController(shell, context, this);
            SkillPacks = new TuiSkillPacksController(shell, context);
            Loops = new TuiLoopsController(shell, context, this);
            Cloud = new TuiCloudCommands(shell);
            Processes = new TuiProcessesController(shell, context);
            Usage = new TuiUsageView(shell, context);
            ConfigWatch = new TuiConfigWatch(shell, context, this);
        }

        #endregion
    }
}
