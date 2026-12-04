namespace Mux.Server.Documentation
{
    using System;
    using System.Collections.Generic;
    using WatsonWebserver.Core.OpenApi;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// OpenAPI route metadata for the operations in the <c>Prompts</c> tag. Each field is passed to a route
    /// registration in the matching route registrar.
    /// </summary>
    public static class PromptsApiDoc
    {
        /// <summary>Metadata for the per-record prompt profile routes under <c>/v3.0/api/prompts</c>.</summary>
        internal static readonly RecordRouteDocs Records = RecordRouteDocs.For(ApiDocTags.Prompts, "prompt profile", "PromptProfileDto", "PromptProfile", "name",
            "A blank `systemPrompt` inherits the built-in default; an omitted prompt field keeps its stored value. Use `POST /prompts/{id}/activate` to switch the active profile.");

        /// <summary>Metadata for <c>POST /v3.0/api/prompts/{id}/activate</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Activate = m => Sec(Init(m, ApiDocTags.Prompts,
            "Activate a prompt profile",
            "Makes one prompt profile active and deactivates the others.",
            operationId: "activatePromptProfile"))
            .WithParameter(PathParam("id", "The prompt profile id; a name is accepted too."))
            .WithResponse(200, Ok("PromptProfileDto"))
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>GET /v3.0/api/prompt-catalog</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> PromptCatalogGet = m => Paged(Sec(Init(m, ApiDocTags.Prompts,
            "List the operational prompt catalog",
            "Returns a page of the operational prompts the model reads, with each one's coded default, current effective value, required placeholders, and whether an override is in effect. `kind` and `overridden` filter.",
            operationId: "listPromptCatalog")), "key, kind")
            .WithParameter(Query("kind", "Only prompts of this kind.", false))
            .WithParameter(Query("overridden", "`true` for overridden prompts only, `false` for defaults only.", false, M.Boolean()))
            .WithResponse(200, OkList("PromptCatalogEntryDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/prompt-catalog/{key}</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> PromptCatalogGetOne = m => Sec(Init(m, ApiDocTags.Prompts,
            "Read an operational prompt",
            "Returns one catalog entry.",
            operationId: "getPromptCatalogEntry"))
            .WithParameter(PathParam("key", "The catalog key, for example `compaction.user`."))
            .WithResponse(200, Ok("PromptCatalogEntryDto"))
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>PUT /v3.0/api/prompt-catalog/{key}</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> PromptCatalogPut = m => Sec(Init(m, ApiDocTags.Prompts,
            "Override an operational prompt",
            "Stores an override for a global-scoped prompt. Refuses a blank `content` (send `DELETE` to restore the default), a profile-scoped key, and an override that drops a required placeholder. Returns the updated entry.",
            operationId: "setPromptOverride"))
            .WithParameter(PathParam("key", "The catalog key."))
            .WithRequestBody(Body("PromptOverrideDto", "The override text."))
            .WithResponse(200, Ok("PromptCatalogEntryDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>DELETE /v3.0/api/prompt-catalog/{key}</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> PromptCatalogDelete = m => Sec(Init(m, ApiDocTags.Prompts,
            "Restore an operational prompt's default",
            "Removes the override of one prompt and returns the entry with its default in effect. Succeeds when there was no override.",
            operationId: "resetPromptOverride"))
            .WithParameter(PathParam("key", "The catalog key."))
            .WithResponse(200, Ok("PromptCatalogEntryDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());
    }
}
