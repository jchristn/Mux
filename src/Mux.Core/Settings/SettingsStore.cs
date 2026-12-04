namespace Mux.Core.Settings
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.ConfigRecords;
    using Mux.Core.Models;
    using Mux.Core.Observability;

    /// <summary>
    /// Reads and writes the global settings (<c>settings.json</c>). Loading normalizes the file (and rewrites it only
    /// when normalization changed it) and applies the <c>MUX_*</c> environment overrides, which are never written back.
    /// The Mux Cloud credential and connect switch are written only through <see cref="UpdateCloud"/>.
    /// <para>Thread safety: see <see cref="ConfigStore"/>. Every write is atomic and holds <c>settings.lock</c>.</para>
    /// </summary>
    public sealed class SettingsStore : ConfigStore
    {
        #region Public-Members

        /// <summary>The file name inside the configuration directory.</summary>
        public const string FileName = "settings.json";

        /// <summary>The lock file every write of <c>settings.json</c> holds, shared with <see cref="SearchProviderStore"/>.</summary>
        public const string LockFileName = "settings.lock";

        /// <summary>The full path of the settings file.</summary>
        public string FilePath => PathOf(FileName);

        #endregion

        #region Private-Members

        private const string _What = "the settings change";
        private static readonly TimeSpan _LockTimeout = TimeSpan.FromSeconds(10);

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Bind the store to a configuration directory.
        /// </summary>
        /// <param name="configDirectory">The configuration directory.</param>
        /// <exception cref="ArgumentException"><paramref name="configDirectory"/> is blank.</exception>
        public SettingsStore(string configDirectory) : base(configDirectory)
        {
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Load the settings, normalized and with environment overrides applied.
        /// </summary>
        /// <returns>The settings; defaults (with overrides) when the file does not exist.</returns>
        /// <exception cref="ConfigFileJsonException">The file is not valid JSON; the message names the file, line, and column.</exception>
        public MuxSettings Load()
        {
            if (!File.Exists(FilePath)) return Defaults();
            return Complete(AtomicFile.ReadAllTextShared(FilePath));
        }

        /// <summary>
        /// Load the settings, normalized and with environment overrides applied.
        /// </summary>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The settings; defaults (with overrides) when the file does not exist.</returns>
        /// <exception cref="ConfigFileJsonException">The file is not valid JSON; the message names the file, line, and column.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public async Task<MuxSettings> LoadAsync(CancellationToken token)
        {
            if (!File.Exists(FilePath)) return Defaults();
            string json = await AtomicFile.ReadAllTextSharedAsync(FilePath, token).ConfigureAwait(false);
            return Complete(json);
        }

        /// <summary>
        /// Load <c>settings.json</c> as persisted: normalized, without environment overrides and without writing. A
        /// missing or unreadable file yields the defaults (also without environment overrides). Settings administration
        /// edits this copy so a value set by an environment variable is never written to the file.
        /// </summary>
        /// <returns>The persisted settings; never null.</returns>
        public MuxSettings LoadPersisted()
        {
            return TryLoadPersisted() ?? SettingsNormalizer.Normalize(new MuxSettings());
        }

        /// <summary>
        /// Save the settings. The Mux Cloud credential and connect switch keep their values on disk, so a surface saving
        /// a stale in-memory copy never signs the machine out or back in. The web search providers
        /// (<c>externalSearch.providers</c>) also keep their values on disk once the file exists: they change only through
        /// <see cref="SearchProviderMutations"/>, so a stale copy never overwrites a provider changed elsewhere.
        /// </summary>
        /// <param name="settings">The settings to persist.</param>
        /// <exception cref="ArgumentNullException"><paramref name="settings"/> is null.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        public void Save(MuxSettings settings)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            Write(() =>
            {
                using (ConfigFileLock held = ConfigFileLock.Acquire(ConfigDirectory, LockFileName, _LockTimeout, _What))
                {
                    EnsureSeeded();
                    ConfigJson.WriteFile(FilePath, PrepareSave(settings));
                    return true;
                }
            });
        }

        /// <summary>
        /// Save the settings (see <see cref="Save"/>).
        /// </summary>
        /// <param name="settings">The settings to persist.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>A task that completes when the file is written.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="settings"/> is null.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public async Task SaveAsync(MuxSettings settings, CancellationToken token)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            await WriteAsync(async () =>
            {
                using (ConfigFileLock held = await ConfigFileLock.AcquireAsync(ConfigDirectory, LockFileName, _LockTimeout, _What, token).ConfigureAwait(false))
                {
                    EnsureSeeded();
                    await ConfigJson.WriteFileAsync(FilePath, PrepareSave(settings), token).ConfigureAwait(false);
                    return true;
                }
            }).ConfigureAwait(false);
        }

        /// <summary>
        /// Change the Mux Cloud block on disk, including the credential and connect switch that <see cref="Save"/>
        /// preserves. Reads the file as persisted (without environment overrides), applies the change, and writes it back.
        /// </summary>
        /// <param name="change">The change to apply.</param>
        /// <returns>The saved cloud settings.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="change"/> is null.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        public CloudSettings UpdateCloud(Action<CloudSettings> change)
        {
            if (change == null) throw new ArgumentNullException(nameof(change));
            return Write(() =>
            {
                using (ConfigFileLock held = ConfigFileLock.Acquire(ConfigDirectory, LockFileName, _LockTimeout, _What))
                {
                    EnsureSeeded();
                    MuxSettings normalized = PrepareCloudUpdate(change);
                    ConfigJson.WriteFile(FilePath, normalized);
                    return normalized.Cloud;
                }
            });
        }

        /// <summary>
        /// Change the Mux Cloud block on disk (see <see cref="UpdateCloud"/>).
        /// </summary>
        /// <param name="change">The change to apply.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The saved cloud settings.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="change"/> is null.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public async Task<CloudSettings> UpdateCloudAsync(Action<CloudSettings> change, CancellationToken token)
        {
            if (change == null) throw new ArgumentNullException(nameof(change));
            return await WriteAsync(async () =>
            {
                using (ConfigFileLock held = await ConfigFileLock.AcquireAsync(ConfigDirectory, LockFileName, _LockTimeout, _What, token).ConfigureAwait(false))
                {
                    EnsureSeeded();
                    MuxSettings normalized = PrepareCloudUpdate(change);
                    await ConfigJson.WriteFileAsync(FilePath, normalized, token).ConfigureAwait(false);
                    return normalized.Cloud;
                }
            }).ConfigureAwait(false);
        }

        #endregion

        #region Private-Methods

        // One locked write transaction of settings.json, counted and traced (MuxConfigTelemetry).
        private static T Write<T>(Func<T> body)
        {
            long started = Stopwatch.GetTimestamp();
            Activity? span = MuxConfigTelemetry.StartWrite(FileName);
            T result;
            try
            {
                result = body();
            }
            catch (Exception e)
            {
                MuxConfigTelemetry.RecordWrite(span, FileName, MuxConfigTelemetry.OutcomeOf(e), started);
                throw;
            }

            MuxConfigTelemetry.RecordWrite(span, FileName, MuxConfigTelemetry.OutcomeWritten, started);
            return result;
        }

        private static async Task<T> WriteAsync<T>(Func<Task<T>> body)
        {
            long started = Stopwatch.GetTimestamp();
            Activity? span = MuxConfigTelemetry.StartWrite(FileName);
            T result;
            try
            {
                result = await body().ConfigureAwait(false);
            }
            catch (Exception e)
            {
                MuxConfigTelemetry.RecordWrite(span, FileName, MuxConfigTelemetry.OutcomeOf(e), started);
                throw;
            }

            MuxConfigTelemetry.RecordWrite(span, FileName, MuxConfigTelemetry.OutcomeWritten, started);
            return result;
        }

        private static MuxSettings Defaults()
        {
            MuxSettings defaults = new MuxSettings();
            SettingsEnvironmentOverrides.Apply(defaults);
            return defaults;
        }

        private MuxSettings Complete(string json)
        {
            MuxSettings? settings;
            try
            {
                settings = ConfigJson.Deserialize<MuxSettings>(json);
            }
            catch (JsonException ex)
            {
                throw ConfigFileJsonException.For(FilePath, ex);
            }

            MuxSettings normalized = SettingsNormalizer.Normalize(settings ?? new MuxSettings());
            string normalizedJson = ConfigJson.Serialize(normalized);

            // Rewrite only when normalization changed something, so a settings watcher (the tray agent watches the
            // cloud block) is not woken by its own reload.
            if (!string.Equals(json, normalizedJson, StringComparison.Ordinal))
            {
                AtomicFile.WriteAllText(FilePath, normalizedJson);
            }

            SettingsEnvironmentOverrides.Apply(normalized);
            return normalized;
        }

        private MuxSettings PrepareSave(MuxSettings settings)
        {
            MuxSettings normalized = SettingsNormalizer.Normalize(settings);
            MuxSettings? persisted = TryLoadPersisted();
            if (persisted != null) normalized.ExternalSearch.Providers = persisted.ExternalSearch.Providers;

            CloudSettings? onDisk = persisted?.Cloud;
            if (onDisk != null)
            {
                normalized.Cloud.Enabled = onDisk.Enabled;
                normalized.Cloud.MachineId = onDisk.MachineId;
                normalized.Cloud.MachineSecret = onDisk.MachineSecret;
                normalized.Cloud.AccountEmail = onDisk.AccountEmail;
            }

            return normalized;
        }

        private MuxSettings PrepareCloudUpdate(Action<CloudSettings> change)
        {
            MuxSettings settings = TryLoadPersisted() ?? new MuxSettings();
            change(settings.Cloud);
            return SettingsNormalizer.Normalize(settings);
        }

        private MuxSettings? TryLoadPersisted()
        {
            if (!File.Exists(FilePath)) return null;
            try
            {
                MuxSettings? persisted = ConfigJson.Deserialize<MuxSettings>(AtomicFile.ReadAllTextShared(FilePath));
                return persisted == null ? null : SettingsNormalizer.Normalize(persisted);
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException || ex is UnauthorizedAccessException)
            {
                return null;
            }
        }

        #endregion
    }
}
