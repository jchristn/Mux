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

        /// <summary>The decision: "y" (approve), "always" (approve for the rest of the run), "always-tool" or
        /// "always-pattern[:glob]" (approve and save an allow rule to settings.json), or "n" (deny). Anything else denies.</summary>
        public string Decision { get; set; } = "n";
    }
}
