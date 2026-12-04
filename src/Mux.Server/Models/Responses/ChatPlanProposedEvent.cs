namespace Mux.Server.Models
{
    using System.Collections.Generic;

    /// <summary>
    /// Payload of the <c>plan_proposed</c> chat stream event: the plan a plan-mode run presented with
    /// <c>exit_plan</c>, for the client to show and approve (an approval is a follow-up turn without plan mode).
    /// </summary>
    public class ChatPlanProposedEvent
    {
        /// <summary>The plan in Markdown.</summary>
        public string Plan { get; set; } = string.Empty;

        /// <summary>The plan's steps, in order.</summary>
        public List<string> Steps { get; set; } = new List<string>();

        /// <summary>The plan rendered as plain text.</summary>
        public string Text { get; set; } = string.Empty;

        /// <summary>The prompt that carries out the plan when the user approves it.</summary>
        public string ExecutionPrompt { get; set; } = string.Empty;
    }
}
