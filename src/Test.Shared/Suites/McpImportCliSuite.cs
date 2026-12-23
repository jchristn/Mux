namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Runtime.CompilerServices;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Cli.App;
    using Mux.Cli.Commands;
    using Mux.Core.Agent;
    using Mux.Core.Enums;
    using Mux.Core.Jobs;
    using Mux.Core.McpImport;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Test.Shared.Support;
    using Touchstone.Core;
    using TUIKit.Terminal;

    /// <summary>
    /// <c>mux mcp import</c> through the command's test constructor (scripted answers, captured output, a fixture
    /// machine), and the Import row of the TUI's <c>/mcp</c> menu.
    /// </summary>
    public static class McpImportCliSuite
    {
        private const string SuiteId = "McpImportCli";
        private static readonly string Secret = "ghp_" + new string('W', 18) + "m1n2b3v4c5x6z7l8k9";

        /// <summary>
        /// Build the suite.
        /// </summary>
        /// <returns>The suite.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(
                SuiteId,
                "MCP import: the mux mcp import command and the TUI Import row",
                new List<TestCaseDescriptor>
                {
                    Case("BadOptions", "Unknown options, missing values, bad formats, and unknown sources exit 2", async ct =>
                    {
                        using (McpImportFixture fx = new McpImportFixture())
                        {
                            CliRunResult bogus = await RunAsync(fx, string.Empty, false, ct, "--bogus").ConfigureAwait(false);
                            MuxAssert.AreEqual(2, bogus.Exit, "unknown option");
                            MuxAssert.Contains("Usage: mux mcp import", bogus.Error, "usage shown");
                            MuxAssert.AreEqual(2, (await RunAsync(fx, string.Empty, false, ct, "--source").ConfigureAwait(false)).Exit, "missing value");
                            MuxAssert.AreEqual(2, (await RunAsync(fx, string.Empty, false, ct, "--output-format", "yaml").ConfigureAwait(false)).Exit, "bad format");
                            CliRunResult unknown = await RunAsync(fx, string.Empty, false, ct, "--source", "notepad").ConfigureAwait(false);
                            MuxAssert.AreEqual(2, unknown.Exit, "unknown source");
                            MuxAssert.Contains("notepad", unknown.Error, "named");
                        }
                    }),

                    Case("ServeCommandRoutesImport", "mux mcp import is routed through the mcp command", async ct =>
                    {
                        int exit = await new McpServeCommand().RunAsync(new string[] { "import", "--definitely-not-an-option" }, ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(2, exit, "the import parser answered");
                    }),

                    Case("JsonListsWithoutPrompting", "JSON with no sources lists sources and candidates, never prompts, never prints a secret", async ct =>
                    {
                        using (McpImportFixture fx = new McpImportFixture())
                        {
                            fx.WriteHome(".cursor/mcp.json", "{\"mcpServers\":{\"gh\":{\"command\":\"npx\",\"env\":{\"GITHUB_TOKEN\":\"" + Secret + "\"}}}}");
                            CliRunResult run = await RunAsync(fx, "y\ny\n", true, ct, "--output-format", "json").ConfigureAwait(false);
                            MuxAssert.AreEqual(0, run.Exit, "exit");
                            using (JsonDocument doc = JsonDocument.Parse(run.Output))
                            {
                                MuxAssert.IsTrue(doc.RootElement.GetProperty("success").GetBoolean(), "success");
                                JsonElement candidate = doc.RootElement.GetProperty("candidates")[0];
                                MuxAssert.AreEqual("cursor:user:gh", candidate.GetProperty("id").GetString(), "id");
                                MuxAssert.AreEqual("new", candidate.GetProperty("status").GetString(), "status");
                                MuxAssert.AreEqual("user", candidate.GetProperty("scope").GetString(), "scope");
                                MuxAssert.AreEqual("GITHUB_TOKEN", candidate.GetProperty("secrets")[0].GetProperty("key").GetString(), "secret named");
                                MuxAssert.IsTrue(doc.RootElement.GetProperty("sources").GetArrayLength() > 0, "sources");
                            }

                            MuxAssert.DoesNotContain(Secret, run.Output, "no secret in output");
                            MuxAssert.DoesNotContain("[Y/n]", run.Output, "no prompt");
                            MuxAssert.AreEqual(0, fx.Servers().Count, "nothing imported");
                        }
                    }),

                    Case("JsonImport", "JSON with --source imports and reports imported, skipped, declined, and errors", async ct =>
                    {
                        using (McpImportFixture fx = new McpImportFixture())
                        {
                            fx.Seed(new McpServerConfig { Name = "dup", Transport = McpTransportTypeEnum.Stdio, Command = "d" });
                            fx.WriteHome(".cursor/mcp.json", "{\"mcpServers\":{\"a\":{\"command\":\"a\"},\"dup\":{\"command\":\"x\"}}}");
                            CliRunResult run = await RunAsync(fx, string.Empty, false, ct, "--source", "cursor", "--output-format", "json").ConfigureAwait(false);
                            using (JsonDocument doc = JsonDocument.Parse(run.Output))
                            {
                                MuxAssert.AreEqual(1, doc.RootElement.GetProperty("imported").GetArrayLength(), "imported");
                                MuxAssert.AreEqual("duplicate-name", doc.RootElement.GetProperty("skipped")[0].GetProperty("reasonCode").GetString(), "skipped reason");
                                MuxAssert.IsFalse(doc.RootElement.GetProperty("dryRun").GetBoolean(), "not dry");
                            }

                            MuxAssert.IsNotNull(fx.Server("a"), "saved");
                        }
                    }),

                    Case("InteractiveAsksPerSource", "In a terminal each source is asked once: yes imports, no declines and is remembered", async ct =>
                    {
                        using (McpImportFixture fx = new McpImportFixture())
                        {
                            fx.WriteHome(".claude.json", "{\"mcpServers\":{\"cc\":{\"command\":\"c\"}}}");
                            fx.WriteHome(".cursor/mcp.json", "{\"mcpServers\":{\"cur\":{\"command\":\"u\"}}}");
                            CliRunResult run = await RunAsync(fx, "y\nn\n", true, ct).ConfigureAwait(false);
                            MuxAssert.AreEqual(0, run.Exit, "exit");
                            MuxAssert.Contains("Import from Claude Code (new servers: 1)? [Y/n]", run.Output, "asked about Claude Code");
                            MuxAssert.Contains("Import from Cursor (new servers: 1)? [Y/n]", run.Output, "asked about Cursor");
                            MuxAssert.IsNotNull(fx.Server("cc"), "yes imported");
                            MuxAssert.IsNull(fx.Server("cur"), "no not imported");
                            MuxAssert.Contains("You said no to cursor:user", run.Output, "decline reported");

                            CliRunResult again = await RunAsync(fx, string.Empty, true, ct).ConfigureAwait(false);
                            MuxAssert.DoesNotContain("[Y/n]", again.Output, "answered files are not asked again");
                            MuxAssert.Contains("--source cursor:user", again.Output, "says how to import later");
                        }
                    }),

                    Case("EnterDefaults", "Enter means yes for the user's own files and no for a project file", async ct =>
                    {
                        using (McpImportFixture fx = new McpImportFixture())
                        {
                            fx.WriteHome(".claude.json", "{\"mcpServers\":{\"user1\":{\"command\":\"u\"}}}");
                            fx.WriteProject(".mcp.json", "{\"mcpServers\":{\"proj1\":{\"command\":\"p\"}}}");
                            CliRunResult run = await RunAsync(fx, "\n\n", true, ct, "--cwd", fx.Project).ConfigureAwait(false);
                            MuxAssert.Contains("[y/N]", run.Output, "project question defaults to no");
                            MuxAssert.Contains("Anyone who can commit to the project can change it", run.Output, "project warning");
                            MuxAssert.IsNotNull(fx.Server("user1"), "user imported on Enter");
                            MuxAssert.IsNull(fx.Server("proj1"), "project declined on Enter");
                        }
                    }),

                    Case("EndOfInputIsNo", "End of input answers no, even where the default is yes", async ct =>
                    {
                        using (McpImportFixture fx = new McpImportFixture())
                        {
                            fx.WriteHome(".cursor/mcp.json", "{\"mcpServers\":{\"e\":{\"command\":\"e\"}}}");
                            await RunAsync(fx, string.Empty, true, ct).ConfigureAwait(false);
                            MuxAssert.IsNull(fx.Server("e"), "nothing imported");
                        }
                    }),

                    Case("AllAndProjectFlags", "--all imports every user source; project files only with --project", async ct =>
                    {
                        using (McpImportFixture fx = new McpImportFixture())
                        {
                            fx.WriteHome(".claude.json", "{\"mcpServers\":{\"a1\":{\"command\":\"1\"}}}");
                            fx.WriteHome(".gemini/settings.json", "{\"mcpServers\":{\"a2\":{\"command\":\"2\"}}}");
                            fx.WriteProject(".cursor/mcp.json", "{\"mcpServers\":{\"a3\":{\"command\":\"3\"}}}");
                            CliRunResult all = await RunAsync(fx, string.Empty, false, ct, "--all", "--cwd", fx.Project).ConfigureAwait(false);
                            MuxAssert.Contains("Imported: 2. Skipped: 0.", all.Output, "summary");
                            MuxAssert.IsNull(fx.Server("a3"), "project skipped");
                            await RunAsync(fx, string.Empty, false, ct, "--all", "--project", "--cwd", fx.Project).ConfigureAwait(false);
                            MuxAssert.IsNotNull(fx.Server("a3"), "project with --project");
                        }
                    }),

                    Case("DryRun", "--dry-run lists what would be imported and saves nothing", async ct =>
                    {
                        using (McpImportFixture fx = new McpImportFixture())
                        {
                            fx.WriteHome(".cursor/mcp.json", "{\"mcpServers\":{\"dry\":{\"command\":\"d\"}}}");
                            CliRunResult run = await RunAsync(fx, string.Empty, false, ct, "--all", "--dry-run").ConfigureAwait(false);
                            MuxAssert.Contains("Would import dry from Cursor", run.Output, "would import");
                            MuxAssert.Contains("Dry run, nothing saved", run.Output, "summary");
                            MuxAssert.AreEqual(0, fx.Servers().Count, "nothing saved");
                            MuxAssert.IsNull(fx.ConsentText(), "nothing remembered");
                        }
                    }),

                    Case("SecretsAskedPerServer", "A server with a literal secret is asked about (default no) and gets a reference otherwise", async ct =>
                    {
                        using (McpImportFixture fx = new McpImportFixture())
                        {
                            fx.WriteHome(".cursor/mcp.json", "{\"mcpServers\":{\"s1\":{\"command\":\"1\",\"env\":{\"API_KEY\":\"" + Secret + "\"}},\"s2\":{\"command\":\"2\",\"env\":{\"API_KEY\":\"" + Secret + "\"}}}}");
                            CliRunResult run = await RunAsync(fx, "y\n\n", true, ct, "--source", "cursor").ConfigureAwait(false);
                            MuxAssert.Contains("Copy the literal secrets of s1 (API_KEY)", run.Output, "asked for s1");
                            MuxAssert.AreEqual(Secret, fx.Server("s1")!.Env["API_KEY"], "yes copies");
                            MuxAssert.AreEqual("${API_KEY}", fx.Server("s2")!.Env["API_KEY"], "Enter keeps a reference");
                            MuxAssert.Contains("Set API_KEY in your environment so s2 can start", run.Output, "tells the user what to set");
                            MuxAssert.DoesNotContain(Secret, run.Output, "never echoed");
                        }
                    }),

                    Case("IncludeSecretsFlag", "--include-secrets by name or all copies without asking; otherwise non-interactive keeps references", async ct =>
                    {
                        using (McpImportFixture fx = new McpImportFixture())
                        {
                            fx.WriteHome(".cursor/mcp.json", "{\"mcpServers\":{\"k1\":{\"command\":\"1\",\"env\":{\"API_KEY\":\"" + Secret + "\"}},\"k2\":{\"command\":\"2\",\"env\":{\"API_KEY\":\"" + Secret + "\"}}}}");
                            await RunAsync(fx, string.Empty, false, ct, "--source", "cursor", "--include-secrets", "k1").ConfigureAwait(false);
                            MuxAssert.AreEqual(Secret, fx.Server("k1")!.Env["API_KEY"], "named copies");
                            MuxAssert.AreEqual("${API_KEY}", fx.Server("k2")!.Env["API_KEY"], "unnamed keeps a reference");
                        }

                        using (McpImportFixture fx = new McpImportFixture())
                        {
                            fx.WriteHome(".cursor/mcp.json", "{\"mcpServers\":{\"k3\":{\"command\":\"3\",\"env\":{\"API_KEY\":\"" + Secret + "\"}}}}");
                            await RunAsync(fx, string.Empty, false, ct, "--source", "cursor", "--include-secrets", "all").ConfigureAwait(false);
                            MuxAssert.AreEqual(Secret, fx.Server("k3")!.Env["API_KEY"], "all copies");
                        }
                    }),

                    Case("NonInteractiveNeedsSources", "Without a terminal and without sources nothing is imported and the user is told how", async ct =>
                    {
                        using (McpImportFixture fx = new McpImportFixture())
                        {
                            fx.WriteHome(".cursor/mcp.json", "{\"mcpServers\":{\"n\":{\"command\":\"n\"}}}");
                            CliRunResult run = await RunAsync(fx, "y\n", false, ct).ConfigureAwait(false);
                            MuxAssert.Contains("Name sources with --source", run.Output, "hint");
                            MuxAssert.Contains("+ n", run.Output, "lists what it found");
                            MuxAssert.AreEqual(0, fx.Servers().Count, "nothing imported");
                        }
                    }),

                    Case("NothingFound", "With no other tool configured the command says so and exits 0", async ct =>
                    {
                        using (McpImportFixture fx = new McpImportFixture())
                        {
                            CliRunResult run = await RunAsync(fx, string.Empty, true, ct).ConfigureAwait(false);
                            MuxAssert.AreEqual(0, run.Exit, "exit");
                            MuxAssert.Contains("No MCP servers were found", run.Output, "message");
                        }
                    }),

                    Case("ListAndForget", "--list only lists; --forget clears remembered answers by source", async ct =>
                    {
                        using (McpImportFixture fx = new McpImportFixture())
                        {
                            fx.WriteHome(".cursor/mcp.json", "{\"mcpServers\":{\"l\":{\"command\":\"l\"}}}");
                            CliRunResult list = await RunAsync(fx, string.Empty, true, ct, "--list", "--source", "cursor").ConfigureAwait(false);
                            MuxAssert.Contains("+ l", list.Output, "listed");
                            MuxAssert.AreEqual(0, fx.Servers().Count, "nothing imported by --list");
                            await RunAsync(fx, "n\n", true, ct).ConfigureAwait(false);
                            MuxAssert.Contains("declined", fx.ConsentText(), "declined remembered");
                            CliRunResult forget = await RunAsync(fx, string.Empty, false, ct, "--forget", "--source", "cursor").ConfigureAwait(false);
                            MuxAssert.Contains("Forgot remembered answers: 1.", forget.Output, "forgot one");
                            CliRunResult asked = await RunAsync(fx, "y\n", true, ct).ConfigureAwait(false);
                            MuxAssert.Contains("[Y/n]", asked.Output, "asked again after forgetting");
                            MuxAssert.AreEqual(2, (await RunAsync(fx, string.Empty, false, ct, "--forget", "--source", "nope").ConfigureAwait(false)).Exit, "unknown source to forget");
                        }
                    }),

                    Case("TuiImportRow", "The /mcp menu has an Import row that imports the chosen source and shows a notice", async ct =>
                    {
                        using (McpImportFixture fx = new McpImportFixture())
                        using (SettingsLoader.PushConfigDirectoryOverride(fx.ConfigDirectory))
                        using (McpImportEnvironment.PushOverride((string? project) => fx.Environment(false)))
                        {
                            fx.WriteHome(".cursor/mcp.json", "{\"mcpServers\":{\"tuiserver\":{\"command\":\"t\"}}}");
                            HeadlessBackend backend = new HeadlessBackend(160, 40);
                            await using (JobManager manager = new JobManager(EchoRunner, maxConcurrency: 2))
                            using (MuxTuiApp app = new MuxTuiApp(backend, manager, "demo", ApprovalPolicyEnum.AutoApprove, null, "endpoint", "model"))
                            {
                                Feed(backend, app, "/mcp\r");
                                await WaitUntilAsync(() => app.IsModalActive, ct).ConfigureAwait(false);
                                app.Start();
                                app.RenderOnce();
                                MuxAssert.Contains("Import from other tools", backend.PeekOutput(), "the menu has the Import row");
                                backend.TakeOutput();
                                Feed(backend, app, "i");
                                await WaitUntilAsync(() =>
                                {
                                    app.RenderOnce();
                                    return app.IsModalActive && backend.PeekOutput().Contains("Import MCP servers from other tools", StringComparison.Ordinal);
                                }, ct).ConfigureAwait(false);
                                MuxAssert.Contains("tuiserver", backend.PeekOutput(), "the source row lists its servers");
                                Feed(backend, app, "\r");
                                await WaitUntilAsync(() => fx.Server("tuiserver") != null, ct).ConfigureAwait(false);
                                MuxAssert.IsNotNull(fx.Server("tuiserver"), "imported");
                            }
                        }
                    }),
                });
        }

        private static async Task<CliRunResult> RunAsync(McpImportFixture fx, string input, bool interactive, CancellationToken ct, params string[] args)
        {
            StringWriter output = new StringWriter();
            StringWriter error = new StringWriter();
            McpImportCommand command = new McpImportCommand(new StringReader(input), output, error, interactive, fx.Factory(), fx.ConfigDirectory);
            int exit = await command.RunAsync(args, ct).ConfigureAwait(false);
            return new CliRunResult(exit, output.ToString(), error.ToString());
        }

        private static void Feed(HeadlessBackend backend, MuxTuiApp app, string input)
        {
            backend.FeedInput(input);
            app.PumpInputOnce();
        }

        private static async Task WaitUntilAsync(Func<bool> condition, CancellationToken cancellationToken)
        {
            using (CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30)))
            using (CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token))
            {
                while (!condition())
                {
                    await Task.Delay(10, linked.Token).ConfigureAwait(false);
                }
            }
        }

        private static async IAsyncEnumerable<AgentEvent> EchoRunner(Job job, string prompt, [EnumeratorCancellation] CancellationToken ct)
        {
            await Task.CompletedTask.ConfigureAwait(false);
            yield return new RunCompletedEvent { RunId = Guid.NewGuid().ToString("N"), Status = "completed", IterationsCompleted = 1, DurationMs = 1 };
        }

        private static TestCaseDescriptor Case(string id, string name, Func<CancellationToken, Task> body)
        {
            return new TestCaseDescriptor(SuiteId, id, name, body);
        }
    }
}
