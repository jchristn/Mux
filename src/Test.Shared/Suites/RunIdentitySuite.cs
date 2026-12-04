namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Net.Http;
    using System.Net.WebSockets;
    using System.Text;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Cli.App;
    using Mux.Core.Agent;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Runs;
    using Test.Shared.Support;
    using Touchstone.Core;
    using TUIKit.Content;

    /// <summary>
    /// Touchstone suite for run identity: a run has one id. The chat stream's <c>run_accepted</c>, every run envelope
    /// and chat event that names the run, the run's WebSocket frames, the run routes, and <c>pendingQuestions</c> all
    /// carry the id the hub registered the run under.
    /// </summary>
    public static class RunIdentitySuite
    {
        #region Private-Members

        private const string Suite = "RunIdentity";
        private const string Key = "mux_RunIdentitySuiteKey0123456789abcdefgh";

        #endregion

        #region Public-Methods

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(Suite, "Run identity: one id from run_accepted to run_completed", new List<TestCaseDescriptor>
            {
                new TestCaseDescriptor(Suite, "OneIdAcceptToCompletion", "A chat run's SSE events, WebSocket frames, run routes, and pending questions all name it by the run_accepted id", OneIdAcceptToCompletionAsync),
                new TestCaseDescriptor(Suite, "MirroredRunOneId", "A terminal run published to the hub is registered under the id its run_started carries", MirroredRunOneIdAsync)
            });
        }

        #endregion

        #region Private-Methods

        private static async Task OneIdAcceptToCompletionAsync(CancellationToken ct)
        {
            using ParityScriptedLlm llm = ParityScriptedLlm.Start();
            List<EndpointConfig> endpoints = new List<EndpointConfig> { new EndpointConfig { Name = "scripted", AdapterType = AdapterTypeEnum.OpenAiCompatible, BaseUrl = llm.BaseUrl, Model = "scripted", IsDefault = true } };
            using LocalServerFixture f = LocalServerFixture.Start(Key, null, endpoints);
            string workDir = Path.Combine(f.ConfigDirectory, "work");
            Directory.CreateDirectory(workDir);
            string body = JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["Endpoint"] = "scripted",
                ["WorkingDirectory"] = workDir,
                ["AskUser"] = true,
                ["Messages"] = new object[] { new Dictionary<string, object?> { ["Role"] = "user", ["Content"] = "Please ASK_USER now" } }
            });
            using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, f.BaseUrl + "/v3.0/api/chat/stream") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            request.Headers.Add("Authorization", "Bearer " + Key);
            using HttpResponseMessage response = await f.Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(200, (int)response.StatusCode, "stream opened");

            string runId = string.Empty;
            List<string> named = new List<string>();
            List<string> seen = new List<string>();
            using ClientWebSocket ws = TestWebSockets.Bearer(new ClientWebSocket(), Key);
            using (StreamReader reader = new StreamReader(await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false), Encoding.UTF8))
            {
                string name = string.Empty;
                string? line;
                while ((line = await reader.ReadLineAsync(ct).ConfigureAwait(false)) != null)
                {
                    if (line.StartsWith("event:", StringComparison.Ordinal)) { name = line.Substring(6).Trim(); continue; }
                    if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;
                    using JsonDocument payload = JsonDocument.Parse(line.Substring(5).TrimStart());
                    seen.Add(name);
                    if (name == "run_accepted")
                    {
                        runId = payload.RootElement.GetProperty("runId").GetString() ?? string.Empty;
                        MuxAssert.IsTrue(runId.Length > 0, "run_accepted names the run");
                        await ConnectAndSubscribeAsync(ws, f.Port, runId, ct).ConfigureAwait(false);
                    }

                    if (payload.RootElement.TryGetProperty("runId", out JsonElement id))
                    {
                        named.Add(name);
                        MuxAssert.AreEqual(runId, id.GetString(), "SSE " + name + " names the run by the run_accepted id");
                    }

                    if (name == "ask_user") await CheckRouteAndAnswerAsync(f, runId, payload.RootElement, ct).ConfigureAwait(false);
                }
            }

            MuxAssert.IsTrue(named.Contains("run_started"), "run_started streamed: " + string.Join(",", seen));
            MuxAssert.IsTrue(named.Contains("ask_user"), "ask_user streamed: " + string.Join(",", seen));
            MuxAssert.IsTrue(named.Contains("run_completed"), "run_completed streamed: " + string.Join(",", seen));

            List<string> frameTypes = new List<string>();
            while (true)
            {
                string? frame = await ReceiveOrCloseAsync(ws, ct).ConfigureAwait(false);
                if (frame == null) break;
                using JsonDocument document = JsonDocument.Parse(frame);
                string eventType = document.RootElement.GetProperty("eventType").GetString() ?? string.Empty;
                frameTypes.Add(eventType);
                if (document.RootElement.TryGetProperty("runId", out JsonElement id))
                {
                    MuxAssert.AreEqual(runId, id.GetString(), "WebSocket " + eventType + " names the run by the run_accepted id");
                }
            }

            MuxAssert.IsTrue(frameTypes.Contains("run_started") && frameTypes.Contains("run_completed"), "the subscription saw the run start and end: " + string.Join(",", frameTypes));
            using (JsonDocument state = JsonDocument.Parse(await GetAsync(f, "/v3.0/api/runs/" + Uri.EscapeDataString(runId), ct).ConfigureAwait(false)))
            {
                MuxAssert.AreEqual(runId, state.RootElement.GetProperty("runId").GetString(), "the finished run is addressed by the same id");
            }
        }

        // The terminal publishes its run to the hub. The hub must know the run by the id the run's own frames carry, so
        // a mirroring client that takes the id from run_started can cancel it, answer it, and read it.
        private static async Task MirroredRunOneIdAsync(CancellationToken ct)
        {
            using LocalServerFixture f = LocalServerFixture.Start(Key);
            string settings = "{\"rest\":{\"hostname\":\"127.0.0.1\",\"port\":" + f.Port + ",\"apiKey\":\"" + Key + "\"}}";
            File.WriteAllText(Path.Combine(f.ConfigDirectory, "settings.json"), settings);
            string runId = "run-identity-" + Guid.NewGuid().ToString("N");
            string sessionId = "ses-identity-" + Guid.NewGuid().ToString("N");
            AgentEventProjector projector = new AgentEventProjector(new Pane("t"));
            projector.EnableMirrorPublishing(sessionId, "ep", "m");
            AgentEvent[] events = new AgentEvent[]
            {
                new RunStartedEvent { RunId = runId, SessionId = sessionId, EndpointName = "ep", Model = "m" },
                new AssistantTextEvent { Text = "hello" },
                new RunCompletedEvent { RunId = runId, SessionId = sessionId, Status = "completed", IterationsCompleted = 1, DurationMs = 1 }
            };
            await projector.ProjectAsync(Script(events, ct), ct).ConfigureAwait(false);

            DateTime deadline = DateTime.UtcNow.AddSeconds(10);
            IReadOnlyList<RunHandle> runs = f.Server.Runs.FindBySession(sessionId);
            while (runs.Count == 0 && DateTime.UtcNow < deadline)
            {
                await Task.Delay(50, ct).ConfigureAwait(false);
                runs = f.Server.Runs.FindBySession(sessionId);
            }

            MuxAssert.AreEqual(1, runs.Count, "the hub mirrored the run");
            MuxAssert.AreEqual(runId, runs[0].RunId, "the hub knows the run by its run_started id, not a second id: " + string.Join(",", runs.Select((RunHandle r) => r.RunId)));
        }

        private static async IAsyncEnumerable<AgentEvent> Script(AgentEvent[] events, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            foreach (AgentEvent agentEvent in events)
            {
                ct.ThrowIfCancellationRequested();
                await Task.Yield();
                yield return agentEvent;
            }
        }

        // While the run waits on its question: the run routes and pendingQuestions name it by the accepted id, and the
        // answer posted to that id lets the run finish.
        private static async Task CheckRouteAndAnswerAsync(LocalServerFixture f, string runId, JsonElement question, CancellationToken ct)
        {
            string questionId = question.GetProperty("questionId").GetString() ?? string.Empty;
            string path = "/v3.0/api/runs/" + Uri.EscapeDataString(runId);
            using (JsonDocument state = JsonDocument.Parse(await GetAsync(f, path, ct).ConfigureAwait(false)))
            {
                MuxAssert.AreEqual(runId, state.RootElement.GetProperty("runId").GetString(), "GET /runs/{runId} answers for the accepted id");
                JsonElement pending = state.RootElement.GetProperty("pendingQuestions");
                MuxAssert.AreEqual(1, pending.GetArrayLength(), "one pending question");
                MuxAssert.AreEqual(questionId, pending[0].GetProperty("questionId").GetString(), "the pending question is the streamed one");
            }

            MuxAssert.Contains("\"runId\":\"" + runId + "\"", await GetAsync(f, "/v3.0/api/runs", ct).ConfigureAwait(false), "the run list carries the accepted id");
            using HttpResponseMessage answered = await f.SendAsync(HttpMethod.Post, path + "/questions/" + Uri.EscapeDataString(questionId) + "/answer", Key, "{\"answers\":[\"Postgres\"]}", null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(200, (int)answered.StatusCode, "the answer to the accepted id is taken");
        }

        private static async Task<string> GetAsync(LocalServerFixture f, string path, CancellationToken ct)
        {
            using HttpResponseMessage response = await f.SendAsync(HttpMethod.Get, path, Key, null, null, ct).ConfigureAwait(false);
            string text = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            MuxAssert.AreEqual(200, (int)response.StatusCode, "GET " + path + ": " + text);
            return text;
        }

        private static async Task ConnectAndSubscribeAsync(ClientWebSocket ws, int port, string runId, CancellationToken ct)
        {
            using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            await ws.ConnectAsync(new Uri("ws://127.0.0.1:" + port + "/v3.0/ws"), timeout.Token).ConfigureAwait(false);
            string? connected = await ReceiveOrCloseAsync(ws, ct).ConfigureAwait(false);
            MuxAssert.Contains("server_connected", connected ?? string.Empty, "socket opened");
            byte[] subscribe = Encoding.UTF8.GetBytes("{\"action\":\"subscribe\",\"runId\":" + JsonSerializer.Serialize(runId) + "}");
            await ws.SendAsync(new ArraySegment<byte>(subscribe), WebSocketMessageType.Text, true, ct).ConfigureAwait(false);
        }

        private static async Task<string?> ReceiveOrCloseAsync(ClientWebSocket ws, CancellationToken ct)
        {
            using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            byte[] buffer = new byte[65536];
            using MemoryStream message = new MemoryStream();
            while (true)
            {
                WebSocketReceiveResult result = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), timeout.Token).ConfigureAwait(false);
                if (result.MessageType == WebSocketMessageType.Close) return null;
                message.Write(buffer, 0, result.Count);
                if (result.EndOfMessage) return Encoding.UTF8.GetString(message.ToArray());
            }
        }

        #endregion
    }
}
