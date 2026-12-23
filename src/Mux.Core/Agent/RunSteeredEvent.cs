namespace Mux.Core.Agent
{
    using System;
    using Mux.Core.Enums;

    /// <summary>
    /// A message the user sent into the running turn was added to the conversation as a user message, before
    /// the next model call.
    /// </summary>
    public class RunSteeredEvent : AgentEvent
    {
        #region Public-Members

        /// <summary>The steering message id (<c>str_...</c>). Never null.</summary>
        public string SteeringId { get; set; } = string.Empty;

        /// <summary>The message text as the model receives it. Never null.</summary>
        public string Text { get; set; } = string.Empty;

        /// <summary>Where the message came from: <c>tui</c>, <c>desktop</c>, <c>rest</c>, <c>websocket</c>, or <c>unknown</c>. Never null.</summary>
        public string Source { get; set; } = string.Empty;

        /// <summary>The iteration (1-based) whose model call first sees the message.</summary>
        public int Iteration { get; set; }

        /// <summary>When the inbox accepted the message, in UTC.</summary>
        public DateTime ReceivedUtc { get; set; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="RunSteeredEvent"/> class.
        /// </summary>
        public RunSteeredEvent()
        {
            EventType = AgentEventTypeEnum.RunSteered;
        }

        #endregion
    }
}
