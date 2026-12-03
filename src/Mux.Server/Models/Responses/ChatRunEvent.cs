namespace Mux.Server.Models
{
    /// <summary>
    /// The first event streamed on a chat run, announcing the run and session ids so the client can address
    /// the run (for example to cancel it via <c>POST /v3.0/api/runs/{runId}/cancel</c> or to subscribe over
    /// the WebSocket bridge).
    /// </summary>
    public class ChatRunEvent
    {
        /// <summary>The run correlation id.</summary>
        public string RunId { get; set; } = string.Empty;

        /// <summary>The session id the run belongs to.</summary>
        public string SessionId { get; set; } = string.Empty;
    }
}
