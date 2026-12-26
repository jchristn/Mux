namespace Mux.Cli.Commands
{
    using System.Collections.Generic;
    using Mux.Core.Jobs;
    using Mux.Core.Models;
    using Mux.Core.Sessions;

    /// <summary>
    /// What a <c>mux print</c> run works from once its configuration, session, schema, and MCP servers are loaded.
    /// </summary>
    internal sealed class PrintRunInputs
    {
        /// <summary>The resolved endpoint, settings, and policies.</summary>
        internal required ResolvedRuntime Runtime { get; init; }

        /// <summary>The scheduler of a <c>--loop</c> run, or null when the run is not a loop.</summary>
        internal LoopScheduler? LoopScheduler { get; init; } = null;

        /// <summary>The full path of the <c>--output-last-message</c> file, or null when none was requested.</summary>
        internal string? OutputLastMessagePath { get; init; } = null;

        /// <summary>The session store, or null when no session flag was given.</summary>
        internal SessionStore? SessionStore { get; init; } = null;

        /// <summary>The session the run continues, or null when it starts fresh.</summary>
        internal SessionSnapshot? LoadedSnapshot { get; init; } = null;

        /// <summary>The id the run persists under. Empty when no session flag was given.</summary>
        internal string SessionId { get; init; } = string.Empty;

        /// <summary>True when the run is saved to <see cref="SessionStore"/>. Default: false.</summary>
        internal bool PersistSession { get; init; } = false;

        /// <summary>The JSON schema the answer must satisfy, or null when none was given.</summary>
        internal string? OutputSchemaJson { get; init; } = null;

        /// <summary>The system prompt, with the schema directive when there is a schema.</summary>
        internal required string SystemPrompt { get; init; }

        /// <summary>True when <c>--mcp-config</c> was given without <c>--no-mcp</c>. Default: false.</summary>
        internal bool McpRequested { get; init; } = false;

        /// <summary>The MCP servers to connect. Empty unless <see cref="McpRequested"/> is true.</summary>
        internal List<McpServerConfig> McpServers { get; init; } = new List<McpServerConfig>();
    }
}
