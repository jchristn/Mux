namespace Mux.Server.Models
{
    /// <summary>
    /// One option of a pending <c>ask_user</c> question, projected for the run routes.
    /// </summary>
    public class RunQuestionOptionDto
    {
        /// <summary>The option label, sent back verbatim as the answer (<c>Yes</c> or <c>No</c> for a confirm question). Never null.</summary>
        public string Label { get; set; } = string.Empty;

        /// <summary>What choosing the option means, or empty. Never null.</summary>
        public string Description { get; set; } = string.Empty;
    }
}
