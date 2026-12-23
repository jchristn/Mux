namespace Test.Shared.Suites.Verify
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Agent;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Plugins;

    /// <summary>
    /// End-to-end verify cases: real agent runs against a mock model with real shell commands.
    /// </summary>
    public static class VerifyAgentRunCases
    {
        #region Private-Members

        private const string FixPrompt = "zq1";
        private const string BrokenCallId = "call_broken";
        private const string FixedCallId = "call_fixed_second_write_tool";

        #endregion

        #region Public-Methods

        /// <summary>
        /// Registers the cases.
        /// </summary>
        /// <param name="add">Adds an asynchronous case.</param>
        public static void Register(Action<string, string, Func<CancellationToken, Task>> add)
        {
            add("RunFailureIsFixedByTheModel", "A failing verify goes back to the model, which fixes the file, and verify then passes", (CancellationToken ct) => VerifyTestSupport.WithTempAsync(async (string dir) =>
            {
                using (MockHttpServer server = new MockHttpServer())
                {
                    RegisterFixScript(server, dir);
                    server.Start();
                    List<AgentEvent> events = await RunAsync(server, dir, Settings(VerifyTestSupport.FileContainsCommand("app.txt", "FIXED"), 2), FixPrompt, ct).ConfigureAwait(false);
                    List<VerifyCompletedEvent> completed = events.OfType<VerifyCompletedEvent>().ToList();
                    MuxAssert.AreEqual(2, events.OfType<VerifyStartedEvent>().Count(), "two verify starts");
                    MuxAssert.AreEqual(2, completed.Count, "two verify results");
                    MuxAssert.AreEqual(VerifyCompletedEvent.OutcomeHandedBack, completed[0].Outcome, "first handed back");
                    MuxAssert.Contains("BROKEN", completed[0].Output, "first output shows the file");
                    MuxAssert.AreEqual(VerifyCompletedEvent.OutcomePassed, completed[1].Outcome, "second passed");
                    MuxAssert.AreEqual(4, server.ReceivedRequests.Count, "four model calls");
                    MuxAssert.Contains("The verify command", server.ReceivedRequests[2], "model saw the failure");
                    MuxAssert.Contains("BROKEN", server.ReceivedRequests[2], "model saw the output");
                    MuxAssert.AreEqual("FIXED", File.ReadAllText(Path.Combine(dir, "app.txt")), "file fixed");
                    MuxAssert.AreEqual("completed", events.OfType<RunCompletedEvent>().Single().Status, "completed");
                    AssertOrder(events);
                }
            }));
            add("RunWithoutChangesSkipsVerify", "A run that changes no files never runs verify", (CancellationToken ct) => VerifyTestSupport.WithTempAsync(async (string dir) =>
            {
                using (MockHttpServer server = new MockHttpServer())
                {
                    server.RegisterStreamingResponse("quiet question", new List<string> { AgentTestHarness.BuildTextSseChunk("Just an answer.") });
                    server.Start();
                    List<AgentEvent> events = await RunAsync(server, dir, Settings("exit 9", 2), "quiet question", ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(0, events.OfType<VerifyStartedEvent>().Count(), "no verify");
                    MuxAssert.AreEqual(1, server.ReceivedRequests.Count, "one model call");
                }
            }));
            add("RunWithOnlyReadsSkipsVerify", "A run that only reads files never runs verify", (CancellationToken ct) => VerifyTestSupport.WithTempAsync(async (string dir) =>
            {
                string target = Path.Combine(dir, "readme.txt");
                File.WriteAllText(target, "READ_ME");
                using (MockHttpServer server = new MockHttpServer())
                {
                    server.RegisterStreamingResponse("reader run", new List<string> { ToolCallChunk("read_file", "call_read_only_tool", "{\"file_path\":" + JsonSerializer.Serialize(target) + "}") });
                    server.RegisterStreamingResponse("call_read_only_tool", new List<string> { AgentTestHarness.BuildTextSseChunk("It says READ_ME.") });
                    server.Start();
                    List<AgentEvent> events = await RunAsync(server, dir, Settings("exit 9", 2), "reader run", ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(1, events.OfType<ToolCallCompletedEvent>().Count(), "the read ran");
                    MuxAssert.AreEqual(0, events.OfType<VerifyStartedEvent>().Count(), "no verify");
                }
            }));
            add("RunVerifyOffByDefault", "With no verify settings a run that changes files behaves as before", (CancellationToken ct) => VerifyTestSupport.WithTempAsync(async (string dir) =>
            {
                using (MockHttpServer server = new MockHttpServer())
                {
                    RegisterFixScript(server, dir);
                    server.Start();
                    List<AgentEvent> events = await RunAsync(server, dir, null, FixPrompt, ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(0, events.OfType<VerifyStartedEvent>().Count(), "no verify");
                    MuxAssert.AreEqual(2, server.ReceivedRequests.Count, "write then answer");
                    List<AgentEvent> blank = await RunAsync(server, dir, new VerifySettings { Command = "  " }, FixPrompt, ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(0, blank.OfType<VerifyStartedEvent>().Count(), "blank command is off");
                }
            }));
            add("RunLimitReachedEndsRun", "When the model keeps failing, verify stops at the limit and the run completes", (CancellationToken ct) => VerifyTestSupport.WithTempAsync(async (string dir) =>
            {
                using (MockHttpServer server = new MockHttpServer())
                {
                    RegisterFixScript(server, dir, "STILL_BROKEN");
                    server.Start();
                    List<AgentEvent> events = await RunAsync(server, dir, Settings(VerifyTestSupport.FileContainsCommand("app.txt", "FIXED"), 1), FixPrompt, ct).ConfigureAwait(false);
                    List<string> outcomes = events.OfType<VerifyCompletedEvent>().Select((VerifyCompletedEvent e) => e.Outcome).ToList();
                    MuxAssert.AreEqual(2, outcomes.Count, "two verify results: " + string.Join(",", outcomes));
                    MuxAssert.AreEqual(VerifyCompletedEvent.OutcomeHandedBack, outcomes[0], "first handed back");
                    MuxAssert.AreEqual(VerifyCompletedEvent.OutcomeLimitReached, outcomes[1], "second hit the limit");
                    MuxAssert.AreEqual(4, server.ReceivedRequests.Count, "no model call after the limit");
                    MuxAssert.AreEqual("completed", events.OfType<RunCompletedEvent>().Single().Status, "completed");
                }
            }));
            add("RunZeroAttemptsReportsOnly", "With maxAttempts 0 a failure is reported and the model is not called again", (CancellationToken ct) => VerifyTestSupport.WithTempAsync(async (string dir) =>
            {
                using (MockHttpServer server = new MockHttpServer())
                {
                    RegisterFixScript(server, dir);
                    server.Start();
                    List<AgentEvent> events = await RunAsync(server, dir, Settings("exit 4", 0), FixPrompt, ct).ConfigureAwait(false);
                    VerifyCompletedEvent only = events.OfType<VerifyCompletedEvent>().Single();
                    MuxAssert.AreEqual(VerifyCompletedEvent.OutcomeReported, only.Outcome, "reported");
                    MuxAssert.AreEqual(4, only.ExitCode, "exit code");
                    MuxAssert.AreEqual(2, server.ReceivedRequests.Count, "no hand-back call");
                }
            }));
            add("RunPlanModeSkipsVerify", "Plan mode never runs verify", (CancellationToken ct) => VerifyTestSupport.WithTempAsync(async (string dir) =>
            {
                using (MockHttpServer server = new MockHttpServer())
                {
                    RegisterFixScript(server, dir);
                    server.Start();
                    List<AgentEvent> events = await RunAsync(server, dir, Settings("exit 9", 2), FixPrompt, ct, planMode: true).ConfigureAwait(false);
                    MuxAssert.AreEqual(0, events.OfType<VerifyStartedEvent>().Count(), "no verify in plan mode");
                    MuxAssert.IsFalse(File.Exists(Path.Combine(dir, "app.txt")), "plan mode wrote nothing");
                }
            }));
            add("RunVerifyBeforeStopHooks", "Verify runs before stop hooks, which still run after a pass", (CancellationToken ct) => VerifyTestSupport.WithTempAsync(async (string dir) =>
            {
                string marker = Path.Combine(dir, "stop-ran.txt");
                HookDefinition hook = VerifyTestSupport.IsWindows
                    ? new HookDefinition { Name = "stopper", Event = HookEventEnum.Stop, Command = "cmd.exe", Args = new List<string> { "/c", "mkdir", marker } }
                    : new HookDefinition { Name = "stopper", Event = HookEventEnum.Stop, Command = "/bin/sh", Args = new List<string> { "-c", "echo ran > '" + marker + "'" } };
                PluginRegistry hooks = new PluginRegistry(new PluginConfig { Hooks = new List<HookDefinition> { hook } });
                using (MockHttpServer server = new MockHttpServer())
                {
                    RegisterFixScript(server, dir);
                    server.Start();
                    List<AgentEvent> events = await RunAsync(server, dir, Settings("exit 0", 2), FixPrompt, ct, hooks: hooks).ConfigureAwait(false);
                    MuxAssert.AreEqual(VerifyCompletedEvent.OutcomePassed, events.OfType<VerifyCompletedEvent>().Single().Outcome, "verify passed");
                    MuxAssert.IsTrue(File.Exists(marker) || Directory.Exists(marker), "stop hook ran after verify");
                }
            }));
            add("RunCancelledDuringVerify", "Cancelling while verify runs ends the run promptly", (CancellationToken ct) => VerifyTestSupport.WithTempAsync(async (string dir) =>
            {
                using (MockHttpServer server = new MockHttpServer())
                using (CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    RegisterFixScript(server, dir);
                    server.Start();
                    List<AgentEvent> seen = new List<AgentEvent>();
                    AgentLoopOptions options = Options(server, dir, Settings(VerifyTestSupport.SleepCommand(30), 2), false, null);
                    DateTime started = DateTime.UtcNow;
                    bool cancelled = false;
                    try
                    {
                        using (AgentLoop loop = new AgentLoop(options))
                        {
                            await foreach (AgentEvent agentEvent in loop.RunAsync(FixPrompt, cts.Token).ConfigureAwait(false))
                            {
                                seen.Add(agentEvent);
                                if (agentEvent is VerifyStartedEvent) cts.CancelAfter(300);
                            }
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        cancelled = true;
                    }

                    MuxAssert.IsTrue(seen.OfType<VerifyStartedEvent>().Any(), "verify started");
                    MuxAssert.IsFalse(seen.OfType<VerifyCompletedEvent>().Any(), "verify did not complete");
                    MuxAssert.IsTrue(cancelled || seen.OfType<RunCompletedEvent>().Any((RunCompletedEvent e) => e.Status == "cancelled"), "run cancelled");
                    MuxAssert.IsTrue((DateTime.UtcNow - started).TotalSeconds < 20, "stopped promptly");
                }
            }));
        }

        #endregion

        #region Private-Methods

        private static void RegisterFixScript(MockHttpServer server, string dir, string secondContent = "FIXED")
        {
            string target = Path.Combine(dir, "app.txt");
            server.RegisterStreamingResponse(FixPrompt, new List<string> { ToolCallChunk("write_file", BrokenCallId, "{\"file_path\":" + JsonSerializer.Serialize(target) + ",\"content\":\"BROKEN\"}") });
            server.RegisterStreamingResponse(BrokenCallId, new List<string> { AgentTestHarness.BuildTextSseChunk("First attempt done.") });
            server.RegisterStreamingResponse("The verify command", new List<string> { ToolCallChunk("write_file", FixedCallId, "{\"file_path\":" + JsonSerializer.Serialize(target) + ",\"content\":\"" + secondContent + "\"}") });
            server.RegisterStreamingResponse(FixedCallId, new List<string> { AgentTestHarness.BuildTextSseChunk("Fixed it.") });
        }

        private static VerifySettings Settings(string command, int maxAttempts)
        {
            return new VerifySettings { Command = command, MaxAttempts = maxAttempts, TimeoutMs = 60000 };
        }

        private static AgentLoopOptions Options(MockHttpServer server, string dir, VerifySettings? verify, bool planMode, PluginRegistry? hooks)
        {
            return new AgentLoopOptions(AgentTestHarness.BuildMockEndpoint(server.BaseUrl))
            {
                ApprovalPolicy = ApprovalPolicyEnum.AutoApprove,
                MaxIterations = 12,
                WorkingDirectory = dir,
                SessionId = "verify-session",
                Verify = verify,
                PlanMode = planMode,
                Hooks = hooks
            };
        }

        private static Task<List<AgentEvent>> RunAsync(MockHttpServer server, string dir, VerifySettings? verify, string prompt, CancellationToken ct, bool planMode = false, PluginRegistry? hooks = null)
        {
            return AgentTestHarness.CollectEventsAsync(Options(server, dir, verify, planMode, hooks), prompt, ct);
        }

        private static string ToolCallChunk(string tool, string id, string argumentsJson)
        {
            string arguments = JsonSerializer.Serialize(argumentsJson);
            return "{\"choices\":[{\"delta\":{\"tool_calls\":[{\"index\":0,\"id\":\"" + id + "\",\"function\":{\"name\":\"" + tool + "\",\"arguments\":" + arguments + "}}]},\"finish_reason\":\"tool_calls\"}]}";
        }

        private static void AssertOrder(List<AgentEvent> events)
        {
            int firstStart = events.FindIndex((AgentEvent e) => e is VerifyStartedEvent);
            int firstDone = events.FindIndex((AgentEvent e) => e is VerifyCompletedEvent);
            int runDone = events.FindIndex((AgentEvent e) => e is RunCompletedEvent);
            MuxAssert.IsTrue(firstStart >= 0 && firstStart < firstDone, "started before completed");
            MuxAssert.IsTrue(firstDone < runDone, "verify before run completion");
        }

        #endregion
    }
}
