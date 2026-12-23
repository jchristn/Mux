namespace Mux.Core.McpImport
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    /// <summary>
    /// Claude Code: the user file <c>~/.claude.json</c> (servers under <c>mcpServers</c>, plus the current project's
    /// private servers under <c>projects["&lt;project path&gt;"].mcpServers</c>) and the checked-in project file
    /// <c>.mcp.json</c> (servers under <c>mcpServers</c>).
    /// <para>Thread safety: stateless.</para>
    /// </summary>
    public sealed class ClaudeCodeImportSource : JsonMcpImportSource
    {
        #region Public-Members

        /// <inheritdoc/>
        public override string Id => "claude-code";

        /// <inheritdoc/>
        public override string DisplayName => "Claude Code";

        #endregion

        #region Public-Methods

        /// <inheritdoc/>
        public override IReadOnlyList<McpImportLocation> GetLocations(McpImportEnvironment environment)
        {
            if (environment == null) throw new ArgumentNullException(nameof(environment));
            List<McpImportLocation> locations = new List<McpImportLocation>
            {
                new McpImportLocation(Id, Path.Combine(environment.HomeDirectory, ".claude.json"), McpImportScopeEnum.User)
            };
            if (environment.ProjectDirectory != null)
            {
                locations.Add(new McpImportLocation(Id, Path.Combine(environment.ProjectDirectory, ".mcp.json"), McpImportScopeEnum.Project));
            }

            return locations;
        }

        #endregion

        #region Protected-Methods

        /// <inheritdoc/>
        protected override IEnumerable<string[]> ServerMapPaths(McpImportLocation location, McpImportEnvironment environment)
        {
            List<string[]> paths = new List<string[]> { new string[] { "mcpServers" } };
            if (location.Scope == McpImportScopeEnum.User && environment.ProjectDirectory != null)
            {
                // Claude Code keys projects by absolute path with forward slashes on every platform.
                string project = environment.ProjectDirectory;
                paths.Add(new string[] { "projects", project, "mcpServers" });
                string forward = project.Replace('\\', '/');
                if (!string.Equals(forward, project, StringComparison.Ordinal)) paths.Add(new string[] { "projects", forward, "mcpServers" });
            }

            return paths;
        }

        #endregion
    }
}
