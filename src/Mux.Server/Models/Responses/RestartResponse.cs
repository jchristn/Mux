namespace Mux.Server.Models
{
    using System.Collections.Generic;
    using System.Text.Json.Serialization;

    /// <summary>
    /// Response of <c>POST /v3.0/api/restart</c> (202): the restart was accepted and follows shortly.
    /// </summary>
    public class RestartResponse
    {
        /// <summary>Always true on 202.</summary>
        [JsonPropertyName("accepted")]
        public bool Accepted { get; set; } = true;

        /// <summary>The saved changes the restart applies.</summary>
        [JsonPropertyName("pendingRestart")]
        public List<string> PendingRestart { get; set; } = new List<string>();
    }
}
