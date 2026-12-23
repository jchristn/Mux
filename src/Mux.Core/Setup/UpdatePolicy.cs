namespace Mux.Core.Setup
{
    using System;
    using Mux.Core.Models;

    /// <summary>
    /// Decides whether mux may look for updates in the background. <c>MUX_NO_UPDATE</c> (1, true, or yes) always
    /// wins; then <c>update.autoCheck</c>: <c>off</c> never, <c>on</c> always, and <c>auto</c> only for installs the
    /// one-line installer made. Checks the user asks for (<c>mux update --check</c>, Check for Updates) always run.
    /// <para>Thread safety: stateless; safe to call concurrently.</para>
    /// </summary>
    public static class UpdatePolicy
    {
        #region Public-Members

        /// <summary>The environment variable that turns background checks off.</summary>
        public const string NoUpdateVariable = "MUX_NO_UPDATE";

        /// <summary>How often a background check runs: once a day.</summary>
        public static readonly TimeSpan CheckInterval = TimeSpan.FromHours(24);

        #endregion

        #region Public-Methods

        /// <summary>
        /// True when <c>MUX_NO_UPDATE</c> is set to 1, true, or yes.
        /// </summary>
        /// <param name="getEnvironment">Reads an environment variable. Required.</param>
        /// <returns>True when background checks are turned off by the environment.</returns>
        public static bool DisabledByEnvironment(Func<string, string?> getEnvironment)
        {
            ArgumentNullException.ThrowIfNull(getEnvironment);
            string value = (getEnvironment(NoUpdateVariable) ?? string.Empty).Trim().ToLowerInvariant();
            return value == "1" || value == "true" || value == "yes";
        }

        /// <summary>
        /// True when a background check may run.
        /// </summary>
        /// <param name="settings">The update settings; null counts as the defaults.</param>
        /// <param name="install">The detected install. Required.</param>
        /// <param name="getEnvironment">Reads an environment variable. Required.</param>
        /// <returns>True when allowed.</returns>
        public static bool AllowsBackgroundCheck(UpdateSettings? settings, InstallInfo install, Func<string, string?> getEnvironment)
        {
            ArgumentNullException.ThrowIfNull(install);
            if (DisabledByEnvironment(getEnvironment)) return false;
            string mode = (settings ?? new UpdateSettings()).AutoCheck;
            if (mode == UpdateSettings.AutoCheckOff) return false;
            if (mode == UpdateSettings.AutoCheckOn) return true;
            return install.Method == InstallMethodEnum.InstallScript;
        }

        #endregion
    }
}
