namespace Mux.Server.Models
{
    using Mux.Core.Models;

    /// <summary>
    /// An approval prompt streamed to the dashboard when a web chat run proposes a tool that requires
    /// approval (only when the server was started with interactive web tools enabled). The browser answers
    /// by POSTing a <see cref="ChatApproveRequest"/> to <c>/v3.0/api/chat/approve</c>.
    /// </summary>
    public class ChatApprovalRequest
    {
        /// <summary>Visible client approval countdown in seconds; zero disables.</summary>
        public int ToolAutoApproveSeconds { get; set; }

        /// <summary>The run id correlating this prompt with its decision.</summary>
        public string RunId { get; set; } = string.Empty;

        /// <summary>The proposed tool call's id.</summary>
        public string ToolCallId { get; set; } = string.Empty;

        /// <summary>The proposed tool name.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>The proposed tool's raw JSON arguments.</summary>
        public string Arguments { get; set; } = string.Empty;
    }
}
