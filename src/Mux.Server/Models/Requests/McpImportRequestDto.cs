namespace Mux.Server.Models
{
    using System.Collections.Generic;

    /// <summary>
    /// Body of <c>POST /v3.0/api/mcp/import</c>: which sources (or servers) to import, whose literal secrets to copy, and
    /// which sources the user said no to.
    /// </summary>
    public sealed class McpImportRequestDto
    {
        /// <summary>Sources to import from: source keys (<c>cursor:project</c>) or bare ids (<c>cursor</c>, user scope only).</summary>
        public List<string>? Sources { get; set; }

        /// <summary>When not empty, only these candidate ids are imported.</summary>
        public List<string>? Candidates { get; set; }

        /// <summary>Candidate ids whose literal secrets the user agreed to copy. Others are saved with environment references.</summary>
        public List<string>? IncludeSecrets { get; set; }

        /// <summary>Sources the user said no to, remembered so mux does not ask again.</summary>
        public List<string>? Decline { get; set; }

        /// <summary>When true, nothing is saved or remembered. Defaults to false.</summary>
        public bool? DryRun { get; set; }

        /// <summary>When false, answers are not remembered. Defaults to true.</summary>
        public bool? Remember { get; set; }

        /// <summary>The project directory whose checked-in files to offer, or null for user files only.</summary>
        public string? ProjectDirectory { get; set; }
    }
}
