namespace Mux.Cli.Commands
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Text;
    using Mux.Core.Agent;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Prompting;
    using Mux.Core.Settings;
    using Mux.Core.Tools;

    /// <summary>
    /// Effective runtime values resolved from config and CLI arguments.
    /// </summary>
    public class ResolvedRuntime
    {
        /// <summary>
        /// Effective endpoint configuration.
        /// </summary>
        public EndpointConfig Endpoint { get; set; } = new EndpointConfig();

        /// <summary>
        /// Loaded mux settings.
        /// </summary>
        public MuxSettings MuxSettings { get; set; } = new MuxSettings();

        /// <summary>
        /// Effective maximum agent iterations after endpoint overrides and global settings are resolved.
        /// </summary>
        public int MaxAgentIterations { get; set; } = 256;

        /// <summary>
        /// Effective working directory.
        /// </summary>
        public string WorkingDirectory { get; set; } = string.Empty;

        /// <summary>
        /// The project instruction files loaded into <see cref="SystemPrompt"/>. Empty when none were found or
        /// loading was disabled. Never null.
        /// </summary>
        public ProjectInstructions ProjectInstructions { get; set; } = new ProjectInstructions();

        /// <summary>
        /// Effective system prompt.
        /// </summary>
        public string SystemPrompt { get; set; } = string.Empty;

        /// <summary>
        /// Effective compaction-sidecar system prompt (empty inherits the built-in default).
        /// </summary>
        public string CompactionSystemPrompt { get; set; } = string.Empty;

        /// <summary>
        /// Effective approval policy.
        /// </summary>
        public ApprovalPolicyEnum ApprovalPolicy { get; set; } = ApprovalPolicyEnum.Deny;

        /// <summary>
        /// Effective application-level confinement posture.
        /// </summary>
        public SandboxPostureEnum SandboxPosture { get; set; } = SandboxPostureEnum.None;

        /// <summary>
        /// Effective allow list of tool-name glob patterns (empty allows all non-denied tools).
        /// </summary>
        public List<string> AllowedTools { get; set; } = new List<string>();

        /// <summary>
        /// Effective deny list of tool-name glob patterns (empty denies nothing).
        /// </summary>
        public List<string> DeniedTools { get; set; } = new List<string>();

        /// <summary>
        /// Effective additional writable roots (absolute) honored under the workspace-write posture.
        /// </summary>
        public List<string> AdditionalDirectories { get; set; } = new List<string>();

        /// <summary>
        /// Routing rules and spend caps for the run (the <c>--routing</c> profile or routing.json's active one, and
        /// the <c>limits</c> settings). Never null; defaults to no routing and no caps.
        /// </summary>
        public Mux.Core.Endpoints.Routing.RoutingRuntime Routing { get; set; } = Mux.Core.Endpoints.Routing.RoutingRuntime.None();

        /// <summary>
        /// Effective non-interactive capability information.
        /// </summary>
        public RuntimeCapabilities Capabilities { get; set; } = new RuntimeCapabilities();

        /// <summary>
        /// Effective runtime metadata useful for automation diagnostics.
        /// </summary>
        public RuntimeMetadata Metadata { get; set; } = new RuntimeMetadata();
    }
}
