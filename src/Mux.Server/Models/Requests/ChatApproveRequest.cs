namespace Mux.Server.Models
{
    /// <summary>
    /// A decision answering a <see cref="ChatApprovalRequest"/>: approve once, approve always, or deny.
    /// </summary>
    public class ChatApproveRequest
    {
        /// <summary>The run id from the prompt.</summary>
        public string RunId { get; set; } = string.Empty;

        /// <summary>The tool-call id from the prompt.</summary>
        public string ToolCallId { get; set; } = string.Empty;

        /// <summary>The decision: "y" (approve), "always" (approve and remember), or "n" (deny).</summary>
        public string Decision { get; set; } = "n";
    }
}
