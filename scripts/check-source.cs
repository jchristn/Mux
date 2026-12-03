// Source guardrails (ENDPOINT_SYNC_PLAN.md task P0.5, decision D20). Run through check-source.sh or check-source.bat,
// which pass --root. The same file lives in the Mux and MuxCloud repositories; keep the two copies identical.
//
// Rules, over the files git lists under --root (tracked, plus untracked files that are not ignored):
//   size       .cs, .ts, .tsx, .js files over 800 lines fail unless listed in scripts/source-size-baseline.json, and a
//              listed file fails if it grows past its listed count. Over 500 lines warns. Files with an
//              auto-generated marker (the angle-bracketed tag) in their first 20 lines are skipped.
//   em-dash    A line with U+2014 in any tracked text file fails, except up to the per-file count listed in
//              scripts/em-dash-baseline.json.
//   localhost  A line with "localhost" in a tracked non-doc text file (not Markdown, not under a docs folder) fails,
//              except up to the per-file count listed in scripts/localhost-baseline.json. A line that also contains
//              "check-source: allow-localhost" is not counted.
//
// Baselines may only fall. --ratchet lowers or removes entries to match the tree and never raises or adds one.
// --init writes the three baselines from the current tree when none exists yet.
//
// Exit codes: 0 no violations (warnings allowed), 1 violations, 2 invalid arguments or an unreadable repository.

