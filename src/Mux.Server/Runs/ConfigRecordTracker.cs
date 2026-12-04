namespace Mux.Server.Runs
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Text.Json;

    /// <summary>
    /// Remembers the records of the configuration files whose records carry ids (MCP servers, prompts, subagents,
    /// hooks and commands) so a <c>config_changed</c> frame can name the records a change added, changed, or removed.
    /// A record is any object with a string <c>id</c> in the file's top-level array, or in an array that is a
    /// top-level property. Values are compared, never sent.
    /// <para>Thread safety: safe to call concurrently.</para>
    /// </summary>
    public sealed class ConfigRecordTracker
    {
        #region Public-Members

        /// <summary>
        /// The files tracked by default.
        /// </summary>
        public static IReadOnlyList<string> DefaultFiles { get; } = new List<string> { "mcp-servers.json", "prompts.json", "subagents.json", "hooks.json" };

        #endregion

        #region Private-Members

        private readonly string _Directory;
        private readonly object _Sync = new object();
        private readonly Dictionary<string, Dictionary<string, string>> _Snapshots = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate and read the current records of <see cref="DefaultFiles"/>.
        /// </summary>
        /// <param name="directory">The configuration directory.</param>
        /// <exception cref="ArgumentNullException">directory is null.</exception>
        public ConfigRecordTracker(string directory)
        {
            _Directory = directory ?? throw new ArgumentNullException(nameof(directory));
            foreach (string file in DefaultFiles)
            {
                Dictionary<string, string>? records = Read(file);
                if (records != null) _Snapshots[file] = records;
            }
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Read a file again and return the ids of the records added, changed, or removed since the last read, in
        /// order. Returns null for a file that is not tracked, and an empty list when nothing changed or the file
        /// does not parse (the last good snapshot is kept).
        /// </summary>
        /// <param name="fileName">The file name inside the configuration directory.</param>
        /// <returns>The changed ids, or null for an untracked file.</returns>
        public List<string>? Diff(string fileName)
        {
            if (String.IsNullOrEmpty(fileName) || !DefaultFiles.Contains(fileName, StringComparer.OrdinalIgnoreCase)) return null;
            bool exists = File.Exists(Path.Combine(_Directory, fileName));
            Dictionary<string, string>? current = exists ? Read(fileName) : new Dictionary<string, string>(StringComparer.Ordinal);
            if (current == null) return new List<string>();
            lock (_Sync)
            {
                _Snapshots.TryGetValue(fileName, out Dictionary<string, string>? previous);
                previous ??= new Dictionary<string, string>(StringComparer.Ordinal);
                List<string> changed = new List<string>();
                foreach (KeyValuePair<string, string> record in current)
                {
                    if (!previous.TryGetValue(record.Key, out string? before) || !String.Equals(before, record.Value, StringComparison.Ordinal)) changed.Add(record.Key);
                }

                foreach (string id in previous.Keys)
                {
                    if (!current.ContainsKey(id)) changed.Add(id);
                }

                _Snapshots[fileName] = current;
                return changed;
            }
        }

        #endregion

        #region Private-Methods

        private Dictionary<string, string>? Read(string fileName)
        {
            try
            {
                string path = Path.Combine(_Directory, fileName);
                if (!File.Exists(path)) return new Dictionary<string, string>(StringComparer.Ordinal);
                using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
                Dictionary<string, string> records = new Dictionary<string, string>(StringComparer.Ordinal);
                JsonElement root = document.RootElement;
                if (root.ValueKind == JsonValueKind.Array) Collect(root, records);
                else if (root.ValueKind == JsonValueKind.Object)
                {
                    foreach (JsonProperty property in root.EnumerateObject())
                    {
                        if (property.Value.ValueKind == JsonValueKind.Array) Collect(property.Value, records);
                    }
                }

                return records;
            }
            catch (Exception e) when (e is IOException || e is JsonException || e is UnauthorizedAccessException)
            {
                return null;
            }
        }

        private static void Collect(JsonElement array, Dictionary<string, string> records)
        {
            foreach (JsonElement item in array.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                if (!item.TryGetProperty("id", out JsonElement id) || id.ValueKind != JsonValueKind.String) continue;
                string key = id.GetString() ?? string.Empty;
                if (key.Length > 0) records[key] = item.GetRawText();
            }
        }

        #endregion
    }
}
