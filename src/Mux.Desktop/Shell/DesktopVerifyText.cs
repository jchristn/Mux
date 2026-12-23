namespace Mux.Desktop.Shell
{
    using System;
    using System.Globalization;
    using Mux.Core.Agent;
    using Mux.Desktop.I18n;

    /// <summary>
    /// The localized transcript notice the desktop app shows for a verify result, chosen by its outcome.
    /// <para>Thread safety: stateless; safe to call concurrently.</para>
    /// </summary>
    public static class DesktopVerifyText
    {
        #region Public-Methods

        /// <summary>
        /// The notice text for a verify result.
        /// </summary>
        /// <param name="completed">The event. Required.</param>
        /// <returns>The localized text.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="completed"/> is null.</exception>
        public static string Completed(VerifyCompletedEvent completed)
        {
            ArgumentNullException.ThrowIfNull(completed);
            switch (completed.Outcome)
            {
                case VerifyCompletedEvent.OutcomePassed:
                    return string.Format(CultureInfo.CurrentCulture, Localizer.T("main.verifyPassed"), completed.Command, completed.DurationMs);
                case VerifyCompletedEvent.OutcomeHandedBack:
                    return string.Format(CultureInfo.CurrentCulture, Localizer.T("main.verifyHandedBack"), completed.ExitCode);
                case VerifyCompletedEvent.OutcomeLimitReached:
                    return string.Format(CultureInfo.CurrentCulture, Localizer.T("main.verifyLimitReached"), completed.ExitCode);
                default:
                    return string.Format(CultureInfo.CurrentCulture, Localizer.T("main.verifyReported"), completed.ExitCode);
            }
        }

        #endregion
    }
}
