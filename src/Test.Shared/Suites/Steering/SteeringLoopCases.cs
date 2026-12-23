namespace Test.Shared.Suites.Steering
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
    using Mux.Core.Jobs;
    using Mux.Core.Models;

    /// <summary>
    /// End-to-end steering cases: real agent runs against a mock model, with messages posted at chosen points.
    /// </summary>
    public static class SteeringLoopCases
    {
        #region Private-Members

        private const string FileText = "STEER_FILE_CONTENT_7";

        #endregion

        #region Public-Methods

        /// <summary>
        /// Registers the cases.
        /// </summary>
        /// <param name="add">Adds an asynchronous case.</param>
        public static void Register(Action<string, string, Func<CancellationToken, Task>> add)
        {
            add("LoopDeliversAtNextIteration", "A message posted during a step reaches the model in the next request, after the step's tool result", (CancellationToken ct) => SteeringTestSupport.WithTempAsync(async (string dir) =>
            {
                using (MockHttpServer server = new MockHttpServer())
                {
                    RegisterReadScript(server, dir, "loop-next-prompt", "call_next_read");
                    server.Start();
                    SteeringInbox inbox = new SteeringInbox();
                    RunOutcome outcome = await RunAsync(server, dir, inbox, "loop-next-prompt", 12, (AgentEvent e) =>
                    {
                        if (e is ToolCallApprovedEvent) inbox.TryPost("steer-next-zebra", "test", out _);
                    }, ct).ConfigureAwait(false);

                    MuxAssert.AreEqual(2, server.ReceivedRequests.Count, "two model calls");
                    MuxAssert.DoesNotContain("steer-next-zebra", server.ReceivedRequests[0], "not in the first request");
                    MuxAssert.Contains("steer-next-zebra", server.ReceivedRequests[1], "in the second request");
                    RunSteeredEvent steered = outcome.Events.OfType<RunSteeredEvent>().Single();
                    MuxAssert.AreEqual(2, steered.Iteration, "delivered before iteration 2");
                    MuxAssert.AreEqual("test", steered.Source, "source");
                    MuxAssert.AreEqual("completed", outcome.Events.OfType<RunCompletedEvent>().Single().Status, "completed");
                    MuxAssert.AreEqual(0, inbox.PendingCount, "inbox empty");
                    MuxAssert.AreEqual(1, inbox.DeliveredCount, "one delivered");
                }
            }));
            add("LoopNeverCutsIntoToolCall", "A message posted while a tool runs waits until the tool result is in the conversation", (CancellationToken ct) => SteeringTestSupport.WithTempAsync(async (string dir) =>
            {
                using (MockHttpServer server = new MockHttpServer())
                {
                    RegisterReadScript(server, dir, "loop-tool-prompt", "call_tool_read");
                    server.Start();
                    SteeringInbox inbox = new SteeringInbox();
                    RunOutcome outcome = await RunAsync(server, dir, inbox, "loop-tool-prompt", 12, (AgentEvent e) =>
                    {
                        if (e is ToolCallApprovedEvent) inbox.TryPost("steer-mid-tool-yak", "test", out _);
                    }, ct).ConfigureAwait(false);

                    int completedIndex = outcome.Events.FindIndex((AgentEvent e) => e is ToolCallCompletedEvent);
                    int steeredIndex = outcome.Events.FindIndex((AgentEvent e) => e is RunSteeredEvent);
                    MuxAssert.IsTrue(completedIndex >= 0 && steeredIndex > completedIndex, "run_steered comes after the tool completed");

                    string second = server.ReceivedRequests[1];
                    int toolResult = second.IndexOf(FileText, StringComparison.Ordinal);
                    int steering = second.IndexOf("steer-mid-tool-yak", StringComparison.Ordinal);
                    MuxAssert.IsTrue(toolResult >= 0 && steering > toolResult, "the tool result precedes the steering message in the request");

                    List<ConversationMessage> final = outcome.Conversation.ToList();
                    int assistantCall = final.FindIndex((ConversationMessage m) => m.Role == RoleEnum.Assistant && m.ToolCalls != null && m.ToolCalls.Count > 0);
                    MuxAssert.IsTrue(assistantCall >= 0, "the tool-calling assistant message is kept");
                    MuxAssert.AreEqual(RoleEnum.Tool, final[assistantCall + 1].Role, "the tool result directly follows the tool call");
                    MuxAssert.IsTrue(final[assistantCall + 2].Steering, "the steering message follows the tool result");
                    MuxAssert.AreEqual("steer-mid-tool-yak", final[assistantCall + 2].Content, "steering text");
                }
            }));
            add("LoopMultipleInOrder", "Several messages arriving together are delivered in arrival order in one step", (CancellationToken ct) => SteeringTestSupport.WithTempAsync(async (string dir) =>
            {
                using (MockHttpServer server = new MockHttpServer())
                {
                    RegisterReadScript(server, dir, "loop-order-prompt", "call_order_read");
                    server.Start();
                    SteeringInbox inbox = new SteeringInbox();
                    RunOutcome outcome = await RunAsync(server, dir, inbox, "loop-order-prompt", 12, (AgentEvent e) =>
                    {
                        if (e is not ToolCallApprovedEvent) return;
                        inbox.TryPost("order-alpha-1", "test", out _);
                        inbox.TryPost("order-beta-2", "rest", out _);
                        inbox.TryPost("order-gamma-3", "websocket", out _);
                    }, ct).ConfigureAwait(false);

                    List<RunSteeredEvent> steered = outcome.Events.OfType<RunSteeredEvent>().ToList();
                    MuxAssert.AreEqual("order-alpha-1,order-beta-2,order-gamma-3", string.Join(",", steered.Select((RunSteeredEvent s) => s.Text)), "event order");
                    MuxAssert.IsTrue(steered.All((RunSteeredEvent s) => s.Iteration == 2), "same iteration");
                    MuxAssert.AreEqual("test,rest,websocket", string.Join(",", steered.Select((RunSteeredEvent s) => s.Source)), "sources kept");
                    string second = server.ReceivedRequests[1];
                    int a = second.IndexOf("order-alpha-1", StringComparison.Ordinal);
                    int b = second.IndexOf("order-beta-2", StringComparison.Ordinal);
                    int c = second.IndexOf("order-gamma-3", StringComparison.Ordinal);
                    MuxAssert.IsTrue(a >= 0 && a < b && b < c, "request order");
                    List<string> marked = outcome.Conversation.Where((ConversationMessage m) => m.Steering).Select((ConversationMessage m) => m.Content ?? string.Empty).ToList();
                    MuxAssert.AreEqual("order-alpha-1,order-beta-2,order-gamma-3", string.Join(",", marked), "conversation order");
                }
            }));
            add("LoopBeforeFirstCall", "A message waiting before the run starts goes into the first request, after the prompt", (CancellationToken ct) => SteeringTestSupport.WithTempAsync(async (string dir) =>
            {
                using (MockHttpServer server = new MockHttpServer())
                {
                    server.RegisterStreamingResponse("loop-first-prompt", new List<string> { AgentTestHarness.BuildTextSseChunk("Answer.") });
                    server.Start();
                    SteeringInbox inbox = new SteeringInbox();
                    inbox.TryPost("early-steer-quokka", "test", out _);
                    RunOutcome outcome = await RunAsync(server, dir, inbox, "loop-first-prompt", 12, null, ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(1, server.ReceivedRequests.Count, "one call");
                    string first = server.ReceivedRequests[0];
                    int prompt = first.IndexOf("loop-first-prompt", StringComparison.Ordinal);
                    int steering = first.IndexOf("early-steer-quokka", StringComparison.Ordinal);
                    MuxAssert.IsTrue(prompt >= 0 && steering > prompt, "steering after the prompt in the first request");
                    MuxAssert.AreEqual(1, outcome.Events.OfType<RunSteeredEvent>().Single().Iteration, "iteration 1");
                    int started = outcome.Events.FindIndex((AgentEvent e) => e is RunStartedEvent);
                    int steeredAt = outcome.Events.FindIndex((AgentEvent e) => e is RunSteeredEvent);
                    MuxAssert.IsTrue(started >= 0 && started < steeredAt, "run_started before run_steered");
                }
            }));
            add("LoopPendingAtFinalAnswerContinues", "A message that arrives while the model writes its final answer keeps the run going so the model answers it", (CancellationToken ct) => SteeringTestSupport.WithTempAsync(async (string dir) =>
            {
                using (MockHttpServer server = new MockHttpServer())
                {
                    server.RegisterStreamingResponse("loop-final-prompt", new List<string> { AgentTestHarness.BuildTextSseChunk("First answer.") });
                    server.RegisterStreamingResponse("also-handle-the-late-steering-message", new List<string> { AgentTestHarness.BuildTextSseChunk("Handled the late message.") });
                    server.Start();
                    SteeringInbox inbox = new SteeringInbox();
                    bool posted = false;
                    RunOutcome outcome = await RunAsync(server, dir, inbox, "loop-final-prompt", 12, (AgentEvent e) =>
                    {
                        if (e is AssistantTextEvent && !posted)
                        {
                            posted = true;
                            inbox.TryPost("also-handle-the-late-steering-message", "test", out _);
                        }
                    }, ct).ConfigureAwait(false);

                    MuxAssert.AreEqual(2, server.ReceivedRequests.Count, "the run called the model again");
                    MuxAssert.AreEqual(2, outcome.Events.OfType<RunSteeredEvent>().Single().Iteration, "delivered at iteration 2");
                    MuxAssert.Contains("Handled the late message.", AgentTestHarness.CombineAssistantText(outcome.Events), "the model answered it");
                    MuxAssert.AreEqual("completed", outcome.Events.OfType<RunCompletedEvent>().Single().Status, "completed");
                    MuxAssert.AreEqual(0, inbox.PendingCount, "nothing left over");
                }
            }));
            add("LoopNoSteeringUnchanged", "Without an inbox, or with an empty one, a run behaves exactly as before", (CancellationToken ct) => SteeringTestSupport.WithTempAsync(async (string dir) =>
            {
                using (MockHttpServer server = new MockHttpServer())
                {
                    RegisterReadScript(server, dir, "loop-plain-prompt", "call_plain_read");
                    server.Start();
                    RunOutcome withoutInbox = await RunAsync(server, dir, null, "loop-plain-prompt", 12, null, ct).ConfigureAwait(false);
                    RunOutcome withEmpty = await RunAsync(server, dir, new SteeringInbox(), "loop-plain-prompt", 12, null, ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(0, withoutInbox.Events.OfType<RunSteeredEvent>().Count() + withEmpty.Events.OfType<RunSteeredEvent>().Count(), "no steering events");
                    MuxAssert.AreEqual(4, server.ReceivedRequests.Count, "two calls per run");
                    MuxAssert.IsFalse(withEmpty.Conversation.Any((ConversationMessage m) => m.Steering), "no steering messages");
                }
            }));
            add("LoopLeftoversAfterIterationLimit", "A message the run ends before delivering stays in the inbox for the owner to queue", (CancellationToken ct) => SteeringTestSupport.WithTempAsync(async (string dir) =>
            {
                using (MockHttpServer server = new MockHttpServer())
                {
                    RegisterReadScript(server, dir, "loop-limit-prompt", "call_limit_read");
                    server.Start();
                    SteeringInbox inbox = new SteeringInbox();
                    RunOutcome outcome = await RunAsync(server, dir, inbox, "loop-limit-prompt", 1, (AgentEvent e) =>
                    {
                        if (e is ToolCallApprovedEvent) inbox.TryPost("too-late-steer", "test", out _);
                    }, ct).ConfigureAwait(false);

                    MuxAssert.AreEqual(1, server.ReceivedRequests.Count, "one call at the limit");
                    MuxAssert.AreEqual(0, outcome.Events.OfType<RunSteeredEvent>().Count(), "not delivered");
                    MuxAssert.AreEqual(1, inbox.PendingCount, "still waiting");
                    IReadOnlyList<SteeringMessage> leftovers = inbox.Close();
                    MuxAssert.AreEqual("too-late-steer", leftovers.Single().Text, "the owner gets it back");
                    MuxAssert.AreEqual(SteeringPostResultEnum.Closed, inbox.TryPost("after close", "test", out _), "closed after the run");
                }
            }));
            add("LoopCancelledKeepsLeftovers", "Cancelling a run with a waiting message leaves it for the owner", (CancellationToken ct) => SteeringTestSupport.WithTempAsync(async (string dir) =>
            {
                using (MockHttpServer server = new MockHttpServer())
                using (CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    RegisterReadScript(server, dir, "loop-cancel-prompt", "call_cancel_read");
                    server.Start();
                    SteeringInbox inbox = new SteeringInbox();
                    try
                    {
                        await RunAsync(server, dir, inbox, "loop-cancel-prompt", 12, (AgentEvent e) =>
                        {
                            if (e is ToolCallApprovedEvent)
                            {
                                inbox.TryPost("cancelled-steer", "test", out _);
                                cts.Cancel();
                            }
                        }, cts.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                    }

                    MuxAssert.AreEqual("cancelled-steer", string.Join(",", inbox.Close().Select((SteeringMessage m) => m.Text)), "left for the owner");
                }
            }));
        }

        #endregion

        #region Private-Methods

        private static void RegisterReadScript(MockHttpServer server, string dir, string prompt, string callId)
        {
            // The mock answers the longest key a request contains: the call id must outrank the prompt.
            callId = callId + "_" + new string('x', prompt.Length);
            string target = Path.Combine(dir, "steer-read.txt");
            File.WriteAllText(target, FileText);
            server.RegisterStreamingResponse(prompt, new List<string> { SteeringTestSupport.ToolCallChunk("read_file", callId, "{\"file_path\":" + JsonSerializer.Serialize(target) + "}") });
            server.RegisterStreamingResponse(callId, new List<string> { AgentTestHarness.BuildTextSseChunk("Read it.") });
        }

        private static async Task<RunOutcome> RunAsync(MockHttpServer server, string dir, SteeringInbox? inbox, string prompt, int maxIterations, Action<AgentEvent>? onEvent, CancellationToken ct)
        {
            AgentLoopOptions options = new AgentLoopOptions(AgentTestHarness.BuildMockEndpoint(server.BaseUrl))
            {
                ApprovalPolicy = ApprovalPolicyEnum.AutoApprove,
                MaxIterations = maxIterations,
                WorkingDirectory = dir,
                SessionId = "steer-session",
                Steering = inbox
            };
            List<AgentEvent> events = new List<AgentEvent>();
            using (AgentLoop loop = new AgentLoop(options))
            using (CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(30));
                await foreach (AgentEvent agentEvent in loop.RunAsync(prompt, timeout.Token).ConfigureAwait(false))
                {
                    events.Add(agentEvent);
                    onEvent?.Invoke(agentEvent);
                }

                return new RunOutcome(events, loop.FinalConversation.ToList());
            }
        }

        #endregion
    }
}
