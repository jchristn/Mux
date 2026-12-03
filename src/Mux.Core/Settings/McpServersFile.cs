namespace Mux.Core.Settings
{
    using System.Collections.Generic;
    using System.Text.Json.Serialization;
    using Mux.Core.Models;

    /// <summary>
    /// The <c>mcp-servers.json</c> document: <c>{ "servers": [ ... ] }</c>.
    /// </summary>
    internal sealed class McpServersFile
    {
        /// <summary>
        /// The MCP server configurations; null when the file has none.
        /// </summary>
        [JsonPropertyName("servers")]
        public List<McpServerConfig>? Servers { get; set; }
    }
}
