namespace Mux.Server.Documentation
{
    /// <summary>
    /// The OpenAPI tag names that group mux's local REST operations in the generated document.
    /// </summary>
    public static class ApiDocTags
    {
        /// <summary>Health and readiness.</summary>
        public const string Health = "Health";

        /// <summary>Home/overview aggregate.</summary>
        public const string Overview = "Overview";

        /// <summary>Tag for the sign-in, bootstrap-code, and WebSocket-ticket routes.</summary>
        public const string Authentication = "Authentication";

        /// <summary>Endpoint (model connection) configuration.</summary>
        public const string Endpoints = "Endpoints";

        /// <summary>Chat and model warm-up.</summary>
        public const string Chat = "Chat";

        /// <summary>Saved conversations.</summary>
        public const string Sessions = "Sessions";

        /// <summary>Turn-level undo/redo checkpoints.</summary>
        public const string Checkpoints = "Checkpoints";

        /// <summary>Prompt profiles.</summary>
        public const string Prompts = "Prompts";

        /// <summary>Large-file context blocks.</summary>
        public const string Context = "Context";

        /// <summary>Persistent memory.</summary>
        public const string Memory = "Memory";

        /// <summary>Tag for the isolated git worktree routes.</summary>
        public const string Worktrees = "Worktrees";

        /// <summary>Subagent definitions.</summary>
        public const string Subagents = "Subagents";

        /// <summary>Event hooks and custom commands.</summary>
        public const string Plugins = "Plugins";

        /// <summary>Keybinding overrides.</summary>
        public const string Keybindings = "Keybindings";

        /// <summary>MCP server configuration.</summary>
        public const string Mcp = "MCP Servers";

        /// <summary>Skills.</summary>
        public const string Skills = "Skills";

        /// <summary>Server settings.</summary>
        public const string Settings = "Settings";

        /// <summary>Usage telemetry and pricing.</summary>
        public const string Usage = "Usage";

        /// <summary>Run lifecycle: list, inspect, and cancel active runs.</summary>
        public const string Runs = "Runs";

        /// <summary>Tag for the shared color palette routes.</summary>
        public const string Palettes = "Palettes";
    }
}
