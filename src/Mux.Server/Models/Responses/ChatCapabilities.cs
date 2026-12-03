namespace Mux.Server.Models
{
    /// <summary>
    /// What the calling client may do about tool approvals in a dashboard chat run.
    /// </summary>
    public class ChatCapabilities
    {
        /// <summary>Whether tool calls that need approval prompt this caller (rather than being denied).</summary>
        public bool ToolApprovals { get; set; }

        /// <summary>Whether this caller may ask runs to auto-approve tools (<see cref="ChatRequest.AutoApproveTools"/>).</summary>
        public bool AutoApproveTools { get; set; }

        /// <summary>Whether the request came through the Mux Cloud relay.</summary>
        public bool Relayed { get; set; }

        /// <summary>
        /// Why approvals are unavailable, when they are: <c>remote_approval_off</c> (relayed and
        /// <c>cloud.allowRemoteToolApproval</c> is false) or <c>read_only</c> (the hub runs without interactive
        /// approvals). Empty when available.
        /// </summary>
        public string Reason { get; set; } = string.Empty;
    }
}
