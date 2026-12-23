namespace Mux.Core.McpImport
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    /// <summary>
    /// Claude Desktop: <c>claude_desktop_config.json</c> in its application-data folder (<c>Claude</c>), servers under
    /// <c>mcpServers</c>.
    /// <para>Thread safety: stateless.</para>
    /// </summary>
    public sealed class ClaudeDesktopImportSource : JsonMcpImportSource
    {
        #region Public-Members

        /// <inheritdoc/>
        public override string Id => "claude-desktop";

        /// <inheritdoc/>
        public override string DisplayName => "Claude Desktop";

        #endregion

        #region Public-Methods

        /// <inheritdoc/>
        public override IReadOnlyList<McpImportLocation> GetLocations(McpImportEnvironment environment)
        {
            if (environment == null) throw new ArgumentNullException(nameof(environment));
            return new List<McpImportLocation>
            {
                new McpImportLocation(Id, Path.Combine(environment.AppDataDirectory, "Claude", "claude_desktop_config.json"), McpImportScopeEnum.User)
            };
        }

        #endregion

        #region Protected-Methods

        /// <inheritdoc/>
        protected override IEnumerable<string[]> ServerMapPaths(McpImportLocation location, McpImportEnvironment environment)
        {
            return new List<string[]> { new string[] { "mcpServers" } };
        }

        #endregion
    }
}
