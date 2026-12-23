namespace Mux.Core.McpImport
{
    using System;
    using System.Text.Json.Serialization;

    /// <summary>
    /// What a scan found in one configuration file: whether it exists, whether it parsed, how many servers it offers, and
    /// the user's remembered answer about it.
    /// </summary>
    public sealed class McpImportSourceReport
    {
        #region Public-Members

        /// <summary>
        /// The source id (for example <c>cursor</c>).
        /// </summary>
        [JsonPropertyName("source")]
        public string SourceId { get; set; } = string.Empty;

        /// <summary>
        /// The source's product name.
        /// </summary>
        [JsonPropertyName("sourceName")]
        public string SourceName { get; set; } = string.Empty;

        /// <summary>
        /// The file's scope.
        /// </summary>
        [JsonIgnore]
        public McpImportScopeEnum Scope { get; set; } = McpImportScopeEnum.User;

        /// <summary>
        /// <see cref="Scope"/> as text: <c>user</c> or <c>project</c>.
        /// </summary>
        [JsonPropertyName("scope")]
        public string ScopeName => McpImportKeys.ScopeName(Scope);

        /// <summary>
        /// The source key, <c>&lt;source&gt;:&lt;scope&gt;</c>.
        /// </summary>
        [JsonPropertyName("sourceKey")]
        public string SourceKey => McpImportKeys.SourceKey(SourceId, Scope);

        /// <summary>
        /// The absolute path of the file.
        /// </summary>
        [JsonPropertyName("path")]
        public string Path { get; set; } = string.Empty;

        /// <summary>
        /// True when the file exists.
        /// </summary>
        [JsonPropertyName("exists")]
        public bool Exists { get; set; }

        /// <summary>
        /// Why the file could not be read or parsed, or null.
        /// </summary>
        [JsonPropertyName("error")]
        public string? Error { get; set; }

        /// <summary>
        /// How many servers the file defines.
        /// </summary>
        [JsonPropertyName("serverCount")]
        public int ServerCount { get; set; }

        /// <summary>
        /// How many of them can be imported.
        /// </summary>
        [JsonPropertyName("importableCount")]
        public int ImportableCount { get; set; }

        /// <summary>
        /// The remembered answer, <c>accepted</c> or <c>declined</c>, or null when the user was never asked.
        /// </summary>
        [JsonPropertyName("decision")]
        public string? Decision { get; set; }

        /// <summary>
        /// When the answer was given, in UTC, or null.
        /// </summary>
        [JsonPropertyName("decidedUtc")]
        public DateTime? DecidedUtc { get; set; }

        /// <summary>
        /// The location this report describes.
        /// </summary>
        [JsonIgnore]
        public McpImportLocation? Location { get; set; }

        #endregion
    }
}
