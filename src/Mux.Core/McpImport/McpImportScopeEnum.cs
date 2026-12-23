namespace Mux.Core.McpImport
{
    /// <summary>
    /// Where an MCP client keeps a configuration file, which decides how import treats it.
    /// </summary>
    public enum McpImportScopeEnum
    {
        /// <summary>
        /// The user's own configuration (for example <c>~/.cursor/mcp.json</c>). Offered by default.
        /// </summary>
        User,

        /// <summary>
        /// A file checked into a project (for example <c>.mcp.json</c>). Anyone with commit access can write it, so it is
        /// asked about separately and the answer defaults to no.
        /// </summary>
        Project
    }
}
