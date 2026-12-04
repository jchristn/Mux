namespace Mux.Core.Startup
{
    using System;
    using System.Collections;

    /// <summary>
    /// What the tray agent does when its menu-bar or tray icon cannot start (for example at login while the macOS
    /// screen is locked, when there is no usable display yet): the REST server and the Mux Cloud tunnel keep running
    /// without the icon, and once a display is usable the agent restarts itself so the icon appears. Under a service
    /// manager that restarts it on failure (launchd with <c>SuccessfulExit=false</c>, systemd with
    /// <c>Restart=on-failure</c>) it exits with <see cref="RelaunchExitCode"/> and lets the manager start it again;
    /// otherwise it starts a new copy of itself first. Thread safe: every member is a pure function.
    /// </summary>
    public static class AgentUiRecovery
    {
        #region Public-Members

        /// <summary>
        /// The exit code that asks the service manager to start the agent again. Non-zero, so launchd and systemd
        /// treat it as a failure and restart; distinct from the generic error code 2.
        /// </summary>
        public const int RelaunchExitCode = 3;

        /// <summary>How often, in seconds, the agent checks for a usable display while it runs without an icon.</summary>
        public const int CheckIntervalSeconds = 10;

        /// <summary>
        /// The least time, in seconds, the agent runs without an icon before restarting when the platform has no
        /// precise display check (Windows and Linux), so a display that never works cannot cause a restart loop.
        /// </summary>
        public const int UncheckedMinimumSeconds = 300;

        #endregion

        #region Public-Methods

        /// <summary>
        /// Whether a service manager that restarts the agent after a failing exit started this process: launchd under
        /// <see cref="StartupRegistrar.Label"/> (it sets <c>XPC_SERVICE_NAME</c>) or systemd (it sets
        /// <c>INVOCATION_ID</c>).
        /// </summary>
        /// <param name="environment">The process environment, as from <see cref="Environment.GetEnvironmentVariables()"/>. Null means none.</param>
        /// <returns>True when exiting with <see cref="RelaunchExitCode"/> brings the agent back.</returns>
        public static bool IsSupervised(IDictionary? environment)
        {
            if (environment == null) return false;
            if (string.Equals(environment["XPC_SERVICE_NAME"] as string, StartupRegistrar.Label, StringComparison.Ordinal)) return true;
            return !string.IsNullOrWhiteSpace(environment["INVOCATION_ID"] as string);
        }

        /// <summary>
        /// Whether the agent, running without an icon, should restart now to bring the icon back.
        /// </summary>
        /// <param name="displayUsable">The platform's display check: true when a display is usable.</param>
        /// <param name="preciseCheck">True when that check is precise (macOS asks CoreVideo for a display link, as the UI does).</param>
        /// <param name="headlessSeconds">How long, in seconds, the agent has run without an icon. Negative counts as 0.</param>
        /// <returns>True to restart.</returns>
        public static bool ShouldRelaunch(bool displayUsable, bool preciseCheck, double headlessSeconds)
        {
            if (!displayUsable) return false;
            if (preciseCheck) return true;
            return Math.Max(0, headlessSeconds) >= UncheckedMinimumSeconds;
        }

        #endregion
    }
}
