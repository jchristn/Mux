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
    /// Effective runtime metadata for automation diagnostics and reproducibility.
    /// </summary>
    public class RuntimeMetadata
    {
        /// <summary>
        /// The command mode executing this runtime.
        /// </summary>
        public string CommandName { get; set; } = string.Empty;

        /// <summary>
        /// The effective mux configuration directory.
        /// </summary>
        public string ConfigDirectory { get; set; } = string.Empty;

        /// <summary>
        /// How mux selected the effective endpoint.
        /// </summary>
        public string EndpointSelectionSource { get; set; } = string.Empty;

        /// <summary>
        /// The CLI override categories applied to the resolved runtime.
        /// </summary>
        public List<string> CliOverridesApplied { get; set; } = new List<string>();

        /// <summary>
        /// Whether TLS certificate validation is disabled for mux-owned network requests.
        /// </summary>
        public bool IgnoreCertErrors { get; set; }

        /// <summary>
        /// Whether endpoints.json exists in the active config directory.
        /// </summary>
        public bool EndpointsFilePresent { get; set; }

        /// <summary>
        /// Whether settings.json exists in the active config directory.
        /// </summary>
        public bool SettingsFilePresent { get; set; }

        /// <summary>
        /// Whether mcp-servers.json exists in the active config directory.
        /// </summary>
        public bool McpServersFilePresent { get; set; }
    }
}
