namespace Test.Shared
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using Test.Shared.Suites;
    using Test.Shared.Support;
    using Touchstone.Core;

    /// <summary>
    /// Aggregates every Touchstone <see cref="TestSuiteDescriptor"/> for MUX so that any runner
    /// (console, xUnit, NUnit) can consume the full set with a single call. New suites are added
    /// to <see cref="All"/> as they are ported to Touchstone.
    /// </summary>
    public static class MuxSuites
    {
        static MuxSuites()
        {
            // Warm the thread pool once before any runner executes suites. The concurrency and
            // agent-loop integration suites spin up many Task workers and async continuations; a cold
            // pool can delay their scheduling enough to intermittently trip timing-sensitive assertions
            // under some runners. Runs before the first access to All on every runner.
            ThreadPool.GetMinThreads(out int workerThreads, out int completionPortThreads);
            ThreadPool.SetMinThreads(Math.Max(workerThreads, 32), Math.Max(completionPortThreads, 32));
        }

        /// <summary>
        /// Gets all registered MUX test suites. The list is rebuilt on each access so callers
        /// always receive fresh descriptor instances.
        /// </summary>
        public static IReadOnlyList<TestSuiteDescriptor> All
        {
            get
            {
                return LocaleIsolation.Wrap(new List<TestSuiteDescriptor>
                {
                    SingleTurnSuite.Create(),
                    ToolUseSuite.Create(),
                    PrintModeSuite.Create(),
                    HeadlessFeaturesSuite.Create(),
                    HeadlessOutputModesSuite.Create(),
                    ToolGovernanceSuite.Create(),
                    Phase4FeaturesSuite.Create(),
                    InputFormatSuite.Create(),
                    CliContractSuite.Create(),
                    RunOutcomeSuite.Create(),

                    // Mux.Core / Agent unit suites (ported from Test.Xunit/Agent).
                    ContextWindowManagerSuite.Create(),
                    ApprovalRoutingSuite.Create(),
                    ApprovalRulesSuite.Create(),
                    ApprovalRulesRouterSuite.Create(),
                    ApprovalRulesStorageSuite.Create(),
                    ApprovalRulesRestSuite.Create(),
                    ApprovalRulesTuiSuite.Create(),
                    ApprovalCountdownSuite.Create(),
                    PermissionPromptSuite.Create(),
                    ConversationCompactionPlannerSuite.Create(),
                    ConversationCompactorSuite.Create(),
                    ConversationTrimCompactorSuite.Create(),
                    AgentLoopOptionsSuite.Create(),
                    ExternalToolProviderSuite.Create(),
                    JobManagerSuite.Create(),
                    WriteLeaseSuite.Create(),
                    WriteLeaseIntegrationSuite.Create(),

                    // Mux.Core / Tools unit suites (ported from Test.Xunit/Tools).
                    BuiltInToolRegistrySuite.Create(),
                    ReadFileToolSuite.Create(),
                    WriteFileToolSuite.Create(),
                    GlobToolSuite.Create(),
                    GrepToolSuite.Create(),
                    EditFileToolSuite.Create(),
                    MultiEditToolSuite.Create(),
                    RunProcessToolSuite.Create(),
                    WebRetrieveToolSuite.Create(),
                    McpToolManagerSuite.Create(),

                    // Mux.Core / Llm bridge suite (PolyPrompt-backed LlmClient against mock servers).
                    LlmBridgeSuite.Create(),

                    // OpenTelemetry instrumentation (Mux meter/activity source, Watson wiring, export host).
                    TelemetryCoreSuite.Create(),
                    TelemetryHostSuite.Create(),
                    TelemetryCloudSuite.Create(),
                    TelemetryAccessSuite.Create(),
                    TelemetryLabelsSuite.Create(),

                    // Settings + non-interactive CLI command unit suites (ported from Test.Xunit).
                    EndpointConfigSuite.Create(),
                    EndpointAuthPlacementSuite.Create(),
                    EndpointDataLossRegressionSuite.Create(),
                    EndpointStoreSuite.Create(),
                    EndpointMutationsSuite.Create(),
                    EndpointsWatcherSuite.Create(),
                    ConfigStoresSuite.Create(),
                    UsageChartsModalSuite.Create(),
                    UsageChartsModalPagesSuite.Create(),
                    UsageChartsModalHeatmapSuite.Create(),
                    UsageChartQueriesSuite.Create(),
                    UsageCsvSuite.Create(),
                    SetupStateSuite.Create(),
                    SettingsLoaderSuite.Create(),

                    // REST server (v0.9.0): settings + live route behavior.
                    RestServerSettingsSuite.Create(),
                    LocalServerSecuritySuite.Create(),
                    DashboardAssetsSuite.Create(),
                    RequestHistorySuite.Create(),
                    AuditSuite.Create(),
                    SettingsAdminSuite.Create(),
                    WebSocketV3Suite.Create(),
                    RunIdentitySuite.Create(),
                    MuxServerRouteSuite.Create(),
                    MuxServerRunRouteSuite.Create(),
                    MuxServerWebSocketSuite.Create(),
                    RestV3ContractSuite.Create(),
                    OpenApiAccuracySuite.Create(),
                    RestRouteContractSuite.Create(),
                    RestDashboardFixesSuite.Create(),
                    RestRecordRoutesSuite.Create(),
                    V1UpgradeRequiredSuite.Create(),
                    EndpointRoutesSuite.Create(),
                    RouteOperationMapSuite.Create(),
                    DocsParitySuite.Create(),
                    CloudGroundworkSuite.Create(),
                    CloudTunnelSuite.Create(),
                    CapabilityAdvertisementSuite.Create(),
                    CloudHostSuite.Create(),
                    ChatAutoApproveSuite.Create(),
                    MobileParityRoutesSuite.Create(),
                    CloudCliSuite.Create(),
                    CloudTuiSuite.Create(),
                    SecretInputSuite.Create(),
                    RunRegistrySuite.Create(),
                    SessionTitleHelperSuite.Create(),

                    // Mux.Desktop.Core logic suites (localization, formatters, thread/usage/conversation services).
                    DesktopLocalizationSuite.Create(),
                    I18nCatalogsSuite.Create(),
                    LocalizationLibrarySuite.Create(),
                    LocalizedErrorsSuite.Create(),
                    MachineOutputLocaleSuite.Create(),
                    PseudoLocaleRenderSuite.Create(),
                    DesktopFormattersSuite.Create(),
                    DesktopTurnInfoSuite.Create(),
                    DesktopEndpointSelectionSuite.Create(),
                    DesktopEndpointEditorSuite.Create(),
                    ConfigRecordEditorSuite.Create(),
                    TuiConfigWritersSuite.Create(),
                    ThreadServiceSuite.Create(),
                    UsageWindowSuite.Create(),
                    UsageAnalyticsSuite.Create(),
                    UsageDesktopChartsSuite.Create(),
                    TurnProjectionSuite.Create(),
                    ConversationStatsSuite.Create(),
                    ConversationControllerSuite.Create(),
                    CoreMappingSuite.Create(),
                    SystemPromptResolverSuite.Create(),
                    ConversationServiceSuite.Create(),
                    EmbeddedServerSuite.Create(),
                    WorkspaceSuite.Create(),
                    CodeTokenizerSuite.Create(),
                    DesktopPreferencesSuite.Create(),
                    PromptHistorySuite.Create(),
                    KeybindingEditorSuite.Create(),
                    WelcomeQuipsSuite.Create(),

                    CommandRuntimeResolverSuite.Create(),
                    EndpointCommandParserSuite.Create(),
                    StructuredOutputFormatterSuite.Create(),
                    AgentEventSerializerSuite.Create(),
                    CliCommandSuite.Create(),

                    // Mux.Search unit suite (ported from Test.Xunit/Search).
                    WebSearchServiceSuite.Create(),

                    // Mux.Core / Sessions persistence suite (M4).
                    SessionStoreSuite.Create(),

                    // Mux.Core / consolidated session lifecycle (merge policy + shared persist).
                    SessionServiceSuite.Create(),

                    // Mux.Core / Sessions shared management verbs (cross-surface parity).
                    SessionManagerSuite.Create(),
                    SessionMetadataNormalizerSuite.Create(),

                    // Mux.Core / Utility: shared /cwd path resolver.
                    WorkingDirectoryResolverSuite.Create(),

                    // Mux.Cli TUIKit interactive shell suite (M6).
                    TuiShellSuite.Create(),
                    TuiJumpToBottomSuite.Create(),
                    TuiLockOrderSuite.Create(),
                    SeverityToastSuite.Create(),
                    SlashCommandCompletionSuite.Create(),

                    // Mux.Cli AgentEvent projector suite (M7).
                    ProjectorSuite.Create(),

                    // Mux.Cli form and editor modals on TUIKit's form support (paste, field errors, scrolling).
                    FormModalsSuite.Create(),
                    PalettesSuite.Create(),

                    // Mux.Cli sidebar + responsive collapse suite (M8).
                    SidebarSuite.Create(),

                    // Mux.Cli composer + prompt history + submit chooser suite (M9).
                    ComposerSuite.Create(),
                    ComposerWordChordSuite.Create(),

                    // Prompt-profile resolution + prompt editor modal.
                    PromptsSuite.Create(),

                    // Prompt catalog foundation: catalog, resolver, operational overrides, validation.
                    PromptCatalogSuite.Create(),

                    // TUI operational-prompt catalog browser modal.
                    PromptCatalogModalSuite.Create(),

                    // Desktop operational-prompt catalog view-model logic.
                    DesktopPromptCatalogSuite.Create(),

                    // Surface-wiring correctness: Prompts/Pricing collision regression + edit-gating contract.
                    SurfaceWiringSuite.Create(),

                    // Large-file context: map/summarize/truncate builder, summary cache, agent read_file path.
                    FileContextSuite.Create(),

                    // Mux.Cli command surfaces: slash / keybinding / menu (M10).
                    CommandSurfacesSuite.Create(),

                    // Mux.Cli global settings editor: /settings modal + persist/apply round trip.
                    SettingsSuite.Create(),

                    // Mux.Cli modals: approval + jobs (M11).
                    ModalsSuite.Create(),

                    // Mux.Cli persistence UX: snapshot/save/load/restore/browser (M12).
                    PersistenceUxSuite.Create(),

                    // Mux.Cli headless frame rendering + golden snapshots (M13).
                    FrameSnapshotSuite.Create(),

                    // Mux.Cli polish: theme / mouse / resize (M14).
                    PolishSuite.Create(),

                    // Mux.Cli interactive endpoint/model management (post-migration restoration).
                    EndpointManagementSuite.Create(),

                    // Ollama completion-model importer: URL normalization + /api/tags discovery.
                    OllamaImportSuite.Create(),

                    // Live model enumeration: /v1/models discovery + per-adapter dispatch and failure capture.
                    EndpointModelListerSuite.Create(),

                    // Mux.Cli interactive MCP-server management (list / add / edit / remove).
                    McpManagementSuite.Create(),
                    McpImportTomlSuite.Create(),
                    McpImportSourcesSuite.Create(),
                    McpImportSecretsSuite.Create(),
                    McpImportServiceSuite.Create(),
                    McpImportCliSuite.Create(),
                    McpImportRoutesSuite.Create(),

                    // Mux.Cli optional dark-grey boundary lines (/borders toggle + rendering).
                    BoundaryLinesSuite.Create(),

                    // Skills: loader, parser, and validation matrix.
                    SkillLoaderSuite.Create(),

                    // Skills: execution and the skill / run_skill tools.
                    SkillProviderSuite.Create(),

                    // Skills: the trust boundary, arguments reach the interpreter without a shell.
                    SkillSecuritySuite.Create(),

                    // Skills: interactive runtime lifecycle and template composition.
                    SkillRuntimeSuite.Create(),
                    ExternalToolsBinderSuite.Create(),
                    ToolRuntimeBinderSuite.Create(),

                    // Skills: manager operations (create/enable/disable/remove/import) and the /skills surface.
                    SkillManagerSuite.Create(),
                    SkillManagementSuite.Create(),
                    SkillEditorCopySuite.Create(),
                    SkillCategoriesSuite.Create(),

                    // Skills: the mux skill CLI verb.
                    SkillCommandSuite.Create(),

                    // Skills: the seeded default library.
                    DefaultSkillsSuite.Create(),

                    // Skills: project scope, trust, invocation by name, and relevance-gated listing.
                    ProjectSkillsSuite.Create(),
                    SkillInvocationSuite.Create(),
                    SkillListingSuite.Create(),

                    // Project instruction files (MUX.md / AGENTS.md / CLAUDE.md) in the system prompt.
                    ProjectInstructionsSuite.Create(),

                    // Phase 2 toolchain skills (JavaScript, Python, project detection) in dry-run mode.
                    ToolchainSkillsSuite.Create(),

                    // Phase 3 review and playbook skills against real git repositories.
                    ReviewSkillsSuite.Create(),
                    LoopSkillsSuite.Create(),
                    LoopSchedulerSuite.Create(),
                    BackgroundProcessSuite.Create(),
                    McpServerSuite.Create(),
                    PlanModeSuite.Create(),
                    AskUserSuite.Create(),
                    AskUserConfirmSuite.Create(),
                    WorktreeIsolationSuite.Create(),
                    MemorySuite.Create(),
                    PricingProviderSuite.Create(),
                    WeathertopPricingSuite.Create(),
                    PricingRefreshSuite.Create(),
                    PricingSurfacesSuite.Create(),
                    RenameSuite.Create(),
                    FileMentionsSuite.Create(),
                    TerminalLaunchSuite.Create(),
                    ImportedSkillsSuite.Create(),
                    ScriptCommandsSuite2.Create(),
                    ScriptCommandsSuite1.Create(),
                    ScriptCommandsSuite3.Create(),
                    SkillScriptRuntimeSuite.Create(),
                    ShippedSkillsSuite.Create(),
                    SkillSelectionEvalSuite.Create(),
                    SkillSelectionLiveSuite.Create(),
                    DependencyAuditSuite.Create(),
                    ScriptLintSuite.Create(),
                    DatabaseSkillsSuite.Create(),
                    UpgradeSkillsSuite.Create(),
                    MobileLanguageSkillsSuite.Create(),
                    WebFrameworkSkillsSuite.Create(),
                    RuntimeSkillsSuite.Create(),
                    InfraSkillsSuite.Create(),
                    ApiContractSkillsSuite.Create(),
                    DockerServicesSuite.Create(),

                    // MCP runtime wiring: template binding (tools + prompt) and lifecycle.
                    McpTemplateBinderSuite.Create(),
                    McpRuntimeSuite.Create(),
                    McpDiagnosticsSuite.Create(),
                    McpClientSuite.Create(),
                    McpStdioClientSuite.Create(),
                    McpConfigSuite.Create(),
                    McpServerToolsSuite.Create(),
                    McpEndToEndSuite.Create(),

                    // Command-menu column alignment (F1 / /? menu).
                    CommandMenuFormatterSuite.Create(),

                    // Background tasks: task-plan model, timing, readiness, and validation (M1).
                    TaskPlanSuite.Create(),

                    // Background tasks: model-facing tools + registration (M3).
                    TaskToolsSuite.Create(),

                    // Background tasks: AgentLoop task-plan event emission (M3).
                    TaskEventSuite.Create(),

                    // Background tasks: /tasks viewer + human annotation (M7).
                    TaskModalSuite.Create(),

                    // Background tasks: orchestrated parallel execution over the job manager (M8).
                    TaskOrchestratorSuite.Create(),

                    // Subagents: registry, spawn_subagent tool, and subagents.json persistence.
                    SubagentSuite.Create(),

                    // Session sharing: local Markdown/HTML export renderer.
                    SessionExporterSuite.Create(),

                    // Custom keybindings: catalog overrides + keybindings.json persistence.
                    KeybindingSuite.Create(),

                    // Undo/redo: git-checkpoint capture, restore, and history.
                    CheckpointSuite.Create(),

                    // Plugin system: event hooks, custom commands, and hooks.json persistence.
                    PluginSuite.Create(),
                    ToolHooksSuite.Create(),

                    // Verify command: settings, shell runner, step decisions, agent runs, and surfaces.
                    VerifySuite.Create(),
                    SteeringSuite.Create(),
                    // Model routing rules and spend caps.
                    EndpointRoutingSuite.Create(),
                    SpendCapSuite.Create(),

                    // Retry and rewind: /retry, /undo --conversation, session_rewound, and the retry endpoint.
                    RetryRewindSuite.Create(),
                    // Signed self-update: minisign verification, install detection, the daily check, and mux update.
                    UpdateServiceSuite.Create(),

                    // Usage telemetry: SQLite store schema, inserts, retention, and concurrent writers.
                    UsageStoreSuite.Create(),

                    // Usage telemetry: filter/breakdown by session label/tag (query-time join).
                    UsageMetadataFilterSuite.Create(),

                    // Usage telemetry: live REST endpoints over a seeded store.
                    UsageRoutesSuite.Create(),

                    // Web dashboard usage view: ranges, tabs, dimension picker, failure reasons, drill-down.
                    DashboardUsageChartsSuite.Create(),

                    // Usage reporting: long ranges, split series, failure reasons, and the all-time window.
                    UsageReportingSuite.Create(),

                    // Tray agent startup from every surface, install locations, and the wordmark geometry.
                    AgentStartupSuite.Create(),

                    // Tray agent menus: layout, the Help submenu and its links, and the server and Mux Cloud lines.
                    TrayMenuSuite.Create(),

                    // Mux.Publisher: manifest parsing/validation, publish args + checksums, channel
                    // driver rendering/command plans, and first-run startup registration recipes.
                    PublisherManifestSuite.Create(),
                    PublishServiceSuite.Create(),
                    PublisherDriversSuite.Create(),
                    StartupRegistrarSuite.Create(),

                    // One version for every artifact, the protocol package of the same release, and /v{major}.0 paths.
                    VersionConsistencySuite.Create(),

                    // Source guardrails: size budget, em-dashes, and loopback by name (scripts/check-source).
                    SourceGuardrailsSuite.Create(),
                    CSharpStyleSuite.Create(),

                    // Every suite class in Test.Shared is registered here, once, with valid identifiers.
                    SuiteRegistrationSuite.Create()
                });
            }
        }
    }
}
