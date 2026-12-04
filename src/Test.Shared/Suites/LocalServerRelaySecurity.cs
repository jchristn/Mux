namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.Text;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Cloud;
    using MuxCloud.Protocol;
    using Test.Shared.Support;

    /// <summary>
    /// The relay case of <see cref="LocalServerSecuritySuite"/>: a real local server reached through the real tunnel
    /// client and forwarder from a fake Mux Cloud, the way a browser or phone reaches it.
    /// </summary>
    public static class LocalServerRelaySecurity
    {
        #region Private-Members

        private const string Key = "mux_RelaySecurityKey0123456789abcdefghijkl";
        private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

        #endregion

        #region Public-Methods

        /// <summary>
        /// Relayed REST calls, the dashboard, ticket issuance, and WebSockets keep working, authenticated by the
        /// forwarder's bearer key; the cloud sign-in route refuses relayed callers.
        /// </summary>
        /// <param name="ct">Cancellation token.</param>
        /// <returns>Task.</returns>
        public static async Task RelayedRequestsStillWorkAsync(CancellationToken ct)
        {
            using LocalServerFixture f = LocalServerFixture.Start(Key);
            using FakeCloudServer cloud = new FakeCloudServer();
            CloudTunnelOptions options = new CloudTunnelOptions
            {
                ServerUrl = cloud.Url,
                MachineId = cloud.MachineId,
                MachineSecret = cloud.MachineSecret,
                MachineName = "relay-security",
                MuxVersion = "9.9.9-test",
                ReconnectBaseDelaySeconds = 1,
                ReconnectMaxDelaySeconds = 2,
                HandshakeTimeoutSeconds = 5
            };
            string machineId = cloud.MachineId;
            CloudRelayForwarder forwarder = new CloudRelayForwarder(() => new CloudLocalEndpoint { BaseUrl = f.Server.LoopbackUrl, ApiKey = f.Server.Settings.ApiKey, MachineId = machineId });
            using CloudTunnelClient client = new CloudTunnelClient(options, forwarder);
            client.Start();
            DateTime deadline = DateTime.UtcNow + Wait;
            while (client.Status.State != CloudStateEnum.Connected && DateTime.UtcNow < deadline) await Task.Delay(25, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(CloudStateEnum.Connected, client.Status.State, "tunnel connected");

            HttpRequestPayload sessions = new HttpRequestPayload { Method = "GET", Path = "/v3.0/api/sessions" };
            sessions.Headers["Cookie"] = "mux_session_" + f.Port + "=forged";
            sessions.Headers["Authorization"] = "Bearer cloud-token";
            List<KeyValuePair<DateTime, TunnelEnvelope>> list = await RequestAsync(cloud, "str_sessions", sessions).ConfigureAwait(false);
            MuxAssert.AreEqual(200, list[0].Value.HttpResponseStart!.StatusCode, "a relayed REST call is authenticated by the forwarder");

            string page = Body(await RequestAsync(cloud, "str_dash", new HttpRequestPayload { Method = "GET", Path = "/dashboard" }).ConfigureAwait(false));
            MuxAssert.DoesNotContain(Key, page, "the relayed page carries no key");
            MuxAssert.Contains("<meta name=\"mux-base-path\" content=\"/m/" + machineId + "\" />", page, "the relayed page routes through the machine prefix");
            MuxAssert.Contains("<base href=\"/m/" + machineId + "/dashboard/\" />", page, "the relayed page loads its files through the machine prefix");

            List<KeyValuePair<DateTime, TunnelEnvelope>> who = await RequestAsync(cloud, "str_who", new HttpRequestPayload { Method = "GET", Path = "/v3.0/api/session" }).ConfigureAwait(false);
            MuxAssert.Contains("\"scheme\":\"bearer\"", Body(who), "the relayed page needs no sign-in");

            List<KeyValuePair<DateTime, TunnelEnvelope>> ticket = await RequestAsync(cloud, "str_ticket", new HttpRequestPayload { Method = "POST", Path = "/v3.0/api/ws-tickets" }).ConfigureAwait(false);
            MuxAssert.AreEqual(201, ticket[0].Value.HttpResponseStart!.StatusCode, "the relayed dashboard can get a ticket");
            using JsonDocument doc = JsonDocument.Parse(Body(ticket));
            string value = doc.RootElement.GetProperty("ticket").GetString()!;

            await cloud.SendAsync(TunnelProtocol.CreateWsOpen("chn_sec", new WsOpenPayload { Path = "/v3.0/ws", Query = "ticket=" + value })).ConfigureAwait(false);
            await cloud.NextAsync(e => e.Id == "chn_sec" && e.Type == TunnelMessageTypes.WsOpened, Wait).ConfigureAwait(false);
            TunnelEnvelope connected = await cloud.NextAsync(e => e.Id == "chn_sec" && e.Type == TunnelMessageTypes.WsFrame, Wait).ConfigureAwait(false);
            MuxAssert.Contains("server_connected", connected.WsFrame!.Text, "the relayed WebSocket reaches the hub");

            HttpRequestPayload login = new HttpRequestPayload { Method = "POST", Path = "/v3.0/api/cloud/login", ContentType = "application/json", BodyBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes("{\"Email\":\"a@example.test\",\"Password\":\"p\"}")) };
            List<KeyValuePair<DateTime, TunnelEnvelope>> refused = await RequestAsync(cloud, "str_login", login).ConfigureAwait(false);
            MuxAssert.AreEqual(403, refused[0].Value.HttpResponseStart!.StatusCode, "the cloud password route refuses relayed callers");
        }

        #endregion

        #region Private-Methods

        private static async Task<List<KeyValuePair<DateTime, TunnelEnvelope>>> RequestAsync(FakeCloudServer cloud, string streamId, HttpRequestPayload request)
        {
            await cloud.SendAsync(TunnelProtocol.CreateHttpRequest(streamId, request)).ConfigureAwait(false);
            return await cloud.CollectStreamAsync(streamId, Wait).ConfigureAwait(false);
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
