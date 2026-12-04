namespace Mux.Server.Documentation
{
    using System.Collections.Generic;
    using WatsonWebserver.Core.OpenApi;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// Shared builders for OpenAPI route metadata and component schemas: the common operation fields, the bearer
    /// requirement, schema references, the list envelope, standard responses, request bodies, and property schemas.
    /// </summary>
    internal static class OpenApiBuilders
    {
        /// <summary>Applies the common summary/description/tag/operationId and returns the metadata for chaining.</summary>
        internal static OpenApiRouteMetadata Init(OpenApiRouteMetadata m, string tag, string summary, string description, string operationId)
        {
            m.Summary = summary;
            m.Description = description;
            m.OperationId = operationId;
            m.WithTag(tag);
            return m;
        }

        /// <summary>Attaches the global bearer security requirement to an authenticated operation.</summary>
        internal static OpenApiRouteMetadata Sec(OpenApiRouteMetadata m)
        {
            m.Security = new List<string> { "bearerAuth" };
            return m;
        }

        internal static M Ref(string name) => M.CreateRef(name);

        /// <summary>The <c>{ items, pageNumber, pageSize, totalCount, totalPages }</c> page every collection route returns.</summary>
        internal static M ListSchema(string itemSchemaName) => new M
        {
            Type = "object",
            Description = "One page of a collection.",
            Properties = new Dictionary<string, M>
            {
                ["items"] = M.CreateArray(Ref(itemSchemaName)),
                ["pageNumber"] = Pint("One-based page number."),
                ["pageSize"] = Pint("Page size (1 to 1000, default 25)."),
                ["totalCount"] = Pint("Items matching the filters across all pages.", "int64"),
                ["totalPages"] = Pint("Pages at this page size.", "int64")
            }
        };

        internal static OpenApiResponseMetadata Ok(string schemaName) => OpenApiResponseMetadata.Json("Success.", Ref(schemaName));

        internal static OpenApiResponseMetadata OkList(string itemSchemaName) => OpenApiResponseMetadata.Json("Success.", ListSchema(itemSchemaName));

        internal static OpenApiResponseMetadata RespJson(string description, M schema) => OpenApiResponseMetadata.Json(description, schema);

        internal static OpenApiResponseMetadata Created(string schemaName) => OpenApiResponseMetadata.Json("Created.", Ref(schemaName));

        internal static OpenApiResponseMetadata Unauthorized() => OpenApiResponseMetadata.Json("Authentication required: send the API key as a bearer token or the dashboard session cookie.", Ref("ErrorResponse"));

        internal static OpenApiResponseMetadata BadRequest() => OpenApiResponseMetadata.Json("The request was malformed or failed validation; `errors` lists the fields.", Ref("ErrorResponse"));

        internal static OpenApiResponseMetadata NotFound() => OpenApiResponseMetadata.Json("The referenced resource was not found.", Ref("ErrorResponse"));

        internal static OpenApiResponseMetadata Conflict() => OpenApiResponseMetadata.Json("The request conflicts with current state, for example a duplicate name.", Ref("ErrorResponse"));

        internal static OpenApiResponseMetadata Forbidden() => OpenApiResponseMetadata.Json("The caller may not perform the operation; the denial fields say why.", Ref("ErrorResponse"));

        internal static OpenApiResponseMetadata PreconditionFailed() => OpenApiResponseMetadata.Json("The record changed since the revision sent in `If-Match`.", Ref("ErrorResponse"));

        internal static OpenApiResponseMetadata TooMany() => OpenApiResponseMetadata.Json("Too many attempts; see `Retry-After`.", Ref("ErrorResponse"));

        internal static OpenApiResponseMetadata Upstream() => OpenApiResponseMetadata.Json("A model provider, MCP server, or Mux Cloud failed or could not be reached (`UpstreamError`).", Ref("ErrorResponse"));

        internal static OpenApiResponseMetadata Unavailable() => OpenApiResponseMetadata.Json("The feature is turned off on this host (`Unavailable`).", Ref("ErrorResponse"));

        internal static OpenApiParameterMetadata PathParam(string name, string description)
            => OpenApiParameterMetadata.Path(name, description);

        /// <summary>A path parameter with a typed schema, for example an integer id; a value that does not parse answers 400.</summary>
        internal static OpenApiParameterMetadata PathParam(string name, string description, M schema)
            => OpenApiParameterMetadata.Path(name, description, schema);

        internal static OpenApiParameterMetadata IfMatch()
            => OpenApiParameterMetadata.Header("If-Match", "The record revision last read; a stale revision answers 412.", false);

        /// <summary>Adds the standard list query parameters (<c>pageNumber</c>, <c>pageSize</c>, <c>sortBy</c>, <c>sortDir</c>, <c>q</c>) to an operation.</summary>
        internal static OpenApiRouteMetadata Paged(OpenApiRouteMetadata m, string sortFields)
        {
            m.WithParameter(Query("pageNumber", "One-based page number (default 1).", false, M.Integer()));
            m.WithParameter(Query("pageSize", "Page size, 1 to 1000 (default 25).", false, M.Integer()));
            m.WithParameter(Query("sortBy", "Sort field: " + sortFields + ". Omitted keeps the natural order.", false));
            m.WithParameter(Query("sortDir", "`asc` (default) or `desc`.", false));
            m.WithParameter(Query("q", "Case-insensitive text search.", false));
            return m;
        }

        internal static OpenApiRequestBodyMetadata Body(string schemaName, string description) => new OpenApiRequestBodyMetadata
        {
            Description = description,
            Required = true,
            Content = new Dictionary<string, OpenApiMediaTypeMetadata>
            {
                ["application/json"] = new OpenApiMediaTypeMetadata { Schema = Ref(schemaName) }
            }
        };

        /// <summary>A JSON body the operation accepts but does not require; an empty body means all defaults.</summary>
        internal static OpenApiRequestBodyMetadata OptionalBody(string schemaName, string description)
        {
            OpenApiRequestBodyMetadata body = Body(schemaName, description);
            body.Required = false;
            return body;
        }

        internal static OpenApiRequestBodyMetadata BodyList(string itemSchemaName, string description) => new OpenApiRequestBodyMetadata
        {
            Description = description,
            Required = true,
            Content = new Dictionary<string, OpenApiMediaTypeMetadata>
            {
                ["application/json"] = new OpenApiMediaTypeMetadata { Schema = ListSchema(itemSchemaName) }
            }
        };

        internal static OpenApiParameterMetadata Query(string name, string description, bool required, M? schema = null)
            => OpenApiParameterMetadata.Query(name, description, required, schema ?? M.String());

        /// <summary>
        /// A string-keyed map (<c>Dictionary&lt;string, T&gt;</c>) whose values follow <paramref name="valueSchema"/>.
        /// Watson's schema model has no <c>additionalProperties</c>, so the map carries its value schema in
        /// <c>items</c> beside <c>type: object</c>, a pairing OpenAPI gives no meaning, and
        /// <see cref="OpenApiDocumentWriter"/> rewrites it to <c>additionalProperties</c> when the document is served.
        /// </summary>
        internal static M Map(M valueSchema, string desc, bool nullable = false) => new M { Type = "object", Items = valueSchema, Description = desc, Nullable = nullable };

        /// <summary>A free-form JSON object whose keys and values are not described (<c>additionalProperties: {}</c>).</summary>
        internal static M AnyObject(string desc, bool nullable = false) => Map(new M(), desc, nullable);

        /// <summary>Marks a schema nullable and returns it, for a nullable reference property built by another helper.</summary>
        internal static M Nullable(M schema)
        {
            schema.Nullable = true;
            return schema;
        }

        internal static M Pstr(string desc) => new M { Type = "string", Description = desc };
        internal static M Pstr(string desc, string format) => new M { Type = "string", Description = desc, Format = format };
        internal static M PstrNullable(string desc) => new M { Type = "string", Description = desc, Nullable = true };
        internal static M Pint(string desc, string format = "int32") => new M { Type = "integer", Format = format, Description = desc };
        internal static M PintNullable(string desc, string format = "int32") => new M { Type = "integer", Format = format, Description = desc, Nullable = true };
        internal static M Pbool(string desc) => new M { Type = "boolean", Description = desc };
        internal static M Pnum(string desc) => new M { Type = "number", Description = desc };
        internal static M Parr(M items, string desc) => new M { Type = "array", Items = items, Description = desc };
        internal static M ParrNullable(M items, string desc) => new M { Type = "array", Items = items, Description = desc, Nullable = true };
        internal static M PboolNullable(string desc) => new M { Type = "boolean", Description = desc, Nullable = true };
        internal static M PnumNullable(string desc) => new M { Type = "number", Description = desc, Nullable = true };
        internal static M PstrNullable(string desc, string format) => new M { Type = "string", Description = desc, Format = format, Nullable = true };

        internal static M Obj(Dictionary<string, M> props, object? example = null, List<string>? required = null, string? description = null) => new M
        {
            Type = "object",
            Description = description,
            Properties = props,
            Required = required,
            Example = example
        };
    }
}
