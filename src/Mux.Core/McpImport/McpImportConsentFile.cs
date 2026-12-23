namespace Mux.Core.McpImport
{
    using System.Collections.Generic;
    using System.Text.Json.Serialization;

    /// <summary>
    /// The document in <c>mcp-import.json</c>: every answer the user gave about importing from another tool's file.
    /// </summary>
    public sealed class McpImportConsentFile
    {
        #region Private-Members

        private List<McpImportConsentEntry> _Decisions = new List<McpImportConsentEntry>();

        #endregion

        #region Public-Members

        /// <summary>
        /// The answers, one per file. Never null.
        /// </summary>
        [JsonPropertyName("decisions")]
        public List<McpImportConsentEntry> Decisions
        {
            get => _Decisions;
            set => _Decisions = value ?? new List<McpImportConsentEntry>();
        }

        #endregion
    }
}
