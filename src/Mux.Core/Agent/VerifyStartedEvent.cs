namespace Mux.Core.Agent
{
    using Mux.Core.Enums;

    /// <summary>
    /// The verify command started after a run that changed files.
    /// </summary>
    public class VerifyStartedEvent : AgentEvent
    {
        #region Public-Members

        /// <summary>The command line being run. Never null.</summary>
        public string Command { get; set; } = string.Empty;

        /// <summary>Which run of the command this is in the current run, starting at 1.</summary>
        public int Attempt { get; set; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="VerifyStartedEvent"/> class.
        /// </summary>
        public VerifyStartedEvent()
        {
            EventType = AgentEventTypeEnum.VerifyStarted;
        }

        #endregion
    }
}
