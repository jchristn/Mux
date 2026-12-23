namespace Mux.Core.McpImport
{
    using System.Text.Json.Serialization;

    /// <summary>
    /// A literal secret found in an imported server. Without the user's consent the value is not copied: mux stores
    /// <see cref="Reference"/> in its place so the server works once that environment variable is set. The secret value
    /// itself is never part of this object.
    /// </summary>
    public sealed class McpImportSecret
    {
        #region Public-Members

        /// <summary>
        /// Where the secret was: <c>env</c> for an environment variable or <c>header</c> for an HTTP header.
        /// </summary>
        [JsonPropertyName("field")]
        public string Field { get; set; } = "env";

        /// <summary>
        /// The environment variable or header name.
        /// </summary>
        [JsonPropertyName("key")]
        public string Key { get; set; } = string.Empty;

        /// <summary>
        /// The reference mux stores instead of the value, for example <c>${GITHUB_TOKEN}</c>.
        /// </summary>
        [JsonPropertyName("reference")]
        public string Reference { get; set; } = string.Empty;

        #endregion
    }
}
