namespace Mux.Core.Agent
{
    using System.Collections.Generic;

    /// <summary>
    /// What the stop hooks decided when the model finished: the events to emit, and the message to add as a new user
    /// turn when a hook asked the model to continue.
    /// <para>Thread safety: not thread-safe; owned by one run.</para>
    /// </summary>
    public sealed class StopHookDecision
    {
        #region Public-Members

        /// <summary>The events to emit, in order. Never null.</summary>
        public List<AgentEvent> Events { get; } = new List<AgentEvent>();

        /// <summary>The user message to add so the model keeps going, or null when the run should end.</summary>
        public string? ContinueMessage { get; set; }

        #endregion
    }
}
