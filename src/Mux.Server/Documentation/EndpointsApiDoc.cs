namespace Mux.Server.Documentation
{
    using System;
    using System.Collections.Generic;
    using WatsonWebserver.Core.OpenApi;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// OpenAPI route metadata for the operations in the <c>Endpoints</c> tag. Each field is passed to a route
    /// registration in <see cref="Routes.EndpointRoutes"/>.
    /// </summary>
    public static class EndpointsApiDoc
    {
        private const string IdText = "The endpoint id (`ep_...`); a name is accepted too.";

        /// <summary>Metadata for <c>GET /v3.0/api/endpoints</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> List = m => Paged(Sec(Init(m, ApiDocTags.Endpoints,
            "List endpoints",
            "Returns a page of endpoints as masked records: `apiKeySet` reports whether a key is stored and header values are blanked (`valueSet`). Filters: `name`, `adapterType`, `isDefault`.",
            operationId: "listEndpoints")), "name, adapterType, model")
            .WithParameter(Query("name", "Exact name, case-insensitive.", false))
            .WithParameter(Query("adapterType", "Adapter type, for example `openai`.", false))
            .WithParameter(Query("isDefault", "`true` or `false`.", false, M.Boolean()))
            .WithResponse(200, OkList("EndpointDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>POST /v3.0/api/endpoints</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Create = m => Sec(Init(m, ApiDocTags.Endpoints,
            "Create an endpoint",
            "Adds one endpoint and returns it with its new id. `isDefault: true` demotes the others. A duplicate name is refused with 409.",
            operationId: "createEndpoint"))
            .WithRequestBody(Body("EndpointDto", "The endpoint. `id` and `revision` are ignored; `apiKey` is write-only."))
            .WithResponse(201, Created("EndpointDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(409, Conflict());

        /// <summary>Metadata for <c>GET /v3.0/api/endpoints/export</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Export = m => Sec(Init(m, ApiDocTags.Endpoints,
            "Export endpoints.json (masked)",
            "Returns the whole `endpoints.json` document as a download, in the file's own field names, with every secret value replaced by `set` or `not set` (D21).",
            operationId: "exportEndpoints"))
            .WithResponse(200, RespJson("The `endpoints.json` document.", Obj(new Dictionary<string, M> { ["endpoints"] = Parr(AnyObject("One endpoint as stored."), "The endpoints as stored.") })))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>POST /v3.0/api/endpoints/export/unmasked</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> ExportUnmasked = m => Sec(Init(m, ApiDocTags.Endpoints,
            "Export endpoints.json with raw secrets",
            "Returns the whole `endpoints.json` document with raw API keys and header values. Audited, sent with `Cache-Control: no-store`, never captured in request history, and limited to 5 calls a minute (429). Through the Mux Cloud relay the raw values pass through the relay's memory without being stored (D21, D29).",
            operationId: "exportEndpointsUnmasked"))
            .WithResponse(200, RespJson("The `endpoints.json` document.", Obj(new Dictionary<string, M> { ["endpoints"] = Parr(AnyObject("One endpoint as stored."), "The endpoints as stored.") })))
            .WithResponse(401, Unauthorized())
            .WithResponse(429, TooMany());

        /// <summary>Metadata for <c>POST /v3.0/api/endpoints/import</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Import = m => Sec(Init(m, ApiDocTags.Endpoints,
            "Import models as endpoints",
            "Adds one endpoint per model in `models`, each a copy of the `source` endpoint (adapter, URL, stored credentials, region, project, tuning) with its own model and a unique name. Models already configured on the same adapter and URL are skipped. Returns the created endpoints.",
            operationId: "importEndpointModels"))
            .WithRequestBody(Body("EndpointImportRequest", "The source endpoint and the models to add."))
            .WithResponse(201, OkList("EndpointDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound())
            .WithResponse(409, Conflict());

        /// <summary>Metadata for <c>GET /v3.0/api/endpoints/{id}</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Get = m => Sec(Init(m, ApiDocTags.Endpoints,
            "Read an endpoint",
            "Returns one masked endpoint. The `ETag` header carries its revision for `If-Match`.",
            operationId: "getEndpoint"))
            .WithParameter(PathParam("id", IdText))
            .WithResponse(200, Ok("EndpointDto"))
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>PATCH /v3.0/api/endpoints/{id}</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Patch = m => Sec(Init(m, ApiDocTags.Endpoints,
            "Update an endpoint's fields",
            "Changes only the fields present in the body; every other field keeps its value on disk, so two clients editing different fields never overwrite each other. A blank `apiKey` or header value keeps the stored secret. With `If-Match`, a stale revision is refused with 412.",
            operationId: "patchEndpoint"))
            .WithParameter(PathParam("id", IdText))
            .WithParameter(IfMatch())
            .WithRequestBody(Body("EndpointPatchRequest", "The fields to change."))
            .WithResponse(200, Ok("EndpointDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound())
            .WithResponse(409, Conflict())
            .WithResponse(412, PreconditionFailed());

        /// <summary>Metadata for <c>DELETE /v3.0/api/endpoints/{id}</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Delete = m => Sec(Init(m, ApiDocTags.Endpoints,
            "Delete an endpoint",
            "Deletes one endpoint and returns it. `scope` (`here` or `everywhere`) chooses what happens to a synced endpoint once endpoint sync ships; today both delete it on this machine. With `If-Match`, a stale revision is refused with 412.",
            operationId: "deleteEndpoint"))
            .WithParameter(PathParam("id", IdText))
            .WithParameter(Query("scope", "`here` or `everywhere`.", false))
            .WithParameter(IfMatch())
            .WithResponse(200, Ok("EndpointDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound())
            .WithResponse(412, PreconditionFailed());

        /// <summary>Metadata for <c>POST /v3.0/api/endpoints/{id}/rename</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Rename = m => Sec(Init(m, ApiDocTags.Endpoints,
            "Rename an endpoint",
            "Renames one endpoint. Its id and secrets are kept. A name in use is refused with 409.",
            operationId: "renameEndpoint"))
            .WithParameter(PathParam("id", IdText))
            .WithParameter(IfMatch())
            .WithRequestBody(Body("EndpointNameRequest", "The new name."))
            .WithResponse(200, Ok("EndpointDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound())
            .WithResponse(409, Conflict())
            .WithResponse(412, PreconditionFailed());

        /// <summary>Metadata for <c>POST /v3.0/api/endpoints/{id}/default</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> SetDefault = m => Sec(Init(m, ApiDocTags.Endpoints,
            "Make an endpoint the default",
            "Makes one endpoint this machine's default and demotes the others.",
            operationId: "setDefaultEndpoint"))
            .WithParameter(PathParam("id", IdText))
            .WithResponse(200, Ok("EndpointDto"))
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>POST /v3.0/api/endpoints/{id}/duplicate</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Duplicate = m => Sec(Init(m, ApiDocTags.Endpoints,
            "Duplicate an endpoint",
            "Copies one endpoint, stored secrets included, under a new id. A blank `name` picks a free copy name.",
            operationId: "duplicateEndpoint"))
            .WithParameter(PathParam("id", IdText))
            .WithRequestBody(OptionalBody("EndpointNameRequest", "Optional name for the copy."))
            .WithResponse(201, Created("EndpointDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound())
            .WithResponse(409, Conflict());

        /// <summary>Metadata for <c>POST /v3.0/api/endpoints/{id}/load</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Load = m => Sec(Init(m, ApiDocTags.Endpoints,
            "Warm an endpoint's model",
            "Asks the backend to load the endpoint's model so the first chat turn is fast. A backend that cannot be reached answers 502.",
            operationId: "loadEndpointModel"))
            .WithParameter(PathParam("id", IdText))
            .WithResponse(200, Ok("ModelLoadReply"))
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound())
            .WithResponse(502, Upstream());

        /// <summary>Metadata for <c>GET /v3.0/api/endpoints/{id}/models</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Models = m => Sec(Init(m, ApiDocTags.Endpoints,
            "List an endpoint's available models",
            "Asks the endpoint's backend which models its credentials can use (OpenAI, Anthropic, Gemini, Bedrock, Azure OpenAI, xAI, Ollama, Ollama Cloud, and OpenAI-compatible model lists). A failure answers 502 `UpstreamError` with the lister's code in `detailCode` (for example `models_not_supported` for Vertex AI).",
            operationId: "listEndpointModels"))
            .WithParameter(PathParam("id", IdText))
            .WithResponse(200, Ok("EndpointModelsDto"))
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound())
            .WithResponse(502, Upstream());
    }
}
