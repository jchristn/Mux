namespace Mux.Core.McpImport
{
    using System.Collections.Generic;
    using System.Text.Json.Serialization;

    /// <summary>
    /// The outcome of an import: the servers saved (or that would be, in a dry run), the selected servers that were
    /// skipped and why, and the sources remembered as declined.
    /// </summary>
    public sealed class McpImportResult
    {
        #region Private-Members

        private List<McpImportCandidate> _Imported = new List<McpImportCandidate>();
        private List<McpImportCandidate> _Skipped = new List<McpImportCandidate>();
        private List<string> _Declined = new List<string>();
        private List<string> _Errors = new List<string>();

        #endregion

        #region Public-Members

        /// <summary>
        /// True when nothing was saved.
        /// </summary>
        [JsonPropertyName("dryRun")]
        public bool DryRun { get; set; }

        /// <summary>
        /// The servers saved, or that would be saved in a dry run. Never null.
        /// </summary>
        [JsonPropertyName("imported")]
        public List<McpImportCandidate> Imported
        {
            get => _Imported;
            set => _Imported = value ?? new List<McpImportCandidate>();
        }

        /// <summary>
        /// Servers from the selected sources that were not imported, each with its reason. Never null.
        /// </summary>
        [JsonPropertyName("skipped")]
        public List<McpImportCandidate> Skipped
        {
            get => _Skipped;
            set => _Skipped = value ?? new List<McpImportCandidate>();
        }

        /// <summary>
        /// The source keys remembered as declined. Never null.
        /// </summary>
        [JsonPropertyName("declined")]
        public List<string> Declined
        {
            get => _Declined;
            set => _Declined = value ?? new List<string>();
        }

        /// <summary>
        /// Files from the selected sources that could not be read, as <c>path: reason</c>. Never null.
        /// </summary>
        [JsonPropertyName("errors")]
        public List<string> Errors
        {
            get => _Errors;
            set => _Errors = value ?? new List<string>();
        }

        #endregion
    }
}
