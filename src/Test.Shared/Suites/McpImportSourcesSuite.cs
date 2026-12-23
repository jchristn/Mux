namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Enums;
    using Mux.Core.McpImport;
    using Mux.Core.Models;
    using Test.Shared.Support;
    using Touchstone.Core;

    /// <summary>
    /// The import sources against fixture files only (never the real configuration of the machine running the tests):
    /// where each tool keeps its servers on macOS, Windows, and Linux, every file format, and malformed files.
    /// </summary>
    public static class McpImportSourcesSuite
    {
        private const string SuiteId = "McpImportSources";

        /// <summary>
        /// Build the suite.
        /// </summary>
        /// <returns>The suite.</returns>
        public static TestSuiteDescriptor Create()
        {
            List<TestCaseDescriptor> cases = new List<TestCaseDescriptor>();
            foreach (McpImportPlatformEnum platform in new McpImportPlatformEnum[] { McpImportPlatformEnum.MacOS, McpImportPlatformEnum.Windows, McpImportPlatformEnum.Linux })
            {
                McpImportPlatformEnum captured = platform;
                cases.Add(Case("Layout" + platform, "Every user file is found in the " + platform + " path layout", ct => LayoutAsync(captured, ct)));
            }

            cases.AddRange(new List<TestCaseDescriptor>
            {
                Case("AppDataDefaults", "Application data defaults per platform, overridable, and CODEX_HOME honored", ct =>
                {
                    string home = Path.Combine(Path.GetTempPath(), "h");
                    MuxAssert.AreEqual(Path.Combine(home, "Library", "Application Support"), new McpImportEnvironment(McpImportPlatformEnum.MacOS, home).AppDataDirectory, "macOS");
                    MuxAssert.AreEqual(Path.Combine(home, "AppData", "Roaming"), new McpImportEnvironment(McpImportPlatformEnum.Windows, home).AppDataDirectory, "Windows");
                    MuxAssert.AreEqual(Path.Combine(home, ".config"), new McpImportEnvironment(McpImportPlatformEnum.Linux, home).AppDataDirectory, "Linux");
                    McpImportEnvironment custom = new McpImportEnvironment(McpImportPlatformEnum.Linux, home, "/xdg", "/codex", " ");
                    MuxAssert.AreEqual("/xdg", custom.AppDataDirectory, "XDG override");
                    MuxAssert.AreEqual("/codex", custom.CodexHome, "CODEX_HOME override");
                    MuxAssert.IsNull(custom.ProjectDirectory, "blank project means none");
                    MuxAssert.AreEqual(Path.Combine(home, ".codex"), new McpImportEnvironment(McpImportPlatformEnum.MacOS, home).CodexHome, "Codex default");
                    MuxAssert.Throws<ArgumentException>(() => new McpImportEnvironment(McpImportPlatformEnum.MacOS, " "), "home required");
                    return Task.CompletedTask;
                }),

                Case("EnvironmentOverride", "The test override replaces the process environment for the current flow only", ct =>
                {
                    using (McpImportFixture fx = new McpImportFixture(McpImportPlatformEnum.Linux))
                    {
                        using (McpImportEnvironment.PushOverride(fx.Factory()))
                        {
                            McpImportEnvironment env = McpImportEnvironment.FromCurrentProcess("/p");
                            MuxAssert.AreEqual(fx.Home, env.HomeDirectory, "fixture home");
                            MuxAssert.AreEqual("/p", env.ProjectDirectory, "project passed through");
                        }

                        MuxAssert.AreNotEqual(fx.Home, McpImportEnvironment.FromCurrentProcess(null).HomeDirectory, "restored");
                    }

                    return Task.CompletedTask;
                }),

                Case("Registry", "The default registry lists every tool once in a stable order and finds ids case-insensitively", ct =>
                {
                    McpImportSourceRegistry registry = McpImportSourceRegistry.CreateDefault();
                    MuxAssert.AreEqual("claude-code,claude-desktop,cursor,vscode,codex,gemini", string.Join(",", registry.Sources.Select(s => s.Id)), "order");
                    MuxAssert.AreEqual("cursor", registry.Find("CURSOR")!.Id, "case-insensitive");
                    MuxAssert.IsNull(registry.Find("nope"), "unknown");
                    MuxAssert.IsNull(registry.Find(null), "null");
                    MuxAssert.Throws<ArgumentException>(() => new McpImportSourceRegistry(new IMcpImportSource[] { new CursorImportSource(), new CursorImportSource() }), "duplicate ids");
                    return Task.CompletedTask;
                }),

                Case("ClaudeCode", "Claude Code: ~/.claude.json top-level and per-project servers, and .mcp.json only with a project", async ct =>
                {
                    using (McpImportFixture fx = new McpImportFixture())
                    {
                        string key = fx.Project.Replace('\\', '/');
                        fx.WriteHome(".claude.json", "{\"numStartups\":3,\"mcpServers\":{\"global\":{\"type\":\"stdio\",\"command\":\"npx\",\"args\":[\"-y\",\"g\"]}},"
                            + "\"projects\":{\"" + key.Replace("\\", "\\\\") + "\":{\"mcpServers\":{\"local\":{\"command\":\"uvx\",\"args\":[\"l\"]}}},\"/other\":{\"mcpServers\":{\"other\":{\"command\":\"x\"}}}}}");
                        fx.WriteProject(".mcp.json", "{\"mcpServers\":{\"shared\":{\"type\":\"http\",\"url\":\"https://mcp.example.com/mcp\"}}}");

                        McpImportScanResult without = await fx.ScanAsync(false, ct).ConfigureAwait(false);
                        MuxAssert.AreEqual("global", Names(without, "claude-code"), "no project: only top-level servers");
                        MuxAssert.IsFalse(without.Sources.Any(s => s.Scope == McpImportScopeEnum.Project), "no project locations");

                        McpImportScanResult with = await fx.ScanAsync(true, ct).ConfigureAwait(false);
                        MuxAssert.AreEqual("global,local,shared", Names(with, "claude-code"), "project servers too, never another project's");
                        McpImportCandidate shared = Find(with, "shared");
                        MuxAssert.AreEqual(McpImportScopeEnum.Project, shared.Scope, "scope");
                        MuxAssert.AreEqual("claude-code:project", shared.SourceKey, "source key");
                        MuxAssert.AreEqual("claude-code:project:shared", shared.Id, "id");
                        MuxAssert.AreEqual(McpTransportTypeEnum.Http, shared.Server.Transport, "http");
                        MuxAssert.AreEqual("https://mcp.example.com", shared.Server.Url, "authority");
                        MuxAssert.AreEqual("/mcp", shared.Server.McpPath, "path");
                        MuxAssert.AreEqual("claude-code:user", Find(with, "local").SourceKey, "a project entry in ~/.claude.json is user scope");
                    }
                }),

                Case("ClaudeDesktop", "Claude Desktop: claude_desktop_config.json with env and a disabled server", async ct =>
                {
                    using (McpImportFixture fx = new McpImportFixture())
                    {
                        fx.WriteAppData("Claude/claude_desktop_config.json", "{\"globalShortcut\":\"\",\"mcpServers\":{\"fs\":{\"command\":\"npx\",\"args\":[\"-y\",\"@modelcontextprotocol/server-filesystem\",\"/tmp\"],\"env\":{\"DEBUG\":\"1\"}},\"off\":{\"command\":\"x\",\"disabled\":true}}}");
                        McpImportScanResult scan = await fx.ScanAsync(false, ct).ConfigureAwait(false);
                        McpImportCandidate fs = Find(scan, "fs");
                        MuxAssert.IsTrue(fs.Importable, "new");
                        MuxAssert.AreEqual("npx", fs.Server.Command, "command");
                        MuxAssert.AreEqual(3, fs.Server.Args.Count, "args");
                        MuxAssert.AreEqual("1", fs.Server.Env["DEBUG"], "plain env kept");
                        McpImportCandidate off = Find(scan, "off");
                        MuxAssert.AreEqual(McpImportCandidateStatusEnum.Disabled, off.Status, "disabled");
                        MuxAssert.AreEqual(McpImportReasonCodes.Disabled, off.ReasonCode, "reason code");
                        MuxAssert.IsFalse(off.Importable, "not importable");
                        McpImportSourceReport report = scan.Sources.Single(s => s.SourceId == "claude-desktop");
                        MuxAssert.AreEqual(2, report.ServerCount, "server count");
                        MuxAssert.AreEqual(1, report.ImportableCount, "importable count");
                    }
                }),

                Case("Cursor", "Cursor: ~/.cursor/mcp.json and the project's .cursor/mcp.json; url without type is http", async ct =>
                {
                    using (McpImportFixture fx = new McpImportFixture())
                    {
                        fx.WriteHome(".cursor/mcp.json", "{\"mcpServers\":{\"remote\":{\"url\":\"http://127.0.0.1:9000/sse-less\"},\"off\":{\"command\":\"x\",\"enabled\":false}}}");
                        fx.WriteProject(".cursor/mcp.json", "{\"mcpServers\":{\"proj\":{\"command\":\"node\",\"args\":[\"s.js\"]}}}");
                        McpImportScanResult scan = await fx.ScanAsync(true, ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(McpTransportTypeEnum.Http, Find(scan, "remote").Server.Transport, "url means http for Cursor");
                        MuxAssert.AreEqual(McpImportCandidateStatusEnum.Disabled, Find(scan, "off").Status, "enabled false");
                        MuxAssert.AreEqual("cursor:project", Find(scan, "proj").SourceKey, "project file");
                    }
                }),

                Case("VsCodeJsonc", "VS Code: mcp.json with comments, trailing commas, inputs, and env references", async ct =>
                {
                    using (McpImportFixture fx = new McpImportFixture())
                    {
                        fx.WriteAppData("Code/User/mcp.json", "// VS Code\n{\n  \"inputs\": [{\"id\":\"tok\",\"type\":\"promptString\",\"password\":true}],\n  \"servers\": {\n    /* stdio */\n    \"gh\": {\"type\":\"stdio\",\"command\":\"docker\",\"args\":[\"run\",\"${workspaceFolder}\"],\"env\":{\"GITHUB_PERSONAL_ACCESS_TOKEN\":\"${input:tok}\",\"HOME_DIR\":\"${userHome}/x\",\"P\":\"${env:PATH}\"}},\n    \"web\": {\"type\":\"http\",\"url\":\"https://api.example.com/mcp\",\"headers\":{\"Authorization\":\"Bearer ${input:tok}\"}},\n  },\n}\n");
                        McpImportScanResult scan = await fx.ScanAsync(false, ct).ConfigureAwait(false);
                        McpImportCandidate gh = Find(scan, "gh");
                        MuxAssert.IsTrue(gh.Importable, "importable");
                        MuxAssert.AreEqual("${TOK}", gh.Server.Env["GITHUB_PERSONAL_ACCESS_TOKEN"], "input becomes an env reference");
                        MuxAssert.AreEqual(fx.Home + "/x", gh.Server.Env["HOME_DIR"], "userHome expanded");
                        MuxAssert.AreEqual("${PATH}", gh.Server.Env["P"], "env: prefix dropped");
                        MuxAssert.AreEqual("${workspaceFolder}", gh.Server.Args[1], "workspaceFolder kept in user scope");
                        MuxAssert.IsTrue(gh.Warnings.Any(w => w.Contains("workspaceFolder", StringComparison.Ordinal)), "warned about workspaceFolder");
                        MuxAssert.IsTrue(gh.Warnings.Any(w => w.Contains("TOK", StringComparison.Ordinal)), "warned about the input");
                        McpImportCandidate web = Find(scan, "web");
                        MuxAssert.AreEqual(McpAuthTypeEnum.Bearer, web.Server.Auth.Type, "bearer");
                        MuxAssert.AreEqual("${TOK}", web.Server.Auth.BearerToken, "reference kept, not a secret");
                        MuxAssert.AreEqual(0, web.Secrets.Count, "no literal secret");
                    }
                }),

                Case("VsCodeSettingsAndInsiders", "VS Code: settings.json mcp.servers and the Insiders folder are both read", async ct =>
                {
                    using (McpImportFixture fx = new McpImportFixture(McpImportPlatformEnum.Windows))
                    {
                        fx.WriteAppData("Code/User/settings.json", "{ \"editor.fontSize\": 14, // c\n \"mcp\": { \"servers\": { \"fromSettings\": { \"command\": \"a\" } } } }");
                        fx.WriteAppData("Code - Insiders/User/mcp.json", "{\"servers\":{\"insiders\":{\"command\":\"b\"}}}");
                        fx.WriteProject(".vscode/mcp.json", "{\"servers\":{\"ws\":{\"command\":\"node\",\"args\":[\"${workspaceFolder}/s.js\"]}}}");
                        McpImportScanResult scan = await fx.ScanAsync(true, ct).ConfigureAwait(false);
                        MuxAssert.AreEqual("fromSettings,insiders,ws", Names(scan, "vscode"), "all three");
                        MuxAssert.AreEqual(fx.Project + "/s.js", Find(scan, "ws").Server.Args[0], "workspaceFolder expanded in project scope");
                        MuxAssert.AreEqual(4, scan.Sources.Count(s => s.SourceId == "vscode" && s.Scope == McpImportScopeEnum.User), "stable and Insiders, mcp.json and settings.json");
                    }
                }),

                Case("Gemini", "Gemini CLI: httpUrl is streamable HTTP, url alone is legacy SSE (skipped), command is stdio", async ct =>
                {
                    using (McpImportFixture fx = new McpImportFixture())
                    {
                        fx.WriteHome(".gemini/settings.json", "{\"theme\":\"x\",\"mcpServers\":{\"h\":{\"httpUrl\":\"https://h.example.com/mcp\",\"headers\":{\"X-API-Key\":\"$MY_KEY\"}},\"s\":{\"url\":\"https://s.example.com/sse\"},\"c\":{\"command\":\"python\",\"args\":[\"-m\",\"srv\"],\"cwd\":\"./srv\"}}}");
                        McpImportScanResult scan = await fx.ScanAsync(false, ct).ConfigureAwait(false);
                        McpImportCandidate h = Find(scan, "h");
                        MuxAssert.AreEqual(McpTransportTypeEnum.Http, h.Server.Transport, "httpUrl");
                        MuxAssert.AreEqual(McpAuthTypeEnum.ApiKey, h.Server.Auth.Type, "api key header");
                        MuxAssert.AreEqual("X-API-Key", h.Server.Auth.ApiKeyHeader, "header name");
                        MuxAssert.AreEqual("$MY_KEY", h.Server.Auth.ApiKeyValue, "reference kept");
                        McpImportCandidate s = Find(scan, "s");
                        MuxAssert.AreEqual(McpImportCandidateStatusEnum.Unsupported, s.Status, "sse unsupported");
                        MuxAssert.AreEqual(McpImportReasonCodes.SseUnsupported, s.ReasonCode, "reason");
                        McpImportCandidate c = Find(scan, "c");
                        MuxAssert.IsTrue(c.Importable, "stdio");
                        MuxAssert.IsTrue(c.Warnings.Any(w => w.Contains("cwd", StringComparison.Ordinal)), "cwd warning");
                    }
                }),

                Case("Codex", "Codex: config.toml servers with env, headers from env, bearer variable, disabled, and url-only", async ct =>
                {
                    using (McpImportFixture fx = new McpImportFixture(McpImportPlatformEnum.Linux))
                    {
                        string toml = "model = \"o3\"\n\n[mcp_servers.docs]\ncommand = \"npx\"\nargs = [\"-y\", \"docs-mcp\"]\nenv = { \"LOG\" = \"debug\" }\n\n"
                            + "[mcp_servers.api]\nurl = \"https://api.example.com/mcp\"\nbearer_token_env_var = \"API_TOKEN\"\n\n"
                            + "[mcp_servers.hdr]\nurl = \"https://hdr.example.com/mcp\"\nenv_http_headers = { \"X-Key\" = \"HDR_KEY\" }\n\n"
                            + "[mcp_servers.off]\ncommand = \"x\"\nenabled = false\n\n[mcp_servers.dir]\ncommand = \"y\"\ncwd = \"/w\"\n";
                        fx.WriteHome(".codex/config.toml", toml);
                        McpImportScanResult scan = await fx.ScanAsync(false, ct).ConfigureAwait(false);
                        MuxAssert.AreEqual("docs,api,hdr,off,dir", Names(scan, "codex"), "every server in file order");
                        MuxAssert.AreEqual("debug", Find(scan, "docs").Server.Env["LOG"], "env");
                        McpImportCandidate api = Find(scan, "api");
                        MuxAssert.AreEqual(McpAuthTypeEnum.Bearer, api.Server.Auth.Type, "bearer");
                        MuxAssert.AreEqual("${API_TOKEN}", api.Server.Auth.BearerToken, "bearer from variable");
                        McpImportCandidate hdr = Find(scan, "hdr");
                        MuxAssert.AreEqual("X-Key", hdr.Server.Auth.ApiKeyHeader, "header");
                        MuxAssert.AreEqual("${HDR_KEY}", hdr.Server.Auth.ApiKeyValue, "header from variable");
                        MuxAssert.AreEqual(McpImportCandidateStatusEnum.Disabled, Find(scan, "off").Status, "enabled false");
                        MuxAssert.IsTrue(Find(scan, "dir").Warnings.Count > 0, "cwd warning");
                    }
                }),

                Case("CodexHomeOverride", "Codex: CODEX_HOME moves config.toml; no mcp_servers table means no servers", async ct =>
                {
                    using (McpImportFixture fx = new McpImportFixture())
                    {
                        string codexHome = Path.Combine(fx.Root, "codex-home");
                        Directory.CreateDirectory(codexHome);
                        File.WriteAllText(Path.Combine(codexHome, "config.toml"), "[mcp_servers.moved]\ncommand = \"m\"\n");
                        fx.WriteHome(".codex/config.toml", "model = \"x\"\n");
                        McpImportService service = new McpImportService(fx.ConfigDirectory, new McpImportEnvironment(McpImportPlatformEnum.MacOS, fx.Home, null, codexHome));
                        McpImportScanResult scan = await service.ScanAsync(ct).ConfigureAwait(false);
                        MuxAssert.AreEqual("moved", Names(scan, "codex"), "read from CODEX_HOME");
                        McpImportScanResult plain = await fx.ScanAsync(false, ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(string.Empty, Names(plain, "codex"), "no table, no servers");
                        MuxAssert.IsNull(plain.Sources.Single(s => s.SourceId == "codex").Error, "not an error");
                    }
                }),

                Case("MalformedFiles", "Broken files are reported per file and never stop the other sources", async ct =>
                {
                    using (McpImportFixture fx = new McpImportFixture())
                    {
                        fx.WriteHome(".cursor/mcp.json", "{\"mcpServers\": {\"a\": {\"command\": \"x\",}");
                        fx.WriteHome(".claude.json", "[1, 2]");
                        fx.WriteHome(".gemini/settings.json", "{\"mcpServers\": [\"not an object\"]}");
                        fx.WriteHome(".codex/config.toml", "[mcp_servers.a]\ncommand = \"x\nnext = 1\n");
                        fx.WriteAppData("Claude/claude_desktop_config.json", "{\"mcpServers\":{\"ok\":{\"command\":\"fine\"},\"num\":5}}");
                        McpImportScanResult scan = await fx.ScanAsync(false, ct).ConfigureAwait(false);
                        MuxAssert.Contains("Invalid JSON", Report(scan, "cursor").Error, "cursor syntax error");
                        MuxAssert.Contains("not a JSON object", Report(scan, "claude-code").Error, "array root");
                        MuxAssert.Contains("server list is not a JSON object", Report(scan, "gemini").Error, "server list array");
                        MuxAssert.Contains("Invalid TOML", Report(scan, "codex").Error, "TOML error");
                        MuxAssert.IsNull(Report(scan, "claude-desktop").Error, "good file");
                        MuxAssert.IsTrue(Find(scan, "ok").Importable, "good server still found");
                        McpImportCandidate num = Find(scan, "num");
                        MuxAssert.AreEqual(McpImportCandidateStatusEnum.Invalid, num.Status, "non-object entry is invalid");
                        MuxAssert.AreEqual(McpImportReasonCodes.Incomplete, num.ReasonCode, "incomplete");
                        MuxAssert.IsTrue(num.Warnings.Any(), "says why");
                    }
                }),

                Case("BlankBomAndMissing", "A blank file and a BOM are fine; a missing file is listed as not existing", async ct =>
                {
                    using (McpImportFixture fx = new McpImportFixture())
                    {
                        fx.WriteHome(".cursor/mcp.json", "   \n");
                        fx.WriteHome(".gemini/settings.json", "\uFEFF{\"mcpServers\":{\"b\":{\"command\":\"bom\"}}}");
                        McpImportScanResult scan = await fx.ScanAsync(false, ct).ConfigureAwait(false);
                        McpImportSourceReport cursor = Report(scan, "cursor");
                        MuxAssert.IsTrue(cursor.Exists, "blank exists");
                        MuxAssert.IsNull(cursor.Error, "blank is not an error");
                        MuxAssert.AreEqual(0, cursor.ServerCount, "no servers");
                        MuxAssert.IsTrue(Find(scan, "b").Importable, "BOM skipped");
                        McpImportSourceReport desktop = scan.Sources.First(s => s.SourceId == "claude-desktop");
                        MuxAssert.IsFalse(desktop.Exists, "missing");
                        MuxAssert.IsNull(desktop.Error, "missing is not an error");
                    }
                }),

                Case("OversizedFile", "A file over the size limit is reported and not parsed", async ct =>
                {
                    using (McpImportFixture fx = new McpImportFixture())
                    {
                        fx.WriteHome(".cursor/mcp.json", "{\"mcpServers\":{\"big\":{\"command\":\"" + new string('x', 4096) + "\"}}}");
                        McpImportService service = fx.Service();
                        service.MaxFileBytes = 1024;
                        McpImportScanResult scan = await service.ScanAsync(ct).ConfigureAwait(false);
                        MuxAssert.Contains("1024-byte limit", Report(scan, "cursor").Error, "size error");
                        MuxAssert.IsFalse(scan.Candidates.Any(), "not parsed");
                        service.MaxFileBytes = 1;
                        MuxAssert.AreEqual(1024L, service.MaxFileBytes, "clamped to the 1 KiB floor");
                        service.MaxFileBytes = long.MaxValue;
                        MuxAssert.AreEqual(64L * 1024 * 1024, service.MaxFileBytes, "clamped to the 64 MiB ceiling");
                    }
                }),
            });

            return new TestSuiteDescriptor(SuiteId, "MCP import: sources, path layouts, and file formats", cases);
        }

        private static async Task LayoutAsync(McpImportPlatformEnum platform, CancellationToken ct)
        {
            using (McpImportFixture fx = new McpImportFixture(platform))
            {
                string appDataPrefix = platform == McpImportPlatformEnum.Windows ? "AppData/Roaming/" : platform == McpImportPlatformEnum.MacOS ? "Library/Application Support/" : ".config/";
                fx.WriteHome(appDataPrefix + "Claude/claude_desktop_config.json", Json("desk"));
                fx.WriteHome(appDataPrefix + "Code/User/mcp.json", "{\"servers\":{\"code\":{\"command\":\"code-cmd\"}}}");
                fx.WriteHome(".claude.json", Json("cc"));
                fx.WriteHome(".cursor/mcp.json", Json("cur"));
                fx.WriteHome(".gemini/settings.json", Json("gem"));
                fx.WriteHome(".codex/config.toml", "[mcp_servers.cdx]\ncommand = \"cdx-cmd\"\n");
                McpImportScanResult scan = await fx.ScanAsync(false, ct).ConfigureAwait(false);
                MuxAssert.AreEqual("cc,desk,cur,code,cdx,gem", string.Join(",", scan.Candidates.Select(c => c.Name)), "one per tool, in registry order");
                MuxAssert.IsTrue(scan.Candidates.All(c => c.Importable), "all new");
                MuxAssert.IsTrue(scan.Candidates.All(c => c.Path.StartsWith(fx.Home, StringComparison.Ordinal)), "paths under the fixture home only");
                MuxAssert.IsFalse(scan.Sources.Any(s => s.Scope == McpImportScopeEnum.Project), "no project locations without a project");
            }
        }

        private static string Json(string name)
        {
            return "{\"mcpServers\":{\"" + name + "\":{\"command\":\"" + name + "-cmd\"}}}";
        }

        private static string Names(McpImportScanResult scan, string sourceId)
        {
            return string.Join(",", scan.Candidates.Where(c => c.SourceId == sourceId).Select(c => c.Name));
        }

        private static McpImportCandidate Find(McpImportScanResult scan, string name)
        {
            McpImportCandidate? found = scan.Candidates.FirstOrDefault(c => c.Name == name);
            MuxAssert.IsNotNull(found, "candidate " + name);
            return found!;
        }

        private static McpImportSourceReport Report(McpImportScanResult scan, string sourceId)
        {
            return scan.Sources.First(s => s.SourceId == sourceId && s.Exists);
        }

        private static TestCaseDescriptor Case(string id, string name, Func<CancellationToken, Task> body)
        {
            return new TestCaseDescriptor(SuiteId, id, name, body);
        }
    }
}
