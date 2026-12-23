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
    /// Effective runtime capabilities for the current command invocation.
    /// </summary>
    public class RuntimeCapabilities
    {
        /// <summary>
        /// Whether built-in tool calling is enabled for the selected endpoint.
        /// </summary>
        public bool ToolsEnabled { get; set; }

        /// <summary>
        /// Number of built-in tools compiled into mux.
        /// </summary>
        public int BuiltInToolCount { get; set; }

        /// <summary>
        /// Number of tools effectively exposed to the model after endpoint capability filtering.
        /// </summary>
        public int EffectiveToolCount { get; set; }

        /// <summary>
        /// Whether the command supports MCP integration.
        /// </summary>
        public bool McpSupported { get; set; }

        /// <summary>
        /// Whether MCP servers are configured in the active config directory.
        /// </summary>
        public bool McpConfigured { get; set; }

        /// <summary>
        /// Number of configured MCP servers in the active config directory.
        /// </summary>
        public int McpServerCount { get; set; }
    }
}
