namespace Mux.Server.Models
{
    using System.Collections.Generic;
    using System.Text.Json.Serialization;

    /// <summary>
    /// Response of <c>PATCH /v3.0/api/settings</c>: what changed, which changes wait for a restart, and every field after
    /// the change.
    /// </summary>
    public class SettingsUpdateResponse : SettingsFieldsResponse
    {
        /// <summary>The paths that changed (empty when the body matched the saved values).</summary>
        [JsonPropertyName("changed")]
        public List<string> Changed { get; set; } = new List<string>();

        /// <summary>The changed paths that apply only after a restart.</summary>
        [JsonPropertyName("restartRequired")]
        public List<string> RestartRequired { get; set; } = new List<string>();
    }
}
