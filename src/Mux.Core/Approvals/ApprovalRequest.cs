namespace Mux.Core.Approvals
{
    using System;
    using Mux.Core.Tools;

    /// <summary>
    /// Describes a single tool call awaiting approval, carrying the context an escalation UI needs to
    /// present the request and the classification the router uses to decide whether to auto-approve.
    /// </summary>
    public class ApprovalRequest
    {
        #region Private-Members

        private string _JobId = "primary";
        private string _ToolCallId = string.Empty;
        private string _ToolName = string.Empty;
        private string _ArgumentsSummary = string.Empty;

        #endregion

        #region Public-Members

        /// <summary>
        /// The id of the job requesting approval.
        /// </summary>
        public string JobId
        {
            get => _JobId;
            set => _JobId = string.IsNullOrEmpty(value) ? "primary" : value;
        }

        /// <summary>
        /// The unique identifier of the tool call.
        /// </summary>
        public string ToolCallId
        {
            get => _ToolCallId;
            set => _ToolCallId = value ?? string.Empty;
        }

        /// <summary>
        /// The name of the tool being called.
        /// </summary>
        public string ToolName
        {
            get => _ToolName;
            set => _ToolName = value ?? string.Empty;
        }

        /// <summary>
        /// A summary of the tool's arguments for display (typically the raw arguments JSON).
        /// </summary>
        public string ArgumentsSummary
        {
            get => _ArgumentsSummary;
            set => _ArgumentsSummary = value ?? string.Empty;
        }

        /// <summary>
        /// An optional human-readable diff to show for edit-style tools; null when not applicable.
        /// </summary>
        public string? Diff { get; set; }

        /// <summary>
        /// The mutation classification of the tool, used by the AutoSafe policy to auto-approve
        /// read-only tools and escalate mutating ones.
        /// </summary>
        public ToolMutationKind MutationKind { get; set; } = ToolMutationKind.Mutating;

        /// <summary>
        /// The canonical subject approval rules matched for this call (the command line, relative path, host, and so
        /// on). Set by the router before any prompt; empty until then. Never null.
        /// </summary>
        public string Subject { get; set; } = string.Empty;

        /// <summary>
        /// The pattern a prompt offers for "always allow this pattern", or null when the tool has none. Set by the
        /// router before any prompt.
        /// </summary>
        public string? SuggestedPattern { get; set; }

        /// <summary>
        /// The pattern the user chose for <see cref="ApprovalDecision.AlwaysPatternSaved"/>, or null to use
        /// <see cref="SuggestedPattern"/>. Set by the prompt's answer.
        /// </summary>
        public string? ChosenPattern { get; set; }

        /// <summary>
        /// The approval rule that decided or forced a prompt for this call, as text (for example
        /// <c>#2 allow run_process "dotnet test *" (user)</c>), or null when no rule matched. Set by the router.
        /// </summary>
        public string? MatchedRule { get; set; }

        /// <summary>
        /// Why a deny rule refused the call, or null when no rule refused it. Set by the router.
        /// </summary>
        public string? RuleDenyMessage { get; set; }

        /// <summary>
        /// The rule saved by an "always allow" answer, as text, or null when none was saved. Set by the router.
        /// </summary>
        public string? SavedRule { get; set; }

        /// <summary>
        /// Why saving an "always allow" rule failed, or null. The call is still approved. Set by the router.
        /// </summary>
        public string? SaveError { get; set; }

        #endregion
    }
}
