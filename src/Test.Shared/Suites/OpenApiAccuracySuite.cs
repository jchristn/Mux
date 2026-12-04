namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Net.Http;
    using System.Reflection;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Telemetry;
    using Mux.Server;
    using Test.Shared.Support;
    using Touchstone.Core;

    /// <summary>
    /// The served OpenAPI document describes the types the server serializes (ENDPOINT_SYNC_PLAN.md task P5.3): every
    /// component schema lists exactly its type's properties, marks the nullable ones <c>nullable</c>, and describes
    /// string-keyed maps with <c>additionalProperties</c>.
    /// </summary>
    public static class OpenApiAccuracySuite
    {
        private const string SuiteId = "OpenApiAccuracy";

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(SuiteId, "OpenAPI document accuracy", new List<TestCaseDescriptor>
            {
                Hub("SchemasMatchTypes", "Every component schema lists its type's properties with their nullability, maps, and arrays", async (EndpointTestHub hub, CancellationToken ct) =>
                {
                    using JsonDocument document = await LoadAsync(hub, ct).ConfigureAwait(false);
                    List<string> errors = OpenApiTypeComparer.Compare(document.RootElement, new Assembly[] { typeof(MuxServer).Assembly, typeof(UsageEvent).Assembly });
                    MuxAssert.AreEqual(0, errors.Count, errors.Count + " schema differences:\n" + String.Join("\n", errors));
                }),

                Hub("ValidatorIsStrict", "The contract validator refuses undocumented properties, absent or null non-nullable ones, and wrong map values", async (EndpointTestHub hub, CancellationToken ct) =>
                {
                    using JsonDocument document = await LoadAsync(hub, ct).ConfigureAwait(false);
                    OpenApiSchemaValidator validator = new OpenApiSchemaValidator(document.RootElement);
                    using JsonDocument reference = JsonDocument.Parse("{\"$ref\":\"#/components/schemas/PaletteDto\"}");
                    Dictionary<string, int> bodies = new Dictionary<string, int>(StringComparer.Ordinal)
                    {
                        ["{\"id\":\"p\",\"name\":\"P\",\"dark\":true,\"builtIn\":false,\"colors\":{\"accent\":\"#000000\"}}"] = 0,
                        ["{\"id\":\"p\",\"name\":\"P\",\"dark\":true,\"builtIn\":false,\"colors\":{},\"extra\":1}"] = 1,
                        ["{\"id\":\"p\",\"dark\":true,\"builtIn\":false,\"colors\":{}}"] = 1,
                        ["{\"id\":\"p\",\"name\":null,\"dark\":true,\"builtIn\":false,\"colors\":{}}"] = 1,
                        ["{\"id\":\"p\",\"name\":\"P\",\"dark\":\"yes\",\"builtIn\":false,\"colors\":{\"accent\":7}}"] = 2
                    };
                    foreach (KeyValuePair<string, int> body in bodies)
                    {
                        using JsonDocument value = JsonDocument.Parse(body.Key);
                        List<string> errors = validator.Validate(value.RootElement, reference.RootElement, "$");
                        MuxAssert.AreEqual(body.Value, errors.Count, body.Key + " -> " + String.Join("; ", errors));
                    }
                }),

                Hub("MapsAreAdditionalProperties", "A string-keyed map is served as additionalProperties, never as an object with items", async (EndpointTestHub hub, CancellationToken ct) =>
                {
                    using JsonDocument document = await LoadAsync(hub, ct).ConfigureAwait(false);
                    JsonElement colors = document.RootElement.GetProperty("components").GetProperty("schemas").GetProperty("PaletteDto").GetProperty("properties").GetProperty("colors");
                    MuxAssert.AreEqual("object", colors.GetProperty("type").GetString(), "a map is an object");
                    MuxAssert.AreEqual("string", colors.GetProperty("additionalProperties").GetProperty("type").GetString(), "its values are strings");
                    MuxAssert.IsFalse(colors.TryGetProperty("items", out JsonElement _), "the generation marker is rewritten");
                    MuxAssert.IsFalse(document.RootElement.GetRawText().Contains("\"x-", StringComparison.Ordinal), "no vendor extensions leak");
                    List<string> leftovers = new List<string>();
                    FindObjectsWithItems(document.RootElement, "$", leftovers);
                    MuxAssert.AreEqual(0, leftovers.Count, "objects still carrying items: " + String.Join(", ", leftovers));
                })
            });
        }

        /// <summary>
        /// Fetch and parse the served document.
        /// </summary>
        /// <param name="hub">The hub.</param>
        /// <param name="ct">Cancellation token.</param>
        /// <returns>The document; the caller disposes it.</returns>
        public static async Task<JsonDocument> LoadAsync(EndpointTestHub hub, CancellationToken ct)
        {
            await hub.SendAsync(HttpMethod.Get, "/health", null, ct).ConfigureAwait(false);
            using HttpClient client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            string json = await client.GetStringAsync(hub.BaseUrl + "/openapi.json", ct).ConfigureAwait(false);
            return JsonDocument.Parse(json);
        }

        private static void FindObjectsWithItems(JsonElement element, string path, List<string> found)
        {
            if (element.ValueKind == JsonValueKind.Object)
            {
                if (element.TryGetProperty("type", out JsonElement type) && type.ValueKind == JsonValueKind.String && type.GetString() == "object" && element.TryGetProperty("items", out JsonElement _)) found.Add(path);
                foreach (JsonProperty property in element.EnumerateObject()) FindObjectsWithItems(property.Value, path + "." + property.Name, found);
            }
            else if (element.ValueKind == JsonValueKind.Array)
            {
                int index = 0;
                foreach (JsonElement item in element.EnumerateArray()) FindObjectsWithItems(item, path + "[" + index++ + "]", found);
            }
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
