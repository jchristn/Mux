namespace Mux.Core.McpImport
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Text.Json.Serialization;

    /// <summary>
    /// Everything a scan found: one report per configuration file mux knows of, and every server in the files that
    /// exist.
    /// </summary>
    public sealed class McpImportScanResult
    {
        #region Private-Members

        private List<McpImportSourceReport> _Sources = new List<McpImportSourceReport>();
        private List<McpImportCandidate> _Candidates = new List<McpImportCandidate>();

        #endregion

        #region Public-Members

        /// <summary>
        /// One report per configuration file, in scan order. Never null.
        /// </summary>
        [JsonPropertyName("sources")]
        public List<McpImportSourceReport> Sources
        {
            get => _Sources;
            set => _Sources = value ?? new List<McpImportSourceReport>();
        }

        /// <summary>
        /// Every server found, in scan order. Never null.
        /// </summary>
        [JsonPropertyName("candidates")]
        public List<McpImportCandidate> Candidates
        {
            get => _Candidates;
            set => _Candidates = value ?? new List<McpImportCandidate>();
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// The reports of files that exist, grouped by source key in scan order.
        /// </summary>
        /// <returns>The groups. Never null.</returns>
        public List<IGrouping<string, McpImportSourceReport>> ExistingBySourceKey()
        {
            return _Sources.Where(s => s.Exists).GroupBy(s => s.SourceKey, StringComparer.OrdinalIgnoreCase).ToList();
        }

        #endregion
    }
}
