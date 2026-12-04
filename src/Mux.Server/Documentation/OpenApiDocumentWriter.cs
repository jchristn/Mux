namespace Mux.Server.Documentation
{
    using System.Collections.Generic;
    using System.Text.Json;
    using System.Text.Json.Nodes;
    using System.Threading.Tasks;
    using WatsonWebserver;
    using WatsonWebserver.Core;
    using WatsonWebserver.Core.OpenApi;

    /// <summary>
    /// Serves the OpenAPI document Watson generates from the route table, after rewriting what Watson's schema model
    /// cannot say: a string-keyed map (see <see cref="OpenApiBuilders.Map"/>) is generated as <c>type: object</c> with
    /// <c>items</c> and is served as <c>additionalProperties</c>.
    /// <para>Thread safety: the registered handlers are safe to call concurrently.</para>
    /// </summary>
    internal static class OpenApiDocumentWriter
    {
        private static readonly JsonSerializerOptions _Indented = new JsonSerializerOptions { WriteIndented = true };

        /// <summary>
        /// Registers the document and Swagger UI routes in the anonymous route group.
        /// </summary>
        /// <param name="app">The webserver.</param>
        /// <param name="settings">The document settings; <c>DocumentPath</c> and <c>SwaggerUiPath</c> name the routes.</param>
        internal static void Register(Webserver app, OpenApiSettings settings)
        {
            OpenApiDocumentGenerator generator = new OpenApiDocumentGenerator();
            app.Routes.PreAuthentication.Static.Add(HttpMethod.GET, settings.DocumentPath, (HttpContextBase ctx) => SendDocumentAsync(ctx, generator, app, settings));
            if (settings.EnableSwaggerUi)
            {
                app.Routes.PreAuthentication.Static.Add(HttpMethod.GET, settings.SwaggerUiPath, SwaggerUiHandler.Create(settings.DocumentPath, settings.Info.Title, settings.SwaggerUiVersion));
            }
        }

        /// <summary>
        /// Rewrites a generated document: every <c>type: object</c> schema carrying <c>items</c> becomes a map with
        /// <c>additionalProperties</c>.
        /// </summary>
        /// <param name="generated">The document Watson generated.</param>
        /// <returns>The rewritten, indented document.</returns>
        /// <exception cref="JsonException">The input is not JSON.</exception>
        internal static string Rewrite(string generated)
        {
            JsonNode? root = JsonNode.Parse(generated);
            if (root == null) return generated;
            Visit(root);
            return root.ToJsonString(_Indented);
        }

        private static async Task SendDocumentAsync(HttpContextBase ctx, OpenApiDocumentGenerator generator, Webserver app, OpenApiSettings settings)
        {
            string json = Rewrite(generator.Generate(app.Routes, settings));
            ctx.Response.StatusCode = 200;
            ctx.Response.ContentType = "application/json; charset=utf-8";
            ctx.Response.Headers.Add("Cache-Control", "no-cache, no-store, must-revalidate");
            ctx.Response.Headers.Add("Pragma", "no-cache");
            ctx.Response.Headers.Add("Expires", "0");
            ctx.Response.Headers.Add("Access-Control-Allow-Origin", "*");
            await ctx.Response.Send(json, ctx.Token).ConfigureAwait(false);
        }

        private static void Visit(JsonNode node)
        {
            if (node is JsonObject obj)
            {
                if (obj["type"] is JsonValue type && type.TryGetValue(out string? typeName) && typeName == "object" && obj.ContainsKey("items"))
                {
                    JsonNode? value = obj["items"];
                    obj.Remove("items");
                    obj["additionalProperties"] = value;
                }

                List<JsonNode> children = new List<JsonNode>();
                foreach (KeyValuePair<string, JsonNode?> property in obj)
                {
                    if (property.Value != null) children.Add(property.Value);
                }

                foreach (JsonNode child in children) Visit(child);
            }
            else if (node is JsonArray array)
            {
                foreach (JsonNode? child in array)
                {
                    if (child != null) Visit(child);
                }
            }
        }
    }
}
