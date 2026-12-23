namespace Mux.Server.Models
{
    using System.Collections.Generic;
    using Mux.Core.McpImport;

    /// <summary>
    /// Response of <c>GET /v3.0/api/mcp/import/candidates</c>: one report per configuration file mux knows of, and every
    /// server found in the files that exist.
    /// </summary>
    public sealed class McpImportCandidatesResponseDto
    {
        /// <summary>The project directory whose files were scanned, or null when only user files were.</summary>
        public string? ProjectDirectory { get; set; }

        /// <summary>One report per configuration file, in scan order.</summary>
        public List<McpImportSourceReport> Sources { get; set; } = new List<McpImportSourceReport>();

        /// <summary>Every server found, in scan order.</summary>
        public List<McpImportCandidateDto> Candidates { get; set; } = new List<McpImportCandidateDto>();
    }
}
