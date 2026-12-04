namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Net.Http;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Server.Http;
    using Test.Shared.Support;
    using Touchstone.Core;
    using WatsonHttpMethod = WatsonWebserver.Core.HttpMethod;

    /// <summary>
    /// The one route table (ENDPOINT_SYNC_PLAN.md section 2.3, AUTH-10): every route registers once with its
    /// operation class, reads never classify as writes, and the sensitive routes carry the right class.
    /// </summary>
    public static class RouteOperationMapSuite
    {
        private const string SuiteId = "RouteOperationMap";

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(SuiteId, "Route operation map", new List<TestCaseDescriptor>
            {
                new TestCaseDescriptor(SuiteId, "DuplicateRegistrationRefused", "A method and path registered twice is refused; Find returns the registered route", (CancellationToken ct) =>
                {
                    RouteOperationMap map = new RouteOperationMap();
                    map.Add(new RouteDescriptor(WatsonHttpMethod.GET, "/v3.0/api/things", true, RouteOperationEnum.Read, "listThings"));
                    map.Add(new RouteDescriptor(WatsonHttpMethod.POST, "/v3.0/api/things", true, RouteOperationEnum.Write, "createThing"));
                    MuxAssert.Throws<InvalidOperationException>(() => map.Add(new RouteDescriptor(WatsonHttpMethod.GET, "/v3.0/api/things", true, RouteOperationEnum.Read, "again")), "registered twice");
                    MuxAssert.AreEqual(RouteOperationEnum.Write, map.Find(WatsonHttpMethod.POST, "/v3.0/api/things")!.Operation, "found");
                    MuxAssert.IsNull(map.Find(WatsonHttpMethod.DELETE, "/v3.0/api/things"), "unknown route");
                    MuxAssert.AreEqual(2, map.All.Count, "two routes");
                    return Task.CompletedTask;
                }),

                new TestCaseDescriptor(SuiteId, "ServerRoutesClassified", "Every server route is classified: reads are never writes, writes are never reads, and the sensitive routes carry their class", async (CancellationToken ct) =>
                {
                    using EndpointTestHub hub = new EndpointTestHub();
                    await hub.SendAsync(HttpMethod.Get, "/health", null, ct).ConfigureAwait(false);
                    IReadOnlyList<RouteDescriptor> all = hub.Server.Operations.All;
                    List<string> getWrites = all.Where(r => r.Method == WatsonHttpMethod.GET && r.Operation == RouteOperationEnum.Write).Select(r => r.Path).ToList();
                    MuxAssert.AreEqual(0, getWrites.Count, "GET routes classified as writes: " + String.Join(", ", getWrites));
                    List<string> mutatingReads = all.Where(r => (r.Method == WatsonHttpMethod.PUT || r.Method == WatsonHttpMethod.PATCH || r.Method == WatsonHttpMethod.DELETE) && r.Operation == RouteOperationEnum.Read).Select(r => r.Method + " " + r.Path).ToList();
                    MuxAssert.AreEqual(0, mutatingReads.Count, "PUT, PATCH, or DELETE routes classified as reads: " + String.Join(", ", mutatingReads));

                    MuxAssert.AreEqual(RouteOperationEnum.Admin, Op(hub, WatsonHttpMethod.POST, "/v3.0/api/endpoints/export/unmasked"), "the unmasked export is an admin operation");
                    MuxAssert.AreEqual(RouteOperationEnum.Read, Op(hub, WatsonHttpMethod.GET, "/v3.0/api/endpoints"), "listing endpoints reads");
                    MuxAssert.AreEqual(RouteOperationEnum.Write, Op(hub, WatsonHttpMethod.PATCH, "/v3.0/api/endpoints/{id}"), "patching an endpoint writes");
                    MuxAssert.AreEqual(RouteOperationEnum.Execute, Op(hub, WatsonHttpMethod.POST, "/v3.0/api/chat/stream"), "a run executes");
                    MuxAssert.AreEqual(RouteOperationEnum.Execute, Op(hub, WatsonHttpMethod.POST, "/v3.0/api/runs/{runId}/approvals/{toolCallId}"), "approving a tool call executes");
                    RouteDescriptor health = hub.Server.Operations.Find(WatsonHttpMethod.GET, "/v3.0/api/health")!;
                    MuxAssert.IsFalse(health.Authenticated, "health is anonymous");
                    MuxAssert.IsTrue(all.Count(r => !r.Authenticated && r.Path.StartsWith("/v3.0/api/", StringComparison.Ordinal)) <= 4, "few anonymous API routes");
                })
            });
        }

        private static RouteOperationEnum Op(EndpointTestHub hub, WatsonHttpMethod method, string path)
        {
            RouteDescriptor? route = hub.Server.Operations.Find(method, path);
            MuxAssert.IsNotNull(route, method + " " + path + " is registered");
            return route!.Operation;
        }
    }
}
