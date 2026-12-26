namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Net.Http;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Runs;
    using Mux.Core.Sessions;
    using Mux.Server;
    using Test.Shared.Support;
    using Touchstone.Core;

    /// <summary>
    /// Touchstone suite that boots a real <see cref="MuxServer"/> on an ephemeral loopback port and exercises
    /// the run routes over HTTP, including runs recorded by a host that shares its registry with the server.
    /// </summary>
    public static class MuxServerRunRouteSuite
    {
        /// <summary>
        /// Builds the run-route suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(
                "MuxServerRunRoutes",
                "Live MuxServer run listing, inspection, and cancellation routes",
                new List<TestCaseDescriptor>
                {
                    new TestCaseDescriptor("MuxServerRunRoutes", "RunRoutesListInspectCancel", "Run routes gate on auth, list runs, and 404 for unknown ids", (CancellationToken ct) =>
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
                        string baseUrl = "http://127.0.0.1:" + port;

                        try
                        {
                            using HttpClient http = new HttpClient();
                            http.Timeout = TimeSpan.FromSeconds(5);

                            // Readiness.
                            for (int attempt = 0; attempt < 20; attempt++)
                            {
                                try { http.GetAsync(baseUrl + "/v3.0/api/health").GetAwaiter().GetResult(); break; }
                                catch (Exception) { Thread.Sleep(100); }
                            }

                            // List without a key -> 401 (negative).
                            HttpResponseMessage listNoKey = http.GetAsync(baseUrl + "/v3.0/api/runs").GetAwaiter().GetResult();
                            MuxAssert.AreEqual(401, (int)listNoKey.StatusCode, "RunsListNoKeyStatus");

                            // List with the key -> 200 and the list envelope (no active runs yet).
                            using HttpRequestMessage listReq = new HttpRequestMessage(HttpMethod.Get, baseUrl + "/v3.0/api/runs");
                            listReq.Headers.Add("Authorization", "Bearer testkey123");
                            HttpResponseMessage listRes = http.SendAsync(listReq).GetAwaiter().GetResult();
                            string listBody = listRes.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                            MuxAssert.AreEqual(200, (int)listRes.StatusCode, "RunsListStatus");
                            MuxAssert.Contains("\"items\"", listBody, "RunsListEnvelope");

                            // Inspect an unknown run -> 404 (negative).
                            using HttpRequestMessage getReq = new HttpRequestMessage(HttpMethod.Get, baseUrl + "/v3.0/api/runs/nope");
                            getReq.Headers.Add("Authorization", "Bearer testkey123");
                            HttpResponseMessage getRes = http.SendAsync(getReq).GetAwaiter().GetResult();
                            MuxAssert.AreEqual(404, (int)getRes.StatusCode, "RunGetUnknownStatus");

                            // Cancel without a key -> 401 (negative).
                            HttpResponseMessage cancelNoKey = http.PostAsync(baseUrl + "/v3.0/api/runs/nope/cancel", new StringContent(string.Empty)).GetAwaiter().GetResult();
                            MuxAssert.AreEqual(401, (int)cancelNoKey.StatusCode, "RunCancelNoKeyStatus");

                            // Cancel an unknown run with the key -> 404 (negative).
                            using HttpRequestMessage cancelReq = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/v3.0/api/runs/nope/cancel");
                            cancelReq.Headers.Add("Authorization", "Bearer testkey123");
                            HttpResponseMessage cancelRes = http.SendAsync(cancelReq).GetAwaiter().GetResult();
                            MuxAssert.AreEqual(404, (int)cancelRes.StatusCode, "RunCancelUnknownStatus");
                        }
                        finally
                        {
                            server?.Stop();
                            server?.Dispose();
                            try { if (Directory.Exists(tempSessions)) Directory.Delete(tempSessions, true); } catch (Exception) { }
                        }

                        return Task.CompletedTask;
                    }),
                    new TestCaseDescriptor("MuxServerRunRoutes", "InjectedRegistryExposesHostRuns", "A server built with a shared registry exposes runs recorded by the host (the desktop producer path)", (CancellationToken ct) =>
                    {
                        string tempSessions = Path.Combine(Path.GetTempPath(), "mux-test-" + Guid.NewGuid().ToString("N"));
                        RestServerSettings rest = new RestServerSettings { Hostname = "127.0.0.1", ApiKey = "testkey123" };
                        List<EndpointConfig> endpoints = new List<EndpointConfig>();

                        // A registry owned by the "host" (as the desktop app owns EmbeddedServerService.SharedRuns).
                        using RunRegistry shared = new RunRegistry();
                        RunHandle hostRun = shared.Create("mirror-run", "sess-x", "local", "m", ct);
                        hostRun.ApplyEvent(new Mux.Core.Agent.AssistantTextEvent { Text = "in-process output" });

                        MuxServer? server = null;
                        int port = 0;
                        for (int bindAttempt = 0; bindAttempt < 10 && server == null; bindAttempt++)
                        {
                            port = LocalServerFixture.FreeLoopbackPort();
                            rest.Port = port;
                            MuxServer candidate = new MuxServer(rest, "9.9.9-test", new SessionStore(tempSessions), () => endpoints, null, null, null, false, shared);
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

                            using HttpRequestMessage listReq = new HttpRequestMessage(HttpMethod.Get, baseUrl + "/v3.0/api/runs");
                            listReq.Headers.Add("Authorization", "Bearer testkey123");
                            HttpResponseMessage listRes = http.SendAsync(listReq).GetAwaiter().GetResult();
                            string listBody = listRes.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                            MuxAssert.AreEqual(200, (int)listRes.StatusCode, "SharedRunsListStatus");
                            MuxAssert.Contains("mirror-run", listBody, "host-recorded run is exposed by the server");

                            using HttpRequestMessage getReq = new HttpRequestMessage(HttpMethod.Get, baseUrl + "/v3.0/api/runs/mirror-run");
                            getReq.Headers.Add("Authorization", "Bearer testkey123");
                            HttpResponseMessage getRes = http.SendAsync(getReq).GetAwaiter().GetResult();
                            MuxAssert.AreEqual(200, (int)getRes.StatusCode, "SharedRunDetailStatus");
                        }
                        finally
                        {
                            server?.Stop();
                            server?.Dispose();
                            try { if (Directory.Exists(tempSessions)) Directory.Delete(tempSessions, true); } catch (Exception) { }
                        }

                        return Task.CompletedTask;
                    })
                });
        }
    }
}
