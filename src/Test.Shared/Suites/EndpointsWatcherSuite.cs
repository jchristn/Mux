namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;
    using System.Net;
    using System.Net.Http;
    using System.Net.Sockets;
    using System.Net.WebSockets;
    using System.Text;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Endpoints;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Sessions;
    using Mux.Core.Settings;
    using Mux.Server;
    using Test.Shared.Support;
    using Touchstone.Core;

    /// <summary>
    /// <see cref="EndpointsFileWatcher"/> and <see cref="ConfigFileWatcher"/>: hand edits and other processes raise
    /// events, a burst collapses into one, the poll catches what native events miss, and a write the caller reports
    /// itself raises nothing in this process (ENDPOINT_SYNC_PLAN.md P2.14, section 12.2). Also proves the local server
    /// forwards both events to a WebSocket client subscribed with <c>all: true</c>.
    /// </summary>
    public static class EndpointsWatcherSuite
    {
        private const string SuiteId = "EndpointsWatcher";
        private static readonly TimeSpan _Wait = TimeSpan.FromSeconds(10);

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            string? host = EndpointStoreChild.FindHost();
            string? noHost = host == null ? "Test.Automated is not built, so there is no second process to run" : null;
            return new TestSuiteDescriptor(SuiteId, "Endpoint and configuration file watchers", new List<TestCaseDescriptor>
            {
                EndpointStoreSuite.InDir(SuiteId, "HandEditRaisesEvent", "Editing endpoints.json by hand raises one event naming the changed endpoint, without secrets", async (string dir, CancellationToken ct) =>
                {
                    string path = Path.Combine(dir, EndpointStore.FileName);
                    File.WriteAllText(path, "{\"endpoints\":[{\"id\":\"ep_hand\",\"name\":\"a\",\"model\":\"m1\",\"apiKey\":\"sk-secret\"},{\"id\":\"ep_other\",\"name\":\"b\",\"model\":\"m\"}]}");
                    EventCollector<EndpointsChangedEventArgs> events = new EventCollector<EndpointsChangedEventArgs>();
                    using (EndpointsFileWatcher watcher = new EndpointsFileWatcher(dir, 50))
                    {
                        watcher.Changed += (sender, args) => events.Add(args);
                        watcher.Start();
                        File.WriteAllText(path, "{\"endpoints\":[{\"id\":\"ep_hand\",\"name\":\"a\",\"model\":\"m2\",\"apiKey\":\"sk-secret\"},{\"id\":\"ep_other\",\"name\":\"b\",\"model\":\"m\"}]}");
                        EndpointsChangedEventArgs? seen = await events.WaitForAsync(e => true, _Wait, ct).ConfigureAwait(false);
                        MuxAssert.IsNotNull(seen, "the hand edit raised an event");
                        MuxAssert.AreEqual(ConfigFileChangeKindEnum.Changed, seen!.Change, "change kind");
                        MuxAssert.AreEqual(EndpointChangeOriginEnum.File, seen.Origin, "origin");
                        MuxAssert.AreEqual("ep_hand", string.Join(",", seen.EndpointIds), "only the edited endpoint is named");

                        File.WriteAllText(path, "{\"endpoints\":[ this is not json");
                        EndpointsChangedEventArgs? invalid = await events.WaitForAsync(e => e.Change == ConfigFileChangeKindEnum.Invalid, _Wait, ct).ConfigureAwait(false);
                        MuxAssert.IsNotNull(invalid, "a file that stops parsing raises an invalid event");
                        File.Delete(path);
                        EndpointsChangedEventArgs? removed = await events.WaitForAsync(e => e.Change == ConfigFileChangeKindEnum.Removed, _Wait, ct).ConfigureAwait(false);
                        MuxAssert.IsNotNull(removed, "deleting the file raises a removed event");
                        MuxAssert.AreEqual("ep_hand,ep_other", string.Join(",", removed!.EndpointIds), "the removed event names the last good list");
                    }
                }),

                new TestCaseDescriptor(SuiteId, "OtherProcessWriteRaisesEvent", "An endpoint added by another process raises an event naming its id", async (CancellationToken ct) =>
                {
                    await InTempDirAsync(async (string dir) =>
                    {
                        EventCollector<EndpointsChangedEventArgs> events = new EventCollector<EndpointsChangedEventArgs>();
                        using (EndpointsFileWatcher watcher = new EndpointsFileWatcher(dir, 50))
                        {
                            watcher.Changed += (sender, args) => events.Add(args);
                            watcher.Start();
                            using (Process child = EndpointStoreChild.Start(host!, dir, "child-", 1))
                            {
                                await child.WaitForExitAsync(ct).ConfigureAwait(false);
                                MuxAssert.AreEqual(0, child.ExitCode, "the child exited cleanly");
                            }

                            string id = new EndpointStore(dir).Load().Single().Id!;
                            EndpointsChangedEventArgs? seen = await events.WaitForAsync(e => e.EndpointIds.Contains(id), _Wait, ct).ConfigureAwait(false);
                            MuxAssert.IsNotNull(seen, "the other process's write raised an event naming " + id);
                        }
                    }).ConfigureAwait(false);
                }, skipReason: noHost),

                EndpointStoreSuite.InDir(SuiteId, "DebounceCoalesces", "Five saves in a burst raise one event naming all five endpoints", async (string dir, CancellationToken ct) =>
                {
                    EventCollector<EndpointsChangedEventArgs> events = new EventCollector<EndpointsChangedEventArgs>();
                    using (EndpointsFileWatcher watcher = new EndpointsFileWatcher(dir, 750))
                    {
                        watcher.Changed += (sender, args) => events.Add(args);
                        watcher.Start();
                        EndpointMutations mutations = new EndpointMutations(new EndpointStore(dir), EndpointChangeOriginEnum.Local);
                        List<string> ids = new List<string>();
                        for (int i = 0; i < 5; i++) ids.Add(mutations.Add(EndpointStoreSuite.Endpoint("burst" + i)).EndpointIds[0]);

                        EndpointsChangedEventArgs? seen = await events.WaitForAsync(e => true, _Wait, ct).ConfigureAwait(false);
                        MuxAssert.IsNotNull(seen, "the burst raised an event");
                        await Task.Delay(2500, ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(1, events.Items.Count, "the burst raised exactly one event");
                        MuxAssert.AreEqual(string.Join(",", ids.OrderBy(i => i, StringComparer.Ordinal)), string.Join(",", seen!.EndpointIds), "the event names every endpoint added");
                    }
                }),

                EndpointStoreSuite.InDir(SuiteId, "PollFallback", "Without native file events, the poll still reports a change", async (string dir, CancellationToken ct) =>
                {
                    EventCollector<EndpointsChangedEventArgs> events = new EventCollector<EndpointsChangedEventArgs>();
                    using (EndpointsFileWatcher watcher = new EndpointsFileWatcher(dir, 50, useNativeWatcher: false, pollMilliseconds: 200))
                    {
                        watcher.Changed += (sender, args) => events.Add(args);
                        watcher.Start();
                        string id = new EndpointMutations(new EndpointStore(dir), EndpointChangeOriginEnum.Local).Add(EndpointStoreSuite.Endpoint("polled")).EndpointIds[0];
                        EndpointsChangedEventArgs? seen = await events.WaitForAsync(e => e.EndpointIds.Contains(id), _Wait, ct).ConfigureAwait(false);
                        MuxAssert.IsNotNull(seen, "the poll reported the change");
                    }

                    EventCollector<ConfigChangedEventArgs> config = new EventCollector<ConfigChangedEventArgs>();
                    using (ConfigFileWatcher watcher = new ConfigFileWatcher(dir, 50, useNativeWatcher: false, pollMilliseconds: 200))
                    {
                        watcher.Changed += (sender, args) => config.Add(args);
                        watcher.Start();
                        File.WriteAllText(Path.Combine(dir, McpServerStore.FileName), "{\"servers\":[]}");
                        ConfigChangedEventArgs? seen = await config.WaitForAsync(e => e.FileName == McpServerStore.FileName, _Wait, ct).ConfigureAwait(false);
                        MuxAssert.IsNotNull(seen, "the configuration watcher's poll reported the change");
                        MuxAssert.AreEqual("mcpServers", seen!.Section, "section");
                        MuxAssert.AreEqual(ConfigFileChangeKindEnum.Changed, seen.Change, "change kind");
                    }
                }),

                EndpointStoreSuite.InDir(SuiteId, "OwnWriteSuppressedForSync", "A write through mutations that report their own changes raises no event here; others still do", async (string dir, CancellationToken ct) =>
                {
                    EventCollector<EndpointsChangedEventArgs> events = new EventCollector<EndpointsChangedEventArgs>();
                    using (EndpointsFileWatcher watcher = new EndpointsFileWatcher(dir, 50))
                    {
                        watcher.Changed += (sender, args) => events.Add(args);
                        watcher.Start();
                        EndpointMutations sync = new EndpointMutations(new EndpointStore(dir), EndpointChangeOriginEnum.Sync, suppressFileEvents: true);
                        EndpointChangeSet applied = sync.Add(EndpointStoreSuite.Endpoint("from-sync"));
                        MuxAssert.IsTrue(applied.FileEventSuppressed, "the change set records the suppression");
                        MuxAssert.IsTrue(sync.SuppressFileEvents, "the mutations report it");
                        await Task.Delay(2500, ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(0, events.Items.Count, "the suppressed write raised no event");

                        string local = new EndpointMutations(new EndpointStore(dir), EndpointChangeOriginEnum.Local).Add(EndpointStoreSuite.Endpoint("from-user")).EndpointIds[0];
                        EndpointsChangedEventArgs? seen = await events.WaitForAsync(e => true, _Wait, ct).ConfigureAwait(false);
                        MuxAssert.IsNotNull(seen, "a write that did not ask for suppression raises an event");
                        MuxAssert.AreEqual(local, string.Join(",", seen!.EndpointIds), "and names only its own endpoint");
                        MuxAssert.IsFalse(new EndpointMutations(new EndpointStore(dir), EndpointChangeOriginEnum.Sync).SuppressFileEvents, "suppression is opt-in, even for the sync origin");
                    }
                }),

                EndpointStoreSuite.InDir(SuiteId, "ServerSendsEventsToWebSocket", "The local server sends endpoints_changed and config_changed to a client subscribed with all: true", async (string dir, CancellationToken ct) =>
                {
                    await ServerCaseAsync(dir, ct).ConfigureAwait(false);
                })
            });
        }

        private static async Task ServerCaseAsync(string dir, CancellationToken ct)
        {
            string sessions = Path.Combine(dir, "sessions");
            RestServerSettings rest = new RestServerSettings { Hostname = "127.0.0.1", ApiKey = "testkey123" };
            MuxServer? server = null;
            using (ConfigDirectory.PushOverride(dir))
            {
                for (int attempt = 0; attempt < 10 && server == null; attempt++)
                {
                    rest.Port = FreeLoopbackPort();
                    MuxServer candidate = new MuxServer(rest, "9.9.9-test", new SessionStore(sessions), () => new List<EndpointConfig>(), null);
                    try { candidate.Start(); server = candidate; }
                    catch (Exception) { candidate.Dispose(); await Task.Delay(50, ct).ConfigureAwait(false); }
                }
            }

            MuxAssert.IsNotNull(server, "server bound to a loopback port");
            try
            {
                using (HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) })
                {
                    for (int attempt = 0; attempt < 20; attempt++)
                    {
                        try { await http.GetAsync("http://127.0.0.1:" + rest.Port + "/v3.0/api/health", ct).ConfigureAwait(false); break; }
                        catch (HttpRequestException) { await Task.Delay(100, ct).ConfigureAwait(false); }
                    }
                }

                using (ClientWebSocket ws = new ClientWebSocket())
                {
                    await TestWebSockets.Bearer(ws, "testkey123").ConnectAsync(new Uri("ws://127.0.0.1:" + rest.Port + "/v3.0/ws"), ct).ConfigureAwait(false);
                    await ReceiveTextAsync(ws, ct).ConfigureAwait(false);
                    byte[] subscribe = Encoding.UTF8.GetBytes("{\"action\":\"subscribe\",\"all\":true}");
                    await ws.SendAsync(new ArraySegment<byte>(subscribe), WebSocketMessageType.Text, true, ct).ConfigureAwait(false);
                    await Task.Delay(300, ct).ConfigureAwait(false);

                    EndpointConfig endpoint = EndpointStoreSuite.Endpoint("over-the-wire");
                    endpoint.ApiKey = "sk-never-sent";
                    string id = new EndpointMutations(new EndpointStore(dir), EndpointChangeOriginEnum.Local).Add(endpoint).EndpointIds[0];
                    string endpointsFrame = await ReceiveUntilAsync(ws, "endpoints_changed", ct).ConfigureAwait(false);
                    MuxAssert.Contains(id, endpointsFrame, "the frame names the endpoint");
                    MuxAssert.Contains("\"change\":\"changed\"", endpointsFrame, "the frame carries the change kind");
                    MuxAssert.DoesNotContain("sk-never-sent", endpointsFrame, "the frame carries no secret");

                    File.WriteAllText(Path.Combine(dir, KeybindingStore.FileName), "{}");
                    // Wait for the keybindings frame: the watcher may still report a file the server touched at startup
                    // (seen on macOS as a late hooks.json change), which is correct and not what this case checks.
                    string configFrame = await ReceiveUntilAsync(ws, "config_changed", ct, "\"section\":\"keybindings\"").ConfigureAwait(false);
                    MuxAssert.Contains("\"section\":\"keybindings\"", configFrame, "the frame names the section");
                    MuxAssert.Contains("\"file\":\"keybindings.json\"", configFrame, "the frame names the file");
                }
            }
            finally
            {
                server!.Stop();
                server.Dispose();
            }
        }

        private static async Task InTempDirAsync(Func<string, Task> body)
        {
            string dir = Path.Combine(Path.GetTempPath(), "mux_epwatch_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, EndpointStore.FileName), "{\"endpoints\":[]}");
            try
            {
                await body(dir).ConfigureAwait(false);
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (IOException) { }
            }
        }

        private static async Task<string> ReceiveUntilAsync(ClientWebSocket ws, string eventType, CancellationToken ct, string? alsoContains = null)
        {
            Stopwatch waited = Stopwatch.StartNew();
            while (waited.Elapsed < _Wait)
            {
                string frame = await ReceiveTextAsync(ws, ct).ConfigureAwait(false);
                if (frame.Contains("\"eventType\":\"" + eventType + "\"", StringComparison.Ordinal) && (alsoContains == null || frame.Contains(alsoContains, StringComparison.Ordinal))) return frame;
            }

            MuxAssert.Fail("no " + eventType + " frame arrived within " + _Wait.TotalSeconds + " seconds");
            return string.Empty;
        }

        private static async Task<string> ReceiveTextAsync(ClientWebSocket ws, CancellationToken ct)
        {
            using (CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                timeout.CancelAfter(_Wait);
                byte[] buffer = new byte[8192];
                StringBuilder text = new StringBuilder();
                while (true)
                {
                    WebSocketReceiveResult result = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), timeout.Token).ConfigureAwait(false);
                    if (result.MessageType == WebSocketMessageType.Close) return text.ToString();
                    text.Append(Encoding.UTF8.GetString(buffer, 0, result.Count));
                    if (result.EndOfMessage) return text.ToString();
                }
            }
        }

        private static int FreeLoopbackPort()
        {
            TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }
    }
}
