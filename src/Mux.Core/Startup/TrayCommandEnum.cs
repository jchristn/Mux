namespace Mux.Core.Startup
{
    /// <summary>
    /// What a tray agent menu entry does when clicked.
    /// </summary>
    public enum TrayCommandEnum
    {
        /// <summary>Nothing: labels, separators, and submenus.</summary>
        None,

        /// <summary>Open the web dashboard.</summary>
        OpenDashboard,

        /// <summary>Open the mux terminal in a new terminal window.</summary>
        OpenTerminal,

        /// <summary>Open the desktop app.</summary>
        OpenDesktop,

        /// <summary>Sign in to Mux Cloud when signed out, or open Mux Cloud when connected.</summary>
        MuxCloud,

        /// <summary>Open the dashboard's Settings view.</summary>
        Settings,

        /// <summary>Open a web page. The entry's argument is the URL.</summary>
        OpenUrl,

        /// <summary>Open the mux configuration folder.</summary>
        OpenDataFolder,

        /// <summary>Open the tray agent's log file.</summary>
        OpenAgentLog,

        /// <summary>Show the About window.</summary>
        About,

        /// <summary>Stop the server and quit the tray agent.</summary>
        Quit
    }
}
