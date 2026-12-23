namespace Mux.Core.Setup
{
    using System;
    using System.IO;
    using System.Text.Json;
    using System.Text.Json.Serialization;

    /// <summary>
    /// The last update check, kept in <c>update-check.json</c> in the config folder so the terminal, the tray agent,
    /// the desktop app, and the dashboard share one answer and the network is asked at most once a day.
    /// <para>Thread safety: not thread-safe; load, change, and save from one thread.</para>
    /// </summary>
    public class UpdateCheckRecord
    {
        #region Public-Members

        /// <summary>The file name in the config folder.</summary>
        public const string FileName = "update-check.json";

        /// <summary>When a check was last attempted, successful or not, or null when never.</summary>
        [JsonPropertyName("lastAttemptUtc")]
        public DateTime? LastAttemptUtc { get; set; } = null;

        /// <summary>When a check last succeeded, or null when never.</summary>
        [JsonPropertyName("checkedUtc")]
        public DateTime? CheckedUtc { get; set; } = null;

        /// <summary>The latest version the last successful check found, or null.</summary>
        [JsonPropertyName("latestVersion")]
        public string? LatestVersion { get; set; } = null;

        /// <summary>The latest release's page, or null.</summary>
        [JsonPropertyName("releaseUrl")]
        public string? ReleaseUrl { get; set; } = null;

        #endregion

        #region Private-Members

        private static readonly JsonSerializerOptions _Json = new JsonSerializerOptions { WriteIndented = true };

        #endregion

        #region Public-Methods

        /// <summary>
        /// The record's path in a config folder.
        /// </summary>
        /// <param name="configDirectory">The config folder. Required.</param>
        /// <returns>The path.</returns>
        public static string PathIn(string configDirectory)
        {
            ArgumentNullException.ThrowIfNull(configDirectory);
            return Path.Combine(configDirectory, FileName);
        }

        /// <summary>
        /// Read the record, or return an empty one when the file is missing or unreadable.
        /// </summary>
        /// <param name="path">The file path. Required.</param>
        /// <returns>The record. Never null.</returns>
        public static UpdateCheckRecord Load(string path)
        {
            ArgumentNullException.ThrowIfNull(path);
            try
            {
                if (!File.Exists(path)) return new UpdateCheckRecord();
                return JsonSerializer.Deserialize<UpdateCheckRecord>(File.ReadAllText(path), _Json) ?? new UpdateCheckRecord();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException)
            {
                return new UpdateCheckRecord();
            }
        }

        /// <summary>
        /// Write the record, replacing the file in one rename. Failures are ignored: the record is a cache.
        /// </summary>
        /// <param name="path">The file path. Required.</param>
        /// <returns>True when written.</returns>
        public bool TrySave(string path)
        {
            ArgumentNullException.ThrowIfNull(path);
            try
            {
                string? folder = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
                string temp = path + ".tmp-" + Guid.NewGuid().ToString("N");
                File.WriteAllText(temp, JsonSerializer.Serialize(this, _Json) + "\n");
                File.Move(temp, path, true);
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return false;
            }
        }

        /// <summary>
        /// True when no check was attempted within the interval.
        /// </summary>
        /// <param name="nowUtc">The current time.</param>
        /// <param name="interval">How often to check.</param>
        /// <returns>True when a check is due.</returns>
        public bool IsDue(DateTime nowUtc, TimeSpan interval)
        {
            if (!LastAttemptUtc.HasValue) return true;
            DateTime last = LastAttemptUtc.Value;
            return last > nowUtc || nowUtc - last >= interval;
        }

        #endregion
    }
}
