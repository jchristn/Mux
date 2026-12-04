namespace Mux.Server.Models
{
    /// <summary>
    /// Response of <c>POST /v3.0/api/runs/{runId}/questions/{questionId}/answer</c> and
    /// <c>POST /v3.0/api/runs/{runId}/approvals/{toolCallId}</c>: the prompt that was resolved.
    /// </summary>
    public class RunPromptReply
    {
        /// <summary>The run id.</summary>
        public string RunId { get; set; } = string.Empty;

        /// <summary>The question id, for an answer; null for an approval.</summary>
        public string? QuestionId { get; set; }

        /// <summary>The tool call id, for an approval; null for an answer.</summary>
        public string? ToolCallId { get; set; }

        /// <summary>The recorded decision for an approval (<c>y</c>, <c>n</c>, or <c>always</c>); null for an answer.</summary>
        public string? Decision { get; set; }

        /// <summary>Always true: an unknown or already-resolved prompt answers 404 instead.</summary>
        public bool Accepted { get; set; } = true;
    }
}
