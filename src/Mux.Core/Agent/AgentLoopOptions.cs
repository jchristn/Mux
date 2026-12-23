namespace Mux.Core.Agent
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Approvals;
    using Mux.Core.Enums;
    using Mux.Core.Jobs;
    using Mux.Core.Models;
    using Mux.Core.Subagents;
    using Mux.Core.Tasks;
    using Mux.Core.Telemetry;
    using Mux.Core.Tools;

    /// <summary>
    /// Configuration options for the <see cref="AgentLoop"/>.
    /// </summary>
    public class AgentLoopOptions
    {
        #region Private-Members

        private EndpointConfig _Endpoint;
        private List<ConversationMessage> _ConversationHistory = new List<ConversationMessage>();
        private string _SystemPrompt = string.Empty;
        private string _CompactionSystemPrompt = string.Empty;
        private ApprovalPolicyEnum _ApprovalPolicy = ApprovalPolicyEnum.Ask;
        private string _WorkingDirectory = Directory.GetCurrentDirectory();
        private int _MaxIterations = 256;
        private bool _Verbose = false;
        private double _TokenEstimationRatio = 3.5;
        private int _ContextWindowSafetyMarginPercent = 15;
        private bool _AutoCompactEnabled = true;
        private int _ContextWarningThresholdPercent = 80;
        private string _CompactionStrategy = "summary";
        private int _CompactionPreserveTurns = 3;
        private string _CommandName = string.Empty;
        private string _SessionId = string.Empty;
        private string _ConfigDirectory = string.Empty;
        private string _EndpointSelectionSource = string.Empty;
        private List<string> _CliOverridesApplied = new List<string>();
        private bool _McpSupported = false;
        private bool _McpConfigured = false;
        private int _McpServerCount = 0;
        private int _BuiltInToolCount = 0;
        private int _EffectiveToolCount = 0;
        private List<ToolDefinition>? _AdditionalTools = null;
        private List<IExternalToolProvider>? _ExternalToolProviders = null;
        private Func<ToolCall, Task<string>>? _PromptUserFunc = null;
        private Func<string, JsonElement, string, CancellationToken, Task<ToolResult>>? _ExternalToolExecutor = null;
        private Action<int, int, string>? _OnRetry = null;
        private MuxSettings _MuxSettings = new MuxSettings();
        private bool _IgnoreCertErrors = false;
        private WriteLease? _WriteLease = null;
        private string _JobId = "primary";
        private Action<bool>? _OnWriteLeaseWaitChanged = null;
        private List<string>? _AutoSafeApprovalAllowlist = null;
        private Mux.Core.Approvals.Rules.ApprovalRuleSet? _ApprovalRules = null;
        private Mux.Core.Approvals.Rules.IApprovalRulePersister? _ApprovalRulePersister = null;
        private TaskPlan? _TaskPlan = null;
        private int? _MaxTokenBudget = null;
        private SandboxPostureEnum _SandboxPosture = SandboxPostureEnum.None;
        private List<string>? _AllowedTools = null;
        private List<string>? _DeniedTools = null;
        private List<string>? _AdditionalDirectories = null;
        private SubagentRegistry? _Subagents = null;
        private ISubagentExecutor? _SubagentExecutor = null;
        private IUsageRecorder? _UsageRecorder = null;
        private UsageCallKindEnum _UsageCallKind = UsageCallKindEnum.Primary;
        private PricingTable? _Pricing = null;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="AgentLoopOptions"/> class.
        /// </summary>
        /// <param name="endpoint">The endpoint configuration to use for LLM requests.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="endpoint"/> is null.</exception>
        public AgentLoopOptions(EndpointConfig endpoint)
        {
            _Endpoint = endpoint ?? throw new ArgumentNullException(nameof(endpoint));
        }

        #endregion

        #region Public-Members

        /// <summary>Interactive approval UI callback receiving the resolved countdown and turn cancellation. When set, takes precedence over PromptUserFunc.</summary>
        public Func<ToolCall, int, CancellationToken, Task<string>>? InteractiveApprovalPrompt { get; set; }


        /// <summary>
        /// The LLM endpoint configuration. Required.
        /// </summary>
        public EndpointConfig Endpoint
        {
            get => _Endpoint;
            set => _Endpoint = value ?? throw new ArgumentNullException(nameof(Endpoint));
        }

        /// <summary>
        /// The existing conversation history to continue from. Defaults to an empty list.
        /// </summary>
        public List<ConversationMessage> ConversationHistory
        {
            get => _ConversationHistory;
            set => _ConversationHistory = value ?? new List<ConversationMessage>();
        }

        /// <summary>
        /// The system prompt to prepend to the conversation. Defaults to empty.
        /// </summary>
        public string SystemPrompt
        {
            get => _SystemPrompt;
            set => _SystemPrompt = value ?? string.Empty;
        }

        /// <summary>
        /// The system prompt for the automatic history-compaction sidecar call. Empty uses the built-in
        /// default (<see cref="Mux.Core.Settings.Defaults.CompactionSystemPrompt"/>).
        /// </summary>
        public string CompactionSystemPrompt
        {
            get => _CompactionSystemPrompt;
            set => _CompactionSystemPrompt = value ?? string.Empty;
        }

        /// <summary>
        /// The approval policy for tool calls. Defaults to <see cref="ApprovalPolicyEnum.Ask"/>.
        /// </summary>
        public ApprovalPolicyEnum ApprovalPolicy
        {
            get => _ApprovalPolicy;
            set => _ApprovalPolicy = value;
        }

        /// <summary>
        /// The working directory for tool execution. Defaults to the current directory.
        /// </summary>
        public string WorkingDirectory
        {
            get => _WorkingDirectory;
            set => _WorkingDirectory = value ?? Directory.GetCurrentDirectory();
        }

        /// <summary>
        /// The maximum number of loop iterations before stopping. Clamped to the range 1-1024. Defaults to 256.
        /// </summary>
        public int MaxIterations
        {
            get => _MaxIterations;
            set => _MaxIterations = Math.Clamp(value, 1, 1024);
        }

        /// <summary>
        /// Whether to emit verbose diagnostic information. Defaults to false.
        /// </summary>
        public bool Verbose
        {
            get => _Verbose;
            set => _Verbose = value;
        }

        /// <summary>
        /// Approximate characters-to-token ratio used for context estimation.
        /// Clamped to the range 2.0-6.0.
        /// </summary>
        public double TokenEstimationRatio
        {
            get => _TokenEstimationRatio;
            set => _TokenEstimationRatio = Math.Clamp(value, 2.0, 6.0);
        }

        /// <summary>
        /// Percentage of the context window reserved as a safety margin.
        /// Clamped to the range 5-50.
        /// </summary>
        public int ContextWindowSafetyMarginPercent
        {
            get => _ContextWindowSafetyMarginPercent;
            set => _ContextWindowSafetyMarginPercent = Math.Clamp(value, 5, 50);
        }

        /// <summary>
        /// Whether the agent loop should automatically compact active conversation state
        /// before a model call when the estimated usable context budget is exceeded.
        /// </summary>
        public bool AutoCompactEnabled
        {
            get => _AutoCompactEnabled;
            set => _AutoCompactEnabled = value;
        }

        /// <summary>
        /// Percentage of the usable context budget at which warning-level context events begin.
        /// Clamped to the range 50-95.
        /// </summary>
        public int ContextWarningThresholdPercent
        {
            get => _ContextWarningThresholdPercent;
            set => _ContextWarningThresholdPercent = Math.Clamp(value, 50, 95);
        }

        /// <summary>
        /// Configured compaction strategy name. Supported values are "summary" and "trim".
        /// Any other value falls back to "summary".
        /// </summary>
        public string CompactionStrategy
        {
            get => _CompactionStrategy;
            set
            {
                _CompactionStrategy = MuxSettingsRules.TryNormalizeCompactionStrategy(value, out string normalized)
                    ? normalized
                    : "summary";
            }
        }

        /// <summary>
        /// Number of recent user-led turns to preserve during compaction.
        /// Clamped to the range 1-10.
        /// </summary>
        public int CompactionPreserveTurns
        {
            get => _CompactionPreserveTurns;
            set => _CompactionPreserveTurns = Math.Clamp(value, 1, 10);
        }

        /// <summary>
        /// The high-level command mode executing the loop, such as print.
        /// </summary>
        public string CommandName
        {
            get => _CommandName;
            set => _CommandName = value ?? string.Empty;
        }

        /// <summary>
        /// The persisted session identifier this run belongs to, surfaced on the run's start and
        /// completion events. Empty (the default) when the run is not associated with a persisted session.
        /// </summary>
        public string SessionId
        {
            get => _SessionId;
            set => _SessionId = value ?? string.Empty;
        }

        /// <summary>
        /// The id the run carries on <see cref="RunStartedEvent"/>, <see cref="RunCompletedEvent"/>, usage records, and
        /// telemetry. Null or blank (the default) generates a new id for each run. A host that registers the run under
        /// its own id first (the local server's run hub) sets it so every frame names the run by that one id. Set it
        /// for one run only: two runs given the same id cannot be told apart.
        /// </summary>
        public string? RunId { get; set; }

        /// <summary>
        /// The effective mux configuration directory used for this run.
        /// </summary>
        public string ConfigDirectory
        {
            get => _ConfigDirectory;
            set => _ConfigDirectory = value ?? string.Empty;
        }

        /// <summary>
        /// Describes how the endpoint was selected for this run.
        /// </summary>
        public string EndpointSelectionSource
        {
            get => _EndpointSelectionSource;
            set => _EndpointSelectionSource = value ?? string.Empty;
        }

        /// <summary>
        /// The CLI override categories applied to this run.
        /// </summary>
        public List<string> CliOverridesApplied
        {
            get => _CliOverridesApplied;
            set => _CliOverridesApplied = value ?? new List<string>();
        }

        /// <summary>
        /// Whether the command mode supports MCP integration.
        /// </summary>
        public bool McpSupported
        {
            get => _McpSupported;
            set => _McpSupported = value;
        }

        /// <summary>
        /// Whether MCP servers are configured in the active config directory.
        /// </summary>
        public bool McpConfigured
        {
            get => _McpConfigured;
            set => _McpConfigured = value;
        }

        /// <summary>
        /// The number of configured MCP servers.
        /// </summary>
        public int McpServerCount
        {
            get => _McpServerCount;
            set => _McpServerCount = value;
        }

        /// <summary>
        /// The number of built-in tools compiled into mux.
        /// </summary>
        public int BuiltInToolCount
        {
            get => _BuiltInToolCount;
            set => _BuiltInToolCount = value;
        }

        /// <summary>
        /// The number of tools effectively available to the model for this run.
        /// </summary>
        public int EffectiveToolCount
        {
            get => _EffectiveToolCount;
            set => _EffectiveToolCount = value;
        }

        /// <summary>
        /// Additional tool definitions (e.g. from MCP servers) to include alongside built-in tools. Nullable.
        /// </summary>
        public List<ToolDefinition>? AdditionalTools
        {
            get => _AdditionalTools;
            set => _AdditionalTools = value;
        }

        /// <summary>
        /// External tool providers (for example MCP connections and the skills catalog) whose tools are
        /// merged alongside the built-in tools and routed to when the model calls one of their tools.
        /// Nullable; when null or empty, only built-in tools and <see cref="AdditionalTools"/> apply.
        /// </summary>
        public List<IExternalToolProvider>? ExternalToolProviders
        {
            get => _ExternalToolProviders;
            set => _ExternalToolProviders = value;
        }

        /// <summary>
        /// The plugin registry whose <c>pre-tool-use</c>, <c>post-tool-use</c>, and <c>stop</c> hooks run inside the
        /// agent loop. Nullable; when null, or when no tool or stop hooks are configured, no hook process is started.
        /// </summary>
        public Mux.Core.Plugins.PluginRegistry? Hooks { get; set; }

        /// <summary>
        /// An external permission prompt (for example an MCP permission prompt tool, see
        /// <see cref="McpPermissionPrompter"/>) that decides tool calls the approval policy escalates.
        /// When set it is used instead of <see cref="InteractiveApprovalPrompt"/> or <see cref="PromptUserFunc"/>, and a denial's message becomes the tool result
        /// the model sees. Null (the default) uses the interactive or legacy prompt callback.
        /// </summary>
        public Func<ApprovalRequest, CancellationToken, Task<PermissionPromptResult>>? PermissionPrompt { get; set; }

        /// <summary>
        /// A callback that prompts the user for interactive approval of a tool call and returns their response. Nullable.
        /// </summary>
        public Func<ToolCall, Task<string>>? PromptUserFunc
        {
            get => _PromptUserFunc;
            set => _PromptUserFunc = value;
        }

        /// <summary>
        /// Shows an <c>ask_user</c> question to the user and returns the answer. Nullable; when null the tool tells the
        /// model that no user is available and to choose a sensible default.
        /// </summary>
        public Func<Mux.Core.Interaction.AskUserRequest, CancellationToken, Task<Mux.Core.Interaction.AskUserResponse>>? AskUserFunc { get; set; }

        /// <summary>
        /// Shows a plan presented with <c>exit_plan</c> and returns the user's review. Nullable; when null the plan is
        /// recorded as the result and the model is told to stop.
        /// </summary>
        public Func<Mux.Core.Interaction.PlanProposal, CancellationToken, Task<Mux.Core.Interaction.PlanReview>>? ReviewPlanFunc { get; set; }

        /// <summary>
        /// Whether this run is in plan mode: the read-only sandbox posture is forced, the system prompt gains the
        /// plan-mode section, and the <c>exit_plan</c> tool is offered. Defaults to false.
        /// </summary>
        public bool PlanMode { get; set; }

        /// <summary>
        /// A callback for executing external (MCP) tools by name.
        /// Parameters: toolName, arguments, workingDirectory, cancellationToken.
        /// Nullable.
        /// </summary>
        public Func<string, JsonElement, string, CancellationToken, Task<ToolResult>>? ExternalToolExecutor
        {
            get => _ExternalToolExecutor;
            set => _ExternalToolExecutor = value;
        }

        /// <summary>
        /// Optional callback invoked on each LLM connection retry attempt.
        /// Parameters: attempt number, max retries, error message.
        /// </summary>
        public Action<int, int, string>? OnRetry
        {
            get => _OnRetry;
            set => _OnRetry = value;
        }

        /// <summary>
        /// Effective mux settings for this run, including optional external-search configuration.
        /// </summary>
        public MuxSettings MuxSettings
        {
            get => _MuxSettings;
            set
            {
                _MuxSettings = value ?? new MuxSettings();
            }
        }

        /// <summary>
        /// Whether TLS certificate validation is disabled for mux-owned network requests.
        /// </summary>
        public bool IgnoreCertErrors
        {
            get => _IgnoreCertErrors || _MuxSettings.IgnoreCertErrors;
            set => _IgnoreCertErrors = value;
        }

        /// <summary>
        /// Optional workspace write lease shared across concurrent jobs. When set, mutating tools
        /// (per <see cref="Mux.Core.Tools.ToolMutationKind"/>) acquire it before executing so only one
        /// job mutates the workspace at a time; read-only tools bypass it and run concurrently. Null
        /// (the default) disables leasing, the single-run behavior used by non-interactive commands.
        /// </summary>
        public WriteLease? WriteLease
        {
            get => _WriteLease;
            set => _WriteLease = value;
        }

        /// <summary>
        /// The identifier used when this loop acquires the <see cref="WriteLease"/>, surfaced as the
        /// lease holder/waiter. Defaults to "primary"; the job manager sets it to the owning job id.
        /// Null or empty values reset to "primary".
        /// </summary>
        public string JobId
        {
            get => _JobId;
            set => _JobId = string.IsNullOrEmpty(value) ? "primary" : value;
        }

        /// <summary>
        /// Optional callback invoked with <c>true</c> when the loop begins waiting for a contended
        /// write lease and <c>false</c> once it is acquired. Used by the job manager to reflect the
        /// <c>AwaitingWriteLease</c> state. Not invoked when the lease is uncontended.
        /// </summary>
        public Action<bool>? OnWriteLeaseWaitChanged
        {
            get => _OnWriteLeaseWaitChanged;
            set => _OnWriteLeaseWaitChanged = value;
        }

        /// <summary>
        /// Optional tool names or glob patterns (<c>*</c>, <c>?</c>, <c>|</c> between alternatives) that the
        /// <c>AutoSafe</c> approval policy auto-approves in addition to read-only tools. Ignored under other policies.
        /// Null (the default) means read-only tools only.
        /// </summary>
        public List<string>? AutoSafeApprovalAllowlist
        {
            get => _AutoSafeApprovalAllowlist;
            set => _AutoSafeApprovalAllowlist = value;
        }

        /// <summary>
        /// The approval rules for the run. Null (the default) builds them from <see cref="MuxSettings"/>
        /// (<c>approvalRules</c>) and the project's <c>.mux/settings.json</c> under <see cref="WorkingDirectory"/>, and
        /// saves "always allow" answers to the user's settings. When set, these rules are used as given and answers are
        /// saved only through <see cref="ApprovalRulePersister"/>.
        /// </summary>
        public Mux.Core.Approvals.Rules.ApprovalRuleSet? ApprovalRules
        {
            get => _ApprovalRules;
            set => _ApprovalRules = value;
        }

        /// <summary>
        /// Saves rules granted by "always allow" answers when <see cref="ApprovalRules"/> is set. Null (the default)
        /// keeps such rules for the run only. Ignored when <see cref="ApprovalRules"/> is null.
        /// </summary>
        public Mux.Core.Approvals.Rules.IApprovalRulePersister? ApprovalRulePersister
        {
            get => _ApprovalRulePersister;
            set => _ApprovalRulePersister = value;
        }

        /// <summary>
        /// The per-job task plan the model edits through the <c>plan_tasks</c> and <c>update_task</c> tools.
        /// When set (and <see cref="MuxSettings.TaskPlanningEnabled"/> is true) the two task tools are
        /// registered and the loop emits a <see cref="TaskPlanUpdatedEvent"/> whenever the plan changes.
        /// Null (the default) disables task planning for the run.
        /// </summary>
        public TaskPlan? TaskPlan
        {
            get => _TaskPlan;
            set => _TaskPlan = value;
        }

        /// <summary>
        /// Optional ceiling on the estimated working-context tokens for the run. When set and the estimate
        /// exceeds this value before a model call, the loop stops cleanly and emits a <c>budget_exceeded</c>
        /// error instead of continuing. Backend-agnostic (based on mux's token estimate, not provider
        /// billing). Null (the default) disables the cap; values are clamped to a minimum of 1 when set.
        /// </summary>
        public int? MaxTokenBudget
        {
            get => _MaxTokenBudget;
            set => _MaxTokenBudget = value.HasValue ? Math.Max(1, value.Value) : (int?)null;
        }

        /// <summary>
        /// The application-level confinement posture for tool execution. Defaults to
        /// <see cref="SandboxPostureEnum.None"/> (no confinement).
        /// </summary>
        public SandboxPostureEnum SandboxPosture
        {
            get => _SandboxPosture;
            set => _SandboxPosture = value;
        }

        /// <summary>
        /// Optional allow list of tool-name glob patterns. When non-empty, only matching tools are
        /// advertised to the model and permitted to run. Null (the default) allows all non-denied tools.
        /// </summary>
        public List<string>? AllowedTools
        {
            get => _AllowedTools;
            set => _AllowedTools = value;
        }

        /// <summary>
        /// Optional deny list of tool-name glob patterns. A denied tool is never advertised or executed,
        /// even when it also matches <see cref="AllowedTools"/>. Null (the default) denies nothing.
        /// </summary>
        public List<string>? DeniedTools
        {
            get => _DeniedTools;
            set => _DeniedTools = value;
        }

        /// <summary>
        /// Optional additional writable roots (beyond <see cref="WorkingDirectory"/>) honored under the
        /// workspace-write posture. Null (the default) means the working directory is the only writable
        /// root.
        /// </summary>
        public List<string>? AdditionalDirectories
        {
            get => _AdditionalDirectories;
            set => _AdditionalDirectories = value;
        }

        /// <summary>
        /// The registry of subagents available to this run. When set alongside
        /// <see cref="SubagentExecutor"/> and non-empty, the <c>spawn_subagent</c> tool is offered to the
        /// model so it can delegate scoped sub-tasks. Null (the default) disables subagent delegation.
        /// </summary>
        public SubagentRegistry? Subagents
        {
            get => _Subagents;
            set => _Subagents = value;
        }

        /// <summary>
        /// The executor that runs a delegated subagent. Required (together with a non-empty
        /// <see cref="Subagents"/>) for the <c>spawn_subagent</c> tool to be registered. Null (the default)
        /// disables subagent delegation.
        /// </summary>
        public ISubagentExecutor? SubagentExecutor
        {
            get => _SubagentExecutor;
            set => _SubagentExecutor = value;
        }

        /// <summary>
        /// Optional sink for durable usage telemetry. When set, the loop records one usage event per model
        /// call (tokens, time-to-first-token, streaming time, total runtime) tagged with this run's
        /// endpoint, session, command, and job context. Null (the default) disables recording; the loop
        /// falls back to a no-op recorder so recording is always safe to call.
        /// </summary>
        public IUsageRecorder? UsageRecorder
        {
            get => _UsageRecorder;
            set => _UsageRecorder = value;
        }

        /// <summary>
        /// The call-kind classification stamped on usage telemetry recorded by this loop. Defaults to
        /// <see cref="UsageCallKindEnum.Primary"/>; a subagent loop sets <see cref="UsageCallKindEnum.Subagent"/>.
        /// </summary>
        public UsageCallKindEnum UsageCallKind
        {
            get => _UsageCallKind;
            set => _UsageCallKind = value;
        }

        /// <summary>
        /// The pricing table used to report the run's cost on <see cref="RunCompletedEvent.CostUsd"/>. Null
        /// (the default) leaves the cost unreported.
        /// </summary>
        public PricingTable? Pricing
        {
            get => _Pricing;
            set => _Pricing = value;
        }

        /// <summary>
        /// Whether this run is saved to a session that a later run can resume, reported on
        /// <see cref="RunCompletedEvent.Resumable"/>. Null (the default) when the caller does not say, and the
        /// field is then left out of the run summary.
        /// </summary>
        public bool? SessionResumable { get; set; }

        /// <summary>
        /// The verify command settings for this run. Null (the default) or a setting with no command turns verify
        /// off. Verify never runs under the read-only posture (plan mode). Subagent runs leave this null.
        /// </summary>
        public VerifySettings? Verify { get; set; }

        /// <summary>
        /// Whether a trusted project's <c>.mux/settings.json</c> <c>verify</c> group may replace <see cref="Verify"/>
        /// for this run. Default true. False when the caller chose the command explicitly for this run (for example
        /// <c>mux print --verify</c>). Has no effect while <see cref="Verify"/> is null (verify off).
        /// </summary>
        public bool ProjectVerify { get; set; } = true;

        /// <summary>
        /// Messages the user sends into this run while it is busy. The loop drains it at the top of each iteration,
        /// before the model call and never during a tool call, and keeps going when one arrives during the final
        /// answer. Null (the default) turns steering off. The owner closes it when the run ends. Subagents leave it null.
        /// </summary>
        public SteeringInbox? Steering { get; set; }

        /// <summary>
        /// Routing rules and spend caps for this run (see <see cref="Mux.Core.Endpoints.Routing.RoutingRuntime.Load"/>).
        /// Null (the default) means no routing and no caps: every call uses <see cref="Endpoint"/>.
        /// </summary>
        public Mux.Core.Endpoints.Routing.RoutingRuntime? Routing { get; set; }

        /// <summary>
        /// The subagent's name when this loop runs inside a subagent, for the <c>subagent</c> routing condition. Null
        /// (the default) for a main run.
        /// </summary>
        public string? SubagentName { get; set; }

        #endregion
    }
}
