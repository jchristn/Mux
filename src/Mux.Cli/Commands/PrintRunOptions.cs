namespace Mux.Cli.Commands
{
    using System;

    /// <summary>
    /// The parsed command-line choices of a <c>mux print</c> run, checked before any configuration is loaded.
    /// </summary>
    internal sealed class PrintRunOptions
    {
        /// <summary>The output format, from <c>--output-format</c>. Default: text.</summary>
        internal OutputFormatEnum OutputFormat { get; init; } = OutputFormatEnum.Text;

        /// <summary>The streaming and statistics decisions for the output format.</summary>
        internal HeadlessOutputPlan Plan { get; init; }

        /// <summary>True when stdin carries one turn per line (<c>--input-format jsonl</c>). Default: false.</summary>
        internal bool JsonlInput { get; init; } = false;

        /// <summary>True when <c>--loop</c> was given. Default: false.</summary>
        internal bool LoopRequested { get; init; } = false;

        /// <summary>The loop's interval. Null when it is self-paced or no loop was requested.</summary>
        internal TimeSpan? LoopInterval { get; init; } = null;

        /// <summary>True when an MCP tool decides approvals (<c>--permission-prompt-tool</c>). Default: false.</summary>
        internal bool PermissionPromptRequested { get; init; } = false;

        /// <summary>How long the permission prompt tool may take, in seconds: 10 to 86400. Default: 900.</summary>
        internal int PermissionPromptTimeoutSeconds { get; init; } = PrintOptionsParser.DefaultPermissionPromptTimeoutSeconds;

        /// <summary>The prompt, from the argument or stdin. Empty when <see cref="JsonlInput"/> is true.</summary>
        internal string Prompt { get; init; } = string.Empty;
    }
}
