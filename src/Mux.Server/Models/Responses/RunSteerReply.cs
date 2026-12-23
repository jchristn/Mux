namespace Mux.Server.Models
{
    using System;

    /// <summary>
    /// Response of <c>POST /v3.0/api/runs/{runId}/steer</c> (202), and one entry of a <c>steering_undelivered</c>
    /// event: a steering message the run accepted.
    /// </summary>
    public class RunSteerReply
    {
        /// <summary>The run id.</summary>
        public string RunId { get; set; } = string.Empty;

        /// <summary>The steering message id (<c>str_...</c>); the matching <c>run_steered</c> event carries it.</summary>
        public string SteeringId { get; set; } = string.Empty;

        /// <summary>The message text, trimmed.</summary>
        public string Text { get; set; } = string.Empty;

        /// <summary>How many messages wait for delivery, including this one.</summary>
        public int Pending { get; set; }

        /// <summary>When the run accepted the message, in UTC.</summary>
        public DateTime ReceivedUtc { get; set; }
    }
}
