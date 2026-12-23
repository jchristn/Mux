namespace Test.Shared.Suites.Steering
{
    using System.Collections.Generic;
    using Mux.Core.Agent;
    using Mux.Core.Models;

    /// <summary>
    /// What a test agent run produced: its events and its final conversation.
    /// </summary>
    public sealed class RunOutcome
    {
        #region Public-Members

        /// <summary>The events, in order.</summary>
        public List<AgentEvent> Events { get; }

        /// <summary>The run's final conversation.</summary>
        public List<ConversationMessage> Conversation { get; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="events">The events. Null becomes empty.</param>
        /// <param name="conversation">The final conversation. Null becomes empty.</param>
        public RunOutcome(List<AgentEvent>? events, List<ConversationMessage>? conversation)
        {
            Events = events ?? new List<AgentEvent>();
            Conversation = conversation ?? new List<ConversationMessage>();
        }

        #endregion
    }
}
