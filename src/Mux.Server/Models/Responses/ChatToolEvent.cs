namespace Mux.Server.Models
{
    /// <summary>
    /// A tool-call lifecycle event streamed to the dashboard chat: the call's id and name and its status
    /// ("running", "ok", or "fail"), plus elapsed time when completed.
    /// </summary>
    public class ChatToolEvent
    {
        /// <summary>The tool-call id (correlates running → completed).</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>The tool name.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>"running", "ok", or "fail".</summary>
        public string Status { get; set; } = string.Empty;

        /// <summary>Elapsed execution time in milliseconds (0 until completed).</summary>
        public long ElapsedMs { get; set; }

        /// <summary>The tool-call arguments as raw JSON text (on the "running" event).</summary>
        public string? Arguments { get; set; }

        /// <summary>The tool result text, truncated to <see cref="MaxResultChars"/> (on the completed event).</summary>
        public string? Result { get; set; }

        /// <summary>Whether <see cref="Result"/> was truncated.</summary>
        public bool ResultTruncated { get; set; }

        /// <summary>The most result text a tool event carries, matching the desktop tool card.</summary>
        public const int MaxResultChars = 8000;
    }
}
