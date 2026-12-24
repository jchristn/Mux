namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Linq;
    using System.Reflection;
    using System.Text.Json;
    using System.Text.RegularExpressions;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Cloud;
    using Mux.Core.Settings;
    using MuxCloud.Protocol;
    using Test.Shared.Support;
    using Touchstone.Core;

    /// <summary>
    /// One version number for everything (MuxCloud ENDPOINT_SYNC_PLAN.md section 2.1): every Mux artifact carries the
    /// single <c>Version</c> in <c>src/Directory.Build.props</c>, Mux builds against the MuxCloud.Protocol of the same
    /// release, and the API path version and tunnel protocol version equal the product major version.
    /// </summary>
    public static class VersionConsistencySuite
    {
        private const string SuiteId = "VersionConsistency";

        private static readonly Regex _ApiPath = new Regex(@"\\?/\(?v(\d+)\\?\.(\d+)\\?/(api|ws|tunnel|events)\b", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly string[] _ScannedDirectories = new[]
        {
            "src/Mux.Agent",
            "src/Mux.Cli",
            "src/Mux.Core",
            "src/Mux.Desktop",
            "src/Mux.Desktop.Core",
            "src/Mux.Server",
            "src/Mux.VSCode/src",
            "src/Mux.VSCode/test",
            "docs",
            "postman",
            "assets/postman",
            "scripts"
        };

        private static readonly string[] _ScannedFiles = new[]
        {
            "README.md",
            "WEBSOCKETS_API.md",
            "TELEMETRY.md",
            "BUILTIN_SKILLS.md",
            "src/Mux.VSCode/README.md"
        };

        // Skill content is third-party text whose own API paths are not mux's.
        private static readonly string[] _SkippedDirectories = new[] { "src/Mux.Core/Skills" };

        // The migration guide names the 2.x paths it replaces.
        private static readonly string[] _SkippedFiles = new[] { "docs/MIGRATING_TO_3.0.md" };

        private static readonly HashSet<string> _ScannedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".cs", ".ts", ".js", ".json", ".md", ".py", ".sh", ".ps1", ".bat" };

        private static readonly HashSet<string> _SkippedDirectoryNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "bin", "obj", "node_modules", "out", "dist", ".vscode-test" };

        /// <summary>
        /// Builds the version consistency suite.
        /// </summary>
        /// <returns>The suite descriptor.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(
                SuiteId,
                "Version consistency",
                new List<TestCaseDescriptor>
                {
                    Case("SingleVersionSource", "No shipping project declares its own Version; src/Directory.Build.props is the one source (Test.* projects do not ship and keep theirs)", (CancellationToken ct) =>
                    {
                        List<string> offenders = Directory.EnumerateFiles(RepositoryRoot.Combine("src"), "*.csproj", SearchOption.AllDirectories)
                            .Where(p => !IsSkipped(p) && !System.IO.Path.GetFileName(p).StartsWith("Test.", StringComparison.Ordinal) && File.ReadAllText(p).Contains("<Version>", StringComparison.Ordinal))
                            .Select(p => System.IO.Path.GetRelativePath(RepositoryRoot.Path, p))
                            .ToList();
                        MuxAssert.IsTrue(offenders.Count == 0, "projects with their own <Version>: " + string.Join(", ", offenders));
                        return Task.CompletedTask;
                    }),

                    Case("ProductVersionEverywhere", "Every assembly, the VS Code extension, and the cloud machine info report the product version", (CancellationToken ct) =>
                    {
                        string version = ProductVersion();
                        MuxAssert.AreEqual(version, Defaults.ProductVersion, "Defaults.ProductVersion");
                        MuxAssert.AreEqual(version, CloudMachineInfo.MuxVersion(), "CloudMachineInfo.MuxVersion");
                        foreach (Type marker in new[] { typeof(Defaults), typeof(Mux.Cli.Program), typeof(Mux.Server.MuxServer), typeof(Mux.Search.Providers.SearchProviderResponse<>), typeof(Mux.Desktop.Services.EmbeddedServerService), typeof(Mux.Publisher.Orchestrator) })
                        {
                            MuxAssert.AreEqual(version, InformationalVersion(marker.Assembly), marker.Assembly.GetName().Name + " informational version");
                        }

                        MuxAssert.AreEqual(version, JsonString("src/Mux.VSCode/package.json", "version"), "VS Code package.json");
                        using (JsonDocument lockFile = JsonDocument.Parse(RepositoryRoot.ReadText("src/Mux.VSCode/package-lock.json")))
                        {
                            MuxAssert.AreEqual(version, lockFile.RootElement.GetProperty("version").GetString(), "VS Code package-lock.json version");
                            MuxAssert.AreEqual(version, lockFile.RootElement.GetProperty("packages").GetProperty(string.Empty).GetProperty("version").GetString(), "VS Code package-lock.json root package");
                        }

                        MuxAssert.AreEqual(version, JsonString("sdk/typescript/package.json", "version"), "TypeScript SDK package.json");
                        using (JsonDocument sdkLock = JsonDocument.Parse(RepositoryRoot.ReadText("sdk/typescript/package-lock.json")))
                        {
                            MuxAssert.AreEqual(version, sdkLock.RootElement.GetProperty("version").GetString(), "TypeScript SDK package-lock.json version");
                            MuxAssert.AreEqual(version, sdkLock.RootElement.GetProperty("packages").GetProperty(string.Empty).GetProperty("version").GetString(), "TypeScript SDK package-lock.json root package");
                        }

                        MuxAssert.AreEqual(version, Regex.Match(RepositoryRoot.ReadText("sdk/python/pyproject.toml"), "(?m)^version = \"([^\"]+)\"", RegexOptions.CultureInvariant).Groups[1].Value, "Python SDK pyproject.toml");
                        MuxAssert.AreEqual(version, Regex.Match(RepositoryRoot.ReadText("sdk/python/mux_sdk/__init__.py"), "__version__ = \"([^\"]+)\"", RegexOptions.CultureInvariant).Groups[1].Value, "Python SDK __version__");
                        return Task.CompletedTask;
                    }),

                    Case("ProtocolPackageMatchesRelease", "Mux builds against a MuxCloud.Protocol of the same major and minor version; its patch level may differ, because Mux Cloud ships server fixes on its own", (CancellationToken ct) =>
                    {
                        string version = ProductVersion();
                        MuxAssert.AreEqual(MajorMinor(version), MajorMinor(InformationalVersion(typeof(TunnelProtocol).Assembly)), "MuxCloud.Protocol in use, major and minor version");
                        Match fallback = Regex.Match(RepositoryRoot.ReadText("src/Mux.Core/Mux.Core.csproj"), "<PackageReference Include=\"MuxCloud.Protocol\" Version=\"([^\"]+)\"", RegexOptions.CultureInvariant);
                        MuxAssert.IsTrue(fallback.Success, "Mux.Core.csproj has a MuxCloud.Protocol package fallback");
                        MuxAssert.AreEqual(version, fallback.Groups[1].Value, "MuxCloud.Protocol package fallback version");
                        return Task.CompletedTask;
                    }),

                    Case("ProtocolVersionIsMajor", "The tunnel protocol version and the cloud paths mux calls equal the product major version", (CancellationToken ct) =>
                    {
                        int major = Major(ProductVersion());
                        MuxAssert.AreEqual(major, TunnelProtocol.CurrentVersion, "TunnelProtocol.CurrentVersion");
                        MuxAssert.AreEqual(major, TunnelProtocol.MinimumSupportedVersion, "TunnelProtocol.MinimumSupportedVersion");
                        string prefix = "/v" + major + ".0/";
                        foreach (string path in new[] { TunnelProtocol.TunnelPath, TunnelProtocol.EnrollPath, TunnelProtocol.SignOutPath })
                        {
                            MuxAssert.IsTrue(path.StartsWith(prefix, StringComparison.Ordinal), path + " starts with " + prefix);
                        }

                        return Task.CompletedTask;
                    }),

                    Case("ApiPathsAreMajor", "Every mux API and WebSocket path in source, docs, scripts, and Postman uses the major version", (CancellationToken ct) =>
                    {
                        string expected = Major(ProductVersion()).ToString(CultureInfo.InvariantCulture) + ".0";
                        List<string> offenders = new List<string>();
                        foreach (string file in ScannedFiles())
                        {
                            string[] lines = File.ReadAllLines(file);
                            for (int i = 0; i < lines.Length; i++)
                            {
                                foreach (Match m in _ApiPath.Matches(lines[i]))
                                {
                                    string found = m.Groups[1].Value + "." + m.Groups[2].Value;
                                    if (found != expected) offenders.Add(System.IO.Path.GetRelativePath(RepositoryRoot.Path, file) + ":" + (i + 1) + " " + m.Value);
                                }
                            }
                        }

                        MuxAssert.IsTrue(offenders.Count == 0, "paths not on /v" + expected + ": " + string.Join(", ", offenders.Take(20)));
                        return Task.CompletedTask;
                    })
                });
        }

        private static TestCaseDescriptor Case(string id, string name, Func<CancellationToken, Task> body)
        {
            return new TestCaseDescriptor(SuiteId, id, name, body);
        }

        private static string ProductVersion()
        {
            Match m = Regex.Match(RepositoryRoot.ReadText("src/Directory.Build.props"), "<Version>([^<]+)</Version>", RegexOptions.CultureInvariant);
            MuxAssert.IsTrue(m.Success, "src/Directory.Build.props has a <Version>");
            return m.Groups[1].Value;
        }

        private static int Major(string version)
        {
            return int.Parse(version.Split('.')[0], CultureInfo.InvariantCulture);
        }

        private static string MajorMinor(string version)
        {
            string[] parts = version.Split('.');
            return parts.Length < 2 ? version : parts[0] + "." + parts[1];
        }

        private static string InformationalVersion(Assembly assembly)
        {
            string value = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? string.Empty;
            int plus = value.IndexOf('+', StringComparison.Ordinal);
            return plus < 0 ? value : value.Substring(0, plus);
        }

        private static string? JsonString(string relativePath, string property)
        {
            using (JsonDocument doc = JsonDocument.Parse(RepositoryRoot.ReadText(relativePath)))
            {
                return doc.RootElement.GetProperty(property).GetString();
            }
        }

        private static bool IsSkipped(string path)
        {
            string relative = System.IO.Path.GetRelativePath(RepositoryRoot.Path, path).Replace('\\', '/');
            if (_SkippedDirectories.Any(d => relative.StartsWith(d + "/", StringComparison.Ordinal))) return true;
            if (_SkippedFiles.Contains(relative, StringComparer.Ordinal)) return true;
            return relative.Split('/').Any(part => _SkippedDirectoryNames.Contains(part));
        }

        private static List<string> ScannedFiles()
        {
            List<string> files = new List<string>();
            foreach (string relative in _ScannedFiles) files.Add(RepositoryRoot.Combine(relative));
            foreach (string relative in _ScannedDirectories)
            {
                string dir = RepositoryRoot.Combine(relative);
                if (!Directory.Exists(dir)) continue;
                files.AddRange(Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
                    .Where(p => _ScannedExtensions.Contains(System.IO.Path.GetExtension(p)) && !IsSkipped(p)));
            }

            return files;
        }
    }
}
