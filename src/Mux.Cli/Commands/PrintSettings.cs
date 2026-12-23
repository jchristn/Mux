namespace Mux.Cli.Commands
{
    using System.ComponentModel;
    using Mux.Core.Models;

    /// <summary>
    /// Settings specific to the print (single-shot) command.
    /// </summary>
    public class PrintSettings : CommonSettings
    {
        #region Public-Members

        /// <summary>
        /// The prompt to send to the agent. If omitted, input is read from stdin.
        /// </summary>
        [Description("The prompt to send to the agent.")]
        [CommandArgument(0, "[prompt]")]
        public string? Prompt { get; set; }

        /// <summary>
        /// Flag indicating single-shot print mode (enables piping via <c>--print</c>).
        /// </summary>
        [Description("Run in single-shot print mode.")]
        [CommandOption("-p|--print")]
        public bool Print { get; set; }

        /// <summary>
        /// Optional file path that receives only the final assistant-visible response text.
        /// </summary>
        [Description("Write only the final assistant response text to the specified file.")]
        [CommandOption("--output-last-message")]
        public string? OutputLastMessage { get; set; }

        /// <summary>
        /// Resume a persisted session by its id or (failing that) its title, continuing its history.
        /// </summary>
        [Description("Resume a persisted session by id or title.")]
        [CommandOption("--resume")]
        public string? Resume { get; set; }

        /// <summary>
        /// Continue the most recently updated persisted session in the active config directory.
        /// </summary>
        [Description("Continue the most recently updated persisted session.")]
        [CommandOption("--continue")]
        public bool Continue { get; set; }

        /// <summary>
        /// Run under a specific session id, creating it if it does not exist.
        /// </summary>
        [Description("Run under a specific session id, creating it if absent.")]
        [CommandOption("--session-id")]
        public string? SessionId { get; set; }

        /// <summary>
        /// When resuming or continuing, persist the updated history under a new session id instead of
        /// overwriting the source session.
        /// </summary>
        [Description("Persist the resumed run under a new session id.")]
        [CommandOption("--fork-session")]
        public bool ForkSession { get; set; }

        /// <summary>
        /// Do not persist the session to disk for this run.
        /// </summary>
        [Description("Do not persist the session to disk for this run.")]
        [CommandOption("--no-session-persistence")]
        public bool NoSessionPersistence { get; set; }

        /// <summary>
        /// Path to a JSON Schema file the final response must conform to.
        /// </summary>
        [Description("Path to a JSON Schema file the final response must conform to.")]
        [CommandOption("--output-schema")]
        public string? OutputSchema { get; set; }

        /// <summary>
        /// Tri-state control over run statistics and token usage in the output. Null selects the per-format
        /// default (off for text, on for json/jsonl); true forces stats on (adding a stderr footer in text
        /// mode); false forces them off. Set by <c>--stats</c> / <c>--no-stats</c>.
        /// </summary>
        [Description("Include (--stats) or omit (--no-stats) run statistics and token usage.")]
        [CommandOption("--stats")]
        public bool? Stats { get; set; }

        /// <summary>
        /// Hold text output until the run completes and emit it in one write, instead of streaming it as it
        /// is produced. Applies to <c>--output-format text</c> only. Set by <c>--buffer</c> / <c>--no-stream</c>.
        /// </summary>
        [Description("Buffer text output and emit it once at the end instead of streaming.")]
        [CommandOption("--buffer")]
        public bool Buffer { get; set; }

        /// <summary>
        /// Repeats the prompt as a loop: an interval such as <c>5m</c> or <c>90s</c>, or <c>self</c> to let the model
        /// pace each next iteration with <c>schedule_next</c>. The command exits when the loop stops. Set by
        /// <c>--loop</c>.
        /// </summary>
        [Description("Repeat the prompt on an interval (for example 5m) or self-paced (self) until the loop stops.")]
        [CommandOption("--loop")]
        public string? Loop { get; set; }

        /// <summary>
        /// Runs in plan mode: read-only exploration that ends with the model presenting a plan through
        /// <c>exit_plan</c>; the plan is printed as the result and nothing is executed. Set by <c>--plan</c>.
        /// </summary>
        [Description("Plan mode: explore read-only and print the model's plan as the result, without executing it.")]
        [CommandOption("--plan")]
        public bool Plan { get; set; }

        /// <summary>
        /// The iteration cap for <c>--loop</c>. Defaults to the <c>loopMaxIterations</c> setting, which also caps it.
        /// Set by <c>--loop-max</c>.
        /// </summary>
        [Description("The most iterations --loop runs (default and maximum: the loopMaxIterations setting).")]
        [CommandOption("--loop-max")]
        public int? LoopMax { get; set; }

        /// <summary>
        /// An MCP tool (from <c>--mcp-config</c>) that decides tool calls needing approval, with the contract of Claude
        /// Code's <c>--permission-prompt-tool</c>. Accepts "server.tool" or "mcp__server__tool". Enables the <c>ask</c>
        /// approval policy (the default when this is set and no other policy is given): read-only tools run, other tools
        /// are sent to the prompt tool, and an error, timeout, or unrecognized answer denies the call.
        /// </summary>
        [Description("MCP tool (server.tool or mcp__server__tool) that approves or denies tool calls under the ask policy.")]
        [CommandOption("--permission-prompt-tool")]
        public string? PermissionPromptTool { get; set; }

        /// <summary>
        /// Seconds a call to <see cref="PermissionPromptTool"/> may wait for its answer (10 to 86400, default 900).
        /// </summary>
        [Description("Seconds to wait for the permission prompt tool's answer (10-86400, default 900).")]
        [CommandOption("--permission-prompt-timeout")]
        public int? PermissionPromptTimeout { get; set; }

        /// <summary>
        /// Tools that run without asking the permission prompt tool: names or globs (<c>*</c>, <c>?</c>), separated by
        /// commas or <c>|</c>. Needs <see cref="PermissionPromptTool"/>.
        /// </summary>
        [Description("Tools (names or globs, comma or | separated) that run without asking the permission prompt tool.")]
        [CommandOption("--auto-approve-tools")]
        public string? AutoApproveTools { get; set; }

        /// <summary>
        /// A verify command for this run only, replacing the <c>verify.command</c> setting (attempt limit, timeout,
        /// and output size still come from settings). Set by <c>--verify</c>. Null keeps the setting.
        /// </summary>
        [Description("Run this verify command after the run changes files, handing failures back to the model.")]
        [CommandOption("--verify")]
        public string? Verify { get; set; }

        /// <summary>
        /// Turns verify off for this run even when <c>verify.command</c> is set. Set by <c>--no-verify</c>; wins over
        /// <see cref="Verify"/>.
        /// </summary>
        [Description("Do not run the verify command for this run.")]
        [CommandOption("--no-verify")]
        public bool NoVerify { get; set; }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Resolves the verify settings for this run from the configured settings and the command-line flags.
        /// </summary>
        /// <param name="configured">The <c>verify</c> settings from settings.json. May be null.</param>
        /// <returns>Null when verify is off for this run; otherwise the settings to use.</returns>
        public VerifySettings? ResolveVerify(VerifySettings? configured)
        {
            if (NoVerify) return null;
            VerifySettings resolved = configured != null ? configured.Clone() : new VerifySettings();
            if (!string.IsNullOrWhiteSpace(Verify)) resolved.Command = Verify;
            return resolved.Enabled ? resolved : null;
        }

        #endregion
    }
}
