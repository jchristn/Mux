namespace Mux.Core.McpImport
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    /// <summary>
    /// Cursor: the user file <c>~/.cursor/mcp.json</c> and the project file <c>.cursor/mcp.json</c>, servers under
    /// <c>mcpServers</c>.
    /// <para>Thread safety: stateless.</para>
    /// </summary>
    public sealed class CursorImportSource : JsonMcpImportSource
    {
        #region Public-Members

        /// <inheritdoc/>
        public override string Id => "cursor";

        /// <inheritdoc/>
        public override string DisplayName => "Cursor";

        #endregion

        #region Public-Methods

        /// <inheritdoc/>
        public override IReadOnlyList<McpImportLocation> GetLocations(McpImportEnvironment environment)
        {
            if (environment == null) throw new ArgumentNullException(nameof(environment));
            List<McpImportLocation> locations = new List<McpImportLocation>
            {
                new McpImportLocation(Id, Path.Combine(environment.HomeDirectory, ".cursor", "mcp.json"), McpImportScopeEnum.User)
            };
            if (environment.ProjectDirectory != null)
            {
                locations.Add(new McpImportLocation(Id, Path.Combine(environment.ProjectDirectory, ".cursor", "mcp.json"), McpImportScopeEnum.Project));
            }

            return locations;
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
