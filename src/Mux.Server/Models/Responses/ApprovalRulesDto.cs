namespace Mux.Server.Models
{
    using System.Collections.Generic;

    /// <summary>
    /// The user's approval rules and, for a working directory, the project's (<c>GET /v3.0/api/settings/approval-rules</c>).
    /// </summary>
    public sealed class ApprovalRulesDto
    {
        /// <summary>The user's rules from settings.json, in order (the last match wins).</summary>
        public List<ApprovalRuleDto> Rules { get; set; } = new List<ApprovalRuleDto>();

        /// <summary>The project's rules from .mux/settings.json, in order; read-only here.</summary>
        public List<ApprovalRuleDto> ProjectRules { get; set; } = new List<ApprovalRuleDto>();

        /// <summary>The project root the project rules come from, or empty.</summary>
        public string ProjectRoot { get; set; } = string.Empty;

        /// <summary>The project settings file path, or empty.</summary>
        public string ProjectFile { get; set; } = string.Empty;

        /// <summary>True when the project is trusted, so its allow rules apply.</summary>
        public bool ProjectTrusted { get; set; } = false;

        /// <summary>Notes about skipped rules or unreadable files.</summary>
        public List<string> Warnings { get; set; } = new List<string>();
    }
}
