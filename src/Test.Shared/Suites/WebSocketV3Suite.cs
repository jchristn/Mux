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
    using System.Text.RegularExpressions;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Server.Administration;
    using Mux.Server.Exceptions;
    using Test.Shared.Support;
    using Touchstone.Core;

    /// <summary>
    /// Touchstone suite for the <c>/v3.0</c> WebSocket and SSE contract (ENDPOINT_SYNC_PLAN.md P3.2, audit rows BA-19
    /// and BA-23): ticket or bearer upgrades, refused upgrades closed with 1008 and audited, snake_case event names,
    /// <c>ErrorResponse</c> error frames, chat SSE events identical to the run's WebSocket envelopes, and
    /// <c>config_changed</c> record ids.
    /// </summary>
    public static class WebSocketV3Suite
    {
        #region Private-Members

        private const string Suite = "WebSocketV3";
        private const string Key = "mux_WebSocketV3SuiteKey0123456789abcdefg";
        private static readonly Regex _SnakeCase = new Regex("^[a-z]+(_[a-z]+)*$", RegexOptions.CultureInvariant);

        #endregion

        #region Public-Methods

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(Suite, "WebSocket and SSE v3: tickets, 1008, snake_case, error frames, SSE alignment", new List<TestCaseDescriptor>
            {
                new TestCaseDescriptor(Suite, "TicketOrBearer", "A bearer header or a single-use ticket opens the socket, which announces server_connected", TicketOrBearerAsync),
                new TestCaseDescriptor(Suite, "RefusedUpgradeCloses1008", "A refused upgrade gets one Unauthorized ErrorResponse frame, a 1008 close, and an audit record", RefusedUpgradeCloses1008Async),
                new TestCaseDescriptor(Suite, "ErrorFrames", "Malformed frames, unknown actions, and unknown runs get ErrorResponse frames and the socket stays open", ErrorFramesAsync),
                new TestCaseDescriptor(Suite, "SnakeCaseNames", "Server event names and client actions are snake_case; the 2.x names are gone", SnakeCaseNamesAsync),
                new TestCaseDescriptor(Suite, "SseMatchesWebSocket", "A chat stream's envelope events are byte for byte the run's WebSocket frames, and chat events are snake_case camelCase", SseMatchesWebSocketAsync),
                new TestCaseDescriptor(Suite, "ConfigChangedRecordIds", "config_changed names the records a change added, changed, or removed", ConfigChangedRecordIdsAsync)
            });
        }

        #endregion

        #region Private-Methods

        private static async Task TicketOrBearerAsync(CancellationToken ct)
        {
            using LocalServerFixture f = LocalServerFixture.Start(Key);
            using (ClientWebSocket bearer = TestWebSockets.Bearer(new ClientWebSocket(), Key))
            {
                await ConnectAsync(bearer, f, string.Empty, ct).ConfigureAwait(false);
                using JsonDocument connected = JsonDocument.Parse(await ReceiveAsync(bearer, ct).ConfigureAwait(false));
                MuxAssert.AreEqual("server_connected", connected.RootElement.GetProperty("eventType").GetString(), "announced");
                MuxAssert.AreEqual("mux", connected.RootElement.GetProperty("product").GetString(), "product");
                MuxAssert.AreEqual("9.9.9-test", connected.RootElement.GetProperty("version").GetString(), "version");
            }

            AdminApiResult issued = await AdminApi.CallAsync(f, HttpMethod.Post, "/v3.0/api/ws-tickets", null, ct).ConfigureAwait(false);
            string ticket = AdminApi.Str(issued.Body, "Ticket");
            if (ticket.Length == 0) ticket = AdminApi.Str(issued.Body, "ticket");
            MuxAssert.IsTrue(ticket.Length > 0, "a ticket was issued");
            using (ClientWebSocket first = new ClientWebSocket())
            {
                await ConnectAsync(first, f, "?ticket=" + Uri.EscapeDataString(ticket), ct).ConfigureAwait(false);
                MuxAssert.Contains("server_connected", await ReceiveAsync(first, ct).ConfigureAwait(false), "the ticket opens the socket");
            }

            using (ClientWebSocket second = new ClientWebSocket())
            {
                await ConnectAsync(second, f, "?ticket=" + Uri.EscapeDataString(ticket), ct).ConfigureAwait(false);
                MuxAssert.Contains("\"code\":\"Unauthorized\"", await ReceiveAsync(second, ct).ConfigureAwait(false), "the ticket works once");
            }
        }

        private static async Task RefusedUpgradeCloses1008Async(CancellationToken ct)
        {
            using LocalServerFixture f = LocalServerFixture.Start(Key);
            using (ClientWebSocket anonymous = new ClientWebSocket())
            {
                await ConnectAsync(anonymous, f, string.Empty, ct).ConfigureAwait(false);
                using JsonDocument error = JsonDocument.Parse(await ReceiveAsync(anonymous, ct).ConfigureAwait(false));
                MuxAssert.AreEqual("error", error.RootElement.GetProperty("eventType").GetString(), "error frame");
                MuxAssert.AreEqual(ErrorCodes.Unauthorized, error.RootElement.GetProperty("code").GetString(), "ErrorResponse code");
                MuxAssert.IsTrue((error.RootElement.GetProperty("requestId").GetString() ?? string.Empty).Length > 0, "request id");
                WebSocketCloseStatus? status = await ReceiveCloseAsync(anonymous, ct).ConfigureAwait(false);
                MuxAssert.AreEqual(WebSocketCloseStatus.PolicyViolation, status, "closed with 1008");
            }

            using (ClientWebSocket wrong = TestWebSockets.Bearer(new ClientWebSocket(), "mux_wrong_key_value"))
            {
                await ConnectAsync(wrong, f, string.Empty, ct).ConfigureAwait(false);
                MuxAssert.Contains("Unauthorized", await ReceiveAsync(wrong, ct).ConfigureAwait(false), "wrong key refused");
                MuxAssert.AreEqual(WebSocketCloseStatus.PolicyViolation, await ReceiveCloseAsync(wrong, ct).ConfigureAwait(false), "closed with 1008");
            }

            JsonElement? missing = await AdminApi.WaitForItemAsync(f, "/v3.0/api/audit?eventType=auth.websocket_denied", i => AdminApi.Str(i, "reason") == "missing_credential", ct).ConfigureAwait(false);
            JsonElement? invalid = await AdminApi.WaitForItemAsync(f, "/v3.0/api/audit?eventType=auth.websocket_denied", i => AdminApi.Str(i, "reason") == "invalid_credential", ct).ConfigureAwait(false);
            MuxAssert.IsNotNull(missing, "missing credential audited");
            MuxAssert.IsNotNull(invalid, "invalid credential audited");
            MuxAssert.AreEqual(AuditRecorder.Denied, AdminApi.Str(invalid!.Value, "result"), "denied");
        }

        private static async Task ErrorFramesAsync(CancellationToken ct)
        {
            using LocalServerFixture f = LocalServerFixture.Start(Key);
            using ClientWebSocket ws = TestWebSockets.Bearer(new ClientWebSocket(), Key);
            await ConnectAsync(ws, f, string.Empty, ct).ConfigureAwait(false);
            await ReceiveAsync(ws, ct).ConfigureAwait(false);
            string[][] cases = new string[][]
            {
                new string[] { "not json", ErrorCodes.BadRequest },
                new string[] { "{\"action\":\"dance\"}", ErrorCodes.BadRequest },
                new string[] { "{\"action\":\"notify-transcript\",\"sessionId\":\"s\"}", ErrorCodes.BadRequest },
                new string[] { "{\"action\":\"subscribe\",\"runId\":\"no-such-run\"}", ErrorCodes.NotFound }
            };
            foreach (string[] item in cases)
            {
                await SendAsync(ws, item[0], ct).ConfigureAwait(false);
                using JsonDocument frame = JsonDocument.Parse(await ReceiveAsync(ws, ct).ConfigureAwait(false));
                MuxAssert.AreEqual("error", frame.RootElement.GetProperty("eventType").GetString(), "error frame for " + item[0]);
                MuxAssert.AreEqual(item[1], frame.RootElement.GetProperty("code").GetString(), "code for " + item[0]);
                MuxAssert.IsTrue(frame.RootElement.GetProperty("message").GetString()!.Length > 0, "message for " + item[0]);
                MuxAssert.IsTrue(frame.RootElement.TryGetProperty("requestId", out JsonElement _), "requestId for " + item[0]);
            }

            MuxAssert.AreEqual(WebSocketState.Open, ws.State, "the socket stays open");
        }

        private static async Task SnakeCaseNamesAsync(CancellationToken ct)
        {
            using LocalServerFixture f = LocalServerFixture.Start(Key);
            using ClientWebSocket ws = TestWebSockets.Bearer(new ClientWebSocket(), Key);
            await ConnectAsync(ws, f, string.Empty, ct).ConfigureAwait(false);
            List<string> names = new List<string>();
            names.Add(EventType(await ReceiveAsync(ws, ct).ConfigureAwait(false)));
            await SendAsync(ws, "{\"action\":\"subscribe\",\"all\":true}", ct).ConfigureAwait(false);
            await SendAsync(ws, "{\"action\":\"subscribe\",\"sessionId\":\"sess-snake\"}", ct).ConfigureAwait(false);
            await Task.Delay(200, ct).ConfigureAwait(false);
            await SendAsync(ws, "{\"action\":\"notify_transcript\",\"sessionId\":\"sess-snake\"}", ct).ConfigureAwait(false);
            for (int i = 0; i < 2; i++) names.Add(EventType(await ReceiveAsync(ws, ct).ConfigureAwait(false)));
            MuxAssert.AreEqual("server_connected", names[0], "connected");
            MuxAssert.IsTrue(names.Contains("transcript_changed") && names.Contains("sessions_changed"), "notify_transcript is accepted: " + String.Join(",", names));
            foreach (string name in names) MuxAssert.IsTrue(_SnakeCase.IsMatch(name), name + " is snake_case");
        }

        private static async Task SseMatchesWebSocketAsync(CancellationToken ct)
        {
            using ScriptedToolCallLlm llm = ScriptedToolCallLlm.Start();
            List<EndpointConfig> endpoints = new List<EndpointConfig> { new EndpointConfig { Name = "scripted", AdapterType = AdapterTypeEnum.OpenAiCompatible, BaseUrl = llm.BaseUrl, Model = "scripted", IsDefault = true } };
            using LocalServerFixture f = LocalServerFixture.Start(Key, null, endpoints);
            string workDir = Path.Combine(f.ConfigDirectory, "work");
            Directory.CreateDirectory(workDir);
            string body = JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["Endpoint"] = "scripted",
                ["WorkingDirectory"] = workDir,
                ["Messages"] = new object[] { new Dictionary<string, object?> { ["Role"] = "user", ["Content"] = "Run the tool." } }
            });
            using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, f.BaseUrl + "/v3.0/api/chat/stream") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            request.Headers.Add("Authorization", "Bearer " + Key);
            using HttpResponseMessage response = await f.Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(200, (int)response.StatusCode, "stream opened");
            List<string> names = new List<string>();
            List<string> envelopes = new List<string>();
            string runId = string.Empty;
            using (StreamReader reader = new StreamReader(await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false), Encoding.UTF8))
            {
                string name = string.Empty;
                string? line;
                while ((line = await reader.ReadLineAsync(ct).ConfigureAwait(false)) != null)
                {
                    if (line.StartsWith("event:", StringComparison.Ordinal)) { name = line.Substring(6).Trim(); continue; }
                    if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;
                    string data = line.Substring(5).TrimStart();
                    names.Add(name);
                    using JsonDocument payload = JsonDocument.Parse(data);
                    MuxAssert.AreEqual(name, payload.RootElement.GetProperty("eventType").GetString(), "the event name is the payload's eventType");
                    if (payload.RootElement.TryGetProperty("contractVersion", out JsonElement _)) envelopes.Add(data);
                    if (name == "run_accepted") runId = payload.RootElement.GetProperty("runId").GetString() ?? string.Empty;
                    if (name == "turn_completed") MuxAssert.IsTrue(payload.RootElement.TryGetProperty("stats", out JsonElement _), "camelCase turn payload");
                }
            }

            MuxAssert.AreEqual("run_accepted", names[0], "run_accepted first");
            MuxAssert.IsTrue(names.Contains("assistant_text") && names.Contains("tool_call_proposed") && names.Contains("run_completed"), "envelope events stream: " + String.Join(",", names.Distinct()));
            MuxAssert.AreEqual("turn_completed", names[names.Count - 1], "turn_completed last");
            foreach (string name in names) MuxAssert.IsTrue(_SnakeCase.IsMatch(name), name + " is snake_case");

            List<string> frames = new List<string>();
            using (ClientWebSocket ws = TestWebSockets.Bearer(new ClientWebSocket(), Key))
            {
                await ConnectAsync(ws, f, string.Empty, ct).ConfigureAwait(false);
                await ReceiveAsync(ws, ct).ConfigureAwait(false);
                await SendAsync(ws, "{\"action\":\"subscribe\",\"runId\":" + JsonSerializer.Serialize(runId) + "}", ct).ConfigureAwait(false);
                while (true)
                {
                    string? frame = await ReceiveOrCloseAsync(ws, ct).ConfigureAwait(false);
                    if (frame == null) break;
                    frames.Add(frame);
                }
            }

            MuxAssert.AreEqual(frames.Count, envelopes.Count, "the same number of envelopes");
            for (int i = 0; i < frames.Count; i++) MuxAssert.AreEqual(frames[i], envelopes[i], "envelope " + i + " is identical");
        }

        private static async Task ConfigChangedRecordIdsAsync(CancellationToken ct)
        {
            using LocalServerFixture f = LocalServerFixture.Start(Key);
            string file = Path.Combine(f.ConfigDirectory, "mcp-servers.json");
            File.WriteAllText(file, "{\"servers\":[{\"id\":\"mcp_keep\",\"name\":\"keep\",\"command\":\"a\"},{\"id\":\"mcp_edit\",\"name\":\"edit\",\"command\":\"b\"}]}");
            await Task.Delay(1500, ct).ConfigureAwait(false);
            using ClientWebSocket ws = TestWebSockets.Bearer(new ClientWebSocket(), Key);
            await ConnectAsync(ws, f, string.Empty, ct).ConfigureAwait(false);
            await ReceiveAsync(ws, ct).ConfigureAwait(false);
            await SendAsync(ws, "{\"action\":\"subscribe\",\"all\":true}", ct).ConfigureAwait(false);
            await Task.Delay(300, ct).ConfigureAwait(false);
            File.WriteAllText(file, "{\"servers\":[{\"id\":\"mcp_keep\",\"name\":\"keep\",\"command\":\"a\"},{\"id\":\"mcp_edit\",\"name\":\"edit\",\"command\":\"changed\"},{\"id\":\"mcp_new\",\"name\":\"new\",\"command\":\"c\"}]}");
            JsonElement frame = await ReceiveNamedConfigChangedAsync(ws, "mcp-servers.json", ct).ConfigureAwait(false);
            MuxAssert.AreEqual("mcpServers", frame.GetProperty("section").GetString(), "section");
            List<string> ids = frame.GetProperty("recordIds").EnumerateArray().Select(e => e.GetString() ?? string.Empty).OrderBy(s => s, StringComparer.Ordinal).ToList();
            MuxAssert.AreEqual("mcp_edit,mcp_new", String.Join(",", ids), "changed and added, not the untouched one");
            MuxAssert.DoesNotContain("changed", frame.GetProperty("recordIds").GetRawText(), "values are never sent");

            File.WriteAllText(file, "{\"servers\":[{\"id\":\"mcp_keep\",\"name\":\"keep\",\"command\":\"a\"}]}");
            JsonElement removed = await ReceiveNamedConfigChangedAsync(ws, "mcp-servers.json", ct).ConfigureAwait(false);
            List<string> gone = removed.GetProperty("recordIds").EnumerateArray().Select(e => e.GetString() ?? string.Empty).OrderBy(s => s, StringComparer.Ordinal).ToList();
            MuxAssert.AreEqual("mcp_edit,mcp_new", String.Join(",", gone), "removed records are named");

            File.WriteAllText(Path.Combine(f.ConfigDirectory, "keybindings.json"), "{}");
            JsonElement other = await ReceiveConfigChangedAsync(ws, "keybindings.json", ct).ConfigureAwait(false);
            MuxAssert.IsFalse(other.TryGetProperty("recordIds", out JsonElement _), "files without record ids omit the field");
        }

        // The operating system may deliver an event late, for a write already in the snapshot. Such a frame names no
        // records (ConfigRecordTracker.Diff), so read on to the one for the change under test.
        private static async Task<JsonElement> ReceiveNamedConfigChangedAsync(ClientWebSocket ws, string file, CancellationToken ct)
        {
            for (int i = 0; i < 5; i++)
            {
                JsonElement frame = await ReceiveConfigChangedAsync(ws, file, ct).ConfigureAwait(false);
                if (frame.GetProperty("recordIds").GetArrayLength() > 0) return frame;
            }

            throw new AssertionFailedException("no config_changed frame named a record for " + file);
        }

        private static async Task<JsonElement> ReceiveConfigChangedAsync(ClientWebSocket ws, string file, CancellationToken ct)
        {
            for (int i = 0; i < 10; i++)
            {
                using JsonDocument frame = JsonDocument.Parse(await ReceiveAsync(ws, ct).ConfigureAwait(false));
                if (frame.RootElement.GetProperty("eventType").GetString() == "config_changed" && frame.RootElement.GetProperty("file").GetString() == file) return frame.RootElement.Clone();
            }

            throw new AssertionFailedException("no config_changed frame for " + file);
        }

        private static string EventType(string frame)
        {
            using JsonDocument document = JsonDocument.Parse(frame);
            return document.RootElement.GetProperty("eventType").GetString() ?? string.Empty;
        }

        private static async Task ConnectAsync(ClientWebSocket ws, LocalServerFixture f, string query, CancellationToken ct)
        {
            using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            await ws.ConnectAsync(new Uri("ws://127.0.0.1:" + f.Port + "/v3.0/ws" + query), timeout.Token).ConfigureAwait(false);
        }

        private static async Task SendAsync(ClientWebSocket ws, string text, CancellationToken ct)
        {
            await ws.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(text)), WebSocketMessageType.Text, true, ct).ConfigureAwait(false);
        }

        private static async Task<string> ReceiveAsync(ClientWebSocket ws, CancellationToken ct)
        {
            string? frame = await ReceiveOrCloseAsync(ws, ct).ConfigureAwait(false);
            if (frame == null) throw new AssertionFailedException("the socket closed before a frame arrived");
            return frame;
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

        private static async Task<WebSocketCloseStatus?> ReceiveCloseAsync(ClientWebSocket ws, CancellationToken ct)
        {
            string? frame = await ReceiveOrCloseAsync(ws, ct).ConfigureAwait(false);
            if (frame != null) throw new AssertionFailedException("expected a close, got " + frame);
            return ws.CloseStatus;
        }

        #endregion
    }
}
