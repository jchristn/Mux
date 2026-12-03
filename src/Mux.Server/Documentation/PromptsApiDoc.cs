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
        /// <summary>Metadata for <c>GET /v3.0/api/prompts</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Get = m => Sec(Init(m, ApiDocTags.Prompts,
            "List prompt profiles",
            "Returns all prompt profiles and which one is active.",
            operationId: "listPrompts"))
            .WithResponse(200, OkList("PromptProfileDto"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>PUT /v3.0/api/prompts</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Put = m => Sec(Init(m, ApiDocTags.Prompts,
            "Replace prompt profiles",
            "Replaces the prompt-profile set with the supplied list. At most one profile should be `IsActive`; a blank `SystemPrompt` inherits the built-in default.",
            operationId: "putPrompts"))
            .WithRequestBody(BodyList("PromptProfileDto", "The complete desired prompt-profile set."))
            .WithResponse(200, OkList("PromptProfileDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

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
