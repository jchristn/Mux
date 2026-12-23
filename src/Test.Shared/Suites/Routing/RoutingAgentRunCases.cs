namespace Test.Shared.Suites.Routing
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Agent;
    using Mux.Core.Endpoints.Routing;
    using Mux.Core.Enums;
    using Mux.Core.Models;

    /// <summary>
    /// End-to-end routing cases: real agent runs against a mock model where rules move calls between endpoints.
    /// </summary>
    public static class RoutingAgentRunCases
    {
        #region Public-Methods

        /// <summary>Registers the cases.</summary>
        /// <param name="add">Adds an asynchronous case.</param>
        public static void Register(Action<string, string, Func<CancellationToken, Task>> add)
        {
            add("SubagentRoutedToCheaperEndpoint", "A subagent's calls go to the cheaper endpoint its rule names, with a notice and usage records", (CancellationToken ct) => RoutingTestSupport.WithTempAsync(async (string dir) =>
            {
                using (MockHttpServer server = new MockHttpServer())
                {
                    server.RegisterStreamingResponse("explore the repo", new List<string> { RoutingTestSupport.TextWithUsage("Explored.", 1000) });
                    server.Start();
                    EndpointConfig own = RoutingTestSupport.Endpoint("own", RoutingTestSupport.BigModel, server.BaseUrl);
                    EndpointConfig cheap = RoutingTestSupport.Endpoint("cheap", RoutingTestSupport.CheapModel, server.BaseUrl);
                    RoutingProfile profile = RoutingTestSupport.Profile("frugal", RoutingTestSupport.Rule("cheap", new RoutingCondition { Subagent = "explore*" }, "explorers"), RoutingTestSupport.Rule("own"));
                    CapturingUsageRecorder usage = new CapturingUsageRecorder();
                    AgentLoopOptions options = Options(own, dir, RoutingTestSupport.Runtime(profile, null, 0, own, cheap), usage);
                    options.SubagentName = "explorer";
                    options.UsageCallKind = Mux.Core.Telemetry.UsageCallKindEnum.Subagent;
                    List<AgentEvent> events = await AgentTestHarness.CollectEventsAsync(options, "explore the repo", ct).ConfigureAwait(false);

                    MuxAssert.AreEqual(RoutingTestSupport.CheapModel, RoutingTestSupport.ModelsCalled(server.ReceivedRequests).Single(), "the cheap model answered");
                    RouteSelectedEvent route = events.OfType<RouteSelectedEvent>().Single();
                    MuxAssert.AreEqual("frugal", route.Profile, "profile");
                    MuxAssert.AreEqual("explorers", route.Rule, "rule");
                    MuxAssert.AreEqual("cheap", route.EndpointName, "endpoint");
                    MuxAssert.AreEqual(RoutingTestSupport.CheapModel, route.Model, "model");
                    MuxAssert.AreEqual("main", route.CallKind, "call kind");
                    MuxAssert.AreEqual("own", events.OfType<RunStartedEvent>().Single().EndpointName, "run_started keeps the run's endpoint");
                    MuxAssert.AreEqual("cheap", usage.Events.Single().EndpointName, "usage endpoint");
                    MuxAssert.AreEqual(RoutingTestSupport.CheapModel, usage.Events.Single().Model, "usage model");
                    MuxAssert.AreEqual("explorers", usage.Events.Single().RoutingRule, "usage rule");
                    MuxAssert.AreEqual("completed", events.OfType<RunCompletedEvent>().Single().Status, "completed");
                }
            }));
            add("MainRunKeepsOwnEndpointUnderSubagentRule", "The same profile leaves the main run on its own endpoint", (CancellationToken ct) => RoutingTestSupport.WithTempAsync(async (string dir) =>
            {
                using (MockHttpServer server = new MockHttpServer())
                {
                    server.RegisterStreamingResponse("main work", new List<string> { RoutingTestSupport.TextWithUsage("Done.", 10) });
                    server.Start();
                    EndpointConfig own = RoutingTestSupport.Endpoint("own", RoutingTestSupport.BigModel, server.BaseUrl);
                    EndpointConfig cheap = RoutingTestSupport.Endpoint("cheap", RoutingTestSupport.CheapModel, server.BaseUrl);
                    RoutingProfile profile = RoutingTestSupport.Profile("frugal", RoutingTestSupport.Rule("cheap", new RoutingCondition { Subagent = "explore*" }), RoutingTestSupport.Rule("own", null, "everything else"));
                    CapturingUsageRecorder usage = new CapturingUsageRecorder();
                    List<AgentEvent> events = await AgentTestHarness.CollectEventsAsync(Options(own, dir, RoutingTestSupport.Runtime(profile, null, 0, own, cheap), usage), "main work", ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(RoutingTestSupport.BigModel, RoutingTestSupport.ModelsCalled(server.ReceivedRequests).Single(), "own model");
                    MuxAssert.AreEqual("everything else", events.OfType<RouteSelectedEvent>().Single().Rule, "the catch-all is announced");
                    MuxAssert.AreEqual("everything else", usage.Events.Single().RoutingRule, "usage rule");
                }
            }));
            add("SwitchesEndpointMidRun", "A spend rule moves the run to the cheap endpoint once today's spend passes it, mid-run", (CancellationToken ct) => RoutingTestSupport.WithTempAsync(async (string dir) =>
            {
                using (MockHttpServer server = new MockHttpServer())
                {
                    server.RegisterStreamingResponse("spendy task", new List<string> { RoutingTestSupport.ToolCallWithUsage("call_list_dir_switch_point", 100000) });
                    server.RegisterStreamingResponse("call_list_dir_switch_point", new List<string> { RoutingTestSupport.TextWithUsage("Cheap finish.", 100) });
                    server.Start();
                    EndpointConfig own = RoutingTestSupport.Endpoint("own", RoutingTestSupport.BigModel, server.BaseUrl);
                    EndpointConfig cheap = RoutingTestSupport.Endpoint("cheap", RoutingTestSupport.CheapModel, server.BaseUrl);
                    RoutingProfile profile = RoutingTestSupport.Profile("budget", RoutingTestSupport.Rule("cheap", new RoutingCondition { SpendTodayAboveUsd = 0.5 }, "over budget"));
                    CapturingUsageRecorder usage = new CapturingUsageRecorder();
                    List<AgentEvent> events = await AgentTestHarness.CollectEventsAsync(Options(own, dir, RoutingTestSupport.Runtime(profile, null, 0, own, cheap), usage), "spendy task", ct).ConfigureAwait(false);

                    MuxAssert.AreEqual(RoutingTestSupport.BigModel + "," + RoutingTestSupport.CheapModel, String.Join(",", RoutingTestSupport.ModelsCalled(server.ReceivedRequests)), "big then cheap");
                    List<RouteSelectedEvent> routes = events.OfType<RouteSelectedEvent>().ToList();
                    MuxAssert.AreEqual(2, routes.Count, "two notices");
                    MuxAssert.AreEqual(RoutingDecision.DefaultLabel, routes[0].Rule, "first call unmatched");
                    MuxAssert.AreEqual("own", routes[0].EndpointName, "first on own");
                    MuxAssert.AreEqual("over budget", routes[1].Rule, "second matched");
                    MuxAssert.AreEqual("cheap", routes[1].EndpointName, "second on cheap");
                    MuxAssert.AreEqual("own,cheap", String.Join(",", usage.Events.Select(e => e.EndpointName)), "usage endpoints");
                    MuxAssert.AreEqual("default,over budget", String.Join(",", usage.Events.Select(e => e.RoutingRule)), "usage rules");
                    RunCompletedEvent done = events.OfType<RunCompletedEvent>().Single();
                    MuxAssert.AreEqual("completed", done.Status, "completed");
                    MuxAssert.AreEqual(100100, done.InputTokens, "usage summed across both clients");
                    MuxAssert.IsTrue(Math.Abs((done.CostUsd ?? 0) - 1.0001) < 1e-9, "cost priced per model: " + done.CostUsd);
                }
            }));
            add("ProviderStateClearedOnAdapterChange", "Switching to another adapter drops provider state the old adapter wrote", (CancellationToken ct) => RoutingTestSupport.WithTempAsync(async (string dir) =>
            {
                EndpointConfig own = RoutingTestSupport.Endpoint("own", RoutingTestSupport.BigModel);
                EndpointConfig other = RoutingTestSupport.Endpoint("other", "other-model");
                other.AdapterType = AdapterTypeEnum.Anthropic;
                other.ApiKey = "sk-test-not-used";
                AgentLoopOptions options = Options(own, dir, RoutingTestSupport.Runtime(RoutingTestSupport.Profile("p", RoutingTestSupport.Rule("other")), null, 0, own, other), null);
                using (Mux.Core.Llm.LlmClient client = new Mux.Core.Llm.LlmClient(own, false))
                using (RunRoutingState state = new RunRoutingState(options, client))
                {
                    List<ConversationMessage> conversation = new List<ConversationMessage> { new ConversationMessage { Role = RoleEnum.Assistant, Content = "x", ProviderState = System.Text.Json.JsonDocument.Parse("{\"id\":\"r1\"}").RootElement } };
                    RouteSelectedEvent? notice = state.BeforeCall(conversation, () => null);
                    MuxAssert.IsNotNull(notice, "notice");
                    MuxAssert.AreEqual("other", state.ActiveEndpoint.Name, "switched");
                    MuxAssert.IsTrue(state.Switched, "Switched");
                    MuxAssert.IsFalse(conversation[0].ProviderState.HasValue, "provider state dropped");
                    MuxAssert.IsNull(state.BeforeCall(conversation, () => null), "no repeat notice when nothing changes");
                }

                await Task.CompletedTask.ConfigureAwait(false);
            }));
            add("UnusableEndpointKeepsRunGoing", "A rule choosing an endpoint that cannot be built (no API key) keeps the current endpoint with a warning", (CancellationToken ct) =>
            {
                EndpointConfig own = RoutingTestSupport.Endpoint("own", RoutingTestSupport.BigModel);
                EndpointConfig keyless = RoutingTestSupport.Endpoint("keyless", "claude-x");
                keyless.AdapterType = AdapterTypeEnum.Anthropic;
                string? previous = Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY");
                Environment.SetEnvironmentVariable("ANTHROPIC_API_KEY", null);
                try
                {
                    AgentLoopOptions options = Options(own, ".", RoutingTestSupport.Runtime(RoutingTestSupport.Profile("p", RoutingTestSupport.Rule("keyless", null, "to claude")), null, 0, own, keyless), null);
                    using (Mux.Core.Llm.LlmClient client = new Mux.Core.Llm.LlmClient(own, false))
                    using (RunRoutingState state = new RunRoutingState(options, client))
                    {
                        RouteSelectedEvent? notice = state.BeforeCall(new List<ConversationMessage>(), () => null);
                        MuxAssert.AreEqual("own", state.ActiveEndpoint.Name, "stayed");
                        MuxAssert.AreEqual("own", notice!.EndpointName, "notice names the endpoint in use");
                        MuxAssert.Contains("cannot be used", notice.Warning, "warning");
                        MuxAssert.IsTrue(ReferenceEquals(client, state.Client), "same client");
                    }
                }
                finally
                {
                    Environment.SetEnvironmentVariable("ANTHROPIC_API_KEY", previous);
                }

                return Task.CompletedTask;
            });
            add("CompactionRouted", "Compaction calls follow a callKind compaction rule", (CancellationToken ct) =>
            {
                EndpointConfig own = RoutingTestSupport.Endpoint("own", RoutingTestSupport.BigModel);
                EndpointConfig cheap = RoutingTestSupport.Endpoint("cheap", RoutingTestSupport.CheapModel);
                RoutingRuntime runtime = RoutingTestSupport.Runtime(RoutingTestSupport.Profile("p", RoutingTestSupport.Rule("cheap", new RoutingCondition { CallKind = "compaction" }), RoutingTestSupport.Rule("own")), null, 0, own, cheap);
                MuxAssert.AreEqual("cheap", runtime.RouteSideCall(RoutingCallKinds.Compaction, own).Endpoint.Name, "compaction to cheap");
                MuxAssert.AreEqual("own", runtime.RouteSideCall(RoutingCallKinds.Title, own).Endpoint.Name, "title stays");
                AgentLoopOptions options = Options(own, ".", runtime, null);
                using (Mux.Core.Llm.LlmClient client = new Mux.Core.Llm.LlmClient(own, false))
                using (RunRoutingState state = new RunRoutingState(options, client))
                {
                    MuxAssert.AreEqual("cheap", state.SideCallEndpoint(RoutingCallKinds.Compaction).Name, "the loop's compaction sidecar is routed");
                }

                using (Mux.Core.Llm.LlmClient client = new Mux.Core.Llm.LlmClient(own, false))
                using (RunRoutingState state = new RunRoutingState(Options(own, ".", null, null), client))
                {
                    MuxAssert.AreEqual("own", state.SideCallEndpoint(RoutingCallKinds.Compaction).Name, "no routing keeps the endpoint");
                    MuxAssert.IsNull(state.BeforeCall(new List<ConversationMessage>(), () => null), "no notices without routing");
                }

                return Task.CompletedTask;
            });
            add("TitleAndSummaryRouted", "Title and summary calls resolve through the active profile on disk", (CancellationToken ct) => RoutingTestSupport.WithTempAsync(async (string dir) =>
            {
                using (Mux.Core.Settings.SettingsLoader.PushConfigDirectoryOverride(dir))
                {
                    new Mux.Core.Endpoints.EndpointStore(dir).Save(new List<EndpointConfig> { RoutingTestSupport.Endpoint("cheap", RoutingTestSupport.CheapModel) });
                    new Mux.Core.Settings.RoutingStore(dir).Save(new RoutingConfig { ActiveProfile = "p", Profiles = new List<RoutingProfile> { RoutingTestSupport.Profile("p", RoutingTestSupport.Rule("cheap", new RoutingCondition { CallKind = "title" }), RoutingTestSupport.Rule("cheap", new RoutingCondition { CallKind = "summary" })) } });
                    EndpointConfig own = RoutingTestSupport.Endpoint("own", RoutingTestSupport.BigModel);
                    MuxAssert.AreEqual("cheap", RoutingRuntime.ResolveSideCall(new MuxSettings(), RoutingCallKinds.Title, own).Name, "title routed");
                    MuxAssert.AreEqual("cheap", RoutingRuntime.ResolveSideCall(null, RoutingCallKinds.Summary, own).Name, "summary routed");
                    MuxAssert.AreEqual("own", RoutingRuntime.ResolveSideCall(null, RoutingCallKinds.Compaction, own).Name, "unmatched kind keeps the endpoint");
                }

                await Task.CompletedTask.ConfigureAwait(false);
            }));
        }

        #endregion

        #region Private-Methods

        private static AgentLoopOptions Options(EndpointConfig endpoint, string dir, RoutingRuntime? routing, Mux.Core.Telemetry.IUsageRecorder? usage)
        {
            return new AgentLoopOptions(endpoint)
            {
                ApprovalPolicy = ApprovalPolicyEnum.AutoApprove,
                MaxIterations = 6,
                WorkingDirectory = dir,
                SessionId = "routing-session",
                Routing = routing,
                UsageRecorder = usage
            };
        }

        #endregion
    }
}
