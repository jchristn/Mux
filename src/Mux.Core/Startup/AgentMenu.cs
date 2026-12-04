namespace Mux.Core.Startup
{
    using System;
    using Mux.Core.Settings;

    /// <summary>
    /// Text the tray agent's menu shows that does not depend on the UI toolkit, so it can be tested without one.
    /// Thread safe: every member is a pure function.
    /// </summary>
    public static class AgentMenu
    {
        #region Public-Members

        /// <summary>The product name at the start of the tray's version line.</summary>
        public const string ProductName = "mux agent";

        #endregion

        #region Public-Methods

        /// <summary>
        /// The tray menu's first, disabled line: the product name and the running version, for example
        /// <c>mux agent 3.0.0</c>.
        /// </summary>
        /// <returns>The version line. Never null.</returns>
        public static string VersionLine()
        {
            return VersionLine(Defaults.ProductVersion);
        }

        /// <summary>
        /// The tray menu's version line for a given version.
        /// </summary>
        /// <param name="version">The version; null or blank gives the product name alone.</param>
        /// <returns>The version line. Never null.</returns>
        public static string VersionLine(string? version)
        {
            return String.IsNullOrWhiteSpace(version) ? ProductName : ProductName + " " + version.Trim();
        }

        #endregion
    }
}
