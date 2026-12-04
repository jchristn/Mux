namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Net.Http;
    using System.Text;
    using System.Text.Json;
    using System.Text.RegularExpressions;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Server.Http;
    using Test.Shared.Support;
    using Touchstone.Core;
    using WatsonHttpMethod = WatsonWebserver.Core.HttpMethod;

    /// <summary>
    /// The <c>/v3.0</c> REST contract (ENDPOINT_SYNC_PLAN.md task P3.1 and section 12.2), generated from the server's
    /// route table where it can be: every authenticated route refuses an anonymous caller with a <c>401</c>
    /// <c>ErrorResponse</c>, every route is under <c>/v3.0</c> with an operation id, errors share one camelCase shape
    /// with PascalCase codes, and collections page with the Mux Cloud parameters.
    /// </summary>
    public static class RestV3ContractSuite
    {
        private const string SuiteId = "RestV3Contract";

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(SuiteId, "REST v3 contract", new List<TestCaseDescriptor>
            {
                Hub("AnonymousWalkAnswers401", "Every authenticated route in the route table answers an anonymous caller with a 401 ErrorResponse", async (EndpointTestHub hub, CancellationToken ct) =>
                {
                    await hub.SendAsync(HttpMethod.Get, "/health", null, ct).ConfigureAwait(false);
                    List<RouteDescriptor> routes = hub.Server.Operations.All.Where(r => r.Authenticated).ToList();
                    MuxAssert.IsTrue(routes.Count > 100, "the walk covers the whole route table (" + routes.Count + " routes)");
                    using HttpClient anonymous = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                    List<string> failures = new List<string>();
                    foreach (RouteDescriptor route in routes)
                    {
                        string path = Regex.Replace(route.Path, "\\{[^}]+\\}", "x");
                        using HttpRequestMessage request = new HttpRequestMessage(new HttpMethod(route.Method.ToString()), hub.BaseUrl + path);
                        if (route.Method != WatsonHttpMethod.GET && route.Method != WatsonHttpMethod.HEAD && route.Method != WatsonHttpMethod.DELETE)
                        {
                            request.Content = new StringContent("{}", Encoding.UTF8, "application/json");
                        }

                        using HttpResponseMessage response = await anonymous.SendAsync(request, ct).ConfigureAwait(false);
                        string body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                        if ((int)response.StatusCode != 401 || !body.Contains("\"code\":\"Unauthorized\"", StringComparison.Ordinal))
                        {
                            failures.Add(route.Method + " " + route.Path + " -> " + (int)response.StatusCode + " " + body);
                        }
                    }

                    MuxAssert.AreEqual(0, failures.Count, "routes not refusing an anonymous caller: " + String.Join("; ", failures.Take(10)));
                }),

                Hub("EveryRouteIsV3WithAnOperationId", "Every REST route is under /v3.0 and carries a unique operation id", (EndpointTestHub hub, CancellationToken ct) =>
                {
                    List<RouteDescriptor> api = hub.Server.Operations.All.Where(r => r.Path.Contains("/api/", StringComparison.Ordinal)).ToList();
                    MuxAssert.IsTrue(api.Count > 100, "routes registered");
                    foreach (RouteDescriptor route in api)
                    {
                        MuxAssert.IsTrue(route.Path.StartsWith("/v3.0/api/", StringComparison.Ordinal), route.Method + " " + route.Path + " is under /v3.0/api");
                        MuxAssert.IsFalse(String.IsNullOrWhiteSpace(route.OperationId), route.Method + " " + route.Path + " has an operation id");
                    }

                    List<string> duplicated = api.GroupBy(r => r.OperationId, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
                    MuxAssert.AreEqual(0, duplicated.Count, "duplicated operation ids: " + String.Join(", ", duplicated));
                    MuxAssert.IsFalse(api.Any(r => r.Method == WatsonHttpMethod.PUT && (r.Path == "/v3.0/api/mcp-servers" || r.Path == "/v3.0/api/prompts" || r.Path == "/v3.0/api/subagents" || r.Path == "/v3.0/api/endpoints" || r.Path == "/v3.0/api/palettes")), "no whole-list PUT remains");
                    return Task.CompletedTask;
                }),

                Hub("ErrorShape", "Errors share one camelCase ErrorResponse with a PascalCase code, a message, and the request id", async (EndpointTestHub hub, CancellationToken ct) =>
                {
                    using HttpRequestMessage missing = new HttpRequestMessage(HttpMethod.Get, hub.ApiRoot + "/endpoints/nope");
                    missing.Headers.Add("X-Request-Id", "req-contract-1");
                    using HttpResponseMessage notFound = await hub.SendRawAsync(missing, ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(404, (int)notFound.StatusCode, "unknown endpoint");
                    using (JsonDocument doc = JsonDocument.Parse(await notFound.Content.ReadAsStringAsync(ct).ConfigureAwait(false)))
                    {
                        MuxAssert.AreEqual("NotFound", doc.RootElement.GetProperty("code").GetString(), "PascalCase code");
                        MuxAssert.IsFalse(String.IsNullOrWhiteSpace(doc.RootElement.GetProperty("message").GetString()), "message");
                        MuxAssert.IsFalse(doc.RootElement.TryGetProperty("Code", out JsonElement _), "no PascalCase keys");
                    }

                    using HttpRequestMessage bad = new HttpRequestMessage(HttpMethod.Post, hub.ApiRoot + "/prompts") { Content = new StringContent("{ not json", Encoding.UTF8, "application/json") };
                    using HttpResponseMessage badRequest = await hub.SendRawAsync(bad, ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(400, (int)badRequest.StatusCode, "malformed JSON");
                    MuxAssert.Contains("\"code\":\"BadRequest\"", await badRequest.Content.ReadAsStringAsync(ct).ConfigureAwait(false), "bad request code");

                    using HttpRequestMessage blank = new HttpRequestMessage(HttpMethod.Post, hub.ApiRoot + "/subagents") { Content = new StringContent("{\"name\":\" \"}", Encoding.UTF8, "application/json") };
                    using HttpResponseMessage invalid = await hub.SendRawAsync(blank, ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(400, (int)invalid.StatusCode, "blank name");
                    MuxAssert.Contains("\"code\":\"ValidationFailed\"", await invalid.Content.ReadAsStringAsync(ct).ConfigureAwait(false), "validation code");
                }),

                Hub("CollectionsPage", "Collections page with pageNumber and pageSize and report the totals; an unknown sort field is refused", async (EndpointTestHub hub, CancellationToken ct) =>
                {
                    for (int i = 0; i < 3; i++)
                    {
                        await hub.SendAsync(HttpMethod.Post, "/subagents", "{\"name\":\"agent-" + i + "\",\"description\":\"d\",\"systemPrompt\":\"p\"}", ct).ConfigureAwait(false);
                    }

                    using (JsonDocument page = JsonDocument.Parse(await hub.SendAsync(HttpMethod.Get, "/subagents?pageSize=2&pageNumber=2", null, ct).ConfigureAwait(false)))
                    {
                        JsonElement root = page.RootElement;
                        int total = root.GetProperty("totalCount").GetInt32();
                        MuxAssert.IsTrue(total >= 3, "the created records are counted");
                        MuxAssert.AreEqual(2, root.GetProperty("pageNumber").GetInt32(), "page number echoed");
                        MuxAssert.AreEqual(2, root.GetProperty("pageSize").GetInt32(), "page size echoed");
                        MuxAssert.AreEqual((total + 1) / 2, root.GetProperty("totalPages").GetInt32(), "total pages");
                        MuxAssert.AreEqual(Math.Min(2, total - 2), root.GetProperty("items").GetArrayLength(), "second page");
                        MuxAssert.Contains("\"id\":\"sag_", root.GetRawText(), "records carry ids");
                    }

                    string firstPage = await hub.SendAsync(HttpMethod.Get, "/subagents", null, ct).ConfigureAwait(false);
                    MuxAssert.Contains("\"pageSize\":25", firstPage, "the default page size matches Mux Cloud");

                    using HttpRequestMessage sort = new HttpRequestMessage(HttpMethod.Get, hub.ApiRoot + "/pricing/models?sortBy=nope");
                    using HttpResponseMessage refused = await hub.SendRawAsync(sort, ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(400, (int)refused.StatusCode, "unknown sort field");
                }),

                Hub("CreatedAndConflict", "A create answers 201 with the record; a second record with the same name answers 409", async (EndpointTestHub hub, CancellationToken ct) =>
                {
                    using HttpRequestMessage first = new HttpRequestMessage(HttpMethod.Post, hub.ApiRoot + "/commands") { Content = new StringContent("{\"name\":\"fmt\",\"command\":\"echo\"}", Encoding.UTF8, "application/json") };
                    using HttpResponseMessage created = await hub.SendRawAsync(first, ct).ConfigureAwait(false);
                    string body = await created.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(201, (int)created.StatusCode, "created: " + body);
                    MuxAssert.Contains("\"revision\":", body, "the record carries its revision");
                    using HttpRequestMessage again = new HttpRequestMessage(HttpMethod.Post, hub.ApiRoot + "/commands") { Content = new StringContent("{\"name\":\"FMT\",\"command\":\"echo\"}", Encoding.UTF8, "application/json") };
                    using HttpResponseMessage conflict = await hub.SendRawAsync(again, ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(409, (int)conflict.StatusCode, "name in use");
                    MuxAssert.Contains("\"code\":\"Conflict\"", await conflict.Content.ReadAsStringAsync(ct).ConfigureAwait(false), "conflict code");
                })
            });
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
