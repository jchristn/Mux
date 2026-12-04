namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Net.Http;
    using System.Text.Json;
    using System.Text.RegularExpressions;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Server.Http;
    using Mux.Server.Security;
    using Test.Shared.Support;
    using Touchstone.Core;

    /// <summary>
    /// Documentation parity (ENDPOINT_SYNC_PLAN.md P5.4): the server's route table, its OpenAPI document, the REST
    /// reference (docs/REST_API.md), and the Postman collection list the same operations (method plus path), and the
    /// shared Postman files carry no secrets and target 127.0.0.1.
    /// </summary>
    public static class DocsParitySuite
    {
        private const string SuiteId = "DocsParity";
        private const string RestApi = "docs/REST_API.md";
        private const string Postman = "assets/postman/mux.postman_collection.json";
        private const string PostmanEnvironment = "assets/postman/mux.postman_environment.json";
        private const string MigrationGuide = "docs/MIGRATING_TO_3.0.md";

        private static readonly Regex _Heading = new Regex(@"^#{3,4} `(?<method>[A-Z]+) (?<path>/[^`\s]*)`\s*$", RegexOptions.Compiled | RegexOptions.Multiline | RegexOptions.CultureInvariant);
        private static readonly Regex _PathParameter = new Regex(@"\{[A-Za-z0-9_]+\}", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex _PostmanVariable = new Regex(@"\{\{[A-Za-z0-9_]+\}\}", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly string[] _OpenApiMethods = new string[] { "get", "post", "put", "patch", "delete", "head", "options" };
        private static readonly string[] _SecretVariables = new string[] { "apiKey", "cloudPassword" };

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(SuiteId, "OpenAPI, REST_API.md, and Postman list the same operations", new List<TestCaseDescriptor>
            {
                new TestCaseDescriptor(SuiteId, "SameOperations", "Every OpenAPI operation has a REST_API.md heading and a Postman request, and neither lists anything else", async (CancellationToken ct) =>
                {
                    HashSet<string> openApi = await OpenApiOperationsAsync(ct).ConfigureAwait(false);
                    MuxAssert.IsTrue(openApi.Count >= 150, "the OpenAPI document lists every operation (" + openApi.Count + ")");
                    Compare(openApi, RestApiOperations(RepositoryRoot.ReadText(RestApi)), RestApi);
                    Compare(openApi, PostmanOperations(RepositoryRoot.ReadText(Postman)), Postman);
                }),

                new TestCaseDescriptor(SuiteId, "RouteTableMatchesOpenApi", "Every /v3.0/api route in the route table is an OpenAPI operation with the same operation id, and the reverse", async (CancellationToken ct) =>
                {
                    using EndpointTestHub hub = new EndpointTestHub();
                    await hub.SendAsync(HttpMethod.Get, "/health", null, ct).ConfigureAwait(false);
                    Dictionary<string, string> routes = new Dictionary<string, string>(StringComparer.Ordinal);
                    foreach (RouteDescriptor route in hub.Server.Operations.All.Where(r => r.Path.StartsWith("/v3.0/api/", StringComparison.Ordinal)))
                    {
                        routes[route.Method.ToString().ToUpperInvariant() + " " + Normalize(route.Path)] = route.OperationId;
                    }

                    Dictionary<string, string> documented = new Dictionary<string, string>(StringComparer.Ordinal);
                    using (HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) })
                    {
                        string json = await http.GetStringAsync(hub.BaseUrl + "/openapi.json", ct).ConfigureAwait(false);
                        foreach (KeyValuePair<string, string> operation in OpenApiOperationIds(json))
                        {
                            if (operation.Key.Split(' ')[1].StartsWith("/v3.0/api/", StringComparison.Ordinal)) documented[operation.Key] = operation.Value;
                        }
                    }

                    Compare(new HashSet<string>(routes.Keys, StringComparer.Ordinal), new HashSet<string>(documented.Keys, StringComparer.Ordinal), "the OpenAPI document");
                    List<string> mismatched = routes.Where(r => !String.Equals(r.Value, documented[r.Key], StringComparison.Ordinal)).Select(r => r.Key + " (" + r.Value + " vs " + documented[r.Key] + ")").ToList();
                    MuxAssert.AreEqual(0, mismatched.Count, "operation ids differ between the route table and OpenAPI: " + String.Join(", ", mismatched));
                }),

                new TestCaseDescriptor(SuiteId, "HeadingsUnique", "Each REST_API.md operation heading appears once", (CancellationToken ct) =>
                {
                    List<string> headings = _Heading.Matches(RepositoryRoot.ReadText(RestApi)).Select(m => m.Groups["method"].Value + " " + m.Groups["path"].Value).ToList();
                    List<string> repeated = headings.GroupBy(h => h, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
                    MuxAssert.AreEqual(0, repeated.Count, "headings listed more than once: " + String.Join(", ", repeated));
                    return Task.CompletedTask;
                }),

                new TestCaseDescriptor(SuiteId, "PostmanShareable", "The Postman collection and environment target 127.0.0.1 through {{baseUrl}} and carry no secrets", (CancellationToken ct) =>
                {
                    string text = RepositoryRoot.ReadText(Postman);
                    MuxAssert.IsFalse(text.Contains("localhost", StringComparison.OrdinalIgnoreCase), "no localhost in the collection"); // check-source: allow-localhost
                    using (JsonDocument doc = JsonDocument.Parse(text))
                    {
                        Dictionary<string, string> variables = Variables(doc.RootElement.GetProperty("variable"), "value");
                        MuxAssert.IsTrue(variables.TryGetValue("baseUrl", out string? baseUrl) && baseUrl.StartsWith("http://127.0.0.1:", StringComparison.Ordinal), "the collection's baseUrl is a 127.0.0.1 origin: " + baseUrl);
                        foreach (string key in _SecretVariables)
                        {
                            MuxAssert.AreEqual(String.Empty, variables.TryGetValue(key, out string? secret) ? secret : String.Empty, key + " is empty in the shared collection");
                        }

                        List<string> urls = new List<string>();
                        CollectUrls(doc.RootElement.GetProperty("item"), urls);
                        List<string> outside = urls.Where(u => !u.StartsWith("{{baseUrl}}/", StringComparison.Ordinal)).ToList();
                        MuxAssert.AreEqual(0, outside.Count, "requests not under {{baseUrl}}: " + String.Join(", ", outside));
                    }

                    string environment = RepositoryRoot.ReadText(PostmanEnvironment);
                    MuxAssert.IsFalse(environment.Contains("localhost", StringComparison.OrdinalIgnoreCase), "no localhost in the environment"); // check-source: allow-localhost
                    using (JsonDocument doc = JsonDocument.Parse(environment))
                    {
                        Dictionary<string, string> values = Variables(doc.RootElement.GetProperty("values"), "value");
                        MuxAssert.IsTrue(values.TryGetValue("baseUrl", out string? baseUrl) && baseUrl.StartsWith("http://127.0.0.1:", StringComparison.Ordinal), "the environment's baseUrl is a 127.0.0.1 origin: " + baseUrl);
                        foreach (string key in _SecretVariables)
                        {
                            MuxAssert.AreEqual(String.Empty, values.TryGetValue(key, out string? secret) ? secret : String.Empty, key + " is empty in the shared environment");
                        }
                    }

                    return Task.CompletedTask;
                }),

                new TestCaseDescriptor(SuiteId, "UpgradeMessageNamesGuide", "The 426 answer to /v1.0 points at the migration guide, and the guide exists", (CancellationToken ct) =>
                {
                    MuxAssert.Contains(MigrationGuide, LocalServerSecurity.LegacyMessage, "the 426 message names the migration guide");
                    MuxAssert.IsTrue(File.Exists(RepositoryRoot.Combine(MigrationGuide)), MigrationGuide + " exists");
                    MuxAssert.IsTrue(File.Exists(RepositoryRoot.Combine("MCP_API.md")), "MCP_API.md exists");
                    return Task.CompletedTask;
                })
            });
        }

        private static async Task<HashSet<string>> OpenApiOperationsAsync(CancellationToken ct)
        {
            using EndpointTestHub hub = new EndpointTestHub();
            using HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            string json = await http.GetStringAsync(hub.BaseUrl + "/openapi.json", ct).ConfigureAwait(false);
            return new HashSet<string>(OpenApiOperationIds(json).Keys, StringComparer.Ordinal);
        }

        private static Dictionary<string, string> OpenApiOperationIds(string json)
        {
            Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.Ordinal);
            using (JsonDocument doc = JsonDocument.Parse(json))
            {
                foreach (JsonProperty path in doc.RootElement.GetProperty("paths").EnumerateObject())
                {
                    foreach (JsonProperty operation in path.Value.EnumerateObject())
                    {
                        if (!_OpenApiMethods.Contains(operation.Name, StringComparer.OrdinalIgnoreCase)) continue;
                        string id = operation.Value.TryGetProperty("operationId", out JsonElement value) ? value.GetString() ?? String.Empty : String.Empty;
                        result[operation.Name.ToUpperInvariant() + " " + Normalize(path.Name)] = id;
                    }
                }
            }

            return result;
        }

        private static string Normalize(string path)
        {
            string withoutQuery = path.Split('?')[0];
            return _PathParameter.Replace(_PostmanVariable.Replace(withoutQuery, "{}"), "{}");
        }

        private static HashSet<string> RestApiOperations(string markdown)
        {
            HashSet<string> result = new HashSet<string>(StringComparer.Ordinal);
            foreach (Match match in _Heading.Matches(markdown))
            {
                result.Add(match.Groups["method"].Value + " " + Normalize(match.Groups["path"].Value));
            }

            return result;
        }

        private static HashSet<string> PostmanOperations(string json)
        {
            HashSet<string> result = new HashSet<string>(StringComparer.Ordinal);
            using (JsonDocument doc = JsonDocument.Parse(json))
            {
                CollectRequests(doc.RootElement.GetProperty("item"), result);
            }

            return result;
        }

        private static void CollectRequests(JsonElement items, HashSet<string> result)
        {
            foreach (JsonElement item in items.EnumerateArray())
            {
                if (item.TryGetProperty("item", out JsonElement children))
                {
                    CollectRequests(children, result);
                    continue;
                }

                JsonElement request = item.GetProperty("request");
                string method = request.GetProperty("method").GetString() ?? String.Empty;
                result.Add(method.ToUpperInvariant() + " " + Normalize(Url(request).Replace("{{baseUrl}}", String.Empty, StringComparison.Ordinal)));
            }
        }

        private static void CollectUrls(JsonElement items, List<string> urls)
        {
            foreach (JsonElement item in items.EnumerateArray())
            {
                if (item.TryGetProperty("item", out JsonElement children)) CollectUrls(children, urls);
                else urls.Add(Url(item.GetProperty("request")));
            }
        }

        private static string Url(JsonElement request)
        {
            JsonElement url = request.GetProperty("url");
            return url.ValueKind == JsonValueKind.String ? url.GetString() ?? String.Empty : url.GetProperty("raw").GetString() ?? String.Empty;
        }

        private static Dictionary<string, string> Variables(JsonElement array, string valueName)
        {
            Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (JsonElement variable in array.EnumerateArray())
            {
                string key = variable.GetProperty("key").GetString() ?? String.Empty;
                result[key] = variable.TryGetProperty(valueName, out JsonElement value) ? value.GetString() ?? String.Empty : String.Empty;
            }

            return result;
        }

        private static void Compare(HashSet<string> expected, HashSet<string> actual, string where)
        {
            List<string> missing = expected.Where(op => !actual.Contains(op)).OrderBy(op => op, StringComparer.Ordinal).ToList();
            List<string> extra = actual.Where(op => !expected.Contains(op)).OrderBy(op => op, StringComparer.Ordinal).ToList();
            MuxAssert.AreEqual(0, missing.Count, where + " is missing " + missing.Count + " operation(s): " + String.Join(", ", missing));
            MuxAssert.AreEqual(0, extra.Count, where + " lists " + extra.Count + " operation(s) the server does not have: " + String.Join(", ", extra));
        }
    }
}
