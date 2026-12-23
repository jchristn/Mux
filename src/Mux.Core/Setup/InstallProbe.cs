namespace Mux.Core.Setup
{
    using System;
    using System.IO;

    /// <summary>
    /// What install detection looks at: the running executable, the platform, the home folder, environment variables,
    /// and which marker paths exist. <see cref="Current"/> reads the real machine; tests build their own.
    /// <para>Thread safety: not thread-safe while being built; read-only use is safe.</para>
    /// </summary>
    public class InstallProbe
    {
        #region Public-Members

        /// <summary>The running executable's full path. Never null; empty when unknown.</summary>
        public string ProcessPath { get; set; } = string.Empty;

        /// <summary>True on Windows.</summary>
        public bool IsWindows { get; set; } = false;

        /// <summary>The user's home folder. Never null.</summary>
        public string HomeDirectory { get; set; } = string.Empty;

        /// <summary>Reads an environment variable; returns null when it is not set. Never null.</summary>
        public Func<string, string?> GetEnvironment { get; set; } = Environment.GetEnvironmentVariable;

        /// <summary>True when a file or folder exists. Never null.</summary>
        public Func<string, bool> PathExists { get; set; } = DefaultPathExists;

        #endregion

        #region Public-Methods

        /// <summary>
        /// The probe for the running process.
        /// </summary>
        /// <returns>The probe.</returns>
        public static InstallProbe Current()
        {
            return new InstallProbe
            {
                ProcessPath = Environment.ProcessPath ?? string.Empty,
                IsWindows = OperatingSystem.IsWindows(),
                HomeDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
            };
        }

        #endregion

        #region Private-Methods

        private static bool DefaultPathExists(string path)
        {
            return File.Exists(path) || Directory.Exists(path);
        }

        #endregion
    }
}
