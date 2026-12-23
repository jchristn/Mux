namespace Mux.Core.Setup
{
    using System;
    using System.IO;
    using System.Text.Json;
    using System.Text.Json.Serialization;

    /// <summary>
    /// The <c>install.json</c> file the one-line installers write (<c>~/.mux/cli/install.json</c> on macOS and
    /// Linux, <c>install.json</c> in the install folder on Windows) and <c>mux update</c> rewrites after an update.
    /// Its presence with <c>"method": "install-script"</c> is what lets mux replace itself.
    /// <para>Thread safety: not thread-safe; load, change, and save from one thread.</para>
    /// </summary>
    public class InstallRecord
    {
        #region Public-Members

        /// <summary>The file name the installers write.</summary>
        public const string FileName = "install.json";

        /// <summary>The method value the installers record.</summary>
        public const string InstallScriptMethod = "install-script";

        /// <summary>How mux was installed; <c>install-script</c> for the one-line installers. Never null.</summary>
        [JsonPropertyName("method")]
        public string Method { get; set; } = string.Empty;

        /// <summary>The installed version, for example <c>3.1.0</c>. Never null.</summary>
        [JsonPropertyName("version")]
        public string Version { get; set; } = string.Empty;

        /// <summary>The runtime identifier of the installed archive, for example <c>osx-arm64</c>. Never null.</summary>
        [JsonPropertyName("rid")]
        public string Rid { get; set; } = string.Empty;

        /// <summary>The folder holding the <c>mux</c> command (the symlink on macOS and Linux). Never null.</summary>
        [JsonPropertyName("binDir")]
        public string BinDir { get; set; } = string.Empty;

        /// <summary>The folder the running version was unpacked into. Never null.</summary>
        [JsonPropertyName("versionDir")]
        public string VersionDir { get; set; } = string.Empty;

        /// <summary>The release base URL the install came from, for example <c>https://github.com/jchristn/Mux/releases</c>. Never null.</summary>
        [JsonPropertyName("baseUrl")]
        public string BaseUrl { get; set; } = string.Empty;

        /// <summary>True when <see cref="Method"/> is <c>install-script</c>.</summary>
        [JsonIgnore]
        public bool IsInstallScript
        {
            get => string.Equals(Method, InstallScriptMethod, StringComparison.Ordinal);
        }

        #endregion

        #region Private-Members

        private static readonly JsonSerializerOptions _Json = new JsonSerializerOptions { WriteIndented = true };

        #endregion

        #region Public-Methods

        /// <summary>
        /// Read a record, or return null when the file is missing or is not a record.
        /// </summary>
        /// <param name="path">The file path. Required.</param>
        /// <returns>The record, or null.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
        public static InstallRecord? TryLoad(string path)
        {
            ArgumentNullException.ThrowIfNull(path);
            try
            {
                if (!File.Exists(path)) return null;
                return JsonSerializer.Deserialize<InstallRecord>(File.ReadAllText(path), _Json);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException)
            {
                return null;
            }
        }

        /// <summary>
        /// Write the record, replacing the file in one rename.
        /// </summary>
        /// <param name="path">The file path. Required.</param>
        /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
        /// <exception cref="IOException">The file cannot be written.</exception>
        public void Save(string path)
        {
            ArgumentNullException.ThrowIfNull(path);
            string temp = path + ".tmp-" + Guid.NewGuid().ToString("N");
            File.WriteAllText(temp, JsonSerializer.Serialize(this, _Json) + "\n");
            File.Move(temp, path, true);
        }

        #endregion
    }
}
