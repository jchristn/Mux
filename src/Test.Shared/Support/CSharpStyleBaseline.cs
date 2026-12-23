namespace Test.Shared.Support
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;
    using System.Text;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// The C# style baseline (<c>scripts/csharp-style-baseline.json</c>): per rule, the files allowed to break it and
    /// how many times. Counts may only fall. Scans the C# files git lists (tracked, plus untracked files that are not
    /// ignored), skipping <c>scripts/</c>, <c>archive/</c>, and files marked auto-generated in their first 20 lines.
    /// Stateless and thread safe.
    /// </summary>
    public static class CSharpStyleBaseline
    {
        #region Public-Members

        /// <summary>
        /// The baseline's path relative to the repository root.
        /// </summary>
        public const string RelativePath = "scripts/csharp-style-baseline.json";

        #endregion

        #region Private-Members

        private const int _GeneratedMarkerLines = 20;
        private static readonly string[] _SkippedPrefixes = new[] { "scripts/", "archive/" };

        #endregion

        #region Public-Methods

        /// <summary>
        /// Count every rule over the repository's C# files.
        /// </summary>
        /// <param name="root">The repository root.</param>
        /// <param name="token">Cancels the git listing.</param>
        /// <returns>Rule name to (file path relative to the root, with forward slashes, to count). Every rule in
        /// <see cref="CSharpStyleRules.All"/> has an entry, possibly empty.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="root"/> is null.</exception>
        /// <exception cref="InvalidOperationException">Thrown when git cannot list the files.</exception>
        public static async Task<Dictionary<string, Dictionary<string, int>>> ScanAsync(string root, CancellationToken token)
        {
            if (root == null) throw new ArgumentNullException(nameof(root));
            Dictionary<string, Dictionary<string, int>> found = Empty();
            foreach (string relative in await ListCSharpFilesAsync(root, token).ConfigureAwait(false))
            {
                string full = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(full)) continue;
                string text = await File.ReadAllTextAsync(full, token).ConfigureAwait(false);
                if (IsGenerated(text)) continue;
                foreach (KeyValuePair<string, int> count in CSharpStyleRules.Count(text))
                {
                    found[count.Key][relative] = count.Value;
                }
            }

            return found;
        }

        /// <summary>
        /// Read a baseline file. A missing file reads as an empty baseline.
        /// </summary>
        /// <param name="path">The baseline path.</param>
        /// <returns>Rule name to (file to allowed count). Every rule has an entry, possibly empty.</returns>
        /// <exception cref="JsonException">Thrown when the file is not valid JSON.</exception>
        public static Dictionary<string, Dictionary<string, int>> Read(string path)
        {
            Dictionary<string, Dictionary<string, int>> baseline = Empty();
            if (!File.Exists(path)) return baseline;
            using (JsonDocument document = JsonDocument.Parse(File.ReadAllText(path)))
            {
                foreach (string rule in CSharpStyleRules.All)
                {
                    if (!document.RootElement.TryGetProperty(rule, out JsonElement files) || files.ValueKind != JsonValueKind.Object) continue;
                    foreach (JsonProperty file in files.EnumerateObject())
                    {
                        if (file.Value.TryGetInt32(out int count) && count > 0) baseline[rule][file.Name] = count;
                    }
                }
            }

            return baseline;
        }

        /// <summary>
        /// Write a baseline file: sorted, two-space indented, LF line endings.
        /// </summary>
        /// <param name="path">The baseline path.</param>
        /// <param name="baseline">Rule name to (file to count). Entries at zero are left out.</param>
        public static void Write(string path, Dictionary<string, Dictionary<string, int>> baseline)
        {
            StringBuilder builder = new StringBuilder();
            builder.Append("{\n  \"description\": \"C# style baseline checked by the CSharpStyle suite (CODE_STYLE.md: no var, no tuples, no partial types, one type per file). Counts may only fall: run the suite with MUX_STYLE_RATCHET=1 to lower them; never raise one by hand.\"");
            foreach (string rule in CSharpStyleRules.All)
            {
                List<KeyValuePair<string, int>> entries = baseline.TryGetValue(rule, out Dictionary<string, int>? files)
                    ? files.Where(p => p.Value > 0).OrderBy(p => p.Key, StringComparer.Ordinal).ToList()
                    : new List<KeyValuePair<string, int>>();
                builder.Append(",\n  ").Append(JsonSerializer.Serialize(rule)).Append(": {");
                for (int i = 0; i < entries.Count; i++)
                {
                    builder.Append(i == 0 ? "\n" : ",\n").Append("    ").Append(JsonSerializer.Serialize(entries[i].Key)).Append(": ").Append(entries[i].Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }

                builder.Append(entries.Count == 0 ? "}" : "\n  }");
            }

            builder.Append("\n}\n");
            File.WriteAllText(path, builder.ToString());
        }

        /// <summary>
        /// The violations: every file whose count for a rule is above its baseline (zero when unlisted).
        /// </summary>
        /// <param name="found">The scan result.</param>
        /// <param name="baseline">The baseline.</param>
        /// <returns>One message per violation, sorted; empty when clean.</returns>
        public static List<string> Violations(Dictionary<string, Dictionary<string, int>> found, Dictionary<string, Dictionary<string, int>> baseline)
        {
            List<string> failures = new List<string>();
            foreach (string rule in CSharpStyleRules.All)
            {
                Dictionary<string, int> allowed = baseline.TryGetValue(rule, out Dictionary<string, int>? b) ? b : new Dictionary<string, int>();
                foreach (KeyValuePair<string, int> entry in found[rule].OrderBy(p => p.Key, StringComparer.Ordinal))
                {
                    int limit = allowed.TryGetValue(entry.Key, out int value) ? value : 0;
                    if (entry.Value > limit) failures.Add(rule + ": " + entry.Key + " has " + entry.Value + " (baseline " + limit + ")");
                }
            }

            return failures;
        }

        /// <summary>
        /// Lower a baseline to the scan: each entry becomes the smaller of its count and the found count, entries that
        /// reach zero are dropped, and nothing is raised or added.
        /// </summary>
        /// <param name="baseline">The baseline.</param>
        /// <param name="found">The scan result.</param>
        /// <returns>The lowered baseline.</returns>
        public static Dictionary<string, Dictionary<string, int>> Ratchet(Dictionary<string, Dictionary<string, int>> baseline, Dictionary<string, Dictionary<string, int>> found)
        {
            Dictionary<string, Dictionary<string, int>> result = Empty();
            foreach (string rule in CSharpStyleRules.All)
            {
                if (!baseline.TryGetValue(rule, out Dictionary<string, int>? files)) continue;
                foreach (KeyValuePair<string, int> entry in files)
                {
                    int current = found.TryGetValue(rule, out Dictionary<string, int>? f) && f.TryGetValue(entry.Key, out int value) ? value : 0;
                    int kept = Math.Min(entry.Value, current);
                    if (kept > 0) result[rule][entry.Key] = kept;
                }
            }

            return result;
        }

        #endregion

        #region Private-Methods

        private static Dictionary<string, Dictionary<string, int>> Empty()
        {
            Dictionary<string, Dictionary<string, int>> result = new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);
            foreach (string rule in CSharpStyleRules.All) result[rule] = new Dictionary<string, int>(StringComparer.Ordinal);
            return result;
        }

        private static bool IsGenerated(string text)
        {
            string[] lines = text.Split('\n', _GeneratedMarkerLines + 1);
            for (int i = 0; i < Math.Min(lines.Length, _GeneratedMarkerLines); i++)
            {
                if (lines[i].Contains("<auto-generated", StringComparison.Ordinal)) return true;
            }

            return false;
        }

        private static async Task<List<string>> ListCSharpFilesAsync(string root, CancellationToken token)
        {
            ProcessStartInfo info = new ProcessStartInfo("git") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            foreach (string arg in new[] { "-C", root, "ls-files", "-z", "--cached", "--others", "--exclude-standard", "--", "*.cs" }) info.ArgumentList.Add(arg);
            using (Process process = Process.Start(info) ?? throw new InvalidOperationException("git could not be started to list C# files under " + root + "."))
            {
                Task<string> stderr = process.StandardError.ReadToEndAsync(token);
                string output = await process.StandardOutput.ReadToEndAsync(token).ConfigureAwait(false);
                await process.WaitForExitAsync(token).ConfigureAwait(false);
                string error = await stderr.ConfigureAwait(false);
                if (process.ExitCode != 0) throw new InvalidOperationException("git ls-files failed under " + root + ": " + error.Trim());
                return output.Split('\0', StringSplitOptions.RemoveEmptyEntries)
                    .Where(p => !_SkippedPrefixes.Any(s => p.StartsWith(s, StringComparison.Ordinal)))
                    .Distinct(StringComparer.Ordinal)
                    .OrderBy(p => p, StringComparer.Ordinal)
                    .ToList();
            }
        }

        #endregion
    }
}
