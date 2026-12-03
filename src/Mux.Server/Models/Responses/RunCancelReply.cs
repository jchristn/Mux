namespace Mux.Server.Models
{
    /// <summary>
    /// The reply to a successful cancel request.
    /// </summary>
    public class RunCancelReply
    {
        /// <summary>Always true on success.</summary>
        public bool Ok { get; set; }

        /// <summary>The run id that was canceled.</summary>
        public string RunId { get; set; } = string.Empty;

        /// <summary>The resulting status ("canceled").</summary>
        public string Status { get; set; } = string.Empty;
    }
}
