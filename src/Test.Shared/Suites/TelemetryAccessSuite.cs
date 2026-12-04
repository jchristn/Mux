namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;
    using System.Net.Http;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Endpoints;
    using Mux.Core.Enums;
    using Mux.Core.McpServer;
    using Mux.Core.Models;
    using Mux.Core.Observability;
    using Mux.Core.Sessions;
    using Mux.Core.Settings;
    using Mux.Server.Exceptions;
    using Mux.Server.Security;
    using Test.Shared.Support;
    using Touchstone.Core;
    using Voltaic.Core;
    using Voltaic.Mcp;

    /// <summary>
    /// The local server's auth metrics (audit row AUTH-12: <c>mux.auth.requests{scheme, result}</c> and
    /// <c>mux.authz.denials{reason}</c>), inbound <c>mux mcp serve</c> tool calls, and configuration writes and watcher
    /// changes (ENDPOINT_SYNC_PLAN.md P5.1, audit row TEL-2), observed with a <see cref="TelemetryCapture"/>.
    /// </summary>
    public static class TelemetryAccessSuite
    {
        private const string Suite = "TelemetryAccess";
        private const string Key = "mux_telemetry-access-key";

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(Suite, "Auth, MCP server, and configuration write telemetry", new List<TestCaseDescriptor>
            {
                new TestCaseDescriptor(Suite, "AuthRequestsBySchemeAndResult", "Every authentication decision is counted by scheme and result", AuthRequestsBySchemeAndResultAsync),
                new TestCaseDescriptor(Suite, "AuthzDenialsByReason", "401, 403, and 429 answers are counted once each by a bounded reason", AuthzDenialsByReasonAsync),
                new TestCaseDescriptor(Suite, "McpServerCalls", "Inbound MCP tool calls are counted, timed, and traced by tool, transport, and outcome", McpServerCallsAsync),
                new TestCaseDescriptor(Suite, "ConfigWrites", "Configuration write transactions are counted, timed, and traced by file and outcome", ConfigWritesAsync),
                new TestCaseDescriptor(Suite, "ConfigWatcherChanges", "Watcher-reported configuration changes are counted by file", ConfigWatcherChangesAsync)
            });
        }

        #region Cases

        private static async Task AuthRequestsBySchemeAndResultAsync(CancellationToken ct)
        {
            using TelemetryCapture capture = new TelemetryCapture();
            using LocalServerFixture server = LocalServerFixture.Start(Key);
            using (HttpResponseMessage ok = await server.SendAsync(HttpMethod.Get, "/v3.0/api/sessions", Key, null, null, ct).ConfigureAwait(false))
            {
                MuxAssert.AreEqual(200, (int)ok.StatusCode, "bearer accepted");
            }

            MuxAssert.IsTrue(capture.Sum(MuxTelemetryNames.AuthRequests, "scheme=bearer", "result=success") >= 1, "bearer success counted");

            using (HttpResponseMessage bad = await server.SendAsync(HttpMethod.Get, "/v3.0/api/sessions", "wrong-key", null, null, ct).ConfigureAwait(false))
            {
                MuxAssert.AreEqual(401, (int)bad.StatusCode, "wrong key refused");
            }

            MuxAssert.IsTrue(capture.Sum(MuxTelemetryNames.AuthRequests, "scheme=bearer", "result=failure") >= 1, "bearer failure counted");

            using (HttpResponseMessage anonymous = await server.SendAsync(HttpMethod.Get, "/v3.0/api/sessions", null, null, null, ct).ConfigureAwait(false))
            {
                MuxAssert.AreEqual(401, (int)anonymous.StatusCode, "anonymous refused");
            }

            MuxAssert.IsTrue(capture.Sum(MuxTelemetryNames.AuthRequests, "scheme=none", "result=anonymous") >= 1, "anonymous counted");

            string? cookie = await server.SignInAsync("{\"ApiKey\":\"" + Key + "\"}", ct).ConfigureAwait(false);
            MuxAssert.IsNotNull(cookie, "signed in");
            using (HttpResponseMessage viaCookie = await server.SendAsync(HttpMethod.Get, "/v3.0/api/sessions", null, null, new Dictionary<string, string> { ["Cookie"] = cookie!, ["Origin"] = server.BaseUrl }, ct).ConfigureAwait(false))
            {
                MuxAssert.AreEqual(200, (int)viaCookie.StatusCode, "cookie accepted");
            }

            MuxAssert.IsTrue(capture.Sum(MuxTelemetryNames.AuthRequests, "scheme=session", "result=success") >= 1, "session success counted");
            MuxAssert.AreEqual("ticket", AuthTelemetry.SchemeLabel(AuthSchemeEnum.Ticket), "ticket label");
        }

        private static async Task AuthzDenialsByReasonAsync(CancellationToken ct)
        {
            using TelemetryCapture capture = new TelemetryCapture();
            using LocalServerFixture server = LocalServerFixture.Start(Key);
            Dictionary<string, string> evil = new Dictionary<string, string> { ["Origin"] = "https://evil.example" };

            double unauthenticated = capture.Sum(MuxTelemetryNames.AuthzDenials, "reason=unauthenticated");
            using (HttpResponseMessage anonymous = await server.SendAsync(HttpMethod.Get, "/v3.0/api/sessions", null, null, null, ct).ConfigureAwait(false))
            {
                MuxAssert.AreEqual(401, (int)anonymous.StatusCode, "anonymous refused");
            }

            await WaitForSumAsync(capture, MuxTelemetryNames.AuthzDenials, unauthenticated + 1, "reason=unauthenticated").ConfigureAwait(false);
            MuxAssert.AreEqual(unauthenticated + 1, capture.Sum(MuxTelemetryNames.AuthzDenials, "reason=unauthenticated"), "one 401 is one denial");

            double origin = capture.Sum(MuxTelemetryNames.AuthzDenials, "reason=origin_not_allowed");
            using (HttpResponseMessage preflight = await server.SendAsync(HttpMethod.Options, "/v3.0/api/sessions", null, null, evil, ct).ConfigureAwait(false))
            {
                MuxAssert.AreEqual(403, (int)preflight.StatusCode, "preflight refused");
            }

            using (HttpResponseMessage signIn = await server.SendAsync(HttpMethod.Post, "/v3.0/api/session", null, "{\"ApiKey\":\"" + Key + "\"}", evil, ct).ConfigureAwait(false))
            {
                MuxAssert.AreEqual(403, (int)signIn.StatusCode, "foreign sign-in refused");
            }

            await WaitForSumAsync(capture, MuxTelemetryNames.AuthzDenials, origin + 2, "reason=origin_not_allowed").ConfigureAwait(false);
            MuxAssert.AreEqual(origin + 2, capture.Sum(MuxTelemetryNames.AuthzDenials, "reason=origin_not_allowed"), "preflight and sign-in each counted once by origin");

            Dictionary<string, string> relayed = new Dictionary<string, string> { ["X-Mux-Relay"] = "cloud" };
            using (HttpResponseMessage login = await server.SendAsync(HttpMethod.Post, "/v3.0/api/cloud/login", Key, "{\"Email\":\"a@example.test\",\"Password\":\"p\"}", relayed, ct).ConfigureAwait(false))
            {
                MuxAssert.AreEqual(403, (int)login.StatusCode, "relayed cloud login refused");
            }

            await WaitForSumAsync(capture, MuxTelemetryNames.AuthzDenials, 1, "reason=loopback_only").ConfigureAwait(false);
            MuxAssert.IsTrue(capture.Sum(MuxTelemetryNames.AuthzDenials, "reason=loopback_only") >= 1, "loopback-only refusal counted");

            for (int i = 0; i < 12; i++)
            {
                using HttpResponseMessage attempt = await server.SendAsync(HttpMethod.Get, "/v3.0/api/sessions", "wrong-" + i, null, null, ct).ConfigureAwait(false);
            }

            await WaitForSumAsync(capture, MuxTelemetryNames.AuthzDenials, 1, "reason=rate_limited").ConfigureAwait(false);
            MuxAssert.IsTrue(capture.Sum(MuxTelemetryNames.AuthzDenials, "reason=rate_limited") >= 1, "rate-limited source counted");

            AccessDeniedException remote = new AccessDeniedException("relayed approval") { Reason = MuxAuthTelemetry.ReasonRemoteToolApprovalDisabled };
            MuxAssert.AreEqual(MuxAuthTelemetry.ReasonRemoteToolApprovalDisabled, AuthTelemetry.ReasonFor(remote), "remote approval reason kept");
            MuxAssert.AreEqual(MuxAuthTelemetry.ReasonForbidden, AuthTelemetry.ReasonFor(new AccessDeniedException("x") { Reason = "free text about mch_1" }), "unknown reasons collapse to forbidden");
            double other = capture.Sum(MuxTelemetryNames.AuthzDenials, "reason=other");
            MuxAuthTelemetry.RecordDenial("user@example.test");
            MuxAssert.AreEqual(other + 1, capture.Sum(MuxTelemetryNames.AuthzDenials, "reason=other"), "free-form reasons are bounded");
        }

        private static async Task McpServerCallsAsync(CancellationToken ct)
        {
            using TelemetryCapture capture = new TelemetryCapture();
            string root = Path.Combine(Path.GetTempPath(), "mux-telemetry-mcp-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            McpTestServer server = await McpTestServer.StartAsync(new MuxMcpServerOptions { DefaultWorkingDirectory = root }, new FakeMcpRunExecutor(), new List<EndpointConfig>(), new SessionStore(Path.Combine(root, "sessions")), null, null).ConfigureAwait(false);
            try
            {
                using (McpHttpClient client = (await server.ConnectAsync(null, ct).ConfigureAwait(false))!)
                {
                    await client.CallAsync("tools/call", new { name = "list_endpoints", arguments = new { } }, 20000, ct).ConfigureAwait(false);
                    await client.CallAsync("tools/call", new { name = "get_session", arguments = new { id = "ses_missing" } }, 20000, ct).ConfigureAwait(false);
                }

                MuxAssert.IsTrue(capture.Sum(MuxTelemetryNames.McpServerCalls, "tool=list_endpoints", "transport=http", "outcome=success") >= 1, "successful call counted");
                MuxAssert.IsTrue(capture.Any(MuxTelemetryNames.McpServerCallDuration, "tool=list_endpoints", "transport=http"), "call timed");
                MuxAssert.IsTrue(capture.Sum(MuxTelemetryNames.McpServerCalls, "tool=get_session", "transport=http", "outcome=failure") >= 1, "a refused call counts as failure");
                Activity? span = capture.SpansNamed("mcp_server tools/call").FirstOrDefault((Activity a) => (a.GetTagItem(MuxTelemetryNames.AttrToolName) as string) == "list_endpoints");
                MuxAssert.IsNotNull(span, "server span per call");
                MuxAssert.AreEqual(ActivityKind.Server, span!.Kind, "server kind");
                MuxAssert.AreEqual(ActivityStatusCode.Ok, span.Status, "span ok");
            }
            finally
            {
                await server.DisposeAsync().ConfigureAwait(false);
                try { Directory.Delete(root, true); } catch (Exception) { }
            }

            Func<RpcParameters?, CancellationToken, Task<object>> broken = MuxMcpServerHost.Instrument("custom_tool", MuxMcpServerTelemetry.TransportStdio, (RpcParameters? p, CancellationToken t) => throw new InvalidOperationException("boom"));
            try { await broken(null, ct).ConfigureAwait(false); MuxAssert.Fail("must throw"); } catch (InvalidOperationException) { }
            MuxAssert.IsTrue(capture.Sum(MuxTelemetryNames.McpServerCalls, "tool=other", "transport=stdio", "outcome=error") >= 1, "unknown tools collapse to other; exceptions are errors");

            using CancellationTokenSource cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            Func<RpcParameters?, CancellationToken, Task<object>> cancel = MuxMcpServerHost.Instrument("run", MuxMcpServerTelemetry.TransportStdio, (RpcParameters? p, CancellationToken t) => throw new OperationCanceledException(t));
            try { await cancel(null, cancelled.Token).ConfigureAwait(false); MuxAssert.Fail("must throw"); } catch (OperationCanceledException) { }
            MuxAssert.IsTrue(capture.Sum(MuxTelemetryNames.McpServerCalls, "tool=run", "transport=stdio", "outcome=cancelled") >= 1, "cancellation counted");
            MuxAssert.IsTrue(MuxMcpServerTelemetry.KnownTools.Count == 8, "the fixed tool set");
        }

        private static Task ConfigWritesAsync(CancellationToken ct)
        {
            using TelemetryCapture capture = new TelemetryCapture();
            string dir = Path.Combine(Path.GetTempPath(), "mux-telemetry-config-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                EndpointStore endpoints = new EndpointStore(dir);
                endpoints.Update((List<EndpointConfig> list) => list.Add(new EndpointConfig { Name = "telemetry", AdapterType = AdapterTypeEnum.Ollama, BaseUrl = "http://127.0.0.1:11434", Model = "m" }));
                MuxAssert.IsTrue(capture.Sum(MuxTelemetryNames.ConfigWrites, "file=endpoints", "outcome=written") >= 1, "endpoint write counted");
                endpoints.Update((List<EndpointConfig> list) => { });
                MuxAssert.IsTrue(capture.Sum(MuxTelemetryNames.ConfigWrites, "file=endpoints", "outcome=unchanged") >= 1, "no-op write counted as unchanged");
                try
                {
                    endpoints.Update((List<EndpointConfig> list) => throw new InvalidOperationException("refused"));
                    MuxAssert.Fail("must throw");
                }
                catch (InvalidOperationException)
                {
                }

                MuxAssert.IsTrue(capture.Sum(MuxTelemetryNames.ConfigWrites, "file=endpoints", "outcome=rejected") >= 1, "a refused change counts as rejected");
                MuxAssert.IsTrue(capture.Any(MuxTelemetryNames.ConfigWriteDuration, "file=endpoints"), "write timed");
                Activity? span = capture.SpansNamed("config write").FirstOrDefault((Activity a) => (a.GetTagItem(MuxTelemetryNames.AttrConfigFile) as string) == "endpoints");
                MuxAssert.IsNotNull(span, "config write span");
                MuxAssert.IsFalse(span!.Tags.Any((KeyValuePair<string, string?> t) => (t.Value ?? string.Empty).Contains(dir, StringComparison.Ordinal)), "no path on the span");

                new SettingsStore(dir).Save(new MuxSettings());
                MuxAssert.IsTrue(capture.Sum(MuxTelemetryNames.ConfigWrites, "file=settings", "outcome=written") >= 1, "settings write counted");

                McpServerStore servers = new McpServerStore(dir);
                servers.Update((List<McpServerConfig> list) => { });
                servers.Update((List<McpServerConfig> list) => { });
                MuxAssert.IsTrue(capture.Sum(MuxTelemetryNames.ConfigWrites, "file=mcp_servers", "outcome=unchanged") >= 1, "record-store write counted");
                MuxAssert.AreEqual("other", MuxConfigTelemetry.FileLabel("/home/someone/secret-notes.json"), "unknown files collapse to other");
                MuxAssert.AreEqual("timeout", MuxConfigTelemetry.OutcomeOf(new TimeoutException()), "busy lock is a timeout");
                MuxAssert.AreEqual("error", MuxConfigTelemetry.OutcomeOf(new IOException()), "io failure is an error");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }

            return Task.CompletedTask;
        }

        private static async Task ConfigWatcherChangesAsync(CancellationToken ct)
        {
            using TelemetryCapture capture = new TelemetryCapture();
            string dir = Path.Combine(Path.GetTempPath(), "mux-telemetry-watch-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                using (ConfigFileWatcher watcher = new ConfigFileWatcher(dir, 20, false, 50))
                {
                    watcher.Start();
                    watcher.Enqueue(McpServerStore.FileName);
                    bool seen = await TelemetryCapture.WaitForAsync(() => capture.Sum(MuxTelemetryNames.ConfigFileChanges, "file=mcp_servers") >= 1, 5000, ct).ConfigureAwait(false);
                    MuxAssert.IsTrue(seen, "watcher change counted by file");
                }
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }

        #endregion

        #region Helpers

        private static async Task WaitForSumAsync(TelemetryCapture capture, string name, double atLeast, params string[] tags)
        {
            // Denials are counted in post-routing, which may finish just after the client reads the response.
            await TelemetryCapture.WaitForAsync(() => capture.Sum(name, tags) >= atLeast, 3000, CancellationToken.None).ConfigureAwait(false);
            await Task.Delay(100).ConfigureAwait(false);
        }

        #endregion
    }
}
