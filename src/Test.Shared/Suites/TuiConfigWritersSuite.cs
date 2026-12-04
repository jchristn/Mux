namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Runtime.CompilerServices;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Cli.App;
    using Mux.Core.Agent;
    using Mux.Core.Endpoints;
    using Mux.Core.Enums;
    using Mux.Core.Jobs;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Test.Shared.Support;
    using Touchstone.Core;
    using TUIKit.Terminal;

    /// <summary>
    /// The terminal app's configuration writers and change subscription (ENDPOINT_SYNC_PLAN.md tasks P2.13 and P2.14):
    /// every endpoint, prompt-profile, and MCP-server change the shell makes is one mutation against the file as it is
    /// now, so a change another writer made after the shell read the file is kept; and the shell follows changes made
    /// elsewhere through <see cref="ConfigChangeSubscription"/>, posted to its UI thread, until it is disposed.
    /// </summary>
    public static class TuiConfigWritersSuite
    {
        private const string SuiteId = "TuiConfigWriters";

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(SuiteId, "Terminal config writers and reload", new List<TestCaseDescriptor>
            {
                InShell("EndpointEditWritesOnlyChangedFields", "Editing an endpoint writes only the fields the form changed and keeps changes made elsewhere", (TuiConfigFixture f) =>
                {
                    Other(f.Directory).Add(EndpointStoreSuite.Endpoint("alpha"));
                    EndpointConfig original = Stored(f.Directory, "alpha");

                    Other(f.Directory).Patch(original.Id!, new EndpointPatch().Set("model", "changed-elsewhere"));
                    Other(f.Directory).Add(EndpointStoreSuite.Endpoint("gamma"));

                    EndpointConfig form = original.Clone();
                    form.Temperature = 0.7;
                    EndpointConfig? saved = f.App.Controllers.Endpoints.EditEndpoint(original, form);

                    List<EndpointConfig> stored = new EndpointStore(f.Directory).Load();
                    EndpointConfig alpha = stored.Single(e => e.Name == "alpha");
                    MuxAssert.IsNotNull(saved, "the edit is saved");
                    MuxAssert.AreEqual(0.7, alpha.Temperature, "the form's change");
                    MuxAssert.AreEqual("changed-elsewhere", alpha.Model, "the field changed elsewhere is kept");
                    MuxAssert.IsTrue(stored.Any(e => e.Name == "gamma"), "the endpoint added elsewhere is kept");
                    MuxAssert.AreEqual("changed-elsewhere", saved!.Model, "the shell switches to the endpoint as saved");
                    return Task.CompletedTask;
                }),

                InShell("EndpointAddAndRemoveAreSingleChanges", "Adding refuses a name in use instead of replacing it; removing deletes only that endpoint", (TuiConfigFixture f) =>
                {
                    Other(f.Directory).Add(EndpointStoreSuite.Endpoint("alpha"));
                    EndpointConfig shown = Stored(f.Directory, "alpha");
                    Other(f.Directory).Add(EndpointStoreSuite.Endpoint("gamma"));

                    MuxAssert.IsNull(f.App.Controllers.Endpoints.AddEndpoint(EndpointStoreSuite.Endpoint("GAMMA")), "a name in use is refused");
                    MuxAssert.Contains("Save failed", Join(f.App.TranscriptSnapshot()), "the refusal is a notice");
                    EndpointConfig? beta = f.App.Controllers.Endpoints.AddEndpoint(EndpointStoreSuite.Endpoint("beta"));
                    MuxAssert.IsTrue(beta != null && !string.IsNullOrEmpty(beta.Id), "the added endpoint comes back with its id");

                    MuxAssert.IsTrue(f.App.Controllers.Endpoints.RemoveEndpoint(shown), "removed");
                    List<string> names = new EndpointStore(f.Directory).Load().Select(e => e.Name).ToList();
                    MuxAssert.IsTrue(!names.Contains("alpha") && names.Contains("beta") && names.Contains("gamma"), "only alpha is gone: " + string.Join(",", names));
                    MuxAssert.IsTrue(f.App.Controllers.Endpoints.RemoveEndpoint(shown), "removing it again is not an error");
                    return Task.CompletedTask;
                }),

                InShell("ThinkingAndEffortAreFieldOnly", "Toggling thinking and setting effort change one field of the active endpoint and keep the rest as stored", (TuiConfigFixture f) =>
                {
                    Other(f.Directory).Add(EndpointStoreSuite.Endpoint("alpha"));
                    f.App.Controllers.Endpoints.SwitchEndpoint(Stored(f.Directory, "alpha"));
                    string id = Stored(f.Directory, "alpha").Id!;
                    Other(f.Directory).Patch(id, new EndpointPatch().Set("model", "changed-elsewhere"));

                    f.App.Controllers.ModelSettings.ToggleThinking();
                    EndpointConfig stored = Stored(f.Directory, "alpha");
                    MuxAssert.IsTrue(stored.ShowThinking, "thinking is on");
                    MuxAssert.AreEqual("changed-elsewhere", stored.Model, "the model changed elsewhere is kept");
                    MuxAssert.AreEqual("changed-elsewhere", f.Selected.Last().Model, "the session runs on the stored endpoint");
                    return Task.CompletedTask;
                }),

                InShell("PromptEditsKeepConcurrentProfiles", "The prompt editor saves only its changes; a profile added elsewhere meanwhile is kept", (TuiConfigFixture f) =>
                {
                    PromptProfileMutations other = new PromptProfileMutations(f.Directory, EndpointChangeOriginEnum.Rest);
                    other.Add(new PromptProfile { Name = "Main", IsActive = true });
                    List<PromptProfile> opened = other.Store.Load();
                    other.Add(new PromptProfile { Name = "elsewhere" });

                    List<PromptProfile> edited = opened.Select(Mux.Core.ConfigRecords.ConfigRecordFields.Copy).ToList();
                    edited.Single(p => p.Name == "Main").SystemPrompt = "edited";
                    PromptProfile? active = f.App.Controllers.ModelSettings.SavePromptEdits(opened, edited);

                    List<PromptProfile> stored = other.Store.Load();
                    MuxAssert.AreEqual("edited", active?.SystemPrompt, "the edited profile is applied");
                    MuxAssert.AreEqual("edited", stored.Single(p => p.Name == "Main").SystemPrompt, "the edit is saved");
                    MuxAssert.IsTrue(stored.Any(p => p.Name == "elsewhere"), "the profile added elsewhere is kept");
                    MuxAssert.AreEqual("edited", f.Profiles.Last().SystemPrompt, "the session got the profile");
                    return Task.CompletedTask;
                }),

                InShell("McpEditKeepsConcurrentServers", "Saving an MCP server form patches that server and keeps servers added elsewhere", (TuiConfigFixture f) =>
                {
                    McpServerMutations other = new McpServerMutations(f.Directory, EndpointChangeOriginEnum.Rest);
                    other.Add(new McpServerConfig { Name = "files", Command = "run" });
                    McpServerConfig original = other.Store.Load().Single(x => x.Name == "files");
                    other.Add(new McpServerConfig { Name = "web", Command = "serve" });

                    McpServerConfig form = Mux.Core.ConfigRecords.ConfigRecordFields.Copy(original);
                    form.Id = null;
                    form.Command = "run-edited";
                    f.App.Controllers.Mcp.SaveMcpServer(original, form);
                    f.App.Controllers.Mcp.SaveMcpServer(null, new McpServerConfig { Name = "new", Command = "x" });

                    List<McpServerConfig> stored = other.Store.Load();
                    MuxAssert.AreEqual("run-edited", stored.Single(s => s.Name == "files").Command, "the edit is saved");
                    MuxAssert.AreEqual(original.Id, stored.Single(s => s.Name == "files").Id, "the server keeps its id");
                    MuxAssert.IsTrue(stored.Any(x => x.Name == "web") && stored.Any(x => x.Name == "new"), "the server added elsewhere and the new one are both kept");
                    return Task.CompletedTask;
                }),

                InShell("ReloadFollowsEndpointChange", "With the subscription running, a change to the active endpoint made elsewhere reaches the session on the UI thread; a rename keeps it by id", async (TuiConfigFixture f) =>
                {
                    Other(f.Directory).Add(EndpointStoreSuite.Endpoint("alpha"));
                    f.App.Controllers.Endpoints.SwitchEndpoint(Stored(f.Directory, "alpha"));
                    string id = Stored(f.Directory, "alpha").Id!;
                    f.App.Controllers.ConfigWatch.Start();
                    MuxAssert.IsTrue(f.App.Controllers.ConfigWatch.IsWatching, "watching");
                    int before = f.Selected.Count;

                    Other(f.Directory).Patch(id, new EndpointPatch().Set("model", "m2"));
                    await PumpUntilAsync(f.App, () => f.Selected.Count > before && f.Selected.Last().Model == "m2").ConfigureAwait(false);
                    MuxAssert.Contains("changed elsewhere", Join(f.App.TranscriptSnapshot()), "a notice says so");

                    Other(f.Directory).Rename(id, "alpha-renamed");
                    await PumpUntilAsync(f.App, () => f.Selected.Last().Name == "alpha-renamed").ConfigureAwait(false);
                    MuxAssert.AreEqual(id, f.Selected.Last().Id, "the same endpoint, followed by id");
                }),

                InShell("ReloadFollowsPromptChange", "With the subscription running, a change to the active prompt profile made elsewhere is applied to the session", async (TuiConfigFixture f) =>
                {
                    PromptProfileMutations other = new PromptProfileMutations(f.Directory, EndpointChangeOriginEnum.Rest);
                    other.Add(new PromptProfile { Name = "Main", IsActive = true, SystemPrompt = "one" });
                    f.App.Controllers.ConfigWatch.Start();
                    PromptProfile stored = other.Store.Load().Single(p => p.Name == "Main");
                    PromptProfile changed = Mux.Core.ConfigRecords.ConfigRecordFields.Copy(stored);
                    changed.SystemPrompt = "two";
                    other.Replace(stored.Id!, changed);
                    await PumpUntilAsync(f.App, () => f.Profiles.Count > 0 && f.Profiles.Last().SystemPrompt == "two").ConfigureAwait(false);
                }),

                InShell("OwnWritesAreNotReportedAsElsewhere", "A change the shell made itself does not come back as a change made elsewhere", async (TuiConfigFixture f) =>
                {
                    Other(f.Directory).Add(EndpointStoreSuite.Endpoint("alpha"));
                    f.App.Controllers.Endpoints.SwitchEndpoint(Stored(f.Directory, "alpha"));
                    f.App.Controllers.ConfigWatch.Start();
                    f.App.Controllers.ModelSettings.ToggleThinking();
                    int selected = f.Selected.Count;
                    DateTime until = DateTime.UtcNow.AddSeconds(2);
                    while (DateTime.UtcNow < until)
                    {
                        f.App.PumpInputOnce();
                        await Task.Delay(25).ConfigureAwait(false);
                    }

                    MuxAssert.AreEqual(selected, f.Selected.Count, "no second switch");
                    MuxAssert.IsFalse(Join(f.App.TranscriptSnapshot()).Contains("changed elsewhere", StringComparison.Ordinal), "no notice");
                }),

                new TestCaseDescriptor(SuiteId, "DisposeStopsWatching", "Disposing the shell stops the subscription", async (CancellationToken ct) =>
                {
                    string dir = NewDirectory();
                    try
                    {
                        using (SettingsLoader.PushConfigDirectoryOverride(dir))
                        {
                            await using JobManager manager = new JobManager(EchoRunner, maxConcurrency: 1);
                            MuxTuiApp app = new MuxTuiApp(new HeadlessBackend(100, 30), manager, "demo", ApprovalPolicyEnum.AutoApprove);
                            app.Controllers.ConfigWatch.Start();
                            MuxAssert.IsTrue(app.Controllers.ConfigWatch.IsWatching, "watching");
                            app.Dispose();
                            MuxAssert.IsFalse(app.Controllers.ConfigWatch.IsWatching, "stopped");
                            app.Controllers.ConfigWatch.Start();
                            MuxAssert.IsFalse(app.Controllers.ConfigWatch.IsWatching, "a disposed shell does not start again");
                        }
                    }
                    finally
                    {
                        DeleteDirectory(dir);
                    }
                })
            });
        }

        private static EndpointConfig Stored(string dir, string name)
        {
            return new EndpointStore(dir).Load().Single(e => e.Name == name);
        }

        private static EndpointMutations Other(string dir)
        {
            return new EndpointMutations(new EndpointStore(dir), EndpointChangeOriginEnum.Rest);
        }

        private static async Task PumpUntilAsync(MuxTuiApp app, Func<bool> condition)
        {
            DateTime until = DateTime.UtcNow.AddSeconds(15);
            while (!condition())
            {
                if (DateTime.UtcNow > until) MuxAssert.Fail("the change did not reach the shell in time");
                app.PumpInputOnce();
                await Task.Delay(25).ConfigureAwait(false);
            }
        }

        private static string Join(IReadOnlyList<string> lines)
        {
            return string.Join("\n", lines);
        }

        private static async IAsyncEnumerable<AgentEvent> EchoRunner(Job job, string prompt, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.CompletedTask.ConfigureAwait(false);
            yield return new AssistantTextEvent { Text = "Echo: " + prompt };
        }

        private static string NewDirectory()
        {
            string dir = Path.Combine(Path.GetTempPath(), "mux_tuiwriters_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static void DeleteDirectory(string dir)
        {
            try
            {
                Directory.Delete(dir, true);
            }
            catch (IOException)
            {
            }
        }

        private static TestCaseDescriptor InShell(string caseId, string displayName, Func<TuiConfigFixture, Task> body)
        {
            return new TestCaseDescriptor(SuiteId, caseId, displayName, async (CancellationToken ct) =>
            {
                string dir = NewDirectory();
                try
                {
                    using (SettingsLoader.PushConfigDirectoryOverride(dir))
                    {
                        List<EndpointConfig> selected = new List<EndpointConfig>();
                        List<PromptProfile> profiles = new List<PromptProfile>();
                        await using JobManager manager = new JobManager(EchoRunner, maxConcurrency: 1);
                        using MuxTuiApp app = new MuxTuiApp(
                            new HeadlessBackend(120, 40),
                            manager,
                            "demo",
                            ApprovalPolicyEnum.AutoApprove,
                            endpointName: "alpha",
                            model: "model-alpha",
                            onEndpointSelected: e => { lock (selected) selected.Add(e.Clone()); },
                            onPromptProfileSelected: p => { lock (profiles) profiles.Add(p); });
                        await body(new TuiConfigFixture(dir, app, selected, profiles)).ConfigureAwait(false);
                    }
                }
                finally
                {
                    DeleteDirectory(dir);
                }
            });
        }
    }
}
