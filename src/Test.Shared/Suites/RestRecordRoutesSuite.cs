namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.Net.Http;
    using System.Runtime.InteropServices;
    using System.Text;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Processes;
    using Test.Shared.Support;
    using Touchstone.Core;

    /// <summary>
    /// The per-record <c>/v3.0</c> routes that replaced the 2.x session, process, and prompt-catalog paths
    /// (ENDPOINT_SYNC_PLAN.md task P4.1): path ids, 201 on create, 404 on a missing id, 400 with field errors, paged
    /// lists, and the bulk operations. Every route's 401 is covered by <c>RestV3Contract.AnonymousWalkAnswers401</c>.
    /// </summary>
    public static class RestRecordRoutesSuite
    {
        private const string SuiteId = "RestRecordRoutes";

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(SuiteId, "REST v3 per-record routes", new List<TestCaseDescriptor>
            {
                Hub("SessionsCreateReadReplace", "A session is created with a ses_ id (201), read and replaced by path id, and a missing id answers 404", async (EndpointTestHub hub, CancellationToken ct) =>
                {
                    HttpResponseMessage created = await SendAsync(hub, HttpMethod.Post, "/sessions", "{\"title\":\"First\",\"messages\":[{\"role\":\"user\",\"content\":\"hello\"}]}", ct).ConfigureAwait(false);
                    string body = await created.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(201, (int)created.StatusCode, "created: " + body);
                    string id = Read(body, "id");
                    MuxAssert.IsTrue(id.StartsWith("ses_", StringComparison.Ordinal), "server-minted ses_ id: " + id);

                    string detail = await hub.SendAsync(HttpMethod.Get, "/sessions/" + id, null, ct).ConfigureAwait(false);
                    MuxAssert.Contains("\"content\":\"hello\"", detail, "transcript read by path id");
                    string replaced = await hub.SendAsync(HttpMethod.Put, "/sessions/" + id, "{\"title\":\"Renamed\",\"labels\":[\"wip\"],\"messages\":[{\"role\":\"user\",\"content\":\"hello\"},{\"role\":\"assistant\",\"content\":\"hi\"}]}", ct).ConfigureAwait(false);
                    MuxAssert.Contains("\"title\":\"Renamed\"", replaced, "replaced");
                    MuxAssert.Contains("\"messageCount\":2", replaced, "messages replaced");

                    HttpResponseMessage duplicate = await SendAsync(hub, HttpMethod.Post, "/sessions", "{\"id\":\"" + id + "\",\"messages\":[{\"role\":\"user\",\"content\":\"x\"}]}", ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(409, (int)duplicate.StatusCode, "a taken id conflicts");
                    HttpResponseMessage empty = await SendAsync(hub, HttpMethod.Post, "/sessions", "{\"messages\":[]}", ct).ConfigureAwait(false);
                    string emptyBody = await empty.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(400, (int)empty.StatusCode, "messages are required");
                    MuxAssert.Contains("\"field\":\"messages\"", emptyBody, "field error names messages");
                    MuxAssert.AreEqual(404, (int)(await SendAsync(hub, HttpMethod.Get, "/sessions/ses_missing", null, ct).ConfigureAwait(false)).StatusCode, "missing read");
                    MuxAssert.AreEqual(404, (int)(await SendAsync(hub, HttpMethod.Put, "/sessions/ses_missing", "{\"messages\":[{\"role\":\"user\",\"content\":\"x\"}]}", ct).ConfigureAwait(false)).StatusCode, "missing replace");
                    MuxAssert.AreEqual(404, (int)(await SendAsync(hub, HttpMethod.Put, "/sessions/ses_missing/metadata", "{\"addLabels\":[\"x\"]}", ct).ConfigureAwait(false)).StatusCode, "missing metadata");
                }),

                Hub("SessionsListFilterExportDelete", "The session list pages and filters by label, export returns the file, and single and bulk deletes report what they removed", async (EndpointTestHub hub, CancellationToken ct) =>
                {
                    for (int i = 0; i < 3; i++)
                    {
                        string labels = i == 0 ? ",\"labels\":[\"keep\"]" : String.Empty;
                        await hub.SendAsync(HttpMethod.Post, "/sessions", "{\"id\":\"s" + i + "\",\"title\":\"T" + i + "\"" + labels + ",\"messages\":[{\"role\":\"user\",\"content\":\"m" + i + "\"}]}", ct).ConfigureAwait(false);
                    }

                    string page = await hub.SendAsync(HttpMethod.Get, "/sessions?pageSize=2&sortBy=title&sortDir=asc", null, ct).ConfigureAwait(false);
                    MuxAssert.Contains("\"totalCount\":3", page, "counted");
                    MuxAssert.Contains("\"totalPages\":2", page, "two pages");
                    MuxAssert.Contains("\"items\":[{\"id\":\"s0\"", page, "sorted by title");
                    string labeled = await hub.SendAsync(HttpMethod.Get, "/sessions?label=keep", null, ct).ConfigureAwait(false);
                    MuxAssert.Contains("\"totalCount\":1", labeled, "label filter");
                    HttpResponseMessage badTag = await SendAsync(hub, HttpMethod.Get, "/sessions?tag=nocolon", null, ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(400, (int)badTag.StatusCode, "a malformed tag filter is refused");

                    HttpResponseMessage export = await SendAsync(hub, HttpMethod.Get, "/sessions/s0/export?format=html", null, ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(200, (int)export.StatusCode, "exported");
                    MuxAssert.AreEqual("text/html", export.Content.Headers.ContentType?.MediaType, "the file's own content type");
                    MuxAssert.Contains("s0.html", export.Content.Headers.ContentDisposition?.ToString() ?? String.Empty, "attachment filename");
                    MuxAssert.Contains("m0", await export.Content.ReadAsStringAsync(ct).ConfigureAwait(false), "rendered transcript");
                    MuxAssert.AreEqual(400, (int)(await SendAsync(hub, HttpMethod.Get, "/sessions/s0/export?format=pdf", null, ct).ConfigureAwait(false)).StatusCode, "unknown format");

                    string deleted = await hub.SendAsync(HttpMethod.Delete, "/sessions/s0", null, ct).ConfigureAwait(false);
                    MuxAssert.Contains("\"id\":\"s0\"", deleted, "the deleted summary is returned");
                    MuxAssert.AreEqual(404, (int)(await SendAsync(hub, HttpMethod.Delete, "/sessions/s0", null, ct).ConfigureAwait(false)).StatusCode, "already gone");
                    string bulk = await hub.SendAsync(HttpMethod.Post, "/sessions/delete", "{\"ids\":[\"s1\",\"s2\",\"nope\"]}", ct).ConfigureAwait(false);
                    MuxAssert.Contains("\"deletedCount\":2", bulk, "bulk delete counts the sessions it removed");
                    MuxAssert.AreEqual(400, (int)(await SendAsync(hub, HttpMethod.Post, "/sessions/delete", "{\"ids\":[]}", ct).ConfigureAwait(false)).StatusCode, "ids are required");
                    MuxAssert.Contains("\"totalCount\":0", await hub.SendAsync(HttpMethod.Get, "/sessions", null, ct).ConfigureAwait(false), "no sessions remain");
                }),

                Hub("ProcessesById", "Processes page, read by id, stop one, stop all, and clear exited ones; a missing id answers 404", async (EndpointTestHub hub, CancellationToken ct) =>
                {
                    bool windows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
                    string dir = hub.ConfigDirectory;
                    BackgroundProcessInfo first = hub.Server.Processes.Start(windows ? "ping -n 60 127.0.0.1" : "sleep 60", dir, "first");
                    BackgroundProcessInfo second = hub.Server.Processes.Start(windows ? "ping -n 60 127.0.0.1" : "sleep 60", dir, "second");
                    string list = await hub.SendAsync(HttpMethod.Get, "/processes?running=true", null, ct).ConfigureAwait(false);
                    MuxAssert.Contains("\"totalCount\":2", list, "both running");
                    MuxAssert.Contains("\"name\":\"first\"", await hub.SendAsync(HttpMethod.Get, "/processes/" + first.Id, null, ct).ConfigureAwait(false), "read by id");
                    MuxAssert.AreEqual(404, (int)(await SendAsync(hub, HttpMethod.Get, "/processes/p999", null, ct).ConfigureAwait(false)).StatusCode, "missing read");
                    MuxAssert.AreEqual(404, (int)(await SendAsync(hub, HttpMethod.Post, "/processes/p999/stop", null, ct).ConfigureAwait(false)).StatusCode, "missing stop");
                    MuxAssert.AreEqual(400, (int)(await SendAsync(hub, HttpMethod.Get, "/processes/" + first.Id + "/output?chars=many", null, ct).ConfigureAwait(false)).StatusCode, "chars must be an integer");

                    string stopped = await hub.SendAsync(HttpMethod.Post, "/processes/" + first.Id + "/stop", null, ct).ConfigureAwait(false);
                    MuxAssert.Contains("\"running\":false", stopped, "stopped");
                    string all = await hub.SendAsync(HttpMethod.Post, "/processes/stop-all", null, ct).ConfigureAwait(false);
                    MuxAssert.Contains("\"stoppedCount\":1", all, "stop-all stops the one still running");
                    MuxAssert.IsFalse(hub.Server.Processes.Get(second.Id)!.Running, "second stopped");
                    MuxAssert.AreEqual(400, (int)(await SendAsync(hub, HttpMethod.Delete, "/processes?state=running", null, ct).ConfigureAwait(false)).StatusCode, "only exited processes clear");
                    string cleared = await hub.SendAsync(HttpMethod.Delete, "/processes?state=exited", null, ct).ConfigureAwait(false);
                    MuxAssert.Contains("\"deletedCount\":2", cleared, "both cleared");
                }),

                Hub("PromptCatalogByKey", "The prompt catalog pages and filters, reads one key, and a missing key answers 404", async (EndpointTestHub hub, CancellationToken ct) =>
                {
                    string page = await hub.SendAsync(HttpMethod.Get, "/prompt-catalog?pageSize=5", null, ct).ConfigureAwait(false);
                    MuxAssert.Contains("\"pageSize\":5", page, "paged");
                    MuxAssert.Contains("\"key\":\"compaction.user\"", await hub.SendAsync(HttpMethod.Get, "/prompt-catalog/compaction.user", null, ct).ConfigureAwait(false), "one key");
                    MuxAssert.Contains("\"totalCount\":0", await hub.SendAsync(HttpMethod.Get, "/prompt-catalog?overridden=true", null, ct).ConfigureAwait(false), "nothing overridden yet");
                    MuxAssert.AreEqual(404, (int)(await SendAsync(hub, HttpMethod.Get, "/prompt-catalog/no.such.key", null, ct).ConfigureAwait(false)).StatusCode, "missing key");
                    MuxAssert.AreEqual(400, (int)(await SendAsync(hub, HttpMethod.Put, "/prompt-catalog/compaction.user", "{\"content\":\" \"}", ct).ConfigureAwait(false)).StatusCode, "blank content refused");
                })
            });
        }

        private static async Task<HttpResponseMessage> SendAsync(EndpointTestHub hub, HttpMethod method, string path, string? json, CancellationToken ct)
        {
            HttpRequestMessage request = new HttpRequestMessage(method, hub.ApiRoot + path);
            if (json != null) request.Content = new StringContent(json, Encoding.UTF8, "application/json");
            return await hub.SendRawAsync(request, ct).ConfigureAwait(false);
        }

        private static string Read(string json, string property)
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            return doc.RootElement.GetProperty(property).GetString() ?? String.Empty;
        }

        private static TestCaseDescriptor Hub(string id, string name, Func<EndpointTestHub, CancellationToken, Task> body)
        {
            return new TestCaseDescriptor(SuiteId, id, name, async (CancellationToken ct) =>
            {
                using EndpointTestHub hub = new EndpointTestHub();
                await body(hub, ct).ConfigureAwait(false);
            });
        }
    }
}
