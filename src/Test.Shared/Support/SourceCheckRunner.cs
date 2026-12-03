namespace Test.Shared.Support
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;
    using System.Text;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// Runs this repository's <c>scripts/check-source.cs</c> (a .NET file-based app) against a directory, and builds
    /// throwaway git repositories for its tests.
    /// Thread safety: stateless; concurrent runs against different roots are safe.
    /// </summary>
    public static class SourceCheckRunner
    {
        private static readonly TimeSpan _Timeout = TimeSpan.FromMinutes(5);

        /// <summary>
        /// Run the check.
        /// </summary>
        /// <param name="root">Directory to check; it must be inside a git work tree.</param>
        /// <param name="token">Cancellation token.</param>
        /// <param name="extraArgs">Extra arguments, such as <c>--ratchet</c>.</param>
        /// <returns>Exit code and combined output. A run longer than five minutes is killed and reports -1.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="root"/> or <paramref name="extraArgs"/> is null.</exception>
        /// <exception cref="InvalidOperationException">The dotnet process could not be started.</exception>
        public static async Task<SourceCheckResult> RunAsync(string root, CancellationToken token, params string[] extraArgs)
        {
            ArgumentNullException.ThrowIfNull(root);
            ArgumentNullException.ThrowIfNull(extraArgs);
            List<string> args = new List<string> { "run", "--file", RepositoryRoot.Combine("scripts/check-source.cs"), "--", "--root", root };
            args.AddRange(extraArgs);
            return await RunProcessAsync("dotnet", args, root, token).ConfigureAwait(false);
        }

        /// <summary>
        /// Create an empty git repository in a new temporary directory.
        /// </summary>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The repository path. The caller deletes it.</returns>
        /// <exception cref="InvalidOperationException">git init failed.</exception>
        public static async Task<string> CreateRepositoryAsync(CancellationToken token)
        {
            string dir = Path.Combine(Path.GetTempPath(), "check-source-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            SourceCheckResult init = await RunProcessAsync("git", new List<string> { "init", "-q" }, dir, token).ConfigureAwait(false);
            if (init.ExitCode != 0) throw new InvalidOperationException("git init failed in " + dir + ": " + init.Output);
            return dir;
        }

        /// <summary>
        /// Write a file of numbered lines below a repository.
        /// </summary>
        /// <param name="root">Repository path.</param>
        /// <param name="relativePath">Path below the root, with forward slashes.</param>
        /// <param name="lines">Number of lines, 0 or more.</param>
        /// <param name="header">Optional first line.</param>
        public static void WriteLines(string root, string relativePath, int lines, string? header = null)
        {
            StringBuilder builder = new StringBuilder();
            if (header != null) builder.Append(header).Append('\n');
            for (int i = header == null ? 0 : 1; i < lines; i++) builder.Append("// line ").Append(i).Append('\n');
            Write(root, relativePath, builder.ToString());
        }

        /// <summary>
        /// Write a text file below a repository, creating folders as needed.
        /// </summary>
        /// <param name="root">Repository path.</param>
        /// <param name="relativePath">Path below the root, with forward slashes.</param>
        /// <param name="text">Contents.</param>
        public static void Write(string root, string relativePath, string text)
        {
            string path = Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text, new UTF8Encoding(false));
        }

        /// <summary>
        /// Delete a temporary repository, ignoring failures.
        /// </summary>
        /// <param name="root">Repository path.</param>
        public static void Delete(string root)
        {
            try
            {
                foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
                Directory.Delete(root, true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        private static async Task<SourceCheckResult> RunProcessAsync(string fileName, List<string> args, string workingDirectory, CancellationToken token)
        {
            ProcessStartInfo info = new ProcessStartInfo(fileName)
            {
                WorkingDirectory = workingDirectory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            };
            foreach (string arg in args) info.ArgumentList.Add(arg);

            // A test host started by dotnet test exports MSBuild variables that would point a nested dotnet run at the
            // host's MSBuild instead of the SDK's own.
            foreach (string key in info.Environment.Keys.Where(k => k.StartsWith("MSBuild", StringComparison.OrdinalIgnoreCase)).ToList()) info.Environment.Remove(key);

            using (Process process = Process.Start(info) ?? throw new InvalidOperationException("Could not start " + fileName + "."))
            {
                Task<string> stdout = process.StandardOutput.ReadToEndAsync(token);
                Task<string> stderr = process.StandardError.ReadToEndAsync(token);
                using (CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    timeout.CancelAfter(_Timeout);
                    try
                    {
                        await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (!token.IsCancellationRequested)
                    {
                        try { process.Kill(true); } catch (InvalidOperationException) { }
                        return new SourceCheckResult { ExitCode = -1, Output = fileName + " timed out after " + _Timeout.TotalMinutes + " minutes." };
                    }
                }

                return new SourceCheckResult { ExitCode = process.ExitCode, Output = await stdout.ConfigureAwait(false) + await stderr.ConfigureAwait(false) };
            }
        }
    }
}
