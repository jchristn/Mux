namespace Test.Shared.Suites.Steering
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Net.WebSockets;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Agent;
    using Mux.Core.Enums;
    using Mux.Core.Jobs;
    using Mux.Core.Models;
    using Mux.Core.Runs;
    using Mux.Core.Sessions;
    using Mux.Server.Exceptions;
    using Mux.Server.Models;
    using Mux.Server.Routes;

    /// <summary>
    /// Server cases: <c>POST /v3.0/api/runs/{runId}/steer</c> over HTTP and directly, the WebSocket <c>steer</c>
    /// action, and saving delivered steering with the turn.
    /// </summary>
    public static class SteeringServerCases
    {
        #region Public-Methods

        /// <summary>
        /// Registers the cases.
        /// </summary>
        /// <param name="add">Adds an asynchronous case.</param>
        /// <param name="addSync">Adds a synchronous case.</param>
        public static void Register(Action<string, string, Func<CancellationToken, Task>> add, Action<string, string, Action> addSync)
        {
            addSync("RoutePostRules", "The steer route accepts for a steerable run and refuses with the documented codes otherwise", () =>
            {
                using (RunRegistry runs = new RunRegistry())
                {
                    RunSteerRoutes route = new RunSteerRoutes(runs);
                    RunHandle live = runs.Create("run-live", "s1", "e", "m", CancellationToken.None);
                    live.Steering = new SteeringInbox();
                    RunSteerReply reply = route.Post("run-live", "  use v2  ", "rest");
                    MuxAssert.AreEqual("run-live", reply.RunId, "run id");
                    MuxAssert.AreEqual("use v2", reply.Text, "trimmed");
                    MuxAssert.AreEqual(1, reply.Pending, "pending");
                    MuxAssert.IsTrue(reply.SteeringId.StartsWith("str_", StringComparison.Ordinal), "steering id");
                    MuxAssert.AreEqual("rest", live.Steering.Drain().Single().Source, "source recorded");

                    InvalidInputException blank = MuxAssert.Throws<InvalidInputException>(() => route.Post("run-live", "   ", "rest"), "blank");
                    MuxAssert.AreEqual("text", blank.Field, "blank field");
                    MuxAssert.AreEqual("Required", blank.DetailCode, "blank detail");
                    MuxAssert.AreEqual("Required", MuxAssert.Throws<InvalidInputException>(() => route.Post("run-live", null, "rest"), "null").DetailCode, "null detail");
                    MuxAssert.AreEqual("TooLong", MuxAssert.Throws<InvalidInputException>(() => route.Post("run-live", new string('x', SteeringInbox.MaxMessageLength + 1), "rest"), "too long").DetailCode, "too long detail");
                    MuxAssert.Throws<ResourceNotFoundException>(() => route.Post("run-nope", "x", "rest"), "unknown run");
                    MuxAssert.Throws<ResourceNotFoundException>(() => route.Post("run-nope", "  ", "rest"), "an unknown run answers 404 before the body is checked");

                    runs.GetOrCreate("run-mirrored", "s2", "e", "m");
                    MuxAssert.AreEqual("RunNotSteerable", MuxAssert.Throws<ConflictException>(() => route.Post("run-mirrored", "x", "rest"), "mirrored").DetailCode, "mirrored detail");

                    for (int i = 0; i < SteeringInbox.MaxPending; i++) route.Post("run-live", "m" + i, "rest");
                    MuxAssert.AreEqual("SteeringFull", MuxAssert.Throws<ConflictException>(() => route.Post("run-live", "overflow", "rest"), "full").DetailCode, "full detail");

                    live.Steering.Close();
                    MuxAssert.AreEqual("RunFinished", MuxAssert.Throws<ConflictException>(() => route.Post("run-live", "x", "rest"), "closed").DetailCode, "closed inbox detail");

                    RunHandle done = runs.Create("run-done", "s3", "e", "m", CancellationToken.None);
                    done.Steering = new SteeringInbox();
                    runs.Complete("run-done", RunStatusEnum.Completed);
                    MuxAssert.AreEqual("RunFinished", MuxAssert.Throws<ConflictException>(() => route.Post("run-done", "x", "rest"), "finished").DetailCode, "finished detail");
                    MuxAssert.AreEqual(0, done.Steering.PendingCount, "nothing posted to a finished run");

                    runs.GetOrCreate("run-mirror-done", "s4", "e", "m");
                    runs.Complete("run-mirror-done", RunStatusEnum.Completed);
                    MuxAssert.AreEqual("RunFinished", MuxAssert.Throws<ConflictException>(() => route.Post("run-mirror-done", "x", "rest"), "mirrored finished").DetailCode, "a finished mirrored run reads as finished");
                }
            });
            add("RestSteerStatusCodes", "Over HTTP: 202 with the reply, 400 for blank text, 401 without a key, 404 unknown, 409 finished, mirrored, and full", (CancellationToken ct) =>
            {
                RunRegistry runs = new RunRegistry();
                return SteeringTestSupport.WithServerAsync(runs, async (string baseUrl) =>
                {
                    try
                    {
                        RunHandle live = runs.Create("http-live", "s1", "e", "m", ct);
                        live.Steering = new SteeringInbox();

                        SteerHttpResult ok = await SteeringTestSupport.PostSteerAsync(baseUrl, "http-live", "{\"text\":\" switch to v2 \"}", true, ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(202, ok.Status, "accepted: " + ok.Body);
                        using (JsonDocument doc = JsonDocument.Parse(ok.Body))
                        {
                            MuxAssert.AreEqual("http-live", doc.RootElement.GetProperty("runId").GetString(), "runId");
                            MuxAssert.AreEqual("switch to v2", doc.RootElement.GetProperty("text").GetString(), "text trimmed");
                            MuxAssert.AreEqual(1, doc.RootElement.GetProperty("pending").GetInt32(), "pending");
                            MuxAssert.IsTrue(doc.RootElement.GetProperty("steeringId").GetString()!.StartsWith("str_", StringComparison.Ordinal), "steeringId");
                            MuxAssert.IsTrue(doc.RootElement.TryGetProperty("receivedUtc", out _), "receivedUtc");
                        }
                        MuxAssert.AreEqual("rest", live.Steering.Drain().Single().Source, "source rest");

                        SteerHttpResult blank = await SteeringTestSupport.PostSteerAsync(baseUrl, "http-live", "{\"text\":\"  \"}", true, ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(400, blank.Status, "blank: " + blank.Body);
                        MuxAssert.Contains("Required", blank.Body, "blank detail code");
                        SteerHttpResult tooLong = await SteeringTestSupport.PostSteerAsync(baseUrl, "http-live", JsonSerializer.Serialize(new Dictionary<string, string> { ["text"] = new string('y', SteeringInbox.MaxMessageLength + 1) }), true, ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(400, tooLong.Status, "too long");
                        MuxAssert.Contains("TooLong", tooLong.Body, "too long detail code");

                        SteerHttpResult noKey = await SteeringTestSupport.PostSteerAsync(baseUrl, "http-live", "{\"text\":\"x\"}", false, ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(401, noKey.Status, "no key");
                        MuxAssert.AreEqual(0, live.Steering.PendingCount, "an unauthorized post changes nothing");

                        SteerHttpResult unknown = await SteeringTestSupport.PostSteerAsync(baseUrl, "http-nope", "{\"text\":\"x\"}", true, ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(404, unknown.Status, "unknown run");

                        runs.GetOrCreate("http-mirrored", "s2", "e", "m");
                        SteerHttpResult mirrored = await SteeringTestSupport.PostSteerAsync(baseUrl, "http-mirrored", "{\"text\":\"x\"}", true, ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(409, mirrored.Status, "mirrored");
                        MuxAssert.Contains("RunNotSteerable", mirrored.Body, "mirrored detail");

                        for (int i = 0; i < SteeringInbox.MaxPending; i++) live.Steering.TryPost("fill" + i, "test", out _);
                        SteerHttpResult full = await SteeringTestSupport.PostSteerAsync(baseUrl, "http-live", "{\"text\":\"x\"}", true, ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(409, full.Status, "full");
                        MuxAssert.Contains("SteeringFull", full.Body, "full detail");

                        runs.Complete("http-live", RunStatusEnum.Completed);
                        SteerHttpResult finished = await SteeringTestSupport.PostSteerAsync(baseUrl, "http-live", "{\"text\":\"x\"}", true, ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(409, finished.Status, "finished");
                        MuxAssert.Contains("RunFinished", finished.Body, "finished detail");
                        MuxAssert.Contains("Conflict", finished.Body, "conflict code");
                    }
                    finally
                    {
                        runs.Dispose();
                    }
                });
            });
            add("WebSocketSteerAction", "The WebSocket steer action posts to the run and answers refusals with an error frame carrying the detail code", (CancellationToken ct) =>
            {
                RunRegistry runs = new RunRegistry();
                return SteeringTestSupport.WithServerAsync(runs, async (string baseUrl) =>
                {
                    try
                    {
                        RunHandle live = runs.Create("ws-live", "s1", "e", "m", ct);
                        live.Steering = new SteeringInbox();
                        runs.GetOrCreate("ws-mirrored", "s2", "e", "m");
                        using (ClientWebSocket socket = new ClientWebSocket())
                        {
                            await Test.Shared.Support.TestWebSockets.Bearer(socket, SteeringTestSupport.ApiKey).ConnectAsync(new Uri(baseUrl.Replace("http://", "ws://", StringComparison.Ordinal) + "/v3.0/ws"), ct).ConfigureAwait(false);
                            MuxAssert.Contains("server_connected", await SteeringTestSupport.ReceiveTextAsync(socket, ct).ConfigureAwait(false), "connected");

                            await SteeringTestSupport.SendTextAsync(socket, "{\"action\":\"steer\",\"runId\":\"ws-live\",\"text\":\"from the socket\"}", ct).ConfigureAwait(false);
                            MuxAssert.IsTrue(await SteeringTestSupport.EventuallyAsync(() => live.Steering.PendingCount == 1).ConfigureAwait(false), "the message reached the run");
                            SteeringMessage message = live.Steering.Drain().Single();
                            MuxAssert.AreEqual("from the socket", message.Text, "text");
                            MuxAssert.AreEqual("websocket", message.Source, "source");

                            await SteeringTestSupport.SendTextAsync(socket, "{\"action\":\"steer\",\"runId\":\"ws-nope\",\"text\":\"x\",\"requestId\":\"r1\"}", ct).ConfigureAwait(false);
                            string unknown = await SteeringTestSupport.ReceiveTextAsync(socket, ct).ConfigureAwait(false);
                            MuxAssert.Contains("\"code\":\"NotFound\"", unknown, "unknown run");

                            await SteeringTestSupport.SendTextAsync(socket, "{\"action\":\"steer\",\"runId\":\"ws-mirrored\",\"text\":\"x\"}", ct).ConfigureAwait(false);
                            string mirrored = await SteeringTestSupport.ReceiveTextAsync(socket, ct).ConfigureAwait(false);
                            MuxAssert.Contains("\"reason\":\"RunNotSteerable\"", mirrored, "mirrored reason");

                            await SteeringTestSupport.SendTextAsync(socket, "{\"action\":\"steer\",\"runId\":\"ws-live\",\"text\":\"   \"}", ct).ConfigureAwait(false);
                            string blank = await SteeringTestSupport.ReceiveTextAsync(socket, ct).ConfigureAwait(false);
                            MuxAssert.Contains("\"reason\":\"Required\"", blank, "blank reason");

                            live.Steering.Close();
                            await SteeringTestSupport.SendTextAsync(socket, "{\"action\":\"steer\",\"runId\":\"ws-live\",\"text\":\"late\"}", ct).ConfigureAwait(false);
                            string finished = await SteeringTestSupport.ReceiveTextAsync(socket, ct).ConfigureAwait(false);
                            MuxAssert.Contains("\"reason\":\"RunFinished\"", finished, "finished reason");
                        }
                    }
                    finally
                    {
                        runs.Dispose();
                    }
                });
            });
            add("PersisterSavesSteeringAfterPrompt", "A saved server turn keeps delivered steering between the prompt and the answer, marked as steering", async (CancellationToken ct) =>
            {
                string dir = Path.Combine(Path.GetTempPath(), "mux-steer-persist-" + Guid.NewGuid().ToString("N"));
                try
                {
                    using (RunRegistry runs = new RunRegistry())
                    {
                        SessionStore store = new SessionStore(dir);
                        ChatTurnPersister persister = new ChatTurnPersister(store, runs);
                        EndpointConfig endpoint = new EndpointConfig { Name = "e", AdapterType = AdapterTypeEnum.OpenAiCompatible, BaseUrl = "http://127.0.0.1:9", Model = "m" };
                        List<ConversationMessage> prior = new List<ConversationMessage>
                        {
                            new ConversationMessage { Role = RoleEnum.User, Content = "earlier" },
                            new ConversationMessage { Role = RoleEnum.Assistant, Content = "earlier answer" }
                        };
                        List<RunSteeredEvent> steered = new List<RunSteeredEvent> { new RunSteeredEvent { Text = "steer-a" }, new RunSteeredEvent { Text = "steer-b" } };
                        await persister.PersistTurnAsync("sess-plain", endpoint, string.Empty, prior, "the prompt", "the answer", string.Empty, new ChatStats(), null, steered).ConfigureAwait(false);
                        SessionSnapshot? plain = await store.LoadAsync("sess-plain", ct).ConfigureAwait(false);
                        MuxAssert.IsNotNull(plain, "saved");
                        MuxAssert.AreEqual("earlier|earlier answer|the prompt|steer-a|steer-b|the answer", string.Join("|", plain!.ConversationHistory.Select((ConversationMessage m) => m.Content)), "order");
                        MuxAssert.AreEqual("False,False,False,True,True,False", string.Join(",", plain.ConversationHistory.Select((ConversationMessage m) => m.Steering)), "flags");

                        // With the loop's own conversation (tool calls kept), the steering it holds is saved as-is and
                        // the prompt is found even though a steering message has the same text.
                        List<ConversationMessage> loopConversation = new List<ConversationMessage>
                        {
                            new ConversationMessage { Role = RoleEnum.User, Content = "the prompt" },
                            new ConversationMessage { Role = RoleEnum.Assistant, Content = "thinking about it" },
                            SteeringDelivery.ToConversationMessage("the prompt"),
                            new ConversationMessage { Role = RoleEnum.Assistant, Content = "final" }
                        };
                        await persister.PersistTurnAsync("sess-loop", endpoint, string.Empty, new List<ConversationMessage>(), "the prompt", "final", string.Empty, new ChatStats(), loopConversation, new List<RunSteeredEvent> { new RunSteeredEvent { Text = "the prompt" } }).ConfigureAwait(false);
                        SessionSnapshot? looped = await store.LoadAsync("sess-loop", ct).ConfigureAwait(false);
                        MuxAssert.AreEqual("the prompt|thinking about it|the prompt|final", string.Join("|", looped!.ConversationHistory.Select((ConversationMessage m) => m.Content)), "loop order, steering not duplicated");
                        MuxAssert.AreEqual("False,False,True,False", string.Join(",", looped.ConversationHistory.Select((ConversationMessage m) => m.Steering)), "loop flags");
                    }
                }
                finally
                {
                    try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (Exception) { }
                }
            });
            addSync("MessageDtoRoundTrip", "The REST message keeps the steering flag both ways and omits it for ordinary messages", () =>
            {
                ChatMessageDto steeringDto = ChatMessageMapper.ToDto(SteeringDelivery.ToConversationMessage("s"));
                MuxAssert.AreEqual(true, steeringDto.Steering, "dto flag");
                MuxAssert.IsTrue(ChatMessageMapper.ToModel(steeringDto).Steering, "model flag");
                ChatMessageDto plain = ChatMessageMapper.ToDto(new ConversationMessage { Role = RoleEnum.User, Content = "p" });
                MuxAssert.IsNull(plain.Steering, "ordinary message has no flag");
                MuxAssert.IsFalse(ChatMessageMapper.ToModel(plain).Steering, "ordinary model");
                MuxAssert.IsFalse(ChatMessageMapper.ToModel(new ChatMessageDto { Role = "user", Content = "x", Steering = false }).Steering, "explicit false");
                string json = JsonSerializer.Serialize(SteeringDelivery.ToConversationMessage("s"));
                MuxAssert.Contains("\"steering\":true", json, "model JSON carries the flag");
                MuxAssert.DoesNotContain("steering", JsonSerializer.Serialize(new ConversationMessage { Role = RoleEnum.User, Content = "p" }), "ordinary model JSON omits it");
                MuxAssert.IsTrue(JsonSerializer.Deserialize<ConversationMessage>(json)!.Steering, "model JSON round trip");
            });
        }

        #endregion
    }
}
