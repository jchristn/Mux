namespace Mux.Core.Settings
{
    using System;
    using System.IO;

    /// <summary>
    /// Base of the stores that read and write one file in a mux configuration directory. A store is bound to a
    /// directory when it is created; <see cref="SettingsLoader"/> creates one per call for the directory active then.
    /// <para>Thread safety: stores hold no mutable state and are safe to use concurrently. Every write is atomic, but a
    /// load-modify-save sequence is not serialized unless the store says so.</para>
    /// </summary>
    public abstract class ConfigStore
    {
        #region Public-Members

        /// <summary>The configuration directory this store reads and writes.</summary>
        public string ConfigDirectory { get; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Bind the store to a configuration directory.
        /// </summary>
        /// <param name="configDirectory">The configuration directory, for example from <see cref="Settings.ConfigDirectory.Resolve"/>.</param>
        /// <exception cref="ArgumentException"><paramref name="configDirectory"/> is blank.</exception>
        protected ConfigStore(string configDirectory)
        {
            if (string.IsNullOrWhiteSpace(configDirectory)) throw new ArgumentException("A configuration directory is required.", nameof(configDirectory));
            ConfigDirectory = configDirectory;
        }

        #endregion

        #region Protected-Methods

        /// <summary>
        /// The full path of a file in the configuration directory.
        /// </summary>
        /// <param name="fileName">The file name, for example <c>skills.json</c>.</param>
        /// <returns>The full path.</returns>
        protected string PathOf(string fileName)
        {
            return Path.Combine(ConfigDirectory, fileName);
        }

        /// <summary>
        /// Create the configuration directory and seed missing default files, as every save does before writing.
        /// </summary>
        protected void EnsureSeeded()
        {
            new ConfigSeeder(ConfigDirectory).EnsureSeeded();
        }

        #endregion
    }
}
