namespace Mux.Core.Settings
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// Reads and writes the user keybinding overrides (<c>keybindings.json</c>). The file maps a command id to a chord string (TUIKit syntax, for example <c>"ctrl+k"</c>); a null or empty value unbinds the command's default chord. Unknown ids are kept and ignored by the catalog when applied.
    /// <para>Thread safety: see <see cref="ConfigStore"/>.</para>
    /// </summary>
    public sealed class KeybindingStore : ConfigStore
    {
        #region Public-Members

        /// <summary>The file name inside the configuration directory.</summary>
        public const string FileName = "keybindings.json";

        /// <summary>The full path of the file.</summary>
        public string FilePath => PathOf(FileName);

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Bind the store to a configuration directory.
        /// </summary>
        /// <param name="configDirectory">The configuration directory.</param>
        /// <exception cref="ArgumentException"><paramref name="configDirectory"/> is blank.</exception>
        public KeybindingStore(string configDirectory) : base(configDirectory)
        {
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Load the command-id-to-chord overrides.
        /// </summary>
        /// <returns>The overrides (ordinal keys, blank ids dropped); empty when the file is missing, unreadable, or not valid JSON.</returns>
        public Dictionary<string, string?> Load()
        {
            try
            {
                return Convert(ConfigJson.ReadFile<KeybindingsFile>(FilePath));
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException)
            {
                return new Dictionary<string, string?>(StringComparer.Ordinal);
            }
        }

        /// <summary>
        /// Load the command-id-to-chord overrides.
        /// </summary>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The overrides (ordinal keys, blank ids dropped); empty when the file is missing, unreadable, or not valid JSON.</returns>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public async Task<Dictionary<string, string?>> LoadAsync(CancellationToken token)
        {
            try
            {
                return Convert(await ConfigJson.ReadFileAsync<KeybindingsFile>(FilePath, token).ConfigureAwait(false));
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException)
            {
                return new Dictionary<string, string?>(StringComparer.Ordinal);
            }
        }

        /// <summary>
        /// Save the command-id-to-chord overrides.
        /// </summary>
        /// <param name="bindings">The overrides to persist.</param>
        /// <exception cref="ArgumentNullException"><paramref name="bindings"/> is null.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        public void Save(Dictionary<string, string?> bindings)
        {
            if (bindings == null) throw new ArgumentNullException(nameof(bindings));
            EnsureSeeded();
            ConfigJson.WriteFile(FilePath, new KeybindingsFile { Bindings = bindings });
        }

        /// <summary>
        /// Save the command-id-to-chord overrides.
        /// </summary>
        /// <param name="bindings">The overrides to persist.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>A task that completes when the file is written.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="bindings"/> is null.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public Task SaveAsync(Dictionary<string, string?> bindings, CancellationToken token)
        {
            if (bindings == null) throw new ArgumentNullException(nameof(bindings));
            EnsureSeeded();
            return ConfigJson.WriteFileAsync(FilePath, new KeybindingsFile { Bindings = bindings }, token);
        }

        #endregion

        #region Private-Methods

        private static Dictionary<string, string?> Convert(KeybindingsFile? file)
        {
            Dictionary<string, string?> result = new Dictionary<string, string?>(StringComparer.Ordinal);
            if (file?.Bindings == null) return result;
            foreach (KeyValuePair<string, string?> entry in file.Bindings)
            {
                if (!string.IsNullOrWhiteSpace(entry.Key))
                {
                    result[entry.Key] = entry.Value;
                }
            }

            return result;
        }

        #endregion
    }
}
