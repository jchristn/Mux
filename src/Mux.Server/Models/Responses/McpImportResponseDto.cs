namespace Mux.Server.Models
{
    using System.Collections.Generic;

    /// <summary>
    /// Response of <c>POST /v3.0/api/mcp/import</c>: the servers saved (or that would be, in a dry run), the selected
    /// servers that were skipped, the sources remembered as declined, and the files that could not be read.
    /// </summary>
    public sealed class McpImportResponseDto
    {
        /// <summary>True when nothing was saved.</summary>
        public bool DryRun { get; set; }

        /// <summary>The servers saved, or that would be saved in a dry run.</summary>
        public List<McpImportCandidateDto> Imported { get; set; } = new List<McpImportCandidateDto>();

        /// <summary>Selected servers that were not imported, each with its reason.</summary>
        public List<McpImportCandidateDto> Skipped { get; set; } = new List<McpImportCandidateDto>();

        /// <summary>The source keys remembered as declined.</summary>
        public List<string> Declined { get; set; } = new List<string>();

        /// <summary>Selected files that could not be read, as <c>path: reason</c>.</summary>
        public List<string> Errors { get; set; } = new List<string>();
    }
}
