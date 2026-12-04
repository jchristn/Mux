namespace Mux.Server.Models
{
    using System;
    using System.Collections.Generic;

    /// <summary>An MCP server projected for editing. The auth secret is blanked on read and preserved-on-blank on write.</summary>
    public sealed class McpServerDto : IRecordDto
    {
        /// <summary>Unique server name.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>The stable record id; null on a create body.</summary>
        public string? Id { get; set; }

        /// <summary>The record's revision for <c>If-Match</c> (read-only).</summary>
        public string? Revision { get; set; }

        /// <summary>Transport: stdio or http.</summary>
        public string Transport { get; set; } = "stdio";

        /// <summary>Executable for stdio servers.</summary>
        public string? Command { get; set; }

        /// <summary>Args for stdio servers.</summary>
        public List<string> Args { get; set; } = new List<string>();

        /// <summary>Environment KEY=VALUE entries for stdio servers.</summary>
        public List<string> Env { get; set; } = new List<string>();

        /// <summary>Base URL for http servers.</summary>
        public string? Url { get; set; }

        /// <summary>Streamable HTTP MCP path.</summary>
        public string? McpPath { get; set; }

        /// <summary>Auth type: none, bearer, or apikey.</summary>
        public string AuthType { get; set; } = "none";

        /// <summary>Header name for apikey auth.</summary>
        public string? AuthHeader { get; set; }

        /// <summary>Whether an auth secret is stored (read-only indicator).</summary>
        public bool AuthSecretSet { get; set; }

        /// <summary>New auth secret; blank/null preserves the stored secret. Never populated on read.</summary>
        public string? AuthSecret { get; set; }
    }
}
