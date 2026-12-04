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
    /// Per-route contract cases generated from the server's <c>/v3.0</c> route table and its served OpenAPI document
    /// (ENDPOINT_SYNC_PLAN.md task P5.3). For every operation: a valid authenticated call answers a documented 2xx
    /// status whose body matches the documented schema (strictly, see <see cref="OpenApiSchemaValidator"/>); a
    /// malformed body answers a documented 400 <c>ErrorResponse</c>; an unknown or malformed path id answers a
    /// documented 404 (400 for a typed id) <c>ErrorResponse</c>. The inputs come from
    /// <see cref="RouteContractFixtures"/>, and a route without a fixture or an exclusion fails the suite.
    /// </summary>
    public static class RestRouteContractSuite
    {
        private const string SuiteId = "RestRouteContract";
        private static readonly Regex _Parameter = new Regex("\\{([^}]+)\\}", RegexOptions.Compiled);

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(SuiteId, "REST route contract", new List<TestCaseDescriptor>
            {
                Case("RouteTableMatchesDocument", "The route table and the OpenAPI document list the same operations, each with a fixture or an exclusion, and no fixture or exclusion is stale", CoverageAsync),
                Case("ValidCallsMatchSchemas", "Every operation's valid call answers a documented 2xx status with a body matching its schema", ValidCallsAsync),
                Case("MalformedBodiesAnswer400", "Every operation that takes a body answers malformed JSON with a documented 400 ErrorResponse", MalformedBodiesAsync),
                Case("UnknownIdsAnswer404", "Every operation with a path id answers an unknown id with a documented 404 ErrorResponse", UnknownIdsAsync),
                Case("MalformedIdsAnswerErrors", "Every operation with a path id answers a malformed id with a documented 4xx ErrorResponse, 400 for a typed id", MalformedIdsAsync)
            });
        }

        #region Cases

        private static Task CoverageAsync(RouteContractContext c, JsonElement document, OpenApiSchemaValidator validator, CancellationToken ct)
        {
            Dictionary<string, Func<RouteContractContext, CancellationToken, Task<RouteContractCall>>> fixtures = RouteContractFixtures.Create();
            List<RouteDescriptor> routes = Routes(c);
            List<string> errors = new List<string>();
            HashSet<string> documented = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonProperty path in document.GetProperty("paths").EnumerateObject())
            {
                if (!path.Name.StartsWith("/v3.0/", StringComparison.Ordinal)) continue;
                foreach (JsonProperty operation in path.Value.EnumerateObject()) documented.Add(operation.Name.ToUpperInvariant() + " " + path.Name + " " + operation.Value.GetProperty("operationId").GetString());
            }

            HashSet<string> registered = new HashSet<string>(routes.Select(r => r.Method + " " + r.Path + " " + r.OperationId), StringComparer.Ordinal);
            foreach (string missing in registered.Except(documented)) errors.Add("route not in the OpenAPI document: " + missing);
            foreach (string missing in documented.Except(registered)) errors.Add("documented operation not in the route table: " + missing);

            HashSet<string> ids = new HashSet<string>(routes.Select(r => r.OperationId), StringComparer.Ordinal);
            foreach (string stale in fixtures.Keys.Where(k => !ids.Contains(k))) errors.Add("fixture names no operation in the route table: " + stale);
            foreach (string stale in RouteContractFixtures.Excluded.Keys.Where(k => !ids.Contains(k))) errors.Add("exclusion names no operation in the route table: " + stale);
            foreach (RouteDescriptor route in routes)
            {
                JsonElement operation = Operation(document, route);
                bool needsInput = _Parameter.IsMatch(route.Path) || operation.TryGetProperty("requestBody", out JsonElement _) || HasQuery(operation, "workingDirectory");
                bool covered = fixtures.ContainsKey(route.OperationId) || RouteContractFixtures.Excluded.ContainsKey(route.OperationId);
                if (needsInput && !covered) errors.Add(route.OperationId + " (" + route.Method + " " + route.Path + ") takes a path id, a body, or a working directory but has no fixture in RouteContractFixtures and no exclusion");
                if (operation.TryGetProperty("requestBody", out JsonElement _) && !Responses(operation).ContainsKey("400")) errors.Add(route.OperationId + " takes a body but documents no 400");
                if (route.Authenticated && !Responses(operation).ContainsKey("401")) errors.Add(route.OperationId + " is authenticated but documents no 401");
                foreach (Match match in _Parameter.Matches(route.Path))
                {
                    bool described = operation.TryGetProperty("parameters", out JsonElement parameters) && parameters.EnumerateArray().Any(p => p.GetProperty("in").GetString() == "path" && p.GetProperty("name").GetString() == match.Groups[1].Value);
                    if (!described) errors.Add(route.OperationId + " does not document its path parameter " + match.Groups[1].Value);
                }
            }

            MuxAssert.IsTrue(routes.Count > 100, "the route table is complete (" + routes.Count + " operations)");
            Fail(errors, routes.Count + " operations");
            return Task.CompletedTask;
        }

        private static async Task ValidCallsAsync(RouteContractContext c, JsonElement document, OpenApiSchemaValidator validator, CancellationToken ct)
        {
            Dictionary<string, Func<RouteContractContext, CancellationToken, Task<RouteContractCall>>> fixtures = RouteContractFixtures.Create();
            List<string> errors = new List<string>();
            int called = 0;
            foreach (RouteDescriptor route in Routes(c))
            {
                if (RouteContractFixtures.Excluded.ContainsKey(route.OperationId)) continue;
                JsonElement operation = Operation(document, route);
                try
                {
                    RouteContractCall call = await PrepareAsync(c, fixtures, route, ct).ConfigureAwait(false);
                    string url = Url(c, route.Path, call.PathValues, call.Query);
                    using HttpResponseMessage response = await SendAsync(c, route, url, call.Body, ct).ConfigureAwait(false);
                    string body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                    int status = (int)response.StatusCode;
                    called++;
                    if (status < 200 || status > 299) errors.Add(route.OperationId + ": a valid call answered " + status + ": " + Trim(body));
                    else Check(route, operation, validator, status, response, body, errors);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    errors.Add(route.OperationId + ": " + e.GetType().Name + ": " + e.Message);
                }
            }

            Fail(errors, called + " valid calls");
        }

        private static async Task MalformedBodiesAsync(RouteContractContext c, JsonElement document, OpenApiSchemaValidator validator, CancellationToken ct)
        {
            Dictionary<string, Func<RouteContractContext, CancellationToken, Task<RouteContractCall>>> fixtures = RouteContractFixtures.Create();
            List<string> errors = new List<string>();
            int called = 0;
            foreach (RouteDescriptor route in Routes(c))
            {
                JsonElement operation = Operation(document, route);
                if (!operation.TryGetProperty("requestBody", out JsonElement _)) continue;
                try
                {
                    RouteContractCall call = await PrepareAsync(c, fixtures, route, ct).ConfigureAwait(false);
                    foreach (string malformed in new string[] { "{ not json", "[1,2]" })
                    {
                        string url = Url(c, route.Path, call.PathValues, call.Query);
                        using HttpResponseMessage response = await SendAsync(c, route, url, malformed, ct).ConfigureAwait(false);
                        called++;
                        await ExpectErrorAsync(route, operation, validator, response, new int[] { 400 }, "the body " + malformed, errors, ct).ConfigureAwait(false);
                    }
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    errors.Add(route.OperationId + ": " + e.GetType().Name + ": " + e.Message);
                }
            }

            Fail(errors, called + " malformed bodies");
        }

        private static async Task UnknownIdsAsync(RouteContractContext c, JsonElement document, OpenApiSchemaValidator validator, CancellationToken ct)
        {
            Dictionary<string, Func<RouteContractContext, CancellationToken, Task<RouteContractCall>>> fixtures = RouteContractFixtures.Create();
            List<string> errors = new List<string>();
            int called = 0;
            foreach (RouteDescriptor route in Routes(c))
            {
                if (!_Parameter.IsMatch(route.Path)) continue;
                JsonElement operation = Operation(document, route);
                if (!Responses(operation).ContainsKey("404")) continue;
                try
                {
                    RouteContractCall call = await PrepareAsync(c, fixtures, route, ct).ConfigureAwait(false);
                    Dictionary<string, string> unknown = new Dictionary<string, string>(StringComparer.Ordinal);
                    foreach (Match match in _Parameter.Matches(route.Path)) unknown[match.Groups[1].Value] = IsInteger(operation, match.Groups[1].Value) ? "987654321" : "zz_unknown_" + Guid.NewGuid().ToString("N").Substring(0, 12);
                    using HttpResponseMessage response = await SendAsync(c, route, Url(c, route.Path, unknown, call.Query), call.Body, ct).ConfigureAwait(false);
                    called++;
                    await ExpectErrorAsync(route, operation, validator, response, new int[] { 404 }, "an unknown id", errors, ct).ConfigureAwait(false);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    errors.Add(route.OperationId + ": " + e.GetType().Name + ": " + e.Message);
                }
            }

            Fail(errors, called + " unknown ids");
        }

        private static async Task MalformedIdsAsync(RouteContractContext c, JsonElement document, OpenApiSchemaValidator validator, CancellationToken ct)
        {
            Dictionary<string, Func<RouteContractContext, CancellationToken, Task<RouteContractCall>>> fixtures = RouteContractFixtures.Create();
            List<string> errors = new List<string>();
            int called = 0;
            foreach (RouteDescriptor route in Routes(c))
            {
                if (!_Parameter.IsMatch(route.Path)) continue;
                JsonElement operation = Operation(document, route);
                if (!Responses(operation).ContainsKey("404")) continue;
                try
                {
                    RouteContractCall call = await PrepareAsync(c, fixtures, route, ct).ConfigureAwait(false);
                    foreach (Match match in _Parameter.Matches(route.Path))
                    {
                        string name = match.Groups[1].Value;
                        bool typed = IsInteger(operation, name);
                        foreach (string malformed in typed ? new string[] { "not-a-number", "1.5" } : new string[] { "bad id", "x\0y", "%" })
                        {
                            Dictionary<string, string> values = new Dictionary<string, string>(call.PathValues, StringComparer.Ordinal) { [name] = malformed };
                            using HttpResponseMessage response = await SendAsync(c, route, Url(c, route.Path, values, call.Query), call.Body, ct).ConfigureAwait(false);
                            called++;
                            await ExpectErrorAsync(route, operation, validator, response, typed ? new int[] { 400 } : new int[] { 400, 404 }, "the " + name + " '" + malformed.Replace("\0", "\\0", StringComparison.Ordinal) + "'", errors, ct).ConfigureAwait(false);
                        }
                    }
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    errors.Add(route.OperationId + ": " + e.GetType().Name + ": " + e.Message);
                }
            }

            Fail(errors, called + " malformed ids");
        }

        #endregion

        #region Helpers

        private static TestCaseDescriptor Case(string id, string name, Func<RouteContractContext, JsonElement, OpenApiSchemaValidator, CancellationToken, Task> body)
        {
            return new TestCaseDescriptor(SuiteId, id, name, async (CancellationToken ct) =>
            {
                using RouteContractContext context = new RouteContractContext();
                using JsonDocument document = await OpenApiAccuracySuite.LoadAsync(context.Hub, ct).ConfigureAwait(false);
                await body(context, document.RootElement, new OpenApiSchemaValidator(document.RootElement), ct).ConfigureAwait(false);
            });
        }

        private static List<RouteDescriptor> Routes(RouteContractContext c)
        {
            return c.Hub.Server.Operations.All.Where(r => r.Path.StartsWith("/v3.0/api/", StringComparison.Ordinal)).ToList();
        }

        private static JsonElement Operation(JsonElement document, RouteDescriptor route)
        {
            if (document.GetProperty("paths").TryGetProperty(route.Path, out JsonElement path) && path.TryGetProperty(route.Method.ToString().ToLowerInvariant(), out JsonElement operation)) return operation;
            throw new AssertionFailedException(route.Method + " " + route.Path + " is not in the OpenAPI document");
        }

        private static Dictionary<string, JsonElement> Responses(JsonElement operation)
        {
            Dictionary<string, JsonElement> responses = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            if (operation.TryGetProperty("responses", out JsonElement all)) foreach (JsonProperty response in all.EnumerateObject()) responses[response.Name] = response.Value;
            return responses;
        }

        private static bool HasQuery(JsonElement operation, string name)
        {
            if (!operation.TryGetProperty("parameters", out JsonElement parameters)) return false;
            return parameters.EnumerateArray().Any(p => p.GetProperty("in").GetString() == "query" && p.GetProperty("name").GetString() == name);
        }

        private static bool IsInteger(JsonElement operation, string name)
        {
            if (!operation.TryGetProperty("parameters", out JsonElement parameters)) return false;
            foreach (JsonElement parameter in parameters.EnumerateArray())
            {
                if (parameter.GetProperty("in").GetString() != "path" || parameter.GetProperty("name").GetString() != name) continue;
                return parameter.TryGetProperty("schema", out JsonElement schema) && schema.TryGetProperty("type", out JsonElement type) && type.GetString() == "integer";
            }

            return false;
        }

        private static async Task<RouteContractCall> PrepareAsync(RouteContractContext c, Dictionary<string, Func<RouteContractContext, CancellationToken, Task<RouteContractCall>>> fixtures, RouteDescriptor route, CancellationToken ct)
        {
            if (fixtures.TryGetValue(route.OperationId, out Func<RouteContractContext, CancellationToken, Task<RouteContractCall>>? fixture) && !RouteContractFixtures.Excluded.ContainsKey(route.OperationId))
            {
                return await fixture(c, ct).ConfigureAwait(false);
            }

            RouteContractCall placeholder = new RouteContractCall();
            foreach (Match match in _Parameter.Matches(route.Path)) placeholder.Path(match.Groups[1].Value, "x");
            return placeholder;
        }

        private static string Url(RouteContractContext c, string template, Dictionary<string, string> values, string? query)
        {
            string path = _Parameter.Replace(template, m => Uri.EscapeDataString(values.TryGetValue(m.Groups[1].Value, out string? value) ? value : "x"));
            return c.Hub.BaseUrl + path + (String.IsNullOrEmpty(query) ? String.Empty : "?" + query);
        }

        private static async Task<HttpResponseMessage> SendAsync(RouteContractContext c, RouteDescriptor route, string url, string? body, CancellationToken ct)
        {
            using HttpRequestMessage request = new HttpRequestMessage(new HttpMethod(route.Method.ToString()), url);
            if (body != null) request.Content = new StringContent(body, Encoding.UTF8, "application/json");
            return await c.Hub.SendRawAsync(request, ct).ConfigureAwait(false);
        }

        private static void Check(RouteDescriptor route, JsonElement operation, OpenApiSchemaValidator validator, int status, HttpResponseMessage response, string body, List<string> errors)
        {
            Dictionary<string, JsonElement> responses = Responses(operation);
            if (!responses.TryGetValue(status.ToString(System.Globalization.CultureInfo.InvariantCulture), out JsonElement documented))
            {
                errors.Add(route.OperationId + ": answered " + status + ", which it does not document (" + String.Join(", ", responses.Keys) + ")");
                return;
            }

            if (!documented.TryGetProperty("content", out JsonElement content))
            {
                if (body.Length > 0) errors.Add(route.OperationId + ": " + status + " documents no body but sent " + Trim(body));
                return;
            }

            string mediaType = response.Content.Headers.ContentType?.MediaType ?? String.Empty;
            if (!content.TryGetProperty("application/json", out JsonElement json) || !mediaType.Contains("json", StringComparison.OrdinalIgnoreCase))
            {
                if (!content.EnumerateObject().Any(m => String.Equals(m.Name, mediaType, StringComparison.OrdinalIgnoreCase))) errors.Add(route.OperationId + ": " + status + " sent " + mediaType + " but documents " + String.Join(", ", content.EnumerateObject().Select(m => m.Name)));
                return;
            }

            JsonDocument parsed;
            try
            {
                parsed = JsonDocument.Parse(body);
            }
            catch (JsonException)
            {
                errors.Add(route.OperationId + ": " + status + " body is not JSON: " + Trim(body));
                return;
            }

            using (parsed)
            {
                foreach (string problem in validator.Validate(parsed.RootElement, json.GetProperty("schema"), "$")) errors.Add(route.OperationId + " " + status + ": " + problem);
            }
        }

        private static async Task ExpectErrorAsync(RouteDescriptor route, JsonElement operation, OpenApiSchemaValidator validator, HttpResponseMessage response, int[] statuses, string what, List<string> errors, CancellationToken ct)
        {
            string body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            int status = (int)response.StatusCode;
            if (!statuses.Contains(status))
            {
                errors.Add(route.OperationId + ": " + what + " answered " + status + ", expected " + String.Join(" or ", statuses) + ": " + Trim(body));
                return;
            }

            int before = errors.Count;
            Check(route, operation, validator, status, response, body, errors);
            if (errors.Count == before && !body.Contains("\"code\":", StringComparison.Ordinal)) errors.Add(route.OperationId + ": " + what + " answered " + status + " without an ErrorResponse: " + Trim(body));
        }

        private static string Trim(string body)
        {
            return body.Length > 300 ? body.Substring(0, 300) + "..." : body;
        }

        private static void Fail(List<string> errors, string summary)
        {
            MuxAssert.AreEqual(0, errors.Count, summary + ", " + errors.Count + " contract failures:\n" + String.Join("\n", errors));
        }

        #endregion
    }
}
