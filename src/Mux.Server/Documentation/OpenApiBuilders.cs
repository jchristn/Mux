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

        /// <summary>The <c>{ Items: [ $ref ], Count }</c> envelope mux wraps array payloads in.</summary>
        internal static M ListSchema(string itemSchemaName) => new M
        {
            Type = "object",
            Description = "A self-describing list envelope.",
            Properties = new Dictionary<string, M>
            {
                ["Items"] = M.CreateArray(Ref(itemSchemaName)),
                ["Count"] = Pint("The number of items.")
            }
        };

        internal static OpenApiResponseMetadata Ok(string schemaName) => OpenApiResponseMetadata.Json("Success.", Ref(schemaName));

        internal static OpenApiResponseMetadata OkList(string itemSchemaName) => OpenApiResponseMetadata.Json("Success.", ListSchema(itemSchemaName));

        internal static OpenApiResponseMetadata RespJson(string description, M schema) => OpenApiResponseMetadata.Json(description, schema);

        internal static OpenApiResponseMetadata Unauthorized() => OpenApiResponseMetadata.Json("Authentication required (an API key is configured and was missing or wrong).", Ref("ApiError"));

        internal static OpenApiResponseMetadata BadRequest() => OpenApiResponseMetadata.Json("The request was malformed or failed validation.", Ref("ApiError"));

        internal static OpenApiResponseMetadata NotFound() => OpenApiResponseMetadata.Json("The referenced resource was not found.", Ref("ApiError"));

        internal static OpenApiRequestBodyMetadata Body(string schemaName, string description) => new OpenApiRequestBodyMetadata
        {
            Description = description,
            Required = true,
            Content = new Dictionary<string, OpenApiMediaTypeMetadata>
            {
                ["application/json"] = new OpenApiMediaTypeMetadata { Schema = Ref(schemaName) }
            }
        };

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



        internal static M Pstr(string desc) => new M { Type = "string", Description = desc };
        internal static M Pstr(string desc, string format) => new M { Type = "string", Description = desc, Format = format };
        internal static M PstrNullable(string desc) => new M { Type = "string", Description = desc, Nullable = true };
        internal static M Pint(string desc, string format = "int32") => new M { Type = "integer", Format = format, Description = desc };
        internal static M PintNullable(string desc, string format = "int32") => new M { Type = "integer", Format = format, Description = desc, Nullable = true };
        internal static M Pbool(string desc) => new M { Type = "boolean", Description = desc };
        internal static M Pnum(string desc) => new M { Type = "number", Description = desc };
        internal static M Parr(M items, string desc) => new M { Type = "array", Items = items, Description = desc };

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
