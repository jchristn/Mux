namespace Mux.Core.McpImport
{
    using System;
    using System.Text.Json.Serialization;

    /// <summary>
    /// One remembered answer about one configuration file in <c>mcp-import.json</c>.
    /// </summary>
    public sealed class McpImportConsentEntry
    {
        #region Public-Members

        /// <summary>
        /// The source id (for example <c>cursor</c>).
        /// </summary>
        [JsonPropertyName("source")]
        public string SourceId { get; set; } = string.Empty;

        /// <summary>
        /// The absolute path of the file.
        /// </summary>
        [JsonPropertyName("path")]
        public string Path { get; set; } = string.Empty;

        /// <summary>
        /// <c>accepted</c> or <c>declined</c>.
        /// </summary>
        [JsonPropertyName("decision")]
        public string Decision { get; set; } = "declined";

        /// <summary>
        /// When the answer was given, in UTC.
        /// </summary>
        [JsonPropertyName("decidedUtc")]
        public DateTime DecidedUtc { get; set; } = DateTime.UtcNow;

        /// <summary>
        /// <see cref="Decision"/> as an enum: anything but <c>accepted</c> reads as declined.
        /// </summary>
        [JsonIgnore]
        public McpImportDecisionEnum DecisionValue => string.Equals(Decision, "accepted", StringComparison.OrdinalIgnoreCase) ? McpImportDecisionEnum.Accepted : McpImportDecisionEnum.Declined;

        #endregion
    }
}
