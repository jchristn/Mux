namespace Mux.Server.Models
{
    using System.Collections.Generic;
    using System.Text.Json.Serialization;

    /// <summary>
    /// Response of <c>GET /v3.0/api/settings/fields</c>: every administrable setting, plus whether this host can restart
    /// the server and which saved changes wait for a restart.
    /// </summary>
    public class SettingsFieldsResponse
    {
        /// <summary>Every field, section by section.</summary>
        [JsonPropertyName("fields")]
        public List<SettingsFieldInfo> Fields { get; set; } = new List<SettingsFieldInfo>();

        /// <summary>Whether <c>POST /v3.0/api/restart</c> can restart this server.</summary>
        [JsonPropertyName("restartAvailable")]
        public bool RestartAvailable { get; set; }

        /// <summary>Paths saved since the server started that apply only after a restart.</summary>
        [JsonPropertyName("pendingRestart")]
        public List<string> PendingRestart { get; set; } = new List<string>();
    }
}
