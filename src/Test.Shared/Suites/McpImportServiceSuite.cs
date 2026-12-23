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
    /// The import service end to end over fixture machines: duplicate detection, importing by source or by candidate,
    /// secrets only with consent, dry runs, project files only when named, and remembered answers in mcp-import.json.
    /// </summary>
    public static class McpImportServiceSuite
    {
        private const string SuiteId = "McpImportService";
        private static readonly string Secret = "ghp_" + new string('Q', 18) + "z9y8x7w6v5u4t3s2r1";

        /// <summary>
        /// Build the suite.
        /// </summary>
        /// <returns>The suite.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(
                SuiteId,
                "MCP import: scan, duplicates, import, and remembered answers",
                new List<TestCaseDescriptor>
                {
                    Case("DuplicateAgainstExisting", "A server mux already has, by name or by command, is skipped as a duplicate", async ct =>
                    {
                        using (McpImportFixture fx = new McpImportFixture())
                        {
                            fx.Seed(new McpServerConfig { Name = "fs", Transport = McpTransportTypeEnum.Stdio, Command = "other" },
                                new McpServerConfig { Name = "mine", Transport = McpTransportTypeEnum.Stdio, Command = "npx", Args = new List<string> { "-y", "same" } },
                                new McpServerConfig { Name = "web", Transport = McpTransportTypeEnum.Http, Url = "https://w.example.com", McpPath = "/mcp" });
                            fx.WriteHome(".cursor/mcp.json", "{\"mcpServers\":{\"FS\":{\"command\":\"x\"},\"copy\":{\"command\":\"NPX\",\"args\":[\"-y\",\"same\"]},\"web2\":{\"url\":\"https://W.example.com/mcp\"},\"new\":{\"command\":\"n\"}}}");
                            McpImportScanResult scan = await fx.ScanAsync(false, ct).ConfigureAwait(false);
                            MuxAssert.AreEqual(McpImportReasonCodes.DuplicateName, Find(scan, "FS").ReasonCode, "name, any case");
                            MuxAssert.AreEqual(McpImportReasonCodes.DuplicateDefinition, Find(scan, "copy").ReasonCode, "same command and args");
                            MuxAssert.AreEqual(McpImportReasonCodes.DuplicateDefinition, Find(scan, "web2").ReasonCode, "same URL");
                            MuxAssert.AreEqual(McpImportCandidateStatusEnum.Duplicate, Find(scan, "copy").Status, "status");
                            MuxAssert.IsTrue(Find(scan, "new").Importable, "new one");
                        }
                    }),

                    Case("DuplicateWithinScan", "The first source in registry order wins; later copies by name or command are skipped", async ct =>
                    {
                        using (McpImportFixture fx = new McpImportFixture())
                        {
                            fx.WriteHome(".claude.json", "{\"mcpServers\":{\"github\":{\"command\":\"gh-mcp\"}}}");
                            fx.WriteHome(".cursor/mcp.json", "{\"mcpServers\":{\"github\":{\"command\":\"different\"},\"gh2\":{\"command\":\"gh-mcp\"}}}");
                            McpImportScanResult scan = await fx.ScanAsync(false, ct).ConfigureAwait(false);
                            McpImportCandidate first = scan.Candidates.Single(c => c.SourceId == "claude-code");
                            MuxAssert.IsTrue(first.Importable, "Claude Code first");
                            McpImportCandidate byName = scan.Candidates.Single(c => c.SourceId == "cursor" && c.Name == "github");
                            MuxAssert.AreEqual(McpImportReasonCodes.DuplicateInScan, byName.ReasonCode, "same name later");
                            MuxAssert.Contains("Claude Code", byName.Reason, "names the winner");
                            MuxAssert.AreEqual(McpImportReasonCodes.DuplicateInScan, Find(scan, "gh2").ReasonCode, "same command later");
                        }
                    }),

                    Case("SkippedServersDoNotBlockOthers", "A disabled or invalid server does not count as seen for duplicate checks", async ct =>
                    {
                        using (McpImportFixture fx = new McpImportFixture())
                        {
                            fx.WriteHome(".claude.json", "{\"mcpServers\":{\"x\":{\"command\":\"c\",\"disabled\":true}}}");
                            fx.WriteHome(".cursor/mcp.json", "{\"mcpServers\":{\"x\":{\"command\":\"c\"}}}");
                            McpImportScanResult scan = await fx.ScanAsync(false, ct).ConfigureAwait(false);
                            MuxAssert.IsTrue(scan.Candidates.Single(c => c.SourceId == "cursor").Importable, "the enabled copy imports");
                        }
                    }),

                    Case("ImportBySourceUsesReferences", "Importing a source saves new servers with references, skips the rest, and remembers", async ct =>
                    {
                        using (McpImportFixture fx = new McpImportFixture())
                        {
                            fx.Seed(new McpServerConfig { Name = "old", Transport = McpTransportTypeEnum.Stdio, Command = "o" });
                            fx.WriteHome(".cursor/mcp.json", "{\"mcpServers\":{\"gh\":{\"command\":\"npx\",\"env\":{\"GITHUB_TOKEN\":\"" + Secret + "\"}},\"old\":{\"command\":\"z\"}}}");
                            McpImportResult result = await fx.Service().ImportAsync(new McpImportRequest { Sources = { "cursor" } }, ct).ConfigureAwait(false);
                            MuxAssert.AreEqual("gh", string.Join(",", result.Imported.Select(c => c.Name)), "imported");
                            MuxAssert.AreEqual("old", string.Join(",", result.Skipped.Select(c => c.Name)), "skipped");
                            McpServerConfig saved = fx.Server("gh")!;
                            MuxAssert.AreEqual("${GITHUB_TOKEN}", saved.Env["GITHUB_TOKEN"], "reference saved, not the secret");
                            MuxAssert.DoesNotContain(Secret, File.ReadAllText(Path.Combine(fx.ConfigDirectory, "mcp-servers.json")), "secret not on disk");
                            MuxAssert.AreEqual("o", fx.Server("old")!.Command, "existing server untouched");
                            MuxAssert.Contains("\"accepted\"", fx.ConsentText(), "accepted remembered");
                        }
                    }),

                    Case("ImportWithSecretsConsent", "A server listed in IncludeSecrets is saved with its literal secrets; others keep references", async ct =>
                    {
                        using (McpImportFixture fx = new McpImportFixture())
                        {
                            fx.WriteHome(".cursor/mcp.json", "{\"mcpServers\":{\"a\":{\"command\":\"a\",\"env\":{\"API_KEY\":\"" + Secret + "\"}},\"b\":{\"command\":\"b\",\"env\":{\"API_KEY\":\"" + Secret + "\"}}}}");
                            McpImportRequest request = new McpImportRequest { Sources = { "cursor:user" }, IncludeSecrets = { "CURSOR:USER:A" } };
                            await fx.Service().ImportAsync(request, ct).ConfigureAwait(false);
                            MuxAssert.AreEqual(Secret, fx.Server("a")!.Env["API_KEY"], "consented server keeps the secret");
                            MuxAssert.AreEqual("${API_KEY}", fx.Server("b")!.Env["API_KEY"], "the other gets a reference");
                        }
                    }),

                    Case("ImportByCandidate", "Importing listed candidates imports only those, across sources, and rejects unknown ids", async ct =>
                    {
                        using (McpImportFixture fx = new McpImportFixture())
                        {
                            fx.WriteHome(".cursor/mcp.json", "{\"mcpServers\":{\"one\":{\"command\":\"1\"},\"two\":{\"command\":\"2\"}}}");
                            fx.WriteHome(".gemini/settings.json", "{\"mcpServers\":{\"three\":{\"command\":\"3\"}}}");
                            McpImportResult result = await fx.Service().ImportAsync(new McpImportRequest { CandidateIds = { "cursor:user:two", "gemini:user:three" } }, ct).ConfigureAwait(false);
                            MuxAssert.AreEqual("two,three", string.Join(",", result.Imported.Select(c => c.Name)), "only listed");
                            MuxAssert.IsNull(fx.Server("one"), "unlisted not imported");
                            await MuxAssert.ThrowsAsync<ArgumentException>(() => fx.Service().ImportAsync(new McpImportRequest { CandidateIds = { "cursor:user:ghost" } }, ct), "unknown id").ConfigureAwait(false);
                        }
                    }),

                    Case("DryRunChangesNothing", "A dry run reports what would be imported and saves and remembers nothing", async ct =>
                    {
                        using (McpImportFixture fx = new McpImportFixture())
                        {
                            fx.WriteHome(".cursor/mcp.json", "{\"mcpServers\":{\"d\":{\"command\":\"d\"}}}");
                            McpImportResult result = await fx.Service().ImportAsync(new McpImportRequest { Sources = { "cursor" }, Decline = { "gemini" }, DryRun = true }, ct).ConfigureAwait(false);
                            MuxAssert.IsTrue(result.DryRun, "flagged");
                            MuxAssert.AreEqual(1, result.Imported.Count, "would import");
                            MuxAssert.AreEqual(0, fx.Servers().Count, "nothing saved");
                            MuxAssert.IsNull(fx.ConsentText(), "nothing remembered");
                        }
                    }),

                    Case("RememberFalse", "Remember false imports without writing mcp-import.json", async ct =>
                    {
                        using (McpImportFixture fx = new McpImportFixture())
                        {
                            fx.WriteHome(".cursor/mcp.json", "{\"mcpServers\":{\"r\":{\"command\":\"r\"}}}");
                            await fx.Service().ImportAsync(new McpImportRequest { Sources = { "cursor" }, Remember = false }, ct).ConfigureAwait(false);
                            MuxAssert.IsNotNull(fx.Server("r"), "imported");
                            MuxAssert.IsNull(fx.ConsentText(), "not remembered");
                        }
                    }),

                    Case("ProjectOnlyWhenNamed", "A bare source id never imports a project file; source:project does", async ct =>
                    {
                        using (McpImportFixture fx = new McpImportFixture())
                        {
                            fx.WriteHome(".claude.json", "{\"mcpServers\":{\"u\":{\"command\":\"u\"}}}");
                            fx.WriteProject(".mcp.json", "{\"mcpServers\":{\"p\":{\"command\":\"p\"}}}");
                            McpImportResult user = await fx.Service(true).ImportAsync(new McpImportRequest { Sources = { "claude-code" } }, ct).ConfigureAwait(false);
                            MuxAssert.AreEqual("u", string.Join(",", user.Imported.Select(c => c.Name)), "user only");
                            MuxAssert.IsNull(fx.Server("p"), "project file not imported by default");
                            McpImportResult project = await fx.Service(true).ImportAsync(new McpImportRequest { Sources = { "claude-code:project" } }, ct).ConfigureAwait(false);
                            MuxAssert.AreEqual("p", string.Join(",", project.Imported.Select(c => c.Name)), "named project");
                        }
                    }),

                    Case("SelectorValidation", "Unknown sources and scopes are rejected before anything is read", async ct =>
                    {
                        using (McpImportFixture fx = new McpImportFixture())
                        {
                            McpImportService service = fx.Service();
                            await MuxAssert.ThrowsAsync<ArgumentException>(() => service.ImportAsync(new McpImportRequest { Sources = { "notepad" } }, ct), "unknown tool").ConfigureAwait(false);
                            await MuxAssert.ThrowsAsync<ArgumentException>(() => service.ImportAsync(new McpImportRequest { Sources = { "cursor:global" } }, ct), "unknown scope").ConfigureAwait(false);
                            await MuxAssert.ThrowsAsync<ArgumentException>(() => service.ImportAsync(new McpImportRequest { Decline = { "" } }, ct), "blank decline").ConfigureAwait(false);
                            await MuxAssert.ThrowsAsync<ArgumentNullException>(() => service.ImportAsync(null!, ct), "null request").ConfigureAwait(false);
                            McpImportResult ok = await service.ImportAsync(new McpImportRequest { Sources = { " Cursor:PROJECT " } }, ct).ConfigureAwait(false);
                            MuxAssert.AreEqual(0, ok.Imported.Count, "case and spaces accepted");
                        }
                    }),

                    Case("FileErrorsInResult", "A broken file in an imported source is listed in Errors and not remembered as accepted", async ct =>
                    {
                        using (McpImportFixture fx = new McpImportFixture())
                        {
                            fx.WriteHome(".cursor/mcp.json", "{ broken");
                            McpImportResult result = await fx.Service().ImportAsync(new McpImportRequest { Sources = { "cursor" } }, ct).ConfigureAwait(false);
                            MuxAssert.AreEqual(1, result.Errors.Count, "one error");
                            MuxAssert.Contains("mcp.json", result.Errors[0], "names the file");
                            MuxAssert.DoesNotContain("accepted", fx.ConsentText() ?? string.Empty, "not accepted");
                        }
                    }),

                    Case("NameTakenDuringImport", "A name taken between scan and save is skipped as a duplicate, not an error", async ct =>
                    {
                        using (McpImportFixture fx = new McpImportFixture())
                        {
                            fx.WriteHome(".cursor/mcp.json", "{\"mcpServers\":{\"race\":{\"command\":\"r\"}}}");
                            fx.WriteHome(".gemini/settings.json", "{\"mcpServers\":{\"RACE\":{\"command\":\"other\"}}}");
                            McpImportScanResult scan = await fx.ScanAsync(false, ct).ConfigureAwait(false);
                            MuxAssert.AreEqual(McpImportReasonCodes.DuplicateInScan, scan.Candidates.Single(c => c.SourceId == "gemini").ReasonCode, "scan catches it");
                            McpImportResult result = await fx.Service().ImportAsync(new McpImportRequest { Sources = { "cursor", "gemini" } }, ct).ConfigureAwait(false);
                            MuxAssert.AreEqual(1, result.Imported.Count, "one imported");
                            MuxAssert.AreEqual(1, result.Skipped.Count, "one skipped");
                            MuxAssert.AreEqual(1, fx.Servers().Count, "one saved");
                        }
                    }),

                    Case("DeclineIsRemembered", "Declined sources are remembered and shown on the next scan; accepting replaces the answer", async ct =>
                    {
                        using (McpImportFixture fx = new McpImportFixture())
                        {
                            fx.WriteHome(".cursor/mcp.json", "{\"mcpServers\":{\"c\":{\"command\":\"c\"}}}");
                            McpImportResult declined = await fx.Service().ImportAsync(new McpImportRequest { Decline = { "cursor" } }, ct).ConfigureAwait(false);
                            MuxAssert.AreEqual("cursor:user", string.Join(",", declined.Declined), "declined key");
                            MuxAssert.AreEqual(0, fx.Servers().Count, "nothing imported");
                            McpImportScanResult scan = await fx.ScanAsync(false, ct).ConfigureAwait(false);
                            McpImportSourceReport report = scan.Sources.Single(s => s.SourceId == "cursor");
                            MuxAssert.AreEqual("declined", report.Decision, "decision shown");
                            MuxAssert.IsNotNull(report.DecidedUtc, "when");
                            await fx.Service().ImportAsync(new McpImportRequest { Sources = { "cursor" } }, ct).ConfigureAwait(false);
                            McpImportScanResult again = await fx.ScanAsync(false, ct).ConfigureAwait(false);
                            MuxAssert.AreEqual("accepted", again.Sources.Single(s => s.SourceId == "cursor").Decision, "replaced");
                            List<McpImportConsentEntry> entries = await new McpImportConsentStore(fx.ConfigDirectory).LoadAsync(ct).ConfigureAwait(false);
                            MuxAssert.AreEqual(1, entries.Count, "one entry per file");
                        }
                    }),

                    Case("ConsentStore", "The consent store records, finds, forgets by source or all, and survives a corrupt file", async ct =>
                    {
                        using (McpImportFixture fx = new McpImportFixture())
                        {
                            McpImportConsentStore store = new McpImportConsentStore(fx.ConfigDirectory);
                            MuxAssert.AreEqual(0, (await store.LoadAsync(ct).ConfigureAwait(false)).Count, "missing file is empty");
                            McpImportLocation cursor = new McpImportLocation("cursor", Path.Combine(fx.Home, ".cursor", "mcp.json"), McpImportScopeEnum.User);
                            McpImportLocation gemini = new McpImportLocation("gemini", Path.Combine(fx.Home, ".gemini", "settings.json"), McpImportScopeEnum.User);
                            await store.RecordAsync(new List<McpImportLocation> { cursor }, McpImportDecisionEnum.Declined, ct).ConfigureAwait(false);
                            await store.RecordAsync(new List<McpImportLocation> { gemini }, McpImportDecisionEnum.Accepted, ct).ConfigureAwait(false);
                            List<McpImportConsentEntry> entries = await store.LoadAsync(ct).ConfigureAwait(false);
                            MuxAssert.AreEqual(McpImportDecisionEnum.Declined, McpImportConsentStore.Find(entries, cursor)!.DecisionValue, "cursor declined");
                            MuxAssert.AreEqual(McpImportDecisionEnum.Accepted, McpImportConsentStore.Find(entries, gemini)!.DecisionValue, "gemini accepted");
                            MuxAssert.IsNull(McpImportConsentStore.Find(entries, new McpImportLocation("cursor", Path.Combine(fx.Project, ".cursor", "mcp.json"), McpImportScopeEnum.Project)), "another file of the same tool is unanswered");
                            MuxAssert.IsNull(McpImportConsentStore.Find(entries, new McpImportLocation("gemini", cursor.Path, McpImportScopeEnum.User)), "the source must match too");
                            MuxAssert.AreEqual(1, await store.ForgetAsync(new List<string> { "cursor" }, ct).ConfigureAwait(false), "forget one");
                            MuxAssert.AreEqual(1, (await store.LoadAsync(ct).ConfigureAwait(false)).Count, "one left");
                            MuxAssert.AreEqual(1, await store.ForgetAsync(null, ct).ConfigureAwait(false), "forget all");
                            File.WriteAllText(store.FilePath, "{ not json");
                            MuxAssert.AreEqual(0, (await store.LoadAsync(ct).ConfigureAwait(false)).Count, "corrupt file reads as empty");
                            await store.RecordAsync(new List<McpImportLocation> { cursor }, McpImportDecisionEnum.Accepted, ct).ConfigureAwait(false);
                            MuxAssert.Contains("\"decisions\"", File.ReadAllText(store.FilePath), "rewritten as valid JSON");
                            MuxAssert.AreEqual(McpImportConsentStore.FileName, Path.GetFileName(store.FilePath), "mcp-import.json");
                        }
                    }),

                    Case("ConsentPathCase", "Remembered paths match case-insensitively on macOS and Windows, exactly on Linux", ct =>
                    {
                        McpImportConsentEntry entry = new McpImportConsentEntry { SourceId = "cursor", Path = "/Home/U/.cursor/mcp.json", Decision = "declined" };
                        McpImportLocation lower = new McpImportLocation("cursor", "/home/u/.cursor/mcp.json", McpImportScopeEnum.User);
                        bool insensitive = OperatingSystem.IsMacOS() || OperatingSystem.IsWindows();
                        MuxAssert.AreEqual(insensitive, McpImportConsentStore.Find(new List<McpImportConsentEntry> { entry }, lower) != null, "platform rule");
                        return Task.CompletedTask;
                    }),

                    Case("ConfigDirHonored", "The consent file lives in the configuration directory, so MUX_CONFIG_DIR moves it", async ct =>
                    {
                        using (McpImportFixture fx = new McpImportFixture())
                        {
                            fx.WriteHome(".cursor/mcp.json", "{\"mcpServers\":{\"m\":{\"command\":\"m\"}}}");
                            await fx.Service().ImportAsync(new McpImportRequest { Sources = { "cursor" } }, ct).ConfigureAwait(false);
                            MuxAssert.IsTrue(File.Exists(Path.Combine(fx.ConfigDirectory, "mcp-import.json")), "under the config dir");
                            MuxAssert.IsFalse(File.Exists(Path.Combine(fx.Home, ".mux", "mcp-import.json")), "not under the fake home");
                        }
                    }),

                    Case("Cancellation", "A cancelled token stops the scan", async ct =>
                    {
                        using (McpImportFixture fx = new McpImportFixture())
                        using (CancellationTokenSource cts = new CancellationTokenSource())
                        {
                            cts.Cancel();
                            await MuxAssert.ThrowsAsync<OperationCanceledException>(() => fx.Service().ScanAsync(cts.Token), "cancelled").ConfigureAwait(false);
                        }
                    }),

                    Case("ImportedServersLoad", "Imported servers load through the normal settings path with the right transports", async ct =>
                    {
                        using (McpImportFixture fx = new McpImportFixture())
                        {
                            fx.WriteHome(".claude.json", "{\"mcpServers\":{\"s\":{\"command\":\"npx\",\"args\":[\"-y\",\"p\"]},\"h\":{\"type\":\"http\",\"url\":\"http://127.0.0.1:7777/mcp\",\"headers\":{\"Authorization\":\"Bearer ${TOKEN}\"}}}}");
                            await fx.Service().ImportAsync(new McpImportRequest { Sources = { "claude-code" } }, ct).ConfigureAwait(false);
                            McpServerConfig s = fx.Server("s")!;
                            MuxAssert.AreEqual(McpTransportTypeEnum.Stdio, s.Transport, "stdio");
                            MuxAssert.AreEqual("-y p", string.Join(" ", s.Args), "args");
                            McpServerConfig h = fx.Server("h")!;
                            MuxAssert.AreEqual("http://127.0.0.1:7777", h.Url, "url");
                            MuxAssert.AreEqual("/mcp", h.McpPath, "path");
                            MuxAssert.AreEqual(McpAuthTypeEnum.Bearer, h.Auth.Type, "bearer");
                            MuxAssert.AreEqual("${TOKEN}", h.Auth.BearerToken, "reference");
                        }
                    }),
                });
        }

        private static McpImportCandidate Find(McpImportScanResult scan, string name)
        {
            McpImportCandidate? found = scan.Candidates.FirstOrDefault(c => c.Name == name);
            MuxAssert.IsNotNull(found, "candidate " + name);
            return found!;
        }

        private static TestCaseDescriptor Case(string id, string name, Func<CancellationToken, Task> body)
        {
            return new TestCaseDescriptor(SuiteId, id, name, body);
        }
    }
}
