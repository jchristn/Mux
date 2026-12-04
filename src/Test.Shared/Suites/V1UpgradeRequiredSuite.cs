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

    /// <summary>
    /// The 2.x paths after the move to <c>/v3.0</c> (ENDPOINT_SYNC_PLAN.md D27 and section 12.2): every <c>/v1.0</c>
    /// path, with or without a key and whatever the method, answers <c>426</c> in the 2.x error shape
    /// (<c>{"Error":"ClientUpgradeRequired","Message":...}</c>) so a 2.x client shows an upgrade message.
    /// </summary>
    public static class V1UpgradeRequiredSuite
    {
        private const string SuiteId = "V1UpgradeRequired";

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(SuiteId, "v1.0 paths answer 426", new List<TestCaseDescriptor>
            {
                new TestCaseDescriptor(SuiteId, "EveryV1PathAnswers426", "Every route moved from /v1.0 answers 426 ClientUpgradeRequired in the 2.x shape, with and without a key", async (CancellationToken ct) =>
                {
                    using EndpointTestHub hub = new EndpointTestHub();
                    await hub.SendAsync(HttpMethod.Get, "/health", null, ct).ConfigureAwait(false);
                    List<string> paths = hub.Server.Operations.All
                        .Where(r => r.Path.StartsWith("/v3.0/", StringComparison.Ordinal))
                        .Select(r => r.Method + " /v1.0/" + Regex.Replace(r.Path.Substring("/v3.0/".Length), "\\{[^}]+\\}", "x"))
                        .ToList();
                    paths.Add("GET /v1.0/api/endpoints/detail");
                    paths.Add("PUT /v1.0/api/endpoints");
                    paths.Add("POST /v1.0/api/chat/approve");
                    paths.Add("GET /v1.0/ws");
                    List<string> failures = new List<string>();
                    using HttpClient anonymous = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                    using HttpClient keyed = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                    keyed.DefaultRequestHeaders.Add("Authorization", "Bearer " + hub.ApiKey);
                    foreach (string entry in paths)
                    {
                        string method = entry.Substring(0, entry.IndexOf(' ', StringComparison.Ordinal));
                        string path = entry.Substring(method.Length + 1);
                        foreach (HttpClient http in new[] { anonymous, keyed })
                        {
                            using HttpRequestMessage request = new HttpRequestMessage(new HttpMethod(method), hub.BaseUrl + path);
                            if (method == "POST" || method == "PUT" || method == "PATCH") request.Content = new StringContent("{}", Encoding.UTF8, "application/json");
                            using HttpResponseMessage response = await http.SendAsync(request, ct).ConfigureAwait(false);
                            string body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                            if ((int)response.StatusCode != 426 || !IsLegacyUpgrade(body))
                            {
                                failures.Add(entry + (ReferenceEquals(http, keyed) ? " (keyed)" : " (anonymous)") + " -> " + (int)response.StatusCode + " " + body);
                            }
                        }
                    }

                    MuxAssert.AreEqual(0, failures.Count, "v1.0 paths not answering 426: " + String.Join("; ", failures.Take(10)));
                }),

                new TestCaseDescriptor(SuiteId, "MessageNamesTheUpgrade", "The 426 message tells a 2.x user to upgrade the client", async (CancellationToken ct) =>
                {
                    using EndpointTestHub hub = new EndpointTestHub();
                    await hub.SendAsync(HttpMethod.Get, "/health", null, ct).ConfigureAwait(false);
                    using HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                    using HttpResponseMessage response = await http.GetAsync(hub.BaseUrl + "/v1.0/api/health", ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(426, (int)response.StatusCode, "426");
                    MuxAssert.Contains("json", response.Content.Headers.ContentType?.MediaType ?? String.Empty, "JSON body");
                    string body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                    using JsonDocument doc = JsonDocument.Parse(body);
                    MuxAssert.Contains("update the client", (doc.RootElement.GetProperty("Message").GetString() ?? String.Empty).ToLowerInvariant(), "the message asks for a client update");
                    MuxAssert.IsFalse(doc.RootElement.TryGetProperty("code", out JsonElement _), "the 2.x shape, not the v3 ErrorResponse");
                    MuxAssert.AreEqual(200, (int)(await http.GetAsync(hub.ApiRoot + "/health", ct).ConfigureAwait(false)).StatusCode, "the v3 path still answers");
                })
            });
        }

        private static bool IsLegacyUpgrade(string body)
        {
            try
            {
                using JsonDocument doc = JsonDocument.Parse(body);
                return doc.RootElement.TryGetProperty("Error", out JsonElement error)
                    && error.GetString() == "ClientUpgradeRequired"
                    && doc.RootElement.TryGetProperty("Message", out JsonElement _);
            }
            catch (JsonException)
            {
                return false;
            }
        }
    }
}
