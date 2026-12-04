namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Net.Http;
    using System.Reflection;
    using System.Text;
    using System.Text.Json;
    using System.Text.Json.Serialization.Metadata;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Models;
    using Mux.Server;
    using Mux.Server.Http;
    using Test.Shared.Support;
    using Touchstone.Core;

    /// <summary>
    /// Server fixes found while moving the React dashboard onto <c>@mux/sdk</c> (ENDPOINT_SYNC_PLAN.md task P4.1): an
    /// endpoint created as the default answers with itself, an endpoint created without token limits gets the
    /// documented defaults, a search provider replace keeps its default flag, a keybinding write refuses a chord the
    /// keybinding parser rejects, the usage routes refuse an unknown <c>range</c>, and every OpenAPI schema lists every
    /// field its type sends.
    /// </summary>
    public static class RestDashboardFixesSuite
    {
        private const string SuiteId = "RestDashboardFixes";

        // The schema name each wire type is published under, where it differs from the type name.
        private static readonly Dictionary<string, Type> _Renamed = new Dictionary<string, Type>(StringComparer.Ordinal)
        {
            ["UsageEvent"] = typeof(Mux.Core.Telemetry.UsageEventRow)
        };

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(SuiteId, "REST fixes for the dashboard", new List<TestCaseDescriptor>
            {
                Hub("CreateDefaultEndpointAnswersItself", "POST /endpoints with isDefault true answers with the created endpoint, not the one it demoted", async (EndpointTestHub hub, CancellationToken ct) =>
                {
                    await hub.SendAsync(HttpMethod.Post, "/endpoints", "{\"name\":\"first\",\"adapterType\":\"ollama\",\"baseUrl\":\"http://127.0.0.1:11434\",\"model\":\"a\",\"isDefault\":true}", ct).ConfigureAwait(false);
                    string body = await hub.SendAsync(HttpMethod.Post, "/endpoints", "{\"name\":\"second\",\"adapterType\":\"ollama\",\"baseUrl\":\"http://127.0.0.1:11434\",\"model\":\"b\",\"isDefault\":true}", ct).ConfigureAwait(false);
                    using JsonDocument doc = JsonDocument.Parse(body);
                    MuxAssert.AreEqual("second", doc.RootElement.GetProperty("name").GetString(), "the reply is the created endpoint: " + body);
                    MuxAssert.IsTrue(doc.RootElement.GetProperty("isDefault").GetBoolean(), "and it is the default");
                    using JsonDocument first = JsonDocument.Parse(await hub.SendAsync(HttpMethod.Get, "/endpoints/first", null, ct).ConfigureAwait(false));
                    MuxAssert.IsFalse(first.RootElement.GetProperty("isDefault").GetBoolean(), "the earlier default was demoted");
                }),

                Hub("CreateEndpointDefaultsTokenLimits", "An endpoint created without maxTokens, contextWindow, temperature, or timeoutMs gets the documented defaults", async (EndpointTestHub hub, CancellationToken ct) =>
                {
                    string body = await hub.SendAsync(HttpMethod.Post, "/endpoints", "{\"name\":\"bare\",\"adapterType\":\"ollama\",\"baseUrl\":\"http://127.0.0.1:11434\",\"model\":\"m\"}", ct).ConfigureAwait(false);
                    using JsonDocument doc = JsonDocument.Parse(body);
                    EndpointConfig defaults = new EndpointConfig();
                    MuxAssert.AreEqual(defaults.MaxTokens, doc.RootElement.GetProperty("maxTokens").GetInt32(), "maxTokens default: " + body);
                    MuxAssert.AreEqual(defaults.ContextWindow, doc.RootElement.GetProperty("contextWindow").GetInt32(), "contextWindow default");
                    MuxAssert.IsTrue(doc.RootElement.GetProperty("contextWindow").GetInt32() > doc.RootElement.GetProperty("maxTokens").GetInt32(), "the window leaves room for input");
                    MuxAssert.AreEqual(defaults.TimeoutMs, doc.RootElement.GetProperty("timeoutMs").GetInt32(), "timeoutMs default");
                    MuxAssert.AreEqual(defaults.Temperature, doc.RootElement.GetProperty("temperature").GetDouble(), "temperature default");

                    string set = await hub.SendAsync(HttpMethod.Post, "/endpoints", "{\"name\":\"set\",\"adapterType\":\"ollama\",\"baseUrl\":\"http://127.0.0.1:11434\",\"model\":\"m\",\"maxTokens\":2048,\"contextWindow\":65536,\"temperature\":0}", ct).ConfigureAwait(false);
                    using JsonDocument given = JsonDocument.Parse(set);
                    MuxAssert.AreEqual(2048, given.RootElement.GetProperty("maxTokens").GetInt32(), "an explicit maxTokens is kept");
                    MuxAssert.AreEqual(65536, given.RootElement.GetProperty("contextWindow").GetInt32(), "an explicit contextWindow is kept");
                    MuxAssert.AreEqual(0.0, given.RootElement.GetProperty("temperature").GetDouble(), "an explicit temperature of 0 is kept");
                }),

                Hub("SearchProviderReplaceKeepsDefault", "PUT /search/providers/{id} without isDefault keeps the provider the default", async (EndpointTestHub hub, CancellationToken ct) =>
                {
                    await hub.SendAsync(HttpMethod.Post, "/search/providers", "{\"name\":\"first\",\"providerType\":\"you\",\"apiKey\":\"k\",\"enabled\":true}", ct).ConfigureAwait(false);
                    string created = await hub.SendAsync(HttpMethod.Post, "/search/providers", "{\"name\":\"tav\",\"providerType\":\"tavily\",\"apiKey\":\"k\",\"enabled\":true}", ct).ConfigureAwait(false);
                    string id;
                    using (JsonDocument doc = JsonDocument.Parse(created)) id = doc.RootElement.GetProperty("id").GetString() ?? string.Empty;
                    await hub.SendAsync(HttpMethod.Post, "/search/providers/" + id + "/default", null, ct).ConfigureAwait(false);
                    string replaced = await hub.SendAsync(HttpMethod.Put, "/search/providers/" + id, "{\"name\":\"tav\",\"providerType\":\"tavily\",\"enabled\":true,\"timeoutMs\":9000}", ct).ConfigureAwait(false);
                    using (JsonDocument doc = JsonDocument.Parse(replaced))
                    {
                        MuxAssert.IsTrue(doc.RootElement.GetProperty("isDefault").GetBoolean(), "still the default: " + replaced);
                        MuxAssert.AreEqual(9000, doc.RootElement.GetProperty("timeoutMs").GetInt32(), "the replace applied");
                    }

                    using JsonDocument read = JsonDocument.Parse(await hub.SendAsync(HttpMethod.Get, "/search/providers/" + id, null, ct).ConfigureAwait(false));
                    MuxAssert.IsTrue(read.RootElement.GetProperty("isDefault").GetBoolean(), "the stored record is still the default");
                }),

                Hub("KeybindingRejectsBadChord", "PUT /keybindings/{commandId} refuses a chord the keybinding parser rejects with a chord field error", async (EndpointTestHub hub, CancellationToken ct) =>
                {
                    using HttpRequestMessage bad = new HttpRequestMessage(HttpMethod.Put, hub.ApiRoot + "/keybindings/mux.quit") { Content = new StringContent("{\"chord\":\"ctrl+nosuchkey\"}", Encoding.UTF8, "application/json") };
                    using HttpResponseMessage refused = await hub.SendRawAsync(bad, ct).ConfigureAwait(false);
                    string body = await refused.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(400, (int)refused.StatusCode, "refused: " + body);
                    using (JsonDocument doc = JsonDocument.Parse(body))
                    {
                        MuxAssert.AreEqual("BadRequest", doc.RootElement.GetProperty("code").GetString(), "the code other field errors use");
                        MuxAssert.AreEqual("chord", doc.RootElement.GetProperty("field").GetString(), "the field is named");
                        MuxAssert.AreEqual("chord", doc.RootElement.GetProperty("errors")[0].GetProperty("field").GetString(), "and listed as a field error");
                    }

                    string listed = await hub.SendAsync(HttpMethod.Get, "/keybindings", null, ct).ConfigureAwait(false);
                    MuxAssert.IsFalse(listed.Contains("nosuchkey", StringComparison.Ordinal), "nothing was stored");
                    string ok = await hub.SendAsync(HttpMethod.Put, "/keybindings/mux.quit", "{\"chord\":\"ctrl+shift+q\"}", ct).ConfigureAwait(false);
                    using (JsonDocument stored = JsonDocument.Parse(ok)) MuxAssert.AreEqual("ctrl+shift+q", stored.RootElement.GetProperty("chord").GetString(), "a valid chord is stored");
                    await hub.SendAsync(HttpMethod.Put, "/keybindings/mux.quit", "{\"chord\":\"\"}", ct).ConfigureAwait(false);
                }),

                Hub("UsageRejectsUnknownRange", "The usage routes answer an unknown range with 400 and a range field error", async (EndpointTestHub hub, CancellationToken ct) =>
                {
                    foreach (string path in new[] { "/usage/summary", "/usage/timeseries", "/usage/timeseries/split", "/usage/heatmap", "/usage/errors", "/usage/breakdown", "/usage/events" })
                    {
                        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, hub.ApiRoot + path + "?range=bogus");
                        using HttpResponseMessage response = await hub.SendRawAsync(request, ct).ConfigureAwait(false);
                        string body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(400, (int)response.StatusCode, path + " refuses range=bogus: " + body);
                        using JsonDocument doc = JsonDocument.Parse(body);
                        MuxAssert.AreEqual("range", doc.RootElement.GetProperty("field").GetString(), path + " names the field");
                        MuxAssert.AreEqual("range", doc.RootElement.GetProperty("errors")[0].GetProperty("field").GetString(), path + " lists the field error");
                    }

                    await hub.SendAsync(HttpMethod.Get, "/usage/summary?range=WEEK", null, ct).ConfigureAwait(false);
                }),

                Hub("SchemasListEveryField", "Every OpenAPI component schema with a matching server type lists every JSON field that type sends", async (EndpointTestHub hub, CancellationToken ct) =>
                {
                    await hub.SendAsync(HttpMethod.Get, "/health", null, ct).ConfigureAwait(false);
                    using HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
                    using JsonDocument openApi = JsonDocument.Parse(await http.GetStringAsync(hub.BaseUrl + "/openapi.json", ct).ConfigureAwait(false));
                    JsonElement schemas = openApi.RootElement.GetProperty("components").GetProperty("schemas");
                    Dictionary<string, Type> types = WireTypes();
                    List<string> gaps = new List<string>();
                    int compared = 0;
                    foreach (JsonProperty schema in schemas.EnumerateObject())
                    {
                        if (!types.TryGetValue(schema.Name, out Type? type)) continue;
                        if (!schema.Value.TryGetProperty("properties", out JsonElement properties)) continue;
                        compared++;
                        HashSet<string> documented = new HashSet<string>(properties.EnumerateObject().Select(p => p.Name), StringComparer.Ordinal);
                        JsonTypeInfo info = ServerJson.Options.GetTypeInfo(type);
                        foreach (JsonPropertyInfo property in info.Properties)
                        {
                            if (property.Get == null) continue;
                            if (!documented.Contains(property.Name)) gaps.Add(schema.Name + "." + property.Name);
                        }
                    }

                    MuxAssert.IsTrue(compared > 50, "schemas compared: " + compared);
                    MuxAssert.AreEqual(0, gaps.Count, "fields missing from their schema: " + String.Join(", ", gaps));
                }),

                Hub("QueryParametersTyped", "Boolean query parameters are declared boolean, and GET /runs and the paged usage routes declare their paging", async (EndpointTestHub hub, CancellationToken ct) =>
                {
                    await hub.SendAsync(HttpMethod.Get, "/health", null, ct).ConfigureAwait(false);
                    using HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
                    using JsonDocument openApi = JsonDocument.Parse(await http.GetStringAsync(hub.BaseUrl + "/openapi.json", ct).ConfigureAwait(false));
                    HashSet<string> booleans = new HashSet<string>(StringComparer.Ordinal) { "enabled", "force", "keepBranch", "overridden", "running", "success", "isDefault", "failed" };
                    List<string> wrong = new List<string>();
                    Dictionary<string, List<string>> paged = new Dictionary<string, List<string>>(StringComparer.Ordinal)
                    {
                        ["/v3.0/api/runs"] = new List<string>(),
                        ["/v3.0/api/usage/timeseries"] = new List<string>(),
                        ["/v3.0/api/usage/timeseries/split"] = new List<string>(),
                        ["/v3.0/api/usage/errors"] = new List<string>(),
                        ["/v3.0/api/usage/breakdown"] = new List<string>()
                    };
                    foreach (JsonProperty path in openApi.RootElement.GetProperty("paths").EnumerateObject())
                    {
                        foreach (JsonProperty operation in path.Value.EnumerateObject())
                        {
                            if (!operation.Value.TryGetProperty("parameters", out JsonElement parameters)) continue;
                            foreach (JsonElement parameter in parameters.EnumerateArray())
                            {
                                if (parameter.GetProperty("in").GetString() != "query") continue;
                                string name = parameter.GetProperty("name").GetString() ?? string.Empty;
                                if (operation.Name == "get" && paged.TryGetValue(path.Name, out List<string>? names)) names.Add(name);
                                if (!booleans.Contains(name)) continue;
                                string type = parameter.GetProperty("schema").GetProperty("type").GetString() ?? string.Empty;
                                if (type != "boolean") wrong.Add(operation.Name.ToUpperInvariant() + " " + path.Name + " " + name + " is " + type);
                            }
                        }
                    }

                    MuxAssert.AreEqual(0, wrong.Count, "boolean query parameters: " + String.Join("; ", wrong));
                    foreach (KeyValuePair<string, List<string>> route in paged)
                    {
                        MuxAssert.IsTrue(route.Value.Contains("pageNumber") && route.Value.Contains("pageSize"), "GET " + route.Key + " declares pageNumber and pageSize: " + String.Join(", ", route.Value));
                    }
                })
            });
        }

        private static Dictionary<string, Type> WireTypes()
        {
            Dictionary<string, Type> types = new Dictionary<string, Type>(StringComparer.Ordinal);
            foreach (Assembly assembly in new[] { typeof(MuxServer).Assembly, typeof(EndpointConfig).Assembly })
            {
                foreach (Type type in assembly.GetExportedTypes())
                {
                    if (!type.IsClass || type.IsAbstract || type.IsGenericTypeDefinition || type.GetConstructor(Type.EmptyTypes) == null) continue;
                    if (types.ContainsKey(type.Name))
                    {
                        // Prefer the server's wire model when a core type shares its name.
                        if (type.Namespace != null && type.Namespace.StartsWith("Mux.Server", StringComparison.Ordinal)) types[type.Name] = type;
                        continue;
                    }

                    types[type.Name] = type;
                }
            }

            foreach (KeyValuePair<string, Type> pair in _Renamed) types[pair.Key] = pair.Value;
            return types;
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
