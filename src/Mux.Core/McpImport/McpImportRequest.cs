namespace Mux.Core.McpImport
{
    using System.Collections.Generic;
    using System.Text.Json.Serialization;

    /// <summary>
    /// What to import: which sources (and optionally which of their servers), whose literal secrets to copy, and which
    /// sources the user said no to.
    /// </summary>
    public sealed class McpImportRequest
    {
        #region Private-Members

        private List<string> _Sources = new List<string>();
        private List<string> _CandidateIds = new List<string>();
        private List<string> _IncludeSecrets = new List<string>();
        private List<string> _Decline = new List<string>();

        #endregion

        #region Public-Members

        /// <summary>
        /// The sources to import from: source keys (<c>cursor:project</c>) or bare source ids (<c>cursor</c>, which
        /// means the user scope only). Never null.
        /// </summary>
        [JsonPropertyName("sources")]
        public List<string> Sources
        {
            get => _Sources;
            set => _Sources = value ?? new List<string>();
        }

        /// <summary>
        /// When not empty, only these candidates are imported (their sources need not be listed in <see cref="Sources"/>).
        /// Never null.
        /// </summary>
        [JsonPropertyName("candidates")]
        public List<string> CandidateIds
        {
            get => _CandidateIds;
            set => _CandidateIds = value ?? new List<string>();
        }

        /// <summary>
        /// The candidate ids whose literal secrets the user agreed to copy. Every other candidate is saved with environment
        /// references in place of its secrets. Never null.
        /// </summary>
        [JsonPropertyName("includeSecrets")]
        public List<string> IncludeSecrets
        {
            get => _IncludeSecrets;
            set => _IncludeSecrets = value ?? new List<string>();
        }

        /// <summary>
        /// Sources the user said no to, remembered so mux does not ask again. Same selectors as <see cref="Sources"/>.
        /// Never null.
        /// </summary>
        [JsonPropertyName("decline")]
        public List<string> Decline
        {
            get => _Decline;
            set => _Decline = value ?? new List<string>();
        }

        /// <summary>
        /// When true, nothing is saved and no answer is remembered; the result shows what would happen. Defaults to false.
        /// </summary>
        [JsonPropertyName("dryRun")]
        public bool DryRun { get; set; }

        /// <summary>
        /// When true (the default), the answers are remembered in <c>mcp-import.json</c>.
        /// </summary>
        [JsonPropertyName("remember")]
        public bool Remember { get; set; } = true;

        #endregion
    }
}
