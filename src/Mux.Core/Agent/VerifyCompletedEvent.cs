namespace Mux.Core.Agent
{
    using Mux.Core.Enums;

    /// <summary>
    /// The verify command finished. <see cref="Outcome"/> says whether it passed, was handed back to the model to fix,
    /// hit the attempt limit, or failed with hand-back turned off.
    /// </summary>
    public class VerifyCompletedEvent : AgentEvent
    {
        #region Public-Members

        /// <summary>The command passed (exit code 0).</summary>
        public const string OutcomePassed = "passed";

        /// <summary>The command failed and its output was handed back to the model.</summary>
        public const string OutcomeHandedBack = "handed_back";

        /// <summary>The command failed and the hand-back limit for the run was already used.</summary>
        public const string OutcomeLimitReached = "limit_reached";

        /// <summary>The command failed and hand-back is turned off (<c>maxAttempts</c> is 0).</summary>
        public const string OutcomeReported = "reported";

        /// <summary>The command line that ran. Never null.</summary>
        public string Command { get; set; } = string.Empty;

        /// <summary>Which run of the command this was in the current run, starting at 1.</summary>
        public int Attempt { get; set; }

        /// <summary>True when the command exited 0 within its timeout.</summary>
        public bool Passed { get; set; }

        /// <summary>The exit code, or -1 when it timed out or could not start.</summary>
        public int ExitCode { get; set; }

        /// <summary>True when the command was killed at its timeout.</summary>
        public bool TimedOut { get; set; }

        /// <summary>How long the command ran, in milliseconds.</summary>
        public long DurationMs { get; set; }

        /// <summary>The trimmed tail of the command's output. Never null.</summary>
        public string Output { get; set; } = string.Empty;

        /// <summary>One of the <c>Outcome*</c> constants.</summary>
        public string Outcome { get; set; } = OutcomePassed;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="VerifyCompletedEvent"/> class.
        /// </summary>
        public VerifyCompletedEvent()
        {
            EventType = AgentEventTypeEnum.VerifyCompleted;
        }

        #endregion
    }
}
