namespace Mux.Core.McpImport
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    /// <summary>
    /// Visual Studio Code (stable and Insiders): the user files <c>User/mcp.json</c> (servers under <c>servers</c>) and
    /// <c>User/settings.json</c> (servers under <c>mcp.servers</c>) in the application-data folder, and the project file
    /// <c>.vscode/mcp.json</c>. All are JSONC.
    /// <para>Thread safety: stateless.</para>
    /// </summary>
    public sealed class VsCodeImportSource : JsonMcpImportSource
    {
        #region Private-Members

        private static readonly string[] _Products = new string[] { "Code", "Code - Insiders" };

        #endregion

        #region Public-Members

        /// <inheritdoc/>
        public override string Id => "vscode";

        /// <inheritdoc/>
        public override string DisplayName => "VS Code";

        #endregion

        #region Public-Methods

        /// <inheritdoc/>
        public override IReadOnlyList<McpImportLocation> GetLocations(McpImportEnvironment environment)
        {
            if (environment == null) throw new ArgumentNullException(nameof(environment));
            List<McpImportLocation> locations = new List<McpImportLocation>();
            foreach (string product in _Products)
            {
                string user = Path.Combine(environment.AppDataDirectory, product, "User");
                locations.Add(new McpImportLocation(Id, Path.Combine(user, "mcp.json"), McpImportScopeEnum.User));
                locations.Add(new McpImportLocation(Id, Path.Combine(user, "settings.json"), McpImportScopeEnum.User));
            }

            if (environment.ProjectDirectory != null)
            {
                locations.Add(new McpImportLocation(Id, Path.Combine(environment.ProjectDirectory, ".vscode", "mcp.json"), McpImportScopeEnum.Project));
            }

            return locations;
        }

        #endregion

        #region Protected-Methods

        /// <inheritdoc/>
        protected override IEnumerable<string[]> ServerMapPaths(McpImportLocation location, McpImportEnvironment environment)
        {
            bool settings = string.Equals(Path.GetFileName(location.Path), "settings.json", StringComparison.OrdinalIgnoreCase);
            return new List<string[]> { settings ? new string[] { "mcp", "servers" } : new string[] { "servers" } };
        }

        #endregion
    }
}
