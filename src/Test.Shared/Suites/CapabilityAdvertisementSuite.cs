namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Cloud;
    using MuxCloud.Protocol;
    using Test.Shared.Support;
    using Touchstone.Core;

    /// <summary>
    /// Tunnel capability advertisement (ENDPOINT_SYNC_PLAN.md P3.13): mux advertises an explicit list of what it
    /// implements, never <see cref="TunnelCapabilities.All"/>, so a newer <c>MuxCloud.Protocol</c> package cannot make it
    /// overclaim; opt-in capabilities are advertised only while turned on; and the client reads the welcome's negotiated
    /// set.
    /// </summary>
    public static class CapabilityAdvertisementSuite
    {
        private const string Suite = "CapabilityAdvertisement";
        private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(Suite, "Tunnel capability advertisement", new List<TestCaseDescriptor>
            {
                new TestCaseDescriptor(Suite, "ExplicitList", "The implemented list names exactly the five relay capabilities, all defined by the protocol package", (CancellationToken ct) =>
                {
                    MuxAssert.AreEqual("http.relay,http.streaming,http.cancel,ws.relay,machine.status", string.Join(",", CloudTunnelCapabilities.Implemented), "explicit list");
                    foreach (string name in CloudTunnelCapabilities.Implemented)
                    {
                        MuxAssert.IsTrue(TunnelCapabilities.IsKnown(name), name + " is defined by MuxCloud.Protocol");
                        MuxAssert.IsTrue(TunnelCapabilities.Base.Contains(name), name + " is a relay capability");
                    }

                    MuxAssert.AreEqual(string.Join(",", CloudTunnelCapabilities.Implemented), string.Join(",", CloudTunnelCapabilities.Build(false)), "nothing opted in");
                    return Task.CompletedTask;
                }),
                new TestCaseDescriptor(Suite, "NoOverclaimWithNewerPackage", "Names the protocol package defines but mux does not implement or has not opted into are never advertised", (CancellationToken ct) =>
                {
                    List<string> advertised = CloudTunnelCapabilities.Build(false);
                    List<string> extra = TunnelCapabilities.All.Where(n => !CloudTunnelCapabilities.Implemented.Contains(n)).ToList();
                    MuxAssert.IsTrue(extra.Count > 0, "the package defines names beyond the implemented list (endpoints.sync at least)");
                    foreach (string name in extra) MuxAssert.IsFalse(advertised.Contains(name), name + " not advertised");
                    MuxAssert.AreNotEqual(TunnelCapabilities.All.Count, advertised.Count, "not the package's All list");
                    foreach (string name in TunnelCapabilities.OptIn) MuxAssert.IsFalse(advertised.Contains(name), "opt-in " + name + " off by default");
                    return Task.CompletedTask;
                }),
                new TestCaseDescriptor(Suite, "OptInAdvertisedWhenEnabled", "endpoints.sync is advertised only while endpoint sync is turned on, and the hello carries the explicit list", async (CancellationToken ct) =>
                {
                    MuxAssert.IsTrue(CloudTunnelCapabilities.Build(true).Contains(TunnelCapabilities.EndpointSync), "enabled");
                    MuxAssert.IsFalse(CloudTunnelCapabilities.Build(false).Contains(TunnelCapabilities.EndpointSync), "disabled");

                    using FakeCloudServer off = new FakeCloudServer();
                    using LocalHubStub hubOff = new LocalHubStub();
                    using (CloudTunnelClient client = NewClient(off, hubOff, false))
                    {
                        client.Start();
                        await WaitConnectedAsync(client).ConfigureAwait(false);
                        MuxAssert.IsTrue(off.Hellos.TryPeek(out TunnelHelloPayload? hello) && hello != null, "hello received");
                        MuxAssert.AreEqual(string.Join(",", CloudTunnelCapabilities.Implemented), string.Join(",", hello!.Capabilities), "hello without sync");
                    }

                    using FakeCloudServer on = new FakeCloudServer { ServerCapabilities = TunnelCapabilities.All };
                    using LocalHubStub hubOn = new LocalHubStub();
                    using (CloudTunnelClient client = NewClient(on, hubOn, true))
                    {
                        client.Start();
                        await WaitConnectedAsync(client).ConfigureAwait(false);
                        MuxAssert.IsTrue(on.Hellos.TryPeek(out TunnelHelloPayload? hello) && hello != null, "hello received");
                        MuxAssert.IsTrue(hello!.Capabilities.Contains(TunnelCapabilities.EndpointSync), "hello with sync");
                        MuxAssert.IsTrue(client.Supports(TunnelCapabilities.EndpointSync), "negotiated when both sides advertise it");
                    }
                }),
                new TestCaseDescriptor(Suite, "ReadsWelcomeCapabilities", "The client exposes the welcome's negotiated set and sends machine.status only when it was negotiated", async (CancellationToken ct) =>
                {
                    using FakeCloudServer cloud = new FakeCloudServer { ServerCapabilities = new List<string> { TunnelCapabilities.HttpRelay, TunnelCapabilities.WsRelay, TunnelCapabilities.EndpointSync } };
                    using LocalHubStub hub = new LocalHubStub();
                    using CloudTunnelClient client = NewClient(cloud, hub, false);
                    MuxAssert.AreEqual(0, client.NegotiatedCapabilities.Count, "empty before connecting");
                    client.Start();
                    await WaitConnectedAsync(client).ConfigureAwait(false);
                    MuxAssert.AreEqual(TunnelCapabilities.HttpRelay + "," + TunnelCapabilities.WsRelay, string.Join(",", client.NegotiatedCapabilities), "negotiated set");
                    MuxAssert.IsTrue(client.Supports(TunnelCapabilities.HttpRelay), "http.relay");
                    MuxAssert.IsFalse(client.Supports(TunnelCapabilities.MachineStatus), "machine.status not negotiated");
                    MuxAssert.IsFalse(client.Supports(TunnelCapabilities.EndpointSync), "sync not advertised by mux");
                    MuxAssert.IsFalse(client.Supports(null), "null");
                    bool sent = await client.SendMachineStatusAsync(new MachineStatusPayload { ActiveRuns = 1 }, ct).ConfigureAwait(false);
                    MuxAssert.IsFalse(sent, "machine.status withheld without the capability");
                    await client.StopAsync().ConfigureAwait(false);
                    MuxAssert.AreEqual(0, client.NegotiatedCapabilities.Count, "cleared after the connection ends");
                }),
                new TestCaseDescriptor(Suite, "MachineStatusSentWhenNegotiated", "With machine.status negotiated the status push is sent", async (CancellationToken ct) =>
                {
                    using FakeCloudServer cloud = new FakeCloudServer();
                    using LocalHubStub hub = new LocalHubStub();
                    using CloudTunnelClient client = NewClient(cloud, hub, false);
                    client.Start();
                    await WaitConnectedAsync(client).ConfigureAwait(false);
                    MuxAssert.IsTrue(client.Supports(TunnelCapabilities.MachineStatus), "machine.status negotiated");
                    MuxAssert.IsTrue(await client.SendMachineStatusAsync(new MachineStatusPayload { ActiveRuns = 1 }, ct).ConfigureAwait(false), "sent");
                })
            });
        }

        private static CloudTunnelClient NewClient(FakeCloudServer cloud, LocalHubStub hub, bool endpointSync)
        {
            CloudTunnelOptions options = new CloudTunnelOptions
            {
                ServerUrl = cloud.Url,
                MachineId = cloud.MachineId,
                MachineSecret = cloud.MachineSecret,
                MachineName = "test-machine",
                MuxVersion = "3.0.0-test",
                ReconnectBaseDelaySeconds = 1,
                ReconnectMaxDelaySeconds = 2,
                HandshakeTimeoutSeconds = 5,
                EndpointSyncEnabled = endpointSync
            };
            string baseUrl = hub.BaseUrl;
            string machineId = cloud.MachineId;
            CloudRelayForwarder forwarder = new CloudRelayForwarder(() => new CloudLocalEndpoint { BaseUrl = baseUrl, ApiKey = "local-key", MachineId = machineId });
            return new CloudTunnelClient(options, forwarder);
        }

        private static async Task WaitConnectedAsync(CloudTunnelClient client)
        {
            DateTime deadline = DateTime.UtcNow + Wait;
            while (DateTime.UtcNow < deadline)
            {
                if (client.Status.State == CloudStateEnum.Connected) return;
                await Task.Delay(25).ConfigureAwait(false);
            }

            MuxAssert.Fail("expected Connected, still " + client.Status.State + " (" + client.Status.Reason + ")");
        }
    }
}
