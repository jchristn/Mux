namespace Mux.Server.Models
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// A summary row for a tracked run, returned by <c>GET /v3.0/api/runs</c>.
    /// </summary>
    public class RunSummaryDto
    {
        /// <summary>The run correlation id.</summary>
        public string RunId { get; set; } = string.Empty;

        /// <summary>The session id the run belongs to (may be empty).</summary>
        public string SessionId { get; set; } = string.Empty;

        /// <summary>The endpoint the run targets.</summary>
        public string EndpointName { get; set; } = string.Empty;

        /// <summary>The model the run targets.</summary>
        public string Model { get; set; } = string.Empty;

        /// <summary>Lifecycle status: running, awaiting_approval, completed, failed, or canceled.</summary>
        public string Status { get; set; } = string.Empty;

        /// <summary>Whether the run has reached a terminal status.</summary>
        public bool IsTerminal { get; set; }

        /// <summary>When the run started (UTC).</summary>
        public DateTime StartedUtc { get; set; }

        /// <summary>When the run reached a terminal status (UTC), or null while running.</summary>
        public DateTime? CompletedUtc { get; set; }

        /// <summary>Tool approvals waiting for a decision.</summary>
        public int PendingApprovalCount { get; set; }

        /// <summary><c>ask_user</c> questions waiting for an answer.</summary>
        public int PendingQuestionCount { get; set; }

        /// <summary>The pending <c>ask_user</c> questions, oldest first, each with its kind and options. Never null.</summary>
        public List<RunQuestionDto> PendingQuestions { get; set; } = new List<RunQuestionDto>();
    }
}
