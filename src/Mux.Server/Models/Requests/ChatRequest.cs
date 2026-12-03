namespace Mux.Server.Models
{
    using System.Collections.Generic;
    using Mux.Core.Models;

    /// <summary>
    /// A dashboard chat request: run a plain (tool-free) completion against a configured endpoint.
    /// </summary>
    public class ChatRequest
    {
        /// <summary>Configured endpoint name to run against.</summary>
        public string Endpoint { get; set; } = string.Empty;

        /// <summary>Optional conversation/session id, used to tag usage telemetry per conversation.</summary>
        public string? Id { get; set; }

        /// <summary>
        /// Optional working directory the run's tools resolve paths against. When set it must exist. When
        /// omitted, the run resolves against the persisted session's working directory, then the server's
        /// current directory. Lets an editor or automation run mux in a specific workspace.
        /// </summary>
        public string? WorkingDirectory { get; set; }

        /// <summary>Conversation so far (including the new user turn).</summary>
        public List<ChatMessageDto> Messages { get; set; } = new List<ChatMessageDto>();

        /// <summary>
        /// When true the turn runs in plan mode: read-only tools only, ending with the model presenting a plan
        /// through <c>exit_plan</c>, which is streamed as a <c>plan</c> event. Nothing is executed.
        /// </summary>
        public bool PlanMode { get; set; }

        /// <summary>
        /// When true, tool calls that would otherwise raise an approval prompt run without asking. Honored only
        /// when this caller could approve tools interactively anyway (see <c>GET /v3.0/api/chat/capabilities</c>):
        /// a request relayed through Mux Cloud while <c>cloud.allowRemoteToolApproval</c> is false, or a hub with
        /// no interactive approvals, ignores it and keeps denying those tools.
        /// </summary>
        public bool AutoApproveTools { get; set; }

        /// <summary>
        /// When true, the client can answer the model's <c>ask_user</c> questions: the run streams an <c>ask_user</c>
        /// event and waits for <c>POST /v3.0/api/chat/answer</c> (or an <c>answer</c> WebSocket frame). When false (the
        /// default, for clients that predate questions), the model is told no user is available and picks a default.
        /// </summary>
        public bool AskUser { get; set; }
    }
}
