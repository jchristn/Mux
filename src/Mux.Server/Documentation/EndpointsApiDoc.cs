namespace Mux.Server.Documentation
{
    using System;
    using System.Collections.Generic;
    using WatsonWebserver.Core.OpenApi;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// OpenAPI route metadata for the operations in the <c>Endpoints</c> tag. Each field is passed to a route
    /// registration in the matching route registrar.
    /// </summary>
    public static class EndpointsApiDoc
    {
        /// <summary>Metadata for <c>GET /v3.0/api/endpoints</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> List = m => Sec(Init(m, ApiDocTags.Endpoints,
            "List endpoints",
            "Returns the configured endpoints as safe summaries (name, adapter, base URL, model, default flag). Never carries secrets.",
            operationId: "listEndpoints"))
            .WithResponse(200, OkList("EndpointSummary"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/endpoints/detail</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Detail = m => Sec(Init(m, ApiDocTags.Endpoints,
            "List endpoints (editable detail)",
            "Returns the full, editable form of every endpoint for a configuration UI. API keys are masked (`ApiKeySet` reports whether one is stored) and header values are blanked; their keys are preserved.",
            operationId: "listEndpointDetails"))
            .WithResponse(200, OkList("EndpointDto"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>PUT /v3.0/api/endpoints</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Put = m => Sec(Init(m, ApiDocTags.Endpoints,
            "Replace endpoints",
            "Upserts the supplied endpoints, matched by `Id`, else by `Name`. Endpoints not sent are kept; delete one with DELETE. A blank `ApiKey` or blank header value preserves the stored secret for that endpoint/header; a non-blank value replaces it. Exactly one endpoint may be `IsDefault`.",
            operationId: "putEndpoints"))
            .WithRequestBody(BodyList("EndpointDto", "The complete desired endpoint set."))
            .WithResponse(200, OkList("EndpointDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>DELETE /v3.0/api/endpoints</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Delete = m => Sec(Init(m, ApiDocTags.Endpoints,
            "Delete an endpoint",
            "Deletes the endpoint named by the `name` query parameter.",
            operationId: "deleteEndpoint"))
            .WithParameter(Query("name", "The endpoint name to delete.", true))
            .WithResponse(200, OkList("EndpointDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>GET /v3.0/api/endpoints/models</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Models = m => Sec(Init(m, ApiDocTags.Endpoints,
            "List an endpoint's available models",
            "Asks the named endpoint's backend which models its credentials can use (OpenAI, Anthropic, Gemini, Bedrock, Azure OpenAI, xAI, Ollama, Ollama Cloud, and OpenAI-compatible model lists). A backend that cannot list models returns `Success: false` with an `ErrorCode` such as `models_not_supported` (Vertex AI).",
            operationId: "listEndpointModels"))
            .WithParameter(Query("name", "The endpoint name.", true))
            .WithResponse(200, Ok("EndpointModelsDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>POST /v3.0/api/endpoints/import</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Import = m => Sec(Init(m, ApiDocTags.Endpoints,
            "Import models as endpoints",
            "Adds one endpoint per model in `Models`, each a copy of the `Source` endpoint (adapter, URL, stored credentials, region, project, tuning) with its own model and a unique name. Models already configured on the same adapter and URL are skipped. Returns the full endpoint list.",
            operationId: "importEndpointModels"))
            .WithRequestBody(Body("EndpointImportRequest", "The source endpoint and the models to add."))
            .WithResponse(200, OkList("EndpointDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());
    }
}
