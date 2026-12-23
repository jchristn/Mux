namespace Mux.Core.Startup
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.Cloud;
    using Mux.Core.Settings;
    using Mux.Core.Setup;

    /// <summary>
    /// The tray agent's menus and the text they show, independent of the UI toolkit so they can be tested without one.
    /// The agent's App only renders these entries. Thread safe: every member is a pure function.
    /// </summary>
    public static class AgentMenu
    {
        #region Public-Members

        /// <summary>The product name at the start of the tray's version line.</summary>
        public const string ProductName = "Mux";

        #endregion

        #region Public-Methods

        /// <summary>
        /// The tray menu, top to bottom: the version and server lines, the three front ends, Mux Cloud, Settings, the
        /// Help submenu (documentation, changelog, issues, Discord, the data folder, and the agent log), About, and Quit.
        /// </summary>
        /// <param name="serverBaseUrl">The local server's base URL, or null or blank when it is not running.</param>
        /// <param name="cloud">The Mux Cloud status, or null when the tunnel host is off.</param>
        /// <returns>The top-level entries. Never null.</returns>
        public static List<TrayMenuEntry> Tray(string? serverBaseUrl, CloudStatus? cloud)
        {
            return Tray(serverBaseUrl, cloud, null);
        }

        /// <summary>
        /// The tray menu, with an "Update available" item under the version line when <paramref name="update"/> found
        /// a newer release. The item opens the release page; the tray never installs.
        /// </summary>
        /// <param name="serverBaseUrl">The local server's base URL, or null or blank when it is not running.</param>
        /// <param name="cloud">The Mux Cloud status, or null when the tunnel host is off.</param>
        /// <param name="update">The last update check, or null when none was made.</param>
        /// <returns>The top-level entries. Never null.</returns>
        public static List<TrayMenuEntry> Tray(string? serverBaseUrl, CloudStatus? cloud, UpdateCheckResult? update)
        {
            List<TrayMenuEntry> menu = new List<TrayMenuEntry>();
            menu.Add(TrayMenuEntry.Label(VersionLine()));
            string? updateLine = UpdateLine(update);
            if (updateLine != null) menu.Add(TrayMenuEntry.Item(updateLine, TrayCommandEnum.OpenUrl, update!.ReleaseUrl ?? ReleaseFeed.DefaultBaseUrl + "/latest"));
            menu.Add(TrayMenuEntry.Label(ServerLine(serverBaseUrl)));
            menu.Add(TrayMenuEntry.Separator());
            menu.AddRange(Launchers());
            menu.Add(TrayMenuEntry.Separator());
            menu.Add(TrayMenuEntry.Item(CloudHeader(cloud), TrayCommandEnum.MuxCloud));
            menu.Add(TrayMenuEntry.Separator());
            menu.Add(TrayMenuEntry.Item("Settings…", TrayCommandEnum.Settings));
            menu.Add(TrayMenuEntry.Separator());
            menu.Add(Help());
            menu.Add(TrayMenuEntry.Separator());
            menu.Add(TrayMenuEntry.Item("About " + ProductName, TrayCommandEnum.About));
            menu.Add(TrayMenuEntry.Item("Quit " + ProductName, TrayCommandEnum.Quit));
            return menu;
        }

        /// <summary>
        /// The macOS application menu shown while an agent window is open: About, the three front ends, and Help.
        /// </summary>
        /// <returns>The entries. Never null.</returns>
        public static List<TrayMenuEntry> Application()
        {
            List<TrayMenuEntry> menu = new List<TrayMenuEntry>();
            menu.Add(TrayMenuEntry.Item("About " + ProductName, TrayCommandEnum.About));
            menu.Add(TrayMenuEntry.Separator());
            menu.AddRange(Launchers());
            menu.Add(TrayMenuEntry.Separator());
            menu.Add(Help());
            return menu;
        }

        /// <summary>
        /// The Help submenu the tray and the macOS application menu share.
        /// </summary>
        /// <returns>The submenu entry. Never null.</returns>
        public static TrayMenuEntry Help()
        {
            return TrayMenuEntry.Submenu("Help", new[]
            {
                TrayMenuEntry.Item("Documentation", TrayCommandEnum.OpenUrl, ProductLinks.DocumentationUrl),
                TrayMenuEntry.Item("Changelog", TrayCommandEnum.OpenUrl, ProductLinks.ChangelogUrl),
                TrayMenuEntry.Item("Report an Issue…", TrayCommandEnum.OpenUrl, ProductLinks.NewIssueUrl),
                TrayMenuEntry.Item("Join the Discord Server", TrayCommandEnum.OpenUrl, ProductLinks.DiscordUrl),
                TrayMenuEntry.Separator(),
                TrayMenuEntry.Item("Open Data Folder", TrayCommandEnum.OpenDataFolder),
                TrayMenuEntry.Item("Open Agent Log", TrayCommandEnum.OpenAgentLog)
            });
        }

        /// <summary>
        /// The tray's update item, for example <c>Update available: Mux 3.1.1…</c>, or null when there is no newer release.
        /// </summary>
        /// <param name="update">The last update check, or null.</param>
        /// <returns>The item text, or null.</returns>
        public static string? UpdateLine(UpdateCheckResult? update)
        {
            if (update == null || !update.UpdateAvailable || string.IsNullOrEmpty(update.LatestVersion)) return null;
            return "Update available: " + ProductName + " " + update.LatestVersion + "…";
        }

        /// <summary>
        /// The tray menu's first, disabled line: the product name and the running version, for example
        /// <c>Mux 3.0.0</c>.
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

        /// <summary>
        /// The tray menu's second, disabled line: where the local server listens, for example
        /// <c>Server: 127.0.0.1:8710</c>, or <c>Server: not running</c>.
        /// </summary>
        /// <param name="baseUrl">The server's base URL, or null or blank when it is not running.</param>
        /// <returns>The server line. Never null.</returns>
        public static string ServerLine(string? baseUrl)
        {
            if (String.IsNullOrWhiteSpace(baseUrl)) return "Server: not running";
            if (Uri.TryCreate(baseUrl.Trim(), UriKind.Absolute, out Uri? uri)) return "Server: " + uri.Authority;
            return "Server: " + baseUrl.Trim();
        }

        /// <summary>
        /// The Mux Cloud item's text, using the state names every surface shows.
        /// </summary>
        /// <param name="status">The status, or null when the tunnel host is off.</param>
        /// <returns>The header. Never null.</returns>
        public static string CloudHeader(CloudStatus? status)
        {
            if (status == null) return "Mux Cloud: Off";
            if (status.StateKey == CloudStateKeys.NotSignedIn) return "Connect to Mux Cloud…";
            bool named = status.State == CloudStateEnum.Connected && !String.IsNullOrEmpty(status.MachineName);
            return "Mux Cloud: " + status.StateLabel + (named ? " (" + status.MachineName + ")" : String.Empty);
        }

        #endregion

        #region Private-Methods

        private static List<TrayMenuEntry> Launchers()
        {
            return new List<TrayMenuEntry>
            {
                TrayMenuEntry.Item("Open Dashboard", TrayCommandEnum.OpenDashboard),
                TrayMenuEntry.Item("Open Terminal", TrayCommandEnum.OpenTerminal),
                TrayMenuEntry.Item("Open Desktop", TrayCommandEnum.OpenDesktop)
            };
        }

        #endregion
    }
}
