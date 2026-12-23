namespace Mux.Core.McpImport
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    /// <summary>
    /// Gemini CLI: the user file <c>~/.gemini/settings.json</c> and the project file <c>.gemini/settings.json</c>,
    /// servers under <c>mcpServers</c>. A bare <c>url</c> is the legacy SSE transport and <c>httpUrl</c> is streamable
    /// HTTP.
    /// <para>Thread safety: stateless.</para>
    /// </summary>
    public sealed class GeminiImportSource : JsonMcpImportSource
    {
        #region Public-Members

        /// <inheritdoc/>
        public override string Id => "gemini";

        /// <inheritdoc/>
        public override string DisplayName => "Gemini CLI";

        #endregion

        #region Protected-Members

        /// <inheritdoc/>
        protected override bool UrlMeansSse => true;

        #endregion

        #region Public-Methods

        /// <inheritdoc/>
        public override IReadOnlyList<McpImportLocation> GetLocations(McpImportEnvironment environment)
        {
            if (environment == null) throw new ArgumentNullException(nameof(environment));
            List<McpImportLocation> locations = new List<McpImportLocation>
            {
                new McpImportLocation(Id, Path.Combine(environment.HomeDirectory, ".gemini", "settings.json"), McpImportScopeEnum.User)
            };
            if (environment.ProjectDirectory != null)
            {
                locations.Add(new McpImportLocation(Id, Path.Combine(environment.ProjectDirectory, ".gemini", "settings.json"), McpImportScopeEnum.Project));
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
