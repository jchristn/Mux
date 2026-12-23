namespace Mux.Core.Agent
{
    using System;
    using Mux.Core.Enums;

    /// <summary>
    /// Event indicating that a proposed tool call was approved for execution.
    /// </summary>
    public class ToolCallApprovedEvent : AgentEvent
    {
        #region Private-Members

        private string _ToolCallId = string.Empty;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="ToolCallApprovedEvent"/> class.
        /// </summary>
        public ToolCallApprovedEvent()
        {
            EventType = AgentEventTypeEnum.ToolCallApproved;
        }

        #endregion

        #region Public-Members

        /// <summary>
        /// The identifier of the approved tool call.
        /// </summary>
        public string ToolCallId
        {
            get => _ToolCallId;
            set => _ToolCallId = value ?? throw new ArgumentNullException(nameof(ToolCallId));
        }

        /// <summary>
        /// The approval rule that approved the call or forced its prompt, as text (for example
        /// <c>#2 allow run_process "dotnet test *" (user)</c>), or null when no rule matched.
        /// </summary>
        public string? MatchedRule { get; set; }

        /// <summary>
        /// The allow rule saved by an "always allow this tool" or "always allow this pattern" answer, as text, or null.
        /// </summary>
        public string? SavedRule { get; set; }

        /// <summary>
        /// Why saving that rule failed, or null. The call was approved regardless.
        /// </summary>
        public string? SaveError { get; set; }

        #endregion
    }
}
