namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Net.Http;
    using System.Text;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Server.Http;
    using MuxCloud.Protocol;
    using Test.Shared.Support;
    using Touchstone.Core;

    /// <summary>
    /// The <c>/v3.0/api/endpoints</c> routes (ENDPOINT_SYNC_PLAN.md task P3.1 and section 12.2): create, read with an
    /// ETag, patch with If-Match, rename, default, duplicate, delete, the masked and unmasked exports, relayed calls,
    /// and the health features.
    /// </summary>
    public static class EndpointRoutesSuite
    {
        private const string SuiteId = "EndpointRoutes";
        private const string Secret = "SECRET-KEY-8c1f";
        private const string HeaderSecret = "ORG-SECRET-77aa";

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(SuiteId, "Endpoint routes", new List<TestCaseDescriptor>
            {
                Hub("CreateGetPatchDelete", "POST answers 201 with an id, GET carries an ETag, a stale If-Match answers 412, DELETE returns the record then 404", async (EndpointTestHub hub, CancellationToken ct) =>
                {
                    using HttpResponseMessage created = await SendAsync(hub, HttpMethod.Post, "/endpoints", Body("alpha"), null, ct).ConfigureAwait(false);
                    string body = await created.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(201, (int)created.StatusCode, "created: " + body);
                    MuxAssert.DoesNotContain(Secret, body, "the key is never returned");
                    string id = Field(body, "id");
                    MuxAssert.IsTrue(id.StartsWith("ep_", StringComparison.Ordinal), "endpoint id");

                    using HttpResponseMessage read = await SendAsync(hub, HttpMethod.Get, "/endpoints/" + id, null, null, ct).ConfigureAwait(false);
                    string revision = Field(await read.Content.ReadAsStringAsync(ct).ConfigureAwait(false), "revision");
                    MuxAssert.AreEqual("\"" + revision + "\"", read.Headers.ETag?.Tag ?? String.Empty, "ETag is the revision");
                    using HttpResponseMessage byName = await SendAsync(hub, HttpMethod.Get, "/endpoints/alpha", null, null, ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(200, (int)byName.StatusCode, "found by name too");

                    using HttpResponseMessage patched = await SendAsync(hub, HttpMethod.Patch, "/endpoints/" + id, "{\"model\":\"m2\"}", revision, ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(200, (int)patched.StatusCode, "patch with the current revision");
                    using HttpResponseMessage stale = await SendAsync(hub, HttpMethod.Patch, "/endpoints/" + id, "{\"model\":\"m3\"}", revision, ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(412, (int)stale.StatusCode, "stale revision");
                    MuxAssert.Contains("\"code\":\"PreconditionFailed\"", await stale.Content.ReadAsStringAsync(ct).ConfigureAwait(false), "precondition code");
                    MuxAssert.AreEqual("m2", SettingsLoader.LoadEndpoints().Single(e => e.Id == id).Model, "the stale write changed nothing");
                    MuxAssert.AreEqual(Secret, SettingsLoader.LoadEndpoints().Single(e => e.Id == id).ApiKey, "the stored key is kept");

                    using HttpResponseMessage deleted = await SendAsync(hub, HttpMethod.Delete, "/endpoints/" + id, null, null, ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(200, (int)deleted.StatusCode, "deleted");
                    MuxAssert.AreEqual("alpha", Field(await deleted.Content.ReadAsStringAsync(ct).ConfigureAwait(false), "name"), "the deleted record is returned");
                    using HttpResponseMessage gone = await SendAsync(hub, HttpMethod.Get, "/endpoints/" + id, null, null, ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(404, (int)gone.StatusCode, "gone");
                }),

                Hub("RenameDefaultDuplicate", "Rename keeps the id and key, default demotes the others, duplicate answers 201 with a new id, and a taken name answers 409", async (EndpointTestHub hub, CancellationToken ct) =>
                {
                    string a = Field(await hub.SendAsync(HttpMethod.Post, "/endpoints", Body("alpha"), ct).ConfigureAwait(false), "id");
                    string b = Field(await hub.SendAsync(HttpMethod.Post, "/endpoints", Body("beta"), ct).ConfigureAwait(false), "id");
                    string renamed = await hub.SendAsync(HttpMethod.Post, "/endpoints/" + a + "/rename", "{\"name\":\"alpha-2\"}", ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(a, Field(renamed, "id"), "rename keeps the id");
                    MuxAssert.AreEqual(Secret, SettingsLoader.LoadEndpoints().Single(e => e.Id == a).ApiKey, "rename keeps the key");

                    await hub.SendAsync(HttpMethod.Post, "/endpoints/" + b + "/default", "{}", ct).ConfigureAwait(false);
                    List<EndpointConfig> all = SettingsLoader.LoadEndpoints();
                    MuxAssert.IsTrue(all.Single(e => e.Id == b).IsDefault && !all.Single(e => e.Id == a).IsDefault, "one default");

                    using HttpResponseMessage copy = await SendAsync(hub, HttpMethod.Post, "/endpoints/" + b + "/duplicate", "{\"name\":\"beta-copy\"}", null, ct).ConfigureAwait(false);
                    string copyBody = await copy.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(201, (int)copy.StatusCode, "duplicated: " + copyBody);
                    string copyId = Field(copyBody, "id");
                    MuxAssert.AreNotEqual(b, copyId, "a new id");
                    MuxAssert.AreEqual(Secret, SettingsLoader.LoadEndpoints().Single(e => e.Id == copyId).ApiKey, "the copy keeps the key");

                    using HttpResponseMessage taken = await SendAsync(hub, HttpMethod.Post, "/endpoints", Body("BETA"), null, ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(409, (int)taken.StatusCode, "name in use");
                }),

                Hub("ExportMasksSecrets", "The export masks the key and header values; the unmasked export carries them, is no-store, and is rate limited", async (EndpointTestHub hub, CancellationToken ct) =>
                {
                    await hub.SendAsync(HttpMethod.Post, "/endpoints", Body("alpha"), ct).ConfigureAwait(false);
                    using HttpResponseMessage masked = await SendAsync(hub, HttpMethod.Get, "/endpoints/export", null, null, ct).ConfigureAwait(false);
                    string maskedBody = await masked.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(200, (int)masked.StatusCode, "masked export");
                    MuxAssert.DoesNotContain(Secret, maskedBody, "the key is masked");
                    MuxAssert.DoesNotContain(HeaderSecret, maskedBody, "the header value is masked");
                    MuxAssert.Contains("\"apiKey\": \"set\"", maskedBody, "the key shows as set");
                    MuxAssert.DoesNotContain(Secret, await hub.SendAsync(HttpMethod.Get, "/endpoints", null, ct).ConfigureAwait(false), "the list never shows the key");

                    using HttpResponseMessage unmasked = await SendAsync(hub, HttpMethod.Post, "/endpoints/export/unmasked", "{}", null, ct).ConfigureAwait(false);
                    string unmaskedBody = await unmasked.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(200, (int)unmasked.StatusCode, "unmasked export");
                    MuxAssert.Contains(Secret, unmaskedBody, "the key is exported");
                    MuxAssert.Contains(HeaderSecret, unmaskedBody, "the header value is exported");
                    MuxAssert.Contains("no-store", unmasked.Headers.CacheControl?.ToString() ?? String.Empty, "never cached");

                    int status = 200;
                    for (int i = 0; i < 6 && status != 429; i++)
                    {
                        using HttpResponseMessage again = await SendAsync(hub, HttpMethod.Post, "/endpoints/export/unmasked", "{}", null, ct).ConfigureAwait(false);
                        status = (int)again.StatusCode;
                    }

                    MuxAssert.AreEqual(429, status, "rate limited after five calls a minute");

                    string audit = String.Empty;
                    for (int attempt = 0; attempt < 50 && !audit.Contains("endpoints.export_unmasked", StringComparison.Ordinal); attempt++)
                    {
                        if (attempt > 0) await Task.Delay(100, ct).ConfigureAwait(false);
                        audit = await hub.SendAsync(HttpMethod.Get, "/audit?eventType=endpoints.export_unmasked", null, ct).ConfigureAwait(false);
                    }

                    MuxAssert.Contains("\"eventType\":\"endpoints.export_unmasked\"", audit, "the unmasked export is audited");
                    MuxAssert.DoesNotContain(Secret, audit, "the audit record never holds a secret");
                    string history = await hub.SendAsync(HttpMethod.Get, "/request-history?pageSize=1000", null, ct).ConfigureAwait(false);
                    MuxAssert.DoesNotContain(Secret, history, "request history never captures the exported secrets");
                    MuxAssert.DoesNotContain(HeaderSecret, history, "nor the header values");
                }),

                Hub("RelayedCallsBehaveIdentically", "A call relayed through Mux Cloud gets the same status and body as a local call", async (EndpointTestHub hub, CancellationToken ct) =>
                {
                    string id = Field(await hub.SendAsync(HttpMethod.Post, "/endpoints", Body("alpha"), ct).ConfigureAwait(false), "id");
                    foreach (string path in new[] { "/endpoints", "/endpoints/" + id, "/endpoints/alpha", "/endpoints/export", "/health" })
                    {
                        using HttpResponseMessage local = await SendAsync(hub, HttpMethod.Get, path, null, null, ct).ConfigureAwait(false);
                        using HttpResponseMessage relayed = await SendAsync(hub, HttpMethod.Get, path, null, null, ct, true).ConfigureAwait(false);
                        MuxAssert.AreEqual((int)local.StatusCode, (int)relayed.StatusCode, "status for " + path);
                        string localBody = await local.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                        string relayedBody = await relayed.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                        if (path == "/health") MuxAssert.AreEqual(Field(localBody, "status"), Field(relayedBody, "status"), "health");
                        else MuxAssert.AreEqual(localBody, relayedBody, "body for " + path);
                    }

                    using HttpResponseMessage missingLocal = await SendAsync(hub, HttpMethod.Get, "/endpoints/nope", null, null, ct).ConfigureAwait(false);
                    using HttpResponseMessage missingRelayed = await SendAsync(hub, HttpMethod.Get, "/endpoints/nope", null, null, ct, true).ConfigureAwait(false);
                    MuxAssert.AreEqual(404, (int)missingRelayed.StatusCode, "relayed 404");
                    MuxAssert.AreEqual(Field(await missingLocal.Content.ReadAsStringAsync(ct).ConfigureAwait(false), "code"), Field(await missingRelayed.Content.ReadAsStringAsync(ct).ConfigureAwait(false), "code"), "same error code");

                    using HttpResponseMessage patched = await SendAsync(hub, HttpMethod.Patch, "/endpoints/" + id, "{\"model\":\"relayed-model\"}", null, ct, true).ConfigureAwait(false);
                    MuxAssert.AreEqual(200, (int)patched.StatusCode, "a relayed write is applied like a local one");
                    MuxAssert.AreEqual("relayed-model", SettingsLoader.LoadEndpoints().Single(e => e.Id == id).Model, "stored");
                }),

                Hub("HealthAdvertisesFeatures", "Anonymous health reports API version 3 and every feature the server offers", async (EndpointTestHub hub, CancellationToken ct) =>
                {
                    await hub.SendAsync(HttpMethod.Get, "/health", null, ct).ConfigureAwait(false);
                    using HttpClient anonymous = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                    string body = await anonymous.GetStringAsync(hub.ApiRoot + "/health", ct).ConfigureAwait(false);
                    using JsonDocument doc = JsonDocument.Parse(body);
                    MuxAssert.AreEqual(3, doc.RootElement.GetProperty("apiVersion").GetInt32(), "API version");
                    List<string> features = doc.RootElement.GetProperty("features").EnumerateArray().Select(f => f.GetString() ?? String.Empty).ToList();
                    foreach (string feature in ServerFeatures.All) MuxAssert.IsTrue(features.Contains(feature), "advertises " + feature);
                    MuxAssert.AreEqual(ServerFeatures.All.Count, features.Count, "no feature it does not offer");
                })
            });
        }

        private static string Body(string name)
        {
            return "{\"name\":\"" + name + "\",\"adapterType\":\"openai\",\"baseUrl\":\"http://127.0.0.1:9/v1\",\"model\":\"m\",\"apiKey\":\"" + Secret + "\",\"headers\":[{\"key\":\"X-Org\",\"value\":\"" + HeaderSecret + "\"}]}";
        }

        private static string Field(string json, string name)
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            return doc.RootElement.GetProperty(name).GetString() ?? String.Empty;
        }

        private static async Task<HttpResponseMessage> SendAsync(EndpointTestHub hub, HttpMethod method, string path, string? json, string? ifMatch, CancellationToken ct, bool relayed = false)
        {
            HttpRequestMessage request = new HttpRequestMessage(method, hub.ApiRoot + path);
            if (json != null) request.Content = new StringContent(json, Encoding.UTF8, "application/json");
            if (ifMatch != null) request.Headers.TryAddWithoutValidation("If-Match", "\"" + ifMatch + "\"");
            if (relayed) request.Headers.Add(TunnelProtocol.RelayHeader, TunnelProtocol.RelayHeaderValue);
            return await hub.SendRawAsync(request, ct).ConfigureAwait(false);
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
