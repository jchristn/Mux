namespace Test.Shared.Support
{
    using System;
    using System.Diagnostics;
    using System.IO;

    /// <summary>
    /// Runs short JavaScript or TypeScript snippets under node so a case can exercise a client's own logic (the
    /// dashboard's inline script, a VS Code module). Every method returns null when node is not installed (or is too
    /// old), so the caller can fall back to a C# mirror of the same logic.
    /// <para>Thread safety: stateless; safe to call concurrently.</para>
    /// </summary>
    public static class NodeScripts
    {
        #region Public-Methods

        /// <summary>
        /// The single line of <paramref name="text"/> that starts with <paramref name="start"/>, for lifting a one-line
        /// function out of the dashboard page.
        /// </summary>
        /// <param name="text">The text to search.</param>
        /// <param name="start">The line's opening text, for example <c>function dupOf(</c>.</param>
        /// <returns>The line, without its terminator.</returns>
        /// <exception cref="AssertionFailedException">No line starts with <paramref name="start"/>.</exception>
        public static string Line(string text, string start)
        {
            ArgumentNullException.ThrowIfNull(text);
            ArgumentNullException.ThrowIfNull(start);
            int index = text.IndexOf("\n" + start, StringComparison.Ordinal);
            if (index < 0) throw new AssertionFailedException("No line starts with '" + start + "'.");
            index++;
            int end = text.IndexOf('\n', index);
            return end < 0 ? text.Substring(index) : text.Substring(index, end - index);
        }

        /// <summary>
        /// Whether node is on the PATH.
        /// </summary>
        /// <returns>True when node can be run.</returns>
        public static bool IsAvailable()
        {
            return FindNode() != null;
        }

        /// <summary>
        /// Run a CommonJS script and return what it printed.
        /// </summary>
        /// <param name="script">The script.</param>
        /// <returns>Standard output, trimmed, or null when node is not installed.</returns>
        /// <exception cref="AssertionFailedException">The script exited with a non-zero code.</exception>
        public static string? RunScript(string script)
        {
            return Run(script, ".js", 0);
        }

        /// <summary>
        /// Run an ES module (which may import <c>.ts</c> files, using node's type stripping) and return what it printed.
        /// </summary>
        /// <param name="script">The module source.</param>
        /// <param name="minimumMajor">The lowest node major version that can run it; 23 or later strips TypeScript types by default.</param>
        /// <returns>Standard output, trimmed, or null when node is missing or older than <paramref name="minimumMajor"/>.</returns>
        /// <exception cref="AssertionFailedException">The module exited with a non-zero code.</exception>
        public static string? RunModule(string script, int minimumMajor)
        {
            return Run(script, ".mjs", minimumMajor);
        }

        #endregion

        #region Private-Methods

        private static string? Run(string script, string extension, int minimumMajor)
        {
            string? node = FindNode();
            if (node == null) return null;
            if (minimumMajor > 0 && MajorVersion(node) < minimumMajor) return null;

            string dir = Path.Combine(Path.GetTempPath(), "mux_node_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string file = Path.Combine(dir, "script" + extension);
                File.WriteAllText(file, script);
                ProcessStartInfo info = new ProcessStartInfo(node) { RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false };
                info.ArgumentList.Add("--no-warnings");
                info.ArgumentList.Add(file);
                using Process process = Process.Start(info)!;
                string output = process.StandardOutput.ReadToEnd();
                string error = process.StandardError.ReadToEnd();
                process.WaitForExit(30000);
                if (process.ExitCode != 0) throw new AssertionFailedException("node failed (" + process.ExitCode + "): " + error);
                return output.Trim();
            }
            finally
            {
                try
                {
                    Directory.Delete(dir, true);
                }
                catch (IOException)
                {
                }
            }
        }

        private static int MajorVersion(string node)
        {
            ProcessStartInfo info = new ProcessStartInfo(node) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            info.ArgumentList.Add("--version");
            using Process process = Process.Start(info)!;
            string version = process.StandardOutput.ReadToEnd().Trim().TrimStart('v');
            process.WaitForExit(10000);
            int dot = version.IndexOf('.');
            return int.TryParse(dot < 0 ? version : version.Substring(0, dot), out int major) ? major : 0;
        }

        private static string? FindNode()
        {
            string[] names = OperatingSystem.IsWindows() ? new[] { "node.exe", "node.cmd" } : new[] { "node" };
            foreach (string directory in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator))
            {
                if (string.IsNullOrWhiteSpace(directory)) continue;
                foreach (string name in names)
                {
                    string candidate = Path.Combine(directory, name);
                    if (File.Exists(candidate)) return candidate;
                }
            }

            return null;
        }

        #endregion
    }
}
