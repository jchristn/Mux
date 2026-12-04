namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using Test.Shared.Support;
    using Touchstone.Core;

    /// <summary>
    /// Touchstone suite for the generated VS Code string files: <c>node tools/i18n/gen.js --check</c> passes against
    /// the checked-in <c>package.nls.*.json</c> and <c>l10n/bundle.l10n.*.json</c>, and fails (naming the file) when a
    /// generated file is edited by hand. Skipped when <c>node</c> is not on PATH or the source tree is not next to the
    /// test build.
    /// </summary>
    public static class I18nCatalogsSuite
    {
        #region Private-Members

        private const string SuiteId = "I18nCatalogs";

        #endregion

        #region Public-Methods

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>The descriptor.</returns>
        public static TestSuiteDescriptor Create()
        {
            string? repo = FindRepoRoot();
            string? node = FindOnPath("node");
            string? skip = repo == null ? "the source tree is not next to the test build" : node == null ? "node is not on PATH" : null;

            return new TestSuiteDescriptor(
                SuiteId,
                "Generated i18n catalogs",
                new List<TestCaseDescriptor>
                {
                    new TestCaseDescriptor(SuiteId, "CatalogsMatchGenerator", "The VS Code string files are exactly what tools/i18n/gen.js generates from the catalog (gen.js --check)", (CancellationToken ct) =>
                    {
                        ProcessOutcome result = RunCheck(node!, Path.Combine(repo!, "tools", "i18n", "gen.js"));
                        MuxAssert.AreEqual(0, result.ExitCode, "gen.js --check passes; run 'node tools/i18n/gen.js' after editing the catalog:\n" + result.Output);
                        return Task.CompletedTask;
                    }, skipReason: skip),

                    new TestCaseDescriptor(SuiteId, "CheckCatchesHandEdits", "gen.js --check fails and names the file when a generated bundle is edited by hand", (CancellationToken ct) =>
                    {
                        string dir = Path.Combine(Path.GetTempPath(), "mux-i18n-" + Guid.NewGuid().ToString("N"));
                        try
                        {
                            CopyTree(Path.Combine(repo!, "tools", "i18n"), Path.Combine(dir, "tools", "i18n"), "*.js");
                            CopyTree(Path.Combine(repo!, "src", "Mux.Localization", "Catalog"), Path.Combine(dir, "src", "Mux.Localization", "Catalog"), "vscode-*.json");
                            string extension = Path.Combine(repo!, "src", "Mux.VSCode");
                            string target = Path.Combine(dir, "src", "Mux.VSCode");
                            CopyTree(extension, target, "package.nls*.json", false);
                            CopyTree(Path.Combine(extension, "l10n"), Path.Combine(target, "l10n"), "*.json");

                            string gen = Path.Combine(dir, "tools", "i18n", "gen.js");
                            ProcessOutcome clean = RunCheck(node!, gen);
                            MuxAssert.AreEqual(0, clean.ExitCode, "a copied tree passes the check:\n" + clean.Output);

                            string bundle = Path.Combine(target, "l10n", "bundle.l10n.de.json");
                            string original = File.ReadAllText(bundle);
                            int brace = original.IndexOf('{');
                            File.WriteAllText(bundle, original.Substring(0, brace + 1) + " \"Hand edited\": \"Von Hand\"," + original.Substring(brace + 1));
                            ProcessOutcome edited = RunCheck(node!, gen);
                            MuxAssert.AreEqual(1, edited.ExitCode, "a hand edit fails the check:\n" + edited.Output);
                            MuxAssert.IsTrue(edited.Output.Contains("bundle.l10n.de.json", StringComparison.Ordinal), "the report names the file:\n" + edited.Output);
                        }
                        finally
                        {
                            try
                            {
                                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                            }
                            catch (Exception)
                            {
                            }
                        }

                        return Task.CompletedTask;
                    }, skipReason: skip),
                });
        }

        #endregion

        #region Private-Methods

        private static void CopyTree(string source, string target, string pattern, bool recursive = true)
        {
            foreach (string path in Directory.GetFiles(source, pattern, recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly))
            {
                string destination = Path.Combine(target, Path.GetRelativePath(source, path));
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(path, destination);
            }
        }

        private static ProcessOutcome RunCheck(string node, string genJs)
        {
            ProcessStartInfo info = new ProcessStartInfo(node) { RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false };
            info.ArgumentList.Add(genJs);
            info.ArgumentList.Add("--check");
            using Process process = Process.Start(info)!;
            Task<string> stdout = process.StandardOutput.ReadToEndAsync();
            Task<string> stderr = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(60000))
            {
                try { process.Kill(true); } catch (Exception) { }
                return new ProcessOutcome(-1, "gen.js --check timed out");
            }

            return new ProcessOutcome(process.ExitCode, stdout.Result + stderr.Result);
        }

        /// <summary>
        /// The repository root (the directory holding <c>tools/i18n/gen.js</c> and the catalog) found by walking up
        /// from the test build, or null when the source tree is not next to it.
        /// </summary>
        private static string? FindRepoRoot()
        {
            DirectoryInfo? directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "tools", "i18n", "gen.js"))
                    && Directory.Exists(Path.Combine(directory.FullName, "src", "Mux.Localization", "Catalog")))
                {
                    return directory.FullName;
                }

                directory = directory.Parent;
            }

            return null;
        }

        private static string? FindOnPath(string executable)
        {
            string[] names = OperatingSystem.IsWindows() ? new[] { executable + ".exe", executable + ".cmd" } : new[] { executable };
            foreach (string directory in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator))
            {
                foreach (string name in names)
                {
                    string candidate = Path.Combine(directory, name);
                    if (!string.IsNullOrWhiteSpace(directory) && File.Exists(candidate)) return candidate;
                }
            }

            return null;
        }

        #endregion
    }
}
