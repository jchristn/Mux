namespace Mux.Core.Settings
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Plugins;

    /// <summary>
    /// Reads and writes the plugin configuration (<c>hooks.json</c>): event hooks and custom commands.
    /// <para>Thread safety: see <see cref="ConfigStore"/>.</para>
    /// </summary>
    public sealed class PluginConfigStore : ConfigStore
    {
        #region Public-Members

        /// <summary>The file name inside the configuration directory.</summary>
        public const string FileName = "hooks.json";

        /// <summary>The full path of the file.</summary>
        public string FilePath => PathOf(FileName);

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Bind the store to a configuration directory.
        /// </summary>
        /// <param name="configDirectory">The configuration directory.</param>
        /// <exception cref="ArgumentException"><paramref name="configDirectory"/> is blank.</exception>
        public PluginConfigStore(string configDirectory) : base(configDirectory)
        {
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Load the plugin configuration.
        /// </summary>
        /// <returns>The configuration; empty when the file is missing, unreadable, or not valid JSON.</returns>
        public PluginConfig Load()
        {
            try
            {
                return Convert(ConfigJson.ReadFile<PluginConfig>(FilePath));
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException)
            {
                return new PluginConfig();
            }
        }

        /// <summary>
        /// Load the plugin configuration.
        /// </summary>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The configuration; empty when the file is missing, unreadable, or not valid JSON.</returns>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public async Task<PluginConfig> LoadAsync(CancellationToken token)
        {
            try
            {
                return Convert(await ConfigJson.ReadFileAsync<PluginConfig>(FilePath, token).ConfigureAwait(false));
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException)
            {
                return new PluginConfig();
            }
        }

        /// <summary>
        /// Save the plugin configuration.
        /// </summary>
        /// <param name="config">The configuration to persist.</param>
        /// <exception cref="ArgumentNullException"><paramref name="config"/> is null.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        public void Save(PluginConfig config)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            EnsureSeeded();
            ConfigJson.WriteFile(FilePath, config);
        }

        /// <summary>
        /// Save the plugin configuration.
        /// </summary>
        /// <param name="config">The configuration to persist.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>A task that completes when the file is written.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="config"/> is null.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public Task SaveAsync(PluginConfig config, CancellationToken token)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            EnsureSeeded();
            return ConfigJson.WriteFileAsync(FilePath, config, token);
        }

        #endregion

        #region Private-Methods

        private static PluginConfig Convert(PluginConfig? file)
        {
            return file ?? new PluginConfig();
        }

        #endregion
    }
}
