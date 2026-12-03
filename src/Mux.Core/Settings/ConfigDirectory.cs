namespace Mux.Core.Settings
{
    using System;
    using System.IO;
    using System.Threading;

    /// <summary>
    /// Resolves the mux configuration directory: an override pushed for the current async flow, else the
    /// <c>MUX_CONFIG_DIR</c> environment variable, else <c>~/.mux</c>.
    /// <para>Thread safety: safe to call concurrently. An override applies only to the async flow that pushed it.</para>
    /// </summary>
    public static class ConfigDirectory
    {
        #region Private-Members

        private static readonly AsyncLocal<string?> _Override = new AsyncLocal<string?>();

        #endregion

        #region Public-Methods

        /// <summary>
        /// Returns the active configuration directory.
        /// </summary>
        /// <returns>The absolute path; the directory need not exist.</returns>
        public static string Resolve()
        {
            string? overridden = _Override.Value;
            if (!string.IsNullOrWhiteSpace(overridden))
            {
                return overridden;
            }

            string? envDir = Environment.GetEnvironmentVariable("MUX_CONFIG_DIR");
            if (!string.IsNullOrWhiteSpace(envDir))
            {
                return Normalize(envDir)!;
            }

            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.GetFullPath(Path.Combine(home, ".mux"));
        }

        /// <summary>
        /// Overrides the active configuration directory for the current async flow until the returned scope is disposed.
        /// </summary>
        /// <param name="configDirectory">The directory to use, or null to clear the override. Environment variables in it are expanded.</param>
        /// <returns>A scope that restores the previous override when disposed.</returns>
        public static IDisposable PushOverride(string? configDirectory)
        {
            string? previous = _Override.Value;
            _Override.Value = Normalize(configDirectory);
            return new ConfigDirectoryOverrideScope(previous);
        }

        #endregion

        #region Internal-Methods

        internal static void RestoreOverride(string? previous)
        {
            _Override.Value = previous;
        }

        internal static string? Normalize(string? configDirectory)
        {
            if (string.IsNullOrWhiteSpace(configDirectory))
            {
                return null;
            }

            string expanded = Environment.ExpandEnvironmentVariables(configDirectory.Trim());
            return Path.GetFullPath(expanded);
        }

        #endregion
    }
}
