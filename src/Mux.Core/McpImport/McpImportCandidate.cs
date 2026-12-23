namespace Mux.Core.McpImport
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json.Serialization;
    using Mux.Core.Models;

    /// <summary>
    /// One server found in another tool's configuration, mapped onto a mux server definition, with whether it can be
    /// imported and why not. <see cref="Server"/> never holds a literal secret: each one found is listed in
    /// <see cref="Secrets"/> and replaced by an environment reference.
    /// </summary>
    public sealed class McpImportCandidate
    {
        #region Private-Members

        private List<string> _Warnings = new List<string>();
        private List<McpImportSecret> _Secrets = new List<McpImportSecret>();
        private McpServerConfig _Server = new McpServerConfig();

        #endregion

        #region Public-Members

        /// <summary>
        /// The stable id, <c>&lt;source&gt;:&lt;scope&gt;:&lt;name&gt;</c> (for example <c>cursor:user:github</c>).
        /// </summary>
        [JsonPropertyName("id")]
        public string Id { get; set; } = string.Empty;

        /// <summary>
        /// The source id (for example <c>cursor</c>).
        /// </summary>
        [JsonPropertyName("source")]
        public string SourceId { get; set; } = string.Empty;

        /// <summary>
        /// The source's product name (for example <c>Cursor</c>).
        /// </summary>
        [JsonPropertyName("sourceName")]
        public string SourceName { get; set; } = string.Empty;

        /// <summary>
        /// The scope of the file the server came from.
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
        /// The absolute path of the file the server came from.
        /// </summary>
        [JsonPropertyName("path")]
        public string Path { get; set; } = string.Empty;

        /// <summary>
        /// The server name.
        /// </summary>
        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Whether the server can be imported. Defaults to <see cref="McpImportCandidateStatusEnum.New"/>.
        /// </summary>
        [JsonIgnore]
        public McpImportCandidateStatusEnum Status { get; set; } = McpImportCandidateStatusEnum.New;

        /// <summary>
        /// <see cref="Status"/> as text: <c>new</c>, <c>duplicate</c>, <c>unsupported</c>, <c>disabled</c>, or <c>invalid</c>.
        /// </summary>
        [JsonPropertyName("status")]
        public string StatusName => Status.ToString().ToLowerInvariant();

        /// <summary>
        /// A stable code for why the server is skipped (for example <c>duplicate-name</c>), or null when it is new.
        /// Surfaces localize it.
        /// </summary>
        [JsonPropertyName("reasonCode")]
        public string? ReasonCode { get; set; }

        /// <summary>
        /// An English explanation of <see cref="ReasonCode"/>, or null when the server is new.
        /// </summary>
        [JsonPropertyName("reason")]
        public string? Reason { get; set; }

        /// <summary>
        /// Notes about what did not carry over exactly. Never null.
        /// </summary>
        [JsonPropertyName("warnings")]
        public List<string> Warnings
        {
            get => _Warnings;
            set => _Warnings = value ?? new List<string>();
        }

        /// <summary>
        /// The literal secrets found, without their values. Never null.
        /// </summary>
        [JsonPropertyName("secrets")]
        public List<McpImportSecret> Secrets
        {
            get => _Secrets;
            set => _Secrets = value ?? new List<McpImportSecret>();
        }

        /// <summary>
        /// The mux server definition with every literal secret replaced by an environment reference. Never null.
        /// </summary>
        [JsonPropertyName("server")]
        public McpServerConfig Server
        {
            get => _Server;
            set => _Server = value ?? throw new ArgumentNullException(nameof(Server));
        }

        /// <summary>
        /// True when <see cref="Status"/> is <see cref="McpImportCandidateStatusEnum.New"/>.
        /// </summary>
        [JsonPropertyName("importable")]
        public bool Importable => Status == McpImportCandidateStatusEnum.New;

        #endregion

        #region Internal-Members

        /// <summary>
        /// The definition with the literal secrets kept, used only when the user consents to copying them. Never sent to a
        /// client or written to output.
        /// </summary>
        [JsonIgnore]
        internal McpServerConfig ServerWithSecrets { get; set; } = new McpServerConfig();

        #endregion

        #region Public-Methods

        /// <summary>
        /// Marks the candidate as skipped.
        /// </summary>
        /// <param name="status">The skip status.</param>
        /// <param name="reasonCode">The stable reason code.</param>
        /// <param name="reason">The English explanation.</param>
        public void Skip(McpImportCandidateStatusEnum status, string reasonCode, string reason)
        {
            Status = status;
            ReasonCode = reasonCode;
            Reason = reason;
        }

        #endregion
    }
}