namespace CheckSource
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;
    using System.Text;
    using System.Text.Json;

    /// <summary>
    /// Entry point of the source guardrail check.
    /// </summary>
    public static class Program
    {
        private const int _SizeLimit = 800;
        private const int _SizeWarning = 500;
        private const int _GeneratedMarkerLines = 20;
        private const string _AllowLocalhost = "check-source: allow-localhost";
        private const string _SizeBaselineName = "source-size-baseline.json";
        private const string _EmDashBaselineName = "em-dash-baseline.json";
        private const string _LocalhostBaselineName = "localhost-baseline.json";

        private static readonly HashSet<string> _SizeExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".cs", ".ts", ".tsx", ".js" };
        private static readonly HashSet<string> _DocExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".md", ".txt" };
        private static readonly HashSet<string> _SkippedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "check-source.cs", "check-source.sh", "check-source.bat", _SizeBaselineName, _EmDashBaselineName, _LocalhostBaselineName };

        /// <summary>
        /// Run the check.
        /// </summary>
        /// <param name="args">Command-line arguments: <c>--root DIR</c> (required), <c>--baselines DIR</c> (default
        /// <c>ROOT/scripts</c>), <c>--ratchet</c>, <c>--init</c>, <c>--quiet</c> (omit warnings).</param>
        /// <returns>0 when clean, 1 on violations, 2 on invalid arguments.</returns>
        public static int Main(string[] args)
        {
            string? root = null;
            string? baselineDir = null;
            bool ratchet = false;
            bool init = false;
            bool quiet = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--root" && i + 1 < args.Length) root = args[++i];
                else if (args[i] == "--baselines" && i + 1 < args.Length) baselineDir = args[++i];
                else if (args[i] == "--ratchet") ratchet = true;
                else if (args[i] == "--init") init = true;
                else if (args[i] == "--quiet") quiet = true;
                else
                {
                    Console.Error.WriteLine("check-source: unknown argument " + args[i] + ". Usage: check-source --root DIR [--baselines DIR] [--ratchet | --init] [--quiet]");
                    return 2;
                }
            }

            if (String.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
            {
                Console.Error.WriteLine("check-source: --root must name an existing directory.");
                return 2;
            }

            root = Path.GetFullPath(root);
            baselineDir = Path.GetFullPath(baselineDir ?? Path.Combine(root, "scripts"));
            List<string> files = TrackedFiles(root);

            Dictionary<string, int> sizes = new Dictionary<string, int>(StringComparer.Ordinal);
            Dictionary<string, int> emDashes = new Dictionary<string, int>(StringComparer.Ordinal);
            Dictionary<string, int> localhosts = new Dictionary<string, int>(StringComparer.Ordinal);
            List<string> warnings = new List<string>();
            foreach (string relative in files)
            {
                if (_SkippedNames.Contains(Path.GetFileName(relative))) continue;
                string full = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
                string? text = ReadText(full);
                if (text == null) continue;
                string[] lines = SplitLines(text);

                if (_SizeExtensions.Contains(Path.GetExtension(relative)) && !IsGenerated(lines))
                {
                    if (lines.Length > _SizeWarning) sizes[relative] = lines.Length;
                }

                int dashes = lines.Count(l => l.IndexOf('\u2014') >= 0);
                if (dashes > 0) emDashes[relative] = dashes;

                if (!IsDoc(relative))
                {
                    int hosts = lines.Count(l => l.IndexOf("localhost", StringComparison.OrdinalIgnoreCase) >= 0 && l.IndexOf(_AllowLocalhost, StringComparison.Ordinal) < 0);
                    if (hosts > 0) localhosts[relative] = hosts;
                }
            }

            string sizePath = Path.Combine(baselineDir, _SizeBaselineName);
            string emDashPath = Path.Combine(baselineDir, _EmDashBaselineName);
            string localhostPath = Path.Combine(baselineDir, _LocalhostBaselineName);

            if (init)
            {
                if (File.Exists(sizePath) || File.Exists(emDashPath) || File.Exists(localhostPath))
                {
                    Console.Error.WriteLine("check-source: --init refuses to overwrite existing baselines in " + baselineDir + "; use --ratchet to lower them.");
                    return 2;
                }

                Directory.CreateDirectory(baselineDir);
                WriteBaseline(sizePath, sizes.Where(p => p.Value > _SizeLimit).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal));
                WriteBaseline(emDashPath, emDashes);
                WriteBaseline(localhostPath, localhosts);
                Console.WriteLine("check-source: wrote baselines to " + baselineDir + ".");
                return 0;
            }

            Dictionary<string, int> sizeBaseline = ReadBaseline(sizePath);
            Dictionary<string, int> emDashBaseline = ReadBaseline(emDashPath);
            Dictionary<string, int> localhostBaseline = ReadBaseline(localhostPath);

            List<string> failures = new List<string>();
            foreach (KeyValuePair<string, int> entry in sizes.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                bool listed = sizeBaseline.TryGetValue(entry.Key, out int allowed);
                if (entry.Value > _SizeLimit && !listed) failures.Add("size: " + entry.Key + " has " + entry.Value + " lines (limit " + _SizeLimit + "); split it.");
                else if (listed && entry.Value > allowed) failures.Add("size: " + entry.Key + " grew to " + entry.Value + " lines (baseline " + allowed + "); baselined files may not grow.");
                else warnings.Add("size: " + entry.Key + " has " + entry.Value + " lines (over " + _SizeWarning + ").");
            }

            CompareCounts("em-dash", "lines with an em-dash", emDashes, emDashBaseline, failures);
            CompareCounts("localhost", "lines with localhost (use 127.0.0.1)", localhosts, localhostBaseline, failures);

            if (ratchet)
            {
                WriteBaseline(sizePath, Ratchet(sizeBaseline, sizes, _SizeLimit));
                WriteBaseline(emDashPath, Ratchet(emDashBaseline, emDashes, 0));
                WriteBaseline(localhostPath, Ratchet(localhostBaseline, localhosts, 0));
                Console.WriteLine("check-source: baselines lowered to match the tree.");
            }

            if (!quiet)
            {
                foreach (string warning in warnings) Console.WriteLine("WARN " + warning);
            }

            foreach (string failure in failures) Console.WriteLine("FAIL " + failure);
            Console.WriteLine("check-source: " + files.Count + " tracked files, " + failures.Count + " violation(s), " + warnings.Count + " warning(s); baselines " + Total(sizeBaseline, true) + " oversized files, " + Total(emDashBaseline, false) + " em-dash lines, " + Total(localhostBaseline, false) + " localhost lines.");
            return failures.Count == 0 ? 0 : 1;
        }

        private static void CompareCounts(string rule, string what, Dictionary<string, int> found, Dictionary<string, int> baseline, List<string> failures)
        {
            foreach (KeyValuePair<string, int> entry in found.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                int allowed = baseline.TryGetValue(entry.Key, out int value) ? value : 0;
                if (entry.Value > allowed) failures.Add(rule + ": " + entry.Key + " has " + entry.Value + " " + what + " (baseline " + allowed + ").");
            }
        }

        private static Dictionary<string, int> Ratchet(Dictionary<string, int> baseline, Dictionary<string, int> found, int floor)
        {
            Dictionary<string, int> result = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, int> entry in baseline)
            {
                int current = found.TryGetValue(entry.Key, out int value) ? value : 0;
                int kept = Math.Min(entry.Value, current);
                if (kept > floor) result[entry.Key] = kept;
            }

            return result;
        }

        private static string Total(Dictionary<string, int> baseline, bool countFiles)
        {
            return (countFiles ? baseline.Count : baseline.Values.Sum()).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        private static List<string> TrackedFiles(string root)
        {
            ProcessStartInfo info = new ProcessStartInfo("git") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            info.ArgumentList.Add("-C");
            info.ArgumentList.Add(root);
            info.ArgumentList.Add("ls-files");
            info.ArgumentList.Add("-z");
            info.ArgumentList.Add("--cached");
            info.ArgumentList.Add("--others");
            info.ArgumentList.Add("--exclude-standard");
            using (Process? git = Process.Start(info))
            {
                if (git == null) throw new InvalidOperationException("check-source: could not start git.");
                string output = git.StandardOutput.ReadToEnd();
                git.WaitForExit();
                if (git.ExitCode != 0) throw new InvalidOperationException("check-source: git ls-files failed in " + root + ": " + git.StandardError.ReadToEnd().Trim());
                return output.Split('\0', StringSplitOptions.RemoveEmptyEntries)
                    .Where(p => File.Exists(Path.Combine(root, p.Replace('/', Path.DirectorySeparatorChar))))
                    .OrderBy(p => p, StringComparer.Ordinal)
                    .ToList();
            }
        }

        private static string? ReadText(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            int probe = Math.Min(bytes.Length, 8000);
            for (int i = 0; i < probe; i++)
            {
                if (bytes[i] == 0) return null;
            }

            try
            {
                return new UTF8Encoding(false, true).GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                return null;
            }
        }

        private static string[] SplitLines(string text)
        {
            if (text.Length == 0) return Array.Empty<string>();
            string[] lines = text.Replace("\r\n", "\n").Split('\n');
            return text.EndsWith('\n') ? lines.Take(lines.Length - 1).ToArray() : lines;
        }

        private static bool IsGenerated(string[] lines)
        {
            return lines.Take(_GeneratedMarkerLines).Any(l => l.IndexOf("<auto-generated", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static bool IsDoc(string relative)
        {
            if (_DocExtensions.Contains(Path.GetExtension(relative))) return true;
            return relative.Split('/').Take(relative.Split('/').Length - 1).Any(d => d.Equals("docs", StringComparison.OrdinalIgnoreCase));
        }

        private static Dictionary<string, int> ReadBaseline(string path)
        {
            Dictionary<string, int> result = new Dictionary<string, int>(StringComparer.Ordinal);
            if (!File.Exists(path)) return result;
            using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path)))
            {
                if (!doc.RootElement.TryGetProperty("files", out JsonElement files)) return result;
                foreach (JsonProperty entry in files.EnumerateObject()) result[entry.Name] = entry.Value.GetInt32();
            }

            return result;
        }

        private static void WriteBaseline(string path, Dictionary<string, int> entries)
        {
            StringBuilder builder = new StringBuilder();
            builder.Append("{\n  \"description\": \"Generated by scripts/check-source. Counts may only fall: lower them with --ratchet; never raise one by hand.\",\n  \"files\": {");
            bool first = true;
            foreach (KeyValuePair<string, int> entry in entries.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                builder.Append(first ? "\n" : ",\n");
                builder.Append("    \"").Append(JsonEncodedText.Encode(entry.Key).ToString()).Append("\"").Append(": ").Append(entry.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
                first = false;
            }

            builder.Append(first ? "}\n}\n" : "\n  }\n}\n");
            File.WriteAllText(path, builder.ToString(), new UTF8Encoding(false));
        }
    }
}
