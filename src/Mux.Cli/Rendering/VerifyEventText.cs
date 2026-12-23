namespace Mux.Cli.Rendering
{
    using System;
    using Mux.Core.Agent;
    using Mux.Localization;

    /// <summary>
    /// The one-line, localized text the terminal surfaces (the TUI transcript, interactive text mode, and
    /// <c>mux print</c> text output) show for verify events.
    /// <para>Thread safety: stateless; safe to call concurrently.</para>
    /// </summary>
    public static class VerifyEventText
    {
        #region Public-Methods

        /// <summary>
        /// The line for a verify start.
        /// </summary>
        /// <param name="started">The event. Required.</param>
        /// <returns>The localized line.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="started"/> is null.</exception>
        public static string Started(VerifyStartedEvent started)
        {
            ArgumentNullException.ThrowIfNull(started);
            return Loc.T("tui.events.verifyStarted", started.Command, started.Attempt);
        }

        /// <summary>
        /// The line for a verify result, chosen by its outcome.
        /// </summary>
        /// <param name="completed">The event. Required.</param>
        /// <returns>The localized line.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="completed"/> is null.</exception>
        public static string Completed(VerifyCompletedEvent completed)
        {
            ArgumentNullException.ThrowIfNull(completed);
            switch (completed.Outcome)
            {
                case VerifyCompletedEvent.OutcomePassed:
                    return Loc.T("tui.events.verifyPassed", completed.Command, completed.DurationMs);
                case VerifyCompletedEvent.OutcomeHandedBack:
                    return Loc.T("tui.events.verifyHandedBack", completed.ExitCode);
                case VerifyCompletedEvent.OutcomeLimitReached:
                    return Loc.T("tui.events.verifyLimitReached", completed.ExitCode);
                default:
                    return Loc.T("tui.events.verifyReported", completed.ExitCode);
            }
        }

        #endregion
    }
}
