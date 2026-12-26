namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Net.Http;
    using System.Net.WebSockets;
    using System.Text;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Sessions;
    using Mux.Server;
    using Test.Shared.Support;
    using Touchstone.Core;

    /// <summary>
    /// Touchstone suite that boots a real <see cref="MuxServer"/> on an ephemeral loopback port and exercises
    /// the WebSocket bridge: the authenticated upgrade, run mirroring, and session-change broadcasts.
    /// </summary>
    public static class MuxServerWebSocketSuite
    {
        /// <summary>
        /// Builds the server WebSocket suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(
                "MuxServerWebSocket",
                "Live MuxServer WebSocket bridge: auth, run mirroring, and change broadcasts",
                new List<TestCaseDescriptor>
                {
                    new TestCaseDescriptor("MuxServerWebSocket", "WebSocketBridgeAuthAndSubscribe", "The WebSocket bridge authenticates the upgrade and answers subscribe frames", async (CancellationToken ct) =>
                    {
                        string tempSessions = Path.Combine(Path.GetTempPath(), "mux-test-" + Guid.NewGuid().ToString("N"));
                        RestServerSettings rest = new RestServerSettings { Hostname = "127.0.0.1", ApiKey = "testkey123" };
                        List<EndpointConfig> endpoints = new List<EndpointConfig>
                        {
                            new EndpointConfig { Name = "unit-ollama", AdapterType = AdapterTypeEnum.Ollama, BaseUrl = "http://127.0.0.1:11434", Model = "gemma3:4b", IsDefault = true }
                        };

                        MuxServer? server = null;
                        int port = 0;
                        for (int bindAttempt = 0; bindAttempt < 10 && server == null; bindAttempt++)
                        {
                            port = LocalServerFixture.FreeLoopbackPort();
                            rest.Port = port;
                            MuxServer candidate = new MuxServer(rest, "9.9.9-test", new SessionStore(tempSessions), () => endpoints, null);
                            try { candidate.Start(); server = candidate; }
                            catch (Exception) { candidate.Dispose(); Thread.Sleep(50); }
                        }

                        MuxAssert.IsNotNull(server, "server bound to a loopback port");

                        try
                        {
                            // Readiness.
                            using (HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) })
                            {
                                for (int attempt = 0; attempt < 20; attempt++)
                                {
                                    try { http.GetAsync("http://127.0.0.1:" + port + "/v3.0/api/health").GetAwaiter().GetResult(); break; }
                                    catch (Exception) { Thread.Sleep(100); }
                                }
                            }

                            // Unauthorized: connect without the key -> the first frame is an unauthorized error (negative).
                            using (ClientWebSocket wsNoKey = new ClientWebSocket())
                            {
                                await wsNoKey.ConnectAsync(new Uri("ws://127.0.0.1:" + port + "/v3.0/ws"), ct).ConfigureAwait(false);
                                string first = await ReceiveTextAsync(wsNoKey, ct).ConfigureAwait(false);
                                MuxAssert.Contains("\"code\":\"Unauthorized\"", first, "unauthenticated upgrade is rejected with an ErrorResponse frame");
                            }

                            // Authorized: connect with the key -> server_connected, then subscribe to an unknown run -> NotFound.
                            using (ClientWebSocket ws = new ClientWebSocket())
                            {
                                await Test.Shared.Support.TestWebSockets.Bearer(ws, "testkey123").ConnectAsync(new Uri("ws://127.0.0.1:" + port + "/v3.0/ws"), ct).ConfigureAwait(false);
                                string connected = await ReceiveTextAsync(ws, ct).ConfigureAwait(false);
                                MuxAssert.Contains("server_connected", connected, "authorized connect announces the server");

                                await SendTextAsync(ws, "this is not json", ct).ConfigureAwait(false);
                                MuxAssert.Contains("BadRequest", await ReceiveTextAsync(ws, ct).ConfigureAwait(false), "malformed frame answered");

                                await SendTextAsync(ws, "{\"action\":\"subscribe\",\"runId\":\"does-not-exist\"}", ct).ConfigureAwait(false);
                                string reply = await ReceiveTextAsync(ws, ct).ConfigureAwait(false);
                                MuxAssert.Contains("\"code\":\"NotFound\"", reply, "subscribing to an unknown run returns a NotFound error frame");
                            }

                            // Publish a run's events over the socket (the in-process producer path); the hub
                            // materializes the run and relays frames to a separate subscriber.
                            using (ClientWebSocket producer = new ClientWebSocket())
                            {
                                await Test.Shared.Support.TestWebSockets.Bearer(producer, "testkey123").ConnectAsync(new Uri("ws://127.0.0.1:" + port + "/v3.0/ws"), ct).ConfigureAwait(false);
                                await ReceiveTextAsync(producer, ct).ConfigureAwait(false); // server_connected
                                await SendTextAsync(producer, "{\"action\":\"publish\",\"runId\":\"pub-1\",\"sessionId\":\"sess-pub\",\"endpointName\":\"local\",\"model\":\"m\",\"frame\":\"{\\\"eventType\\\":\\\"assistant_text\\\",\\\"text\\\":\\\"published hello\\\"}\"}", ct).ConfigureAwait(false);

                                // The published run now shows up over REST.
                                bool appeared = false;
                                using HttpClient http2 = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
                                for (int i = 0; i < 30 && !appeared; i++)
                                {
                                    using HttpRequestMessage runsReq = new HttpRequestMessage(HttpMethod.Get, "http://127.0.0.1:" + port + "/v3.0/api/runs");
                                    runsReq.Headers.Add("Authorization", "Bearer testkey123");
                                    string runsBody = http2.SendAsync(runsReq).GetAwaiter().GetResult().Content.ReadAsStringAsync().GetAwaiter().GetResult();
                                    if (runsBody.Contains("pub-1")) { appeared = true; break; }
                                    Thread.Sleep(100);
                                }
                                MuxAssert.IsTrue(appeared, "a published run is registered in the hub and listed over REST");

                                // A subscriber to that run replays the published frame.
                                using ClientWebSocket sub2 = new ClientWebSocket();
                                await Test.Shared.Support.TestWebSockets.Bearer(sub2, "testkey123").ConnectAsync(new Uri("ws://127.0.0.1:" + port + "/v3.0/ws"), ct).ConfigureAwait(false);
                                await ReceiveTextAsync(sub2, ct).ConfigureAwait(false); // server_connected
                                await SendTextAsync(sub2, "{\"action\":\"subscribe\",\"runId\":\"pub-1\"}", ct).ConfigureAwait(false);
                                string mirrored = await ReceiveTextAsync(sub2, ct).ConfigureAwait(false);
                                MuxAssert.Contains("published hello", mirrored, "a subscriber receives the published run's frames");
                            }

                            // Session-scoped subscribe with no run yet: no error, and a run that starts LATER
                            // for that session streams in (this is what makes "mirror on by default" work when
                            // you open an idle conversation).
                            using (ClientWebSocket sessionSub = new ClientWebSocket())
                            {
                                await Test.Shared.Support.TestWebSockets.Bearer(sessionSub, "testkey123").ConnectAsync(new Uri("ws://127.0.0.1:" + port + "/v3.0/ws"), ct).ConfigureAwait(false);
                                await ReceiveTextAsync(sessionSub, ct).ConfigureAwait(false); // server_connected
                                await SendTextAsync(sessionSub, "{\"action\":\"subscribe\",\"sessionId\":\"sess-live\"}", ct).ConfigureAwait(false);
                                await Task.Delay(200, ct).ConfigureAwait(false); // let the session watcher register

                                using (ClientWebSocket producer2 = new ClientWebSocket())
                                {
                                    await Test.Shared.Support.TestWebSockets.Bearer(producer2, "testkey123").ConnectAsync(new Uri("ws://127.0.0.1:" + port + "/v3.0/ws"), ct).ConfigureAwait(false);
                                    await ReceiveTextAsync(producer2, ct).ConfigureAwait(false); // server_connected
                                    await SendTextAsync(producer2, "{\"action\":\"publish\",\"runId\":\"live-1\",\"sessionId\":\"sess-live\",\"endpointName\":\"local\",\"model\":\"m\",\"frame\":\"{\\\"eventType\\\":\\\"assistant_text\\\",\\\"text\\\":\\\"live mirror text\\\"}\"}", ct).ConfigureAwait(false);
                                }

                                string streamed = await ReceiveTextAsync(sessionSub, ct).ConfigureAwait(false);
                                MuxAssert.Contains("live mirror text", streamed, "a session subscriber receives a run that starts after it subscribed");
                            }
                        }
                        finally
                        {
                            server?.Stop();
                            server?.Dispose();
                            try { if (Directory.Exists(tempSessions)) Directory.Delete(tempSessions, true); } catch (Exception) { }
                        }
                    }),
                    new TestCaseDescriptor("MuxServerWebSocket", "SessionMirrorClientConsumesPublishedRun", "SessionMirrorClient (the desktop/TUI consumer) raises RunCompleted for a run published to the hub", async (CancellationToken ct) =>
                    {
                        string tempSessions = Path.Combine(Path.GetTempPath(), "mux-test-" + Guid.NewGuid().ToString("N"));
                        RestServerSettings rest = new RestServerSettings { Hostname = "127.0.0.1", ApiKey = "testkey123" };
                        List<EndpointConfig> endpoints = new List<EndpointConfig>();

                        MuxServer? server = null;
                        int port = 0;
                        for (int bindAttempt = 0; bindAttempt < 10 && server == null; bindAttempt++)
                        {
                            port = LocalServerFixture.FreeLoopbackPort();
                            rest.Port = port;
                            MuxServer candidate = new MuxServer(rest, "9.9.9-test", new SessionStore(tempSessions), () => endpoints, null);
                            try { candidate.Start(); server = candidate; }
                            catch (Exception) { candidate.Dispose(); Thread.Sleep(50); }
                        }

                        MuxAssert.IsNotNull(server, "server bound to a loopback port");
                        string baseUrl = "http://127.0.0.1:" + port;

                        Mux.Core.Runs.SessionMirrorClient? mirror = null;
                        try
                        {
                            using (HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) })
                            {
                                for (int attempt = 0; attempt < 20; attempt++)
                                {
                                    try { http.GetAsync(baseUrl + "/v3.0/api/health").GetAwaiter().GetResult(); break; }
                                    catch (Exception) { Thread.Sleep(100); }
                                }
                            }

                            TaskCompletionSource<bool> completed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                            mirror = new Mux.Core.Runs.SessionMirrorClient(baseUrl, "testkey123");
                            mirror.RunCompleted += () => completed.TrySetResult(true);
                            await mirror.StartAsync("sess-consumer", ct).ConfigureAwait(false);
                            await Task.Delay(250, ct).ConfigureAwait(false); // let the session watcher register

                            using (ClientWebSocket producer = new ClientWebSocket())
                            {
                                await Test.Shared.Support.TestWebSockets.Bearer(producer, "testkey123").ConnectAsync(new Uri("ws://127.0.0.1:" + port + "/v3.0/ws"), ct).ConfigureAwait(false);
                                await ReceiveTextAsync(producer, ct).ConfigureAwait(false); // server_connected
                                await SendTextAsync(producer, "{\"action\":\"publish\",\"runId\":\"cons-1\",\"sessionId\":\"sess-consumer\",\"endpointName\":\"local\",\"model\":\"m\",\"frame\":\"{\\\"eventType\\\":\\\"run_completed\\\",\\\"status\\\":\\\"completed\\\"}\"}", ct).ConfigureAwait(false);
                            }

                            Task finished = await Task.WhenAny(completed.Task, Task.Delay(TimeSpan.FromSeconds(4), ct)).ConfigureAwait(false);
                            MuxAssert.IsTrue(ReferenceEquals(finished, completed.Task) && completed.Task.IsCompleted, "the consumer client raised RunCompleted for the published run");
                        }
                        finally
                        {
                            if (mirror != null) { await mirror.DisposeAsync().ConfigureAwait(false); }
                            server?.Stop();
                            server?.Dispose();
                            try { if (Directory.Exists(tempSessions)) Directory.Delete(tempSessions, true); } catch (Exception) { }
                        }
                    }),
                    new TestCaseDescriptor("MuxServerWebSocket", "AllSubscriberGetsSessionsChangedOnUpsert", "An `all` subscriber receives sessions_changed when a session is upserted over REST", async (CancellationToken ct) =>
                    {
                        string tempSessions = Path.Combine(Path.GetTempPath(), "mux-test-" + Guid.NewGuid().ToString("N"));
                        RestServerSettings rest = new RestServerSettings { Hostname = "127.0.0.1", ApiKey = "testkey123" };
                        List<EndpointConfig> endpoints = new List<EndpointConfig>();

                        MuxServer? server = null;
                        int port = 0;
                        for (int bindAttempt = 0; bindAttempt < 10 && server == null; bindAttempt++)
                        {
                            port = LocalServerFixture.FreeLoopbackPort();
                            rest.Port = port;
                            MuxServer candidate = new MuxServer(rest, "9.9.9-test", new SessionStore(tempSessions), () => endpoints, null);
                            try { candidate.Start(); server = candidate; }
                            catch (Exception) { candidate.Dispose(); Thread.Sleep(50); }
                        }

                        MuxAssert.IsNotNull(server, "server bound to a loopback port");
                        string baseUrl = "http://127.0.0.1:" + port;

                        try
                        {
                            using HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
                            for (int attempt = 0; attempt < 20; attempt++)
                            {
                                try { http.GetAsync(baseUrl + "/v3.0/api/health").GetAwaiter().GetResult(); break; }
                                catch (Exception) { Thread.Sleep(100); }
                            }
                            using ClientWebSocket ws = new ClientWebSocket();
                            await Test.Shared.Support.TestWebSockets.Bearer(ws, "testkey123").ConnectAsync(new Uri("ws://127.0.0.1:" + port + "/v3.0/ws"), ct).ConfigureAwait(false);
                            await ReceiveTextAsync(ws, ct).ConfigureAwait(false); // server_connected
                            await SendTextAsync(ws, "{\"action\":\"subscribe\",\"all\":true}", ct).ConfigureAwait(false);
                            await Task.Delay(200, ct).ConfigureAwait(false);

                            using HttpRequestMessage put = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/v3.0/api/sessions");
                            put.Headers.Add("Authorization", "Bearer testkey123");
                            put.Content = new StringContent("{\"id\":\"sc-1\",\"title\":\"T\",\"endpointName\":\"local\",\"model\":\"m\",\"messages\":[{\"role\":\"user\",\"content\":\"hi\"}]}", System.Text.Encoding.UTF8, "application/json");
                            http.SendAsync(put).GetAwaiter().GetResult();

                            string frame = string.Empty; for (int skip = 0; skip < 5 && !frame.Contains("sessions_changed", StringComparison.Ordinal); skip++) frame = await ReceiveTextAsync(ws, ct).ConfigureAwait(false);
                            MuxAssert.Contains("sessions_changed", frame, "the all-subscriber is notified of the list change (configuration frames may come first)");
                        }
                        finally
                        {
                            server?.Stop();
                            server?.Dispose();
                            try { if (Directory.Exists(tempSessions)) Directory.Delete(tempSessions, true); } catch (Exception) { }
                        }
                    }),
                    new TestCaseDescriptor("MuxServerWebSocket", "SessionSubscriberGetsTranscriptChangedOnUpsert", "A session-scoped subscriber receives transcript_changed when that session's turn is persisted", async (CancellationToken ct) =>
                    {
                        // The heart of the cross-surface fix: persisting a turn for session S must tell a viewer
                        // subscribed to S to reload the OPEN transcript (not just refresh the list). This is what
                        // carries a turn made on one surface into a conversation held open on another.
                        string tempSessions = Path.Combine(Path.GetTempPath(), "mux-test-" + Guid.NewGuid().ToString("N"));
                        RestServerSettings rest = new RestServerSettings { Hostname = "127.0.0.1", ApiKey = "testkey123" };
                        List<EndpointConfig> endpoints = new List<EndpointConfig>();

                        MuxServer? server = null;
                        int port = 0;
                        for (int bindAttempt = 0; bindAttempt < 10 && server == null; bindAttempt++)
                        {
                            port = LocalServerFixture.FreeLoopbackPort();
                            rest.Port = port;
                            MuxServer candidate = new MuxServer(rest, "9.9.9-test", new SessionStore(tempSessions), () => endpoints, null);
                            try { candidate.Start(); server = candidate; }
                            catch (Exception) { candidate.Dispose(); Thread.Sleep(50); }
                        }

                        MuxAssert.IsNotNull(server, "server bound to a loopback port");
                        string baseUrl = "http://127.0.0.1:" + port;

                        try
                        {
                            using HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
                            for (int attempt = 0; attempt < 20; attempt++)
                            {
                                try { http.GetAsync(baseUrl + "/v3.0/api/health").GetAwaiter().GetResult(); break; }
                                catch (Exception) { Thread.Sleep(100); }
                            }

                            using ClientWebSocket ws = new ClientWebSocket();
                            await Test.Shared.Support.TestWebSockets.Bearer(ws, "testkey123").ConnectAsync(new Uri("ws://127.0.0.1:" + port + "/v3.0/ws"), ct).ConfigureAwait(false);
                            await ReceiveTextAsync(ws, ct).ConfigureAwait(false); // server_connected
                            await SendTextAsync(ws, "{\"action\":\"subscribe\",\"sessionId\":\"tc-1\"}", ct).ConfigureAwait(false);
                            await Task.Delay(200, ct).ConfigureAwait(false); // let the transcript listener register

                            using HttpRequestMessage put = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/v3.0/api/sessions");
                            put.Headers.Add("Authorization", "Bearer testkey123");
                            put.Content = new StringContent("{\"id\":\"tc-1\",\"title\":\"T\",\"endpointName\":\"local\",\"model\":\"m\",\"messages\":[{\"role\":\"user\",\"content\":\"hi\"}]}", System.Text.Encoding.UTF8, "application/json");
                            http.SendAsync(put).GetAwaiter().GetResult();

                            string frame = await ReceiveTextAsync(ws, ct).ConfigureAwait(false);
                            MuxAssert.Contains("transcript_changed", frame, "the session subscriber is told the transcript changed");
                            MuxAssert.Contains("tc-1", frame, "the transcript_changed frame carries the session id");
                        }
                        finally
                        {
                            server?.Stop();
                            server?.Dispose();
                            try { if (Directory.Exists(tempSessions)) Directory.Delete(tempSessions, true); } catch (Exception) { }
                        }
                    }),
                    new TestCaseDescriptor("MuxServerWebSocket", "MirrorClientRaisesTranscriptChanged", "SessionMirrorClient raises TranscriptChanged when an in-process surface signals notify_transcript", async (CancellationToken ct) =>
                    {
                        // The in-process producer path: a TUI/desktop turn writes the store directly and sends a
                        // notify_transcript over the socket; a consumer mirror for that session must raise its
                        // TranscriptChanged event so the other surface reloads.
                        string tempSessions = Path.Combine(Path.GetTempPath(), "mux-test-" + Guid.NewGuid().ToString("N"));
                        RestServerSettings rest = new RestServerSettings { Hostname = "127.0.0.1", ApiKey = "testkey123" };
                        List<EndpointConfig> endpoints = new List<EndpointConfig>();

                        MuxServer? server = null;
                        int port = 0;
                        for (int bindAttempt = 0; bindAttempt < 10 && server == null; bindAttempt++)
                        {
                            port = LocalServerFixture.FreeLoopbackPort();
                            rest.Port = port;
                            MuxServer candidate = new MuxServer(rest, "9.9.9-test", new SessionStore(tempSessions), () => endpoints, null);
                            try { candidate.Start(); server = candidate; }
                            catch (Exception) { candidate.Dispose(); Thread.Sleep(50); }
                        }

                        MuxAssert.IsNotNull(server, "server bound to a loopback port");
                        string baseUrl = "http://127.0.0.1:" + port;

                        Mux.Core.Runs.SessionMirrorClient? mirror = null;
                        try
                        {
                            using (HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) })
                            {
                                for (int attempt = 0; attempt < 20; attempt++)
                                {
                                    try { http.GetAsync(baseUrl + "/v3.0/api/health").GetAwaiter().GetResult(); break; }
                                    catch (Exception) { Thread.Sleep(100); }
                                }
                            }

                            TaskCompletionSource<bool> changed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                            mirror = new Mux.Core.Runs.SessionMirrorClient(baseUrl, "testkey123");
                            mirror.TranscriptChanged += () => changed.TrySetResult(true);
                            await mirror.StartAsync("tc-mirror", ct).ConfigureAwait(false);
                            await Task.Delay(250, ct).ConfigureAwait(false); // let the transcript listener register

                            using (ClientWebSocket producer = new ClientWebSocket())
                            {
                                await Test.Shared.Support.TestWebSockets.Bearer(producer, "testkey123").ConnectAsync(new Uri("ws://127.0.0.1:" + port + "/v3.0/ws"), ct).ConfigureAwait(false);
                                await ReceiveTextAsync(producer, ct).ConfigureAwait(false); // server_connected
                                await SendTextAsync(producer, "{\"action\":\"notify_transcript\",\"sessionId\":\"tc-mirror\"}", ct).ConfigureAwait(false);
                            }

                            Task finished = await Task.WhenAny(changed.Task, Task.Delay(TimeSpan.FromSeconds(4), ct)).ConfigureAwait(false);
                            MuxAssert.IsTrue(ReferenceEquals(finished, changed.Task) && changed.Task.IsCompleted, "the consumer mirror raised TranscriptChanged for the notify_transcript signal");
                        }
                        finally
                        {
                            if (mirror != null) { await mirror.DisposeAsync().ConfigureAwait(false); }
                            server?.Stop();
                            server?.Dispose();
                            try { if (Directory.Exists(tempSessions)) Directory.Delete(tempSessions, true); } catch (Exception) { }
                        }
                    }),
                    new TestCaseDescriptor("MuxServerWebSocket", "StoreWriteBroadcastsTranscriptChanged", "The server's store watcher rebroadcasts a direct-to-disk session write to a WebSocket subscriber", async (CancellationToken ct) =>
                    {
                        // The reliability fix: a turn written straight to the shared store by ANOTHER process (an
                        // in-process TUI/desktop run), with no run and no notify through this server, must still
                        // reach a thin client, because the server watches the store directory and rebroadcasts.
                        string tempSessions = Path.Combine(Path.GetTempPath(), "mux-test-" + Guid.NewGuid().ToString("N"));
                        Directory.CreateDirectory(tempSessions);
                        RestServerSettings rest = new RestServerSettings { Hostname = "127.0.0.1", ApiKey = "testkey123" };
                        List<EndpointConfig> endpoints = new List<EndpointConfig>();

                        MuxServer? server = null;
                        int port = 0;
                        for (int bindAttempt = 0; bindAttempt < 10 && server == null; bindAttempt++)
                        {
                            port = LocalServerFixture.FreeLoopbackPort();
                            rest.Port = port;
                            MuxServer candidate = new MuxServer(rest, "9.9.9-test", new SessionStore(tempSessions), () => endpoints, null);
                            try { candidate.Start(); server = candidate; }
                            catch (Exception) { candidate.Dispose(); Thread.Sleep(50); }
                        }

                        MuxAssert.IsNotNull(server, "server bound to a loopback port");

                        try
                        {
                            using (HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) })
                            {
                                for (int attempt = 0; attempt < 20; attempt++)
                                {
                                    try { http.GetAsync("http://127.0.0.1:" + port + "/v3.0/api/health").GetAwaiter().GetResult(); break; }
                                    catch (Exception) { Thread.Sleep(100); }
                                }
                            }

                            using ClientWebSocket ws = new ClientWebSocket();
                            await Test.Shared.Support.TestWebSockets.Bearer(ws, "testkey123").ConnectAsync(new Uri("ws://127.0.0.1:" + port + "/v3.0/ws"), ct).ConfigureAwait(false);
                            await ReceiveTextAsync(ws, ct).ConfigureAwait(false); // server_connected
                            await SendTextAsync(ws, "{\"action\":\"subscribe\",\"sessionId\":\"watch-1\"}", ct).ConfigureAwait(false);
                            await Task.Delay(200, ct).ConfigureAwait(false);

                            // Simulate an in-process surface writing the store directly (no run, no notify).
                            SessionStore external = new SessionStore(tempSessions);
                            SessionSnapshot snapshot = new SessionSnapshot { Id = "watch-1", Title = "Direct write" };
                            snapshot.ConversationHistory.Add(new ConversationMessage { Role = RoleEnum.User, Content = "written straight to disk" });
                            await external.SaveAsync(snapshot, ct).ConfigureAwait(false);

                            string frame = await ReceiveTextAsync(ws, ct).ConfigureAwait(false);
                            MuxAssert.Contains("transcript_changed", frame, "the server watcher rebroadcast the external write");
                            MuxAssert.Contains("watch-1", frame, "the rebroadcast carries the changed session id");
                        }
                        finally
                        {
                            server?.Stop();
                            server?.Dispose();
                            try { if (Directory.Exists(tempSessions)) Directory.Delete(tempSessions, true); } catch (Exception) { }
                        }
                    }),
                    new TestCaseDescriptor("MuxServerWebSocket", "StoreWriteBroadcastsSessionsChangedToAll", "The store watcher rebroadcasts a direct-to-disk write as sessions_changed to a global (all) subscriber", async (CancellationToken ct) =>
                    {
                        // The list-sync half of the reliability fix: a thin client (dashboard, VS Code) that is NOT
                        // viewing a session still learns of a new/updated conversation written straight to the shared
                        // store by another process, because the server watcher also raises sessions_changed to
                        // every "all" subscriber. This is the signal the surfaces reload their open transcript on.
                        string tempSessions = Path.Combine(Path.GetTempPath(), "mux-test-" + Guid.NewGuid().ToString("N"));
                        Directory.CreateDirectory(tempSessions);
                        RestServerSettings rest = new RestServerSettings { Hostname = "127.0.0.1", ApiKey = "testkey123" };
                        List<EndpointConfig> endpoints = new List<EndpointConfig>();

                        MuxServer? server = null;
                        int port = 0;
                        for (int bindAttempt = 0; bindAttempt < 10 && server == null; bindAttempt++)
                        {
                            port = LocalServerFixture.FreeLoopbackPort();
                            rest.Port = port;
                            MuxServer candidate = new MuxServer(rest, "9.9.9-test", new SessionStore(tempSessions), () => endpoints, null);
                            try { candidate.Start(); server = candidate; }
                            catch (Exception) { candidate.Dispose(); Thread.Sleep(50); }
                        }

                        MuxAssert.IsNotNull(server, "server bound to a loopback port");

                        try
                        {
                            using (HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) })
                            {
                                for (int attempt = 0; attempt < 20; attempt++)
                                {
                                    try { http.GetAsync("http://127.0.0.1:" + port + "/v3.0/api/health").GetAwaiter().GetResult(); break; }
                                    catch (Exception) { Thread.Sleep(100); }
                                }
                            }

                            using ClientWebSocket ws = new ClientWebSocket();
                            await Test.Shared.Support.TestWebSockets.Bearer(ws, "testkey123").ConnectAsync(new Uri("ws://127.0.0.1:" + port + "/v3.0/ws"), ct).ConfigureAwait(false);
                            await ReceiveTextAsync(ws, ct).ConfigureAwait(false); // server_connected
                            await SendTextAsync(ws, "{\"action\":\"subscribe\",\"all\":true}", ct).ConfigureAwait(false);
                            await Task.Delay(200, ct).ConfigureAwait(false);

                            SessionStore external = new SessionStore(tempSessions);
                            SessionSnapshot snapshot = new SessionSnapshot { Id = "list-1", Title = "Direct write" };
                            snapshot.ConversationHistory.Add(new ConversationMessage { Role = RoleEnum.User, Content = "new conversation from another process" });
                            await external.SaveAsync(snapshot, ct).ConfigureAwait(false);

                            string frame = string.Empty; for (int skip = 0; skip < 5 && !frame.Contains("sessions_changed", StringComparison.Ordinal); skip++) frame = await ReceiveTextAsync(ws, ct).ConfigureAwait(false);
                            MuxAssert.Contains("sessions_changed", frame, "the watcher rebroadcast the external write as a list change (configuration frames may come first)");
                            MuxAssert.Contains("list-1", frame, "the sessions_changed frame carries the changed session id");
                        }
                        finally
                        {
                            server?.Stop();
                            server?.Dispose();
                            try { if (Directory.Exists(tempSessions)) Directory.Delete(tempSessions, true); } catch (Exception) { }
                        }
                    })
                });
        }

        private static async Task SendTextAsync(ClientWebSocket ws, string text, CancellationToken ct)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            await ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, ct).ConfigureAwait(false);
        }

        private static async Task<string> ReceiveTextAsync(ClientWebSocket ws, CancellationToken ct)
        {
            using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            byte[] buffer = new byte[8192];
            StringBuilder sb = new StringBuilder();
            while (true)
            {
                WebSocketReceiveResult result = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), timeout.Token).ConfigureAwait(false);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    return sb.ToString();
                }

                sb.Append(Encoding.UTF8.GetString(buffer, 0, result.Count));
                if (result.EndOfMessage)
                {
                    return sb.ToString();
                }
            }
        }
    }
}
