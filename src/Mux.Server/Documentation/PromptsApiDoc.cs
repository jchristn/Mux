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

        /// <summary>Metadata for <c>GET /v3.0/api/prompts/catalog</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> PromptCatalogGet = m => Sec(Init(m, ApiDocTags.Prompts,
            "List the operational prompt catalog",
            "Returns every operational prompt the model reads, grouped by kind, with its coded default, current effective value, required placeholders, and whether an override is in effect.",
            operationId: "listPromptCatalog"))
            .WithResponse(200, OkList("PromptCatalogEntryDto"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>PUT /v3.0/api/prompts/catalog</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> PromptCatalogPut = m => Sec(Init(m, ApiDocTags.Prompts,
            "Set or clear an operational prompt override",
            "Stores an override for a global-scoped prompt `Key`; a blank or omitted `Content` clears the override and restores the default. Rejects an unknown or profile-scoped key, and an override that drops a required placeholder. Returns the updated entry.",
            operationId: "putPromptCatalog"))
            .WithRequestBody(Body("PromptOverrideDto", "The prompt key to override and its content (blank clears the override)."))
            .WithResponse(200, Ok("PromptCatalogEntryDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());
    }
}
