namespace Mux.Core.Settings
{
    using System;
    using System.IO;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Endpoints.Routing;
    using Mux.Core.Models;

    /// <summary>
    /// Reads and writes <c>routing.json</c> in the configuration directory: the routing profiles and the active one.
    /// A missing file is an empty configuration (no routing). Writes are atomic.
    /// <para>Thread safety: safe to use concurrently; each call reads or replaces the whole file.</para>
    /// </summary>
    public sealed class RoutingStore
    {
        #region Public-Members

        /// <summary>The file name inside the configuration directory.</summary>
        public const string FileName = "routing.json";

        /// <summary>The configuration directory.</summary>
        public string ConfigDirectory { get; }

        /// <summary>The full path of <c>routing.json</c>.</summary>
        public string FilePath => Path.Combine(ConfigDirectory, FileName);

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Bind the store to a configuration directory.
        /// </summary>
        /// <param name="configDirectory">The configuration directory; null or blank uses the active one.</param>
        public RoutingStore(string? configDirectory = null)
        {
            ConfigDirectory = String.IsNullOrWhiteSpace(configDirectory) ? SettingsLoader.GetConfigDirectory() : configDirectory!;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Load the configuration.
        /// </summary>
        /// <returns>The configuration; empty when the file is missing or blank.</returns>
        /// <exception cref="ConfigFileJsonException">The file is not valid JSON.</exception>
        public RoutingConfig Load()
        {
            try
            {
                return ConfigJson.ReadFile<RoutingConfig>(FilePath) ?? new RoutingConfig();
            }
            catch (JsonException ex) when (!(ex is ConfigFileJsonException))
            {
                throw new ConfigFileJsonException(FilePath, ex);
            }
        }

        /// <summary>
        /// Load the configuration.
        /// </summary>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The configuration; empty when the file is missing or blank.</returns>
        /// <exception cref="ConfigFileJsonException">The file is not valid JSON.</exception>
        public async Task<RoutingConfig> LoadAsync(CancellationToken token)
        {
            try
            {
                return await ConfigJson.ReadFileAsync<RoutingConfig>(FilePath, token).ConfigureAwait(false) ?? new RoutingConfig();
            }
            catch (JsonException ex) when (!(ex is ConfigFileJsonException))
            {
                throw new ConfigFileJsonException(FilePath, ex);
            }
        }

        /// <summary>
        /// Load the configuration, returning an empty one when the file is unreadable or not valid JSON.
        /// </summary>
        /// <returns>The configuration.</returns>
        public RoutingConfig LoadOrEmpty()
        {
            try
            {
                return Load();
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException || ex is UnauthorizedAccessException)
            {
                return new RoutingConfig();
            }
        }

        /// <summary>
        /// Validate and replace the configuration.
        /// </summary>
        /// <param name="config">The configuration. Required.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>A task that completes when the file is written.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="config"/> is null.</exception>
        /// <exception cref="ArgumentException">The configuration is not valid; the message lists the problems.</exception>
        public async Task SaveAsync(RoutingConfig config, CancellationToken token)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            System.Collections.Generic.List<string> errors = RoutingValidator.Validate(config);
            if (errors.Count > 0) throw new ArgumentException("The routing configuration is not valid: " + String.Join("; ", errors), nameof(config));
            Directory.CreateDirectory(ConfigDirectory);
            await ConfigJson.WriteFileAsync(FilePath, config, token).ConfigureAwait(false);
        }

        /// <summary>
        /// Validate and replace the configuration.
        /// </summary>
        /// <param name="config">The configuration. Required.</param>
        /// <exception cref="ArgumentNullException"><paramref name="config"/> is null.</exception>
        /// <exception cref="ArgumentException">The configuration is not valid.</exception>
        public void Save(RoutingConfig config)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            System.Collections.Generic.List<string> errors = RoutingValidator.Validate(config);
            if (errors.Count > 0) throw new ArgumentException("The routing configuration is not valid: " + String.Join("; ", errors), nameof(config));
            Directory.CreateDirectory(ConfigDirectory);
            ConfigJson.WriteFile(FilePath, config);
        }

        /// <summary>
        /// Make a profile active (or turn routing off) and save.
        /// </summary>
        /// <param name="profileName">The profile name, case ignored; null, blank, or <c>off</c> turns routing off.</param>
        /// <returns>The saved configuration.</returns>
        /// <exception cref="ArgumentException">No profile has that name.</exception>
        public RoutingConfig SetActive(string? profileName)
        {
            RoutingConfig config = Load();
            if (String.IsNullOrWhiteSpace(profileName) || String.Equals(profileName.Trim(), "off", StringComparison.OrdinalIgnoreCase))
            {
                config.ActiveProfile = null;
            }
            else
            {
                RoutingProfile? profile = config.Find(profileName);
                if (profile == null) throw new ArgumentException("No routing profile is named '" + profileName.Trim() + "'.", nameof(profileName));
                config.ActiveProfile = profile.Name;
            }

            Save(config);
            return config;
        }

        #endregion
    }
}
