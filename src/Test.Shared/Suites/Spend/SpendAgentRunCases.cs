namespace Test.Shared.Suites.Spend
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Agent;
    using Mux.Core.Endpoints.Routing;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Telemetry;
    using Test.Shared.Suites.Routing;
    using Test.Shared.Support;

    /// <summary>
    /// End-to-end spend cap cases: agent runs against a mock model that stop cleanly with <c>budget_exceeded</c> when a
    /// cap is reached, the daily cap across runs through the usage database, unpriced models, and the surfaces.
    /// </summary>
    public static class SpendAgentRunCases
    {
        #region Public-Methods

        /// <summary>Registers the cases.</summary>
        /// <param name="add">Adds an asynchronous case.</param>
        /// <param name="addSync">Adds a synchronous case.</param>
        public static void Register(Action<string, string, Func<CancellationToken, Task>> add, Action<string, string, Action> addSync)
        {
            add("RunCapHitMidRun", "A run that reaches limits.maxRunUsd stops before the next model call with budget_exceeded", (CancellationToken ct) => RoutingTestSupport.WithTempAsync(async (string dir) =>
            {
                using (MockHttpServer server = new MockHttpServer())
                {
                    server.RegisterStreamingResponse("costly loop", new List<string> { RoutingTestSupport.ToolCallWithUsage("call_list_dir_costly_one", 200000) });
                    server.RegisterStreamingResponse("call_list_dir_costly_one", new List<string> { RoutingTestSupport.TextWithUsage("Never reached.", 10) });
                    server.Start();
                    EndpointConfig own = RoutingTestSupport.Endpoint("own", RoutingTestSupport.BigModel, server.BaseUrl);
                    List<AgentEvent> events = await AgentTestHarness.CollectEventsAsync(Options(own, dir, RoutingTestSupport.Runtime(null, new LimitsSettings { MaxRunUsd = 1.5 }, 0, own)), "costly loop", ct).ConfigureAwait(false);

                    MuxAssert.AreEqual(1, server.ReceivedRequests.Count, "the second call was never made: " + string.Join(",", events.Select(e => e.GetType().Name)));
                    MuxAssert.AreEqual(1, events.OfType<ToolCallCompletedEvent>().Count(), "the tool call from the first answer ran");
                    MuxAssert.AreEqual(1, events.OfType<ErrorEvent>().Count(), "one error: " + string.Join(" | ", events.OfType<ErrorEvent>().Select(e => e.Code + ": " + e.Message)));
                    MuxAssert.AreEqual(1, events.OfType<SpendStatusEvent>().Count(), "one status");
                    ErrorEvent error = events.OfType<ErrorEvent>().Single();
                    MuxAssert.AreEqual("spend_cap_reached", error.Code, "code");
                    MuxAssert.Contains("$2.00", error.Message, "says what the run spent");
                    MuxAssert.Contains("$1.50", error.Message, "says the cap");
                    SpendStatusEvent status = events.OfType<SpendStatusEvent>().Single();
                    MuxAssert.AreEqual(2.0, status.RunUsd, "status run spend");
                    MuxAssert.AreEqual(1.5, status.MaxRunUsd, "status cap");
                    RunCompletedEvent done = events.OfType<RunCompletedEvent>().Single();
                    MuxAssert.AreEqual("budget_exceeded", done.Status, "status");
                    MuxAssert.IsTrue(events.IndexOf(status) < events.IndexOf(error) && events.IndexOf(error) < events.IndexOf(done), "status, then the stop, then completion");
                }
            }));
            add("DailyCapStopsBeforeFirstCall", "When today's earlier spend already reaches limits.maxDailyUsd the run makes no model call", (CancellationToken ct) => RoutingTestSupport.WithTempAsync(async (string dir) =>
            {
                using (MockHttpServer server = new MockHttpServer())
                {
                    server.RegisterStreamingResponse("any prompt", new List<string> { RoutingTestSupport.TextWithUsage("No.", 1) });
                    server.Start();
                    EndpointConfig own = RoutingTestSupport.Endpoint("own", RoutingTestSupport.BigModel, server.BaseUrl);
                    List<AgentEvent> events = await AgentTestHarness.CollectEventsAsync(Options(own, dir, RoutingTestSupport.Runtime(null, new LimitsSettings { MaxDailyUsd = 5 }, 5, own)), "any prompt", ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(0, server.ReceivedRequests.Count, "no model call");
                    MuxAssert.Contains("daily spend cap", events.OfType<ErrorEvent>().Single().Message, "daily cap named");
                    MuxAssert.AreEqual("budget_exceeded", events.OfType<RunCompletedEvent>().Single().Status, "status");
                }
            }));
            add("DailyCapAcrossRunsFromUsageDb", "The daily cap reads earlier runs from usage.db, so a second run stops once the first spent the day's cap", (CancellationToken ct) => RoutingTestSupport.WithTempAsync(async (string dir) =>
            {
                string path = Path.Combine(dir, "usage.db");
                using (SqliteUsageStore store = new SqliteUsageStore(path, 30, 100000))
                {
                    UsageQueryService query = new UsageQueryService(store, RoutingTestSupport.Pricing);
                    UsageDailySpendSource daily = new UsageDailySpendSource(() => query);
                    MuxAssert.AreEqual(0.0, await daily.GetSpendTodayUsdAsync(ct).ConfigureAwait(false), "nothing yet");
                    using (MockHttpServer server = new MockHttpServer())
                    {
                        server.RegisterStreamingResponse("first run", new List<string> { RoutingTestSupport.TextWithUsage("One.", 300000) });
                        server.RegisterStreamingResponse("second run", new List<string> { RoutingTestSupport.TextWithUsage("Two.", 1) });
                        server.Start();
                        EndpointConfig own = RoutingTestSupport.Endpoint("own", RoutingTestSupport.BigModel, server.BaseUrl);
                        LimitsSettings limits = new LimitsSettings { MaxDailyUsd = 3 };
                        DirectRecorder recorder = new DirectRecorder(store);
                        AgentLoopOptions first = Options(own, dir, new RoutingRuntime(EndpointRouter.ForEndpoints(null, null), limits, daily, null, RoutingTestSupport.Pricing()));
                        first.UsageRecorder = recorder;
                        List<AgentEvent> one = await AgentTestHarness.CollectEventsAsync(first, "first run", ct).ConfigureAwait(false);
                        MuxAssert.AreEqual("completed", one.OfType<RunCompletedEvent>().Single().Status, "the first run finishes (the cap is checked before calls)");
                        await recorder.DrainAsync(ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(3.0, await daily.GetSpendTodayUsdAsync(ct).ConfigureAwait(false), "usage.db has today's $3");

                        AgentLoopOptions second = Options(own, dir, new RoutingRuntime(EndpointRouter.ForEndpoints(null, null), limits, daily, null, RoutingTestSupport.Pricing()));
                        List<AgentEvent> two = await AgentTestHarness.CollectEventsAsync(second, "second run", ct).ConfigureAwait(false);
                        MuxAssert.AreEqual("budget_exceeded", two.OfType<RunCompletedEvent>().Single().Status, "second run stopped");
                        MuxAssert.AreEqual(1, server.ReceivedRequests.Count, "the second run made no call");
                    }
                }
            }));
            add("DailySpendStartsAtLocalMidnight", "Spend before local midnight does not count toward today", (CancellationToken ct) => RoutingTestSupport.WithTempAsync(async (string dir) =>
            {
                using (SqliteUsageStore store = new SqliteUsageStore(Path.Combine(dir, "usage.db"), 30, 100000))
                {
                    DateTimeOffset now = DateTimeOffset.Now;
                    DateTimeOffset midnight = new DateTimeOffset(now.Year, now.Month, now.Day, 0, 0, 0, now.Offset);
                    await store.InsertBatchAsync(new List<UsageEvent>
                    {
                        new UsageEvent { TimestampUnixMs = midnight.AddMinutes(-5).ToUnixTimeMilliseconds(), EndpointName = "own", AdapterType = "OpenAiCompatible", Model = RoutingTestSupport.BigModel, InputTokens = 1000000, TotalTokens = 1000000 },
                        new UsageEvent { TimestampUnixMs = midnight.AddMinutes(5).ToUnixTimeMilliseconds(), EndpointName = "own", AdapterType = "OpenAiCompatible", Model = RoutingTestSupport.CheapModel, InputTokens = 1000000, TotalTokens = 1000000 }
                    }, ct).ConfigureAwait(false);
                    UsageQueryService query = new UsageQueryService(store, RoutingTestSupport.Pricing);
                    double spend = await new UsageDailySpendSource(() => query, () => midnight.AddHours(1)).GetSpendTodayUsdAsync(ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(1.0, spend, "only today's cheap call");
                    MuxAssert.AreEqual(0.0, await new UsageDailySpendSource(() => null).GetSpendTodayUsdAsync(ct).ConfigureAwait(false), "telemetry off reads 0");
                    MuxAssert.AreEqual(0.0, await new UsageDailySpendSource(() => throw new IOException("gone")).GetSpendTodayUsdAsync(ct).ConfigureAwait(false), "an unreadable store reads 0");
                }
            }));
            add("UnpricedModelWarnsAndCountsZero", "A model without a price runs to completion, counts as $0, and raises one spend_status warning", (CancellationToken ct) => RoutingTestSupport.WithTempAsync(async (string dir) =>
            {
                using (MockHttpServer server = new MockHttpServer())
                {
                    server.RegisterStreamingResponse("unpriced prompt", new List<string> { RoutingTestSupport.TextWithUsage("Free?", 5000000) });
                    server.Start();
                    EndpointConfig own = RoutingTestSupport.Endpoint("own", "mystery-model", server.BaseUrl);
                    List<AgentEvent> events = await AgentTestHarness.CollectEventsAsync(Options(own, dir, RoutingTestSupport.Runtime(null, new LimitsSettings { MaxRunUsd = 0.01 }, 0, own)), "unpriced prompt", ct).ConfigureAwait(false);
                    SpendStatusEvent status = events.OfType<SpendStatusEvent>().Single();
                    MuxAssert.AreEqual("mystery-model", status.UnpricedModel, "warning names the model");
                    MuxAssert.AreEqual(0.0, status.RunUsd, "counted as $0");
                    MuxAssert.AreEqual("completed", events.OfType<RunCompletedEvent>().Single().Status, "completed");
                }
            }));
            add("NoLimitsNoSpendEvents", "Without caps a run emits no spend events and behaves as before", (CancellationToken ct) => RoutingTestSupport.WithTempAsync(async (string dir) =>
            {
                using (MockHttpServer server = new MockHttpServer())
                {
                    server.RegisterStreamingResponse("plain prompt", new List<string> { RoutingTestSupport.TextWithUsage("Hi.", 5000000) });
                    server.Start();
                    EndpointConfig own = RoutingTestSupport.Endpoint("own", RoutingTestSupport.BigModel, server.BaseUrl);
                    List<AgentEvent> events = await AgentTestHarness.CollectEventsAsync(Options(own, dir, RoutingRuntime.None()), "plain prompt", ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(0, events.OfType<SpendStatusEvent>().Count(), "no spend events");
                    MuxAssert.AreEqual(0, events.OfType<RouteSelectedEvent>().Count(), "no route notices");
                    MuxAssert.AreEqual("completed", events.OfType<RunCompletedEvent>().Single().Status, "completed");
                }
            }));
            addSync("PrintExitCodeIsDistinct", "mux print exits 3 on spend_cap_reached and USAGE.md documents it", () =>
            {
                string print = RepositoryRoot.ReadText("src/Mux.Cli/Commands/PrintTurnEventWriter.cs");
                MuxAssert.Contains("errorEvent.Code == \"spend_cap_reached\" ? 3", print, "exit 3");
                string usage = RepositoryRoot.ReadText("docs/USAGE.md");
                MuxAssert.Contains("spend_cap_reached", usage, "documented code");
                MuxAssert.Contains("- `3`: a spend cap stopped the run", usage, "documented exit code");
            });
        }

        #endregion

        #region Private-Methods

        private static AgentLoopOptions Options(EndpointConfig endpoint, string dir, RoutingRuntime routing)
        {
            return new AgentLoopOptions(endpoint)
            {
                ApprovalPolicy = ApprovalPolicyEnum.AutoApprove,
                MaxIterations = 6,
                WorkingDirectory = dir,
                SessionId = "spend-session",
                Routing = routing
            };
        }

        #endregion
    }
}
