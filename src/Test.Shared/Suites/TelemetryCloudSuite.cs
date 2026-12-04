namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Linq;
    using System.Text;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Cloud;
    using Mux.Core.Observability;
    using MuxCloud.Protocol;
    using Test.Shared.Support;
    using Touchstone.Core;

    /// <summary>
    /// The Mux Cloud tunnel and relay instruments (ENDPOINT_SYNC_PLAN.md P5.1, audit row TEL-2): tunnel state gauge,
    /// connection attempts and disconnects, relayed requests and WebSocket channels with their spans, trace propagation
    /// from a relayed <c>traceparent</c> into the local API, and the enrollment integration calls. Runs against the
    /// in-process fake cloud and local hub with a <see cref="TelemetryCapture"/>.
    /// </summary>
    public static class TelemetryCloudSuite
    {
        private const string Suite = "TelemetryCloud";
        private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(Suite, "Mux Cloud tunnel and relay telemetry", new List<TestCaseDescriptor>
            {
                new TestCaseDescriptor(Suite, "ConnectStateAndDisconnect", "A connection is counted and traced, the state gauge follows the client, and a drop is counted by reason", ConnectStateAndDisconnectAsync),
                new TestCaseDescriptor(Suite, "RefusedHandshake", "A refused handshake is counted as failed with its reason and marks the connect span failed", RefusedHandshakeAsync),
                new TestCaseDescriptor(Suite, "RelayHttpContinuesTrace", "A relayed request is counted and timed, its span continues the relayed traceparent, and the local API receives the span's context", RelayHttpContinuesTraceAsync),
                new TestCaseDescriptor(Suite, "RelayFailures", "Stream-cap refusals and an unreachable local API are counted as rejected and error", RelayFailuresAsync),
                new TestCaseDescriptor(Suite, "RelayWebSocket", "A relayed WebSocket channel moves the open-channel gauge and is counted when it closes; a failed open is an error", RelayWebSocketAsync),
                new TestCaseDescriptor(Suite, "EnrollmentIntegration", "Enrollment and sign-out are counted as mux_cloud integration calls by outcome", EnrollmentIntegrationAsync)
            });
        }

        #region Cases

        private static async Task ConnectStateAndDisconnectAsync(CancellationToken ct)
        {
            using TelemetryCapture capture = new TelemetryCapture();
            using FakeCloudServer cloud = new FakeCloudServer();
            using LocalHubStub hub = new LocalHubStub();
            using CloudTunnelClient client = NewClient(cloud, hub.BaseUrl, null);
            client.Start();
            await WaitUntilAsync(() => client.Status.State == CloudStateEnum.Connected).ConfigureAwait(false);
            await WaitUntilAsync(() => capture.Sum(MuxTelemetryNames.CloudTunnelConnects, "outcome=connected", "reason=none") >= 1).ConfigureAwait(false);
            MuxAssert.IsTrue(capture.Sum(MuxTelemetryNames.CloudTunnelConnects, "outcome=connected", "reason=none") >= 1, "connect counted");
            MuxAssert.IsTrue(capture.Any(MuxTelemetryNames.CloudTunnelHandshakeDuration, "outcome=connected"), "handshake timed");
            Activity? connect = capture.SpansNamed("cloud tunnel connect").LastOrDefault();
            MuxAssert.IsNotNull(connect, "connect span");
            MuxAssert.AreEqual(ActivityKind.Client, connect!.Kind, "client span");
            MuxAssert.AreEqual(ActivityStatusCode.Ok, connect.Status, "span ok");
            MuxAssert.AreEqual("127.0.0.1", connect.GetTagItem(MuxTelemetryNames.AttrServerAddress)?.ToString(), "server address on the span");

            double connectedBefore = LatestState(capture, "connected");
            MuxAssert.IsTrue(connectedBefore >= 1, "state gauge counts the connected client");

            await cloud.CloseCurrentAsync(TunnelCloseCodes.Draining, "deploy").ConfigureAwait(false);
            await WaitUntilAsync(() => capture.Sum(MuxTelemetryNames.CloudTunnelDisconnects, "reason=" + CloudReasonCodes.ServerRestarting) >= 1).ConfigureAwait(false);
            MuxAssert.IsTrue(capture.Sum(MuxTelemetryNames.CloudTunnelDisconnects, "reason=" + CloudReasonCodes.ServerRestarting) >= 1, "disconnect counted by reason");
            MuxAssert.IsTrue(capture.Any(MuxTelemetryNames.CloudTunnelConnectionDuration, "reason=" + CloudReasonCodes.ServerRestarting), "connection lifetime recorded");

            // The drop is counted before the status leaves Connected, so a state check can pass on the old connection
            // and the stop then lands on an attempt that is not established. Wait for the second connect instead.
            await WaitUntilAsync(() => capture.Sum(MuxTelemetryNames.CloudTunnelConnects, "outcome=connected", "reason=none") >= 2 && client.Status.State == CloudStateEnum.Connected).ConfigureAwait(false);
            await client.StopAsync().ConfigureAwait(false);
            MuxAssert.IsTrue(capture.Sum(MuxTelemetryNames.CloudTunnelDisconnects, "reason=" + CloudReasonCodes.TurnedOff) >= 1, "a stop is counted as turned_off");
            await WaitUntilAsync(() => LatestState(capture, "connected") <= connectedBefore - 1).ConfigureAwait(false);
            MuxAssert.IsTrue(LatestState(capture, "connected") <= connectedBefore - 1, "a stopped client leaves the gauge");
        }

        private static async Task RefusedHandshakeAsync(CancellationToken ct)
        {
            using TelemetryCapture capture = new TelemetryCapture();
            using FakeCloudServer cloud = new FakeCloudServer { RejectHelloWith = TunnelCloseCodes.Revoked };
            using LocalHubStub hub = new LocalHubStub();
            using CloudTunnelClient client = NewClient(cloud, hub.BaseUrl, null);
            client.Start();
            await WaitUntilAsync(() => client.Status.State == CloudStateEnum.Revoked).ConfigureAwait(false);
            await WaitUntilAsync(() => capture.Sum(MuxTelemetryNames.CloudTunnelConnects, "outcome=failed", "reason=" + CloudReasonCodes.Removed) >= 1).ConfigureAwait(false);
            MuxAssert.IsTrue(capture.Sum(MuxTelemetryNames.CloudTunnelConnects, "outcome=failed", "reason=" + CloudReasonCodes.Removed) >= 1, "refusal counted with its reason");
            Activity? connect = capture.SpansNamed("cloud tunnel connect").LastOrDefault((Activity a) => a.Status == ActivityStatusCode.Error);
            MuxAssert.IsNotNull(connect, "failed connect span");
            MuxAssert.AreEqual(CloudReasonCodes.Removed, connect!.GetTagItem(MuxTelemetryNames.LabelErrorType)?.ToString(), "error type is the reason code");
            MuxAssert.AreEqual(CloudReasonCodes.Removed, MuxCloudTelemetry.ReasonLabel(CloudReasonCodes.Removed), "known reason kept");
            MuxAssert.AreEqual("other", MuxCloudTelemetry.ReasonLabel("Mux Cloud said: machine mch_123 is gone"), "free text collapses");
            MuxAssert.AreEqual("none", MuxCloudTelemetry.ReasonLabel(null), "blank reason");
        }

        private static async Task RelayHttpContinuesTraceAsync(CancellationToken ct)
        {
            using TelemetryCapture capture = new TelemetryCapture();
            using FakeCloudServer cloud = new FakeCloudServer();
            using LocalHubStub hub = new LocalHubStub();
            using CloudTunnelClient client = NewClient(cloud, hub.BaseUrl, null);
            client.Start();
            await WaitUntilAsync(() => client.Status.State == CloudStateEnum.Connected).ConfigureAwait(false);

            ActivityTraceId traceId = ActivityTraceId.CreateRandom();
            ActivitySpanId callerSpan = ActivitySpanId.CreateRandom();
            string inbound = "00-" + traceId.ToHexString() + "-" + callerSpan.ToHexString() + "-01";
            HttpRequestPayload request = new HttpRequestPayload { Method = "GET", Path = "/headers" };
            request.Headers["traceparent"] = inbound;
            await cloud.SendAsync(TunnelProtocol.CreateHttpRequest("str_trace", request)).ConfigureAwait(false);
            string body = Body(await cloud.CollectStreamAsync("str_trace", Wait).ConfigureAwait(false));
            using JsonDocument doc = JsonDocument.Parse(body);
            string forwarded = doc.RootElement.GetProperty("traceparent").GetString() ?? string.Empty;

            await WaitUntilAsync(() => capture.SpansNamed("cloud relay http").Any((Activity a) => a.TraceId == traceId)).ConfigureAwait(false);
            Activity? relay = capture.SpansNamed("cloud relay http").FirstOrDefault((Activity a) => a.TraceId == traceId);
            MuxAssert.IsNotNull(relay, "relay span joins the caller's trace");
            MuxAssert.AreEqual(ActivityKind.Server, relay!.Kind, "server span");
            MuxAssert.AreEqual(callerSpan, relay.ParentSpanId, "parented to the relayed span");
            MuxAssert.AreEqual(ActivityStatusCode.Ok, relay.Status, "span ok");
            MuxAssert.AreEqual("200", relay.GetTagItem(MuxTelemetryNames.AttrHttpStatusCode)?.ToString(), "status on the span");
            MuxAssert.Contains(traceId.ToHexString(), forwarded, "the local API continues the same trace");
            MuxAssert.DoesNotContain(callerSpan.ToHexString(), forwarded, "the local API's parent is the relay span, not the caller");
            MuxAssert.IsFalse(forwarded.Contains(','), "a single traceparent value is forwarded");
            MuxAssert.IsTrue(capture.Sum(MuxTelemetryNames.CloudRelayRequests, "kind=http", "outcome=success") >= 1, "relayed request counted");
            MuxAssert.IsTrue(capture.Any(MuxTelemetryNames.CloudRelayDuration, "kind=http", "outcome=success"), "relayed request timed");

            await cloud.SendAsync(TunnelProtocol.CreateHttpRequest("str_plain", new HttpRequestPayload { Method = "GET", Path = "/fast" })).ConfigureAwait(false);
            await cloud.CollectStreamAsync("str_plain", Wait).ConfigureAwait(false);
            await WaitUntilAsync(() => capture.SpansNamed("cloud relay http").Count >= 2).ConfigureAwait(false);
            Activity? root = capture.SpansNamed("cloud relay http").FirstOrDefault((Activity a) => a.TraceId != traceId);
            MuxAssert.IsNotNull(root, "a request without traceparent gets its own span");
            MuxAssert.AreEqual(default(ActivitySpanId), root!.ParentSpanId, "and starts a new trace");
        }

        private static async Task RelayFailuresAsync(CancellationToken ct)
        {
            using TelemetryCapture capture = new TelemetryCapture();
            using (FakeCloudServer cloud = new FakeCloudServer { MaxConcurrentStreams = 1 })
            using (LocalHubStub hub = new LocalHubStub { SlowDelay = TimeSpan.FromSeconds(2) })
            using (CloudTunnelClient client = NewClient(cloud, hub.BaseUrl, null))
            {
                client.Start();
                await WaitUntilAsync(() => client.Status.State == CloudStateEnum.Connected).ConfigureAwait(false);
                await cloud.SendAsync(TunnelProtocol.CreateHttpRequest("str_1", new HttpRequestPayload { Method = "GET", Path = "/slow" })).ConfigureAwait(false);
                await cloud.SendAsync(TunnelProtocol.CreateHttpRequest("str_2", new HttpRequestPayload { Method = "GET", Path = "/fast" })).ConfigureAwait(false);
                await cloud.NextAsync((TunnelEnvelope e) => e.Id == "str_2", Wait).ConfigureAwait(false);
                MuxAssert.IsTrue(capture.Sum(MuxTelemetryNames.CloudRelayRequests, "kind=http", "outcome=rejected") >= 1, "stream-cap refusal counted");
                await cloud.CollectStreamAsync("str_1", Wait).ConfigureAwait(false);
            }

            using (FakeCloudServer cloud = new FakeCloudServer())
            using (CloudTunnelClient client = NewClient(cloud, "http://127.0.0.1:" + LocalServerFixture.FreeLoopbackPort(), null))
            {
                client.Start();
                await WaitUntilAsync(() => client.Status.State == CloudStateEnum.Connected).ConfigureAwait(false);
                await cloud.SendAsync(TunnelProtocol.CreateHttpRequest("str_dead", new HttpRequestPayload { Method = "GET", Path = "/fast" })).ConfigureAwait(false);
                await cloud.NextAsync((TunnelEnvelope e) => e.Id == "str_dead", Wait).ConfigureAwait(false);
                await WaitUntilAsync(() => capture.Sum(MuxTelemetryNames.CloudRelayRequests, "kind=http", "outcome=error") >= 1).ConfigureAwait(false);
                MuxAssert.IsTrue(capture.Sum(MuxTelemetryNames.CloudRelayRequests, "kind=http", "outcome=error") >= 1, "loopback failure counted as error");
                MuxAssert.IsTrue(capture.SpansNamed("cloud relay http").Any((Activity a) => a.Status == ActivityStatusCode.Error), "failed relay span");
            }
        }

        private static async Task RelayWebSocketAsync(CancellationToken ct)
        {
            using TelemetryCapture capture = new TelemetryCapture();
            using FakeCloudServer cloud = new FakeCloudServer();
            using LocalHubStub hub = new LocalHubStub();
            using CloudTunnelClient client = NewClient(cloud, hub.BaseUrl, null);
            client.Start();
            await WaitUntilAsync(() => client.Status.State == CloudStateEnum.Connected).ConfigureAwait(false);
            await cloud.SendAsync(TunnelProtocol.CreateWsOpen("chn_t", new WsOpenPayload { Path = "/echo" })).ConfigureAwait(false);
            await cloud.NextAsync((TunnelEnvelope e) => e.Id == "chn_t" && e.Type == TunnelMessageTypes.WsOpened, Wait).ConfigureAwait(false);
            MuxAssert.AreEqual(1.0, capture.Sum(MuxTelemetryNames.CloudWsChannelsActive), "one channel open");
            Activity? open = capture.SpansNamed("cloud relay websocket").LastOrDefault();
            MuxAssert.IsNotNull(open, "websocket open span");
            MuxAssert.AreEqual(ActivityStatusCode.Ok, open!.Status, "open span ok");

            await cloud.SendAsync(TunnelProtocol.CreateWsClose("chn_t", 1000, "bye")).ConfigureAwait(false);
            await WaitUntilAsync(() => capture.Sum(MuxTelemetryNames.CloudRelayRequests, "kind=websocket", "outcome=success") >= 1).ConfigureAwait(false);
            MuxAssert.IsTrue(capture.Sum(MuxTelemetryNames.CloudRelayRequests, "kind=websocket", "outcome=success") >= 1, "closed channel counted");
            MuxAssert.IsTrue(capture.Any(MuxTelemetryNames.CloudRelayDuration, "kind=websocket"), "channel lifetime recorded");
            MuxAssert.AreEqual(0.0, capture.Sum(MuxTelemetryNames.CloudWsChannelsActive), "gauge back to zero");

            await cloud.SendAsync(TunnelProtocol.CreateWsOpen("chn_bad", new WsOpenPayload { Path = "/no-socket-here" })).ConfigureAwait(false);
            await cloud.NextAsync((TunnelEnvelope e) => e.Id == "chn_bad", Wait).ConfigureAwait(false);
            await WaitUntilAsync(() => capture.Sum(MuxTelemetryNames.CloudRelayRequests, "kind=websocket", "outcome=error") >= 1).ConfigureAwait(false);
            MuxAssert.IsTrue(capture.Sum(MuxTelemetryNames.CloudRelayRequests, "kind=websocket", "outcome=error") >= 1, "failed open counted as error");
        }

        private static async Task EnrollmentIntegrationAsync(CancellationToken ct)
        {
            using TelemetryCapture capture = new TelemetryCapture();
            using FakeCloudServer cloud = new FakeCloudServer();
            CloudEnrollmentClient enroll = new CloudEnrollmentClient();
            CloudEnrollmentRequest request = new CloudEnrollmentRequest { Email = "dev@example.test", Password = "pw", MachineName = "box", Hostname = "h", Os = "o", MuxVersion = "3.0.0", Fingerprint = "f" };
            await enroll.EnrollAsync(cloud.Url, request, false, ct).ConfigureAwait(false);
            MuxAssert.IsTrue(capture.Sum(MuxTelemetryNames.IntegrationRequests, "service=mux_cloud", "operation=enroll", "outcome=success") >= 1, "enrollment counted");
            MuxAssert.IsTrue(capture.SpansNamed("mux_cloud enroll").Any((Activity a) => a.Status == ActivityStatusCode.Ok && a.Kind == ActivityKind.Client), "enroll client span");

            cloud.EnrollStatus = 401;
            try { await enroll.EnrollAsync(cloud.Url, request, false, ct).ConfigureAwait(false); } catch (CloudEnrollmentException) { }
            MuxAssert.IsTrue(capture.Sum(MuxTelemetryNames.IntegrationRequests, "service=mux_cloud", "operation=enroll", "outcome=failure") >= 1, "refused enrollment counted as failure");

            try { await enroll.EnrollAsync("http://127.0.0.1:1", request, false, ct).ConfigureAwait(false); } catch (CloudEnrollmentException) { }
            MuxAssert.IsTrue(capture.Sum(MuxTelemetryNames.IntegrationRequests, "service=mux_cloud", "operation=enroll", "outcome=error") >= 1, "unreachable cloud counted as error");

            bool signedOut = await enroll.SignOutAsync(cloud.Url, cloud.MachineId, cloud.MachineSecret, false, ct).ConfigureAwait(false);
            MuxAssert.IsTrue(capture.Sum(MuxTelemetryNames.IntegrationRequests, "service=mux_cloud", "operation=sign_out", "outcome=" + (signedOut ? "success" : "failure")) >= 1, "sign-out counted");
        }

        #endregion

        #region Helpers

        private static CloudTunnelClient NewClient(FakeCloudServer cloud, string localBaseUrl, Action<CloudTunnelOptions>? configure)
        {
            CloudTunnelOptions options = new CloudTunnelOptions
            {
                ServerUrl = cloud.Url,
                MachineId = cloud.MachineId,
                MachineSecret = cloud.MachineSecret,
                MachineName = "telemetry-machine",
                MuxVersion = "3.0.0-test",
                ReconnectBaseDelaySeconds = 1,
                ReconnectMaxDelaySeconds = 2,
                HandshakeTimeoutSeconds = 5
            };
            configure?.Invoke(options);
            string machineId = cloud.MachineId;
            CloudRelayForwarder forwarder = new CloudRelayForwarder(() => new CloudLocalEndpoint { BaseUrl = localBaseUrl, ApiKey = "local-key", MachineId = machineId });
            return new CloudTunnelClient(options, forwarder);
        }

        private static double LatestState(TelemetryCapture capture, string state)
        {
            capture.CollectObservables();
            CapturedMeasurement? latest = capture.Measurements(MuxTelemetryNames.CloudTunnelState, "state=" + state).LastOrDefault();
            MuxAssert.IsNotNull(latest, "state gauge observed for " + state);
            return latest!.Value;
        }

        private static async Task WaitUntilAsync(Func<bool> condition)
        {
            await TelemetryCapture.WaitForAsync(condition, (int)Wait.TotalMilliseconds, CancellationToken.None).ConfigureAwait(false);
        }

        private static string Body(List<KeyValuePair<DateTime, TunnelEnvelope>> frames)
        {
            StringBuilder sb = new StringBuilder();
            foreach (KeyValuePair<DateTime, TunnelEnvelope> frame in frames)
            {
                if (frame.Value.Type == TunnelMessageTypes.HttpResponseChunk) sb.Append(Encoding.UTF8.GetString(Convert.FromBase64String(frame.Value.HttpChunk!.Data)));
            }

            return sb.ToString();
        }

        #endregion
    }
}
