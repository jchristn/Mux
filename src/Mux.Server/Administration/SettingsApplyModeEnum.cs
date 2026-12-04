namespace Mux.Server.Administration
{
    /// <summary>
    /// When a saved change to a setting takes effect.
    /// </summary>
    public enum SettingsApplyModeEnum
    {
        /// <summary>At once: the setting is read on each use.</summary>
        Live = 0,

        /// <summary>After the server (or the process hosting it) restarts.</summary>
        Restart = 1
    }
}
