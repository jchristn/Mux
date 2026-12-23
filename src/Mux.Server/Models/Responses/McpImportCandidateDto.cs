namespace Mux.Server.Models
{
    using System.Collections.Generic;
    using Mux.Core.McpImport;

    /// <summary>
    /// One MCP server found in another tool's configuration, as <c>GET /v3.0/api/mcp/import/candidates</c> and
    /// <c>POST /v3.0/api/mcp/import</c> return it. Literal secrets are never included: <see cref="Secrets"/> names them and
    /// <see cref="Server"/> carries environment references in their place, with its auth secret masked.
    /// </summary>
    public sealed class McpImportCandidateDto
    {
        /// <summary>The stable id, <c>&lt;source&gt;:&lt;scope&gt;:&lt;name&gt;</c>, for example <c>cursor:user:github</c>.</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>The source id, for example <c>cursor</c>.</summary>
        public string Source { get; set; } = string.Empty;

        /// <summary>The source's product name, for example <c>Cursor</c>.</summary>
        public string SourceName { get; set; } = string.Empty;

        /// <summary><c>user</c> for the user's own file or <c>project</c> for a checked-in project file.</summary>
        public string Scope { get; set; } = "user";

        /// <summary>The source key, <c>&lt;source&gt;:&lt;scope&gt;</c>.</summary>
        public string SourceKey { get; set; } = string.Empty;

        /// <summary>The absolute path of the file the server came from.</summary>
        public string Path { get; set; } = string.Empty;

        /// <summary>The server name.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary><c>new</c>, <c>duplicate</c>, <c>unsupported</c>, <c>disabled</c>, or <c>invalid</c>.</summary>
        public string Status { get; set; } = "new";

        /// <summary>A stable code for why the server is skipped, or null when it is new.</summary>
        public string? ReasonCode { get; set; }

        /// <summary>An English explanation of <see cref="ReasonCode"/>, or null.</summary>
        public string? Reason { get; set; }

        /// <summary>True when the server can be imported.</summary>
        public bool Importable { get; set; }

        /// <summary>Notes about what did not carry over exactly.</summary>
        public List<string> Warnings { get; set; } = new List<string>();

        /// <summary>The literal secrets found, without their values.</summary>
        public List<McpImportSecret> Secrets { get; set; } = new List<McpImportSecret>();

        /// <summary>The server as it would be saved without its secrets, with the auth secret masked.</summary>
        public McpServerDto Server { get; set; } = new McpServerDto();
    }
}
