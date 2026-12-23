namespace Mux.Core.McpImport
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json;

    /// <summary>
    /// Base for MCP clients that keep servers in a JSON or JSONC object at a fixed path (for example
    /// <c>mcpServers</c>). Subclasses name their files and the path of the server map in each.
    /// <para>Thread safety: stateless.</para>
    /// </summary>
    public abstract class JsonMcpImportSource : IMcpImportSource
    {
        #region Public-Members

        /// <inheritdoc/>
        public abstract string Id { get; }

        /// <inheritdoc/>
        public abstract string DisplayName { get; }

        #endregion

        #region Protected-Members

        /// <summary>
        /// True when a bare <c>url</c> means the legacy SSE transport. Defaults to false (streamable HTTP).
        /// </summary>
        protected virtual bool UrlMeansSse => false;

        #endregion

        #region Public-Methods

        /// <inheritdoc/>
        public abstract IReadOnlyList<McpImportLocation> GetLocations(McpImportEnvironment environment);

        /// <inheritdoc/>
        public virtual List<McpImportRawServer> Read(string content, McpImportLocation location, McpImportEnvironment environment)
        {
            if (content == null) throw new ArgumentNullException(nameof(content));
            if (location == null) throw new ArgumentNullException(nameof(location));
            if (environment == null) throw new ArgumentNullException(nameof(environment));
            using (JsonDocument document = McpImportJson.Parse(content))
            {
                List<McpImportRawServer> servers = new List<McpImportRawServer>();
                foreach (string[] path in ServerMapPaths(location, environment))
                {
                    if (McpImportJson.TryGetPath(document.RootElement, path, out JsonElement map))
                    {
                        servers.AddRange(McpImportJson.ReadServerMap(map, UrlMeansSse));
                    }
                }

                return servers;
            }
        }

        #endregion

        #region Protected-Methods

        /// <summary>
        /// The property paths of the server maps in one file, read in order. Most clients have one
        /// (<c>["mcpServers"]</c>).
        /// </summary>
        /// <param name="location">The file being read.</param>
        /// <param name="environment">The scan's directories.</param>
        /// <returns>The paths. Never null.</returns>
        protected abstract IEnumerable<string[]> ServerMapPaths(McpImportLocation location, McpImportEnvironment environment);

        #endregion
    }
}
