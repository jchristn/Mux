namespace Mux.Server.Models
{
    using System.Collections.Generic;

    /// <summary>
    /// <c>steering_undelivered</c>: messages sent into the run with <c>POST /v3.0/api/runs/{runId}/steer</c> that
    /// the run ended before delivering (it was canceled, failed, or reached its iteration limit). The client sends
    /// them as new prompts, in order, so nothing the user typed is lost.
    /// </summary>
    public class ChatSteeringUndeliveredEvent
    {
        /// <summary>The run correlation id.</summary>
        public string RunId { get; set; } = string.Empty;

        /// <summary>The undelivered messages, oldest first. Never null.</summary>
        public List<RunSteerReply> Messages { get; set; } = new List<RunSteerReply>();
    }
}
