namespace Mux.Server.Models
{
    using System.Collections.Generic;

    /// <summary>
    /// A pending <c>ask_user</c> question on a run, carried by the run summary and run-state replies so a client that
    /// arrives late (for example an approvals inbox) can show and answer it.
    /// </summary>
    public class RunQuestionDto
    {
        /// <summary>The question id for <c>POST /v3.0/api/runs/{runId}/questions/{questionId}/answer</c>. Never null.</summary>
        public string QuestionId { get; set; } = string.Empty;

        /// <summary>The question text. Never null.</summary>
        public string Question { get; set; } = string.Empty;

        /// <summary>The question kind: <c>choice</c> (2 to 4 options) or <c>confirm</c> (options <c>Yes</c> and <c>No</c>). Never null.</summary>
        public string Kind { get; set; } = "choice";

        /// <summary>The options, in order. Never null.</summary>
        public List<RunQuestionOptionDto> Options { get; set; } = new List<RunQuestionOptionDto>();

        /// <summary>Whether several options may be chosen (always false for <c>confirm</c>).</summary>
        public bool MultiSelect { get; set; }
    }
}
