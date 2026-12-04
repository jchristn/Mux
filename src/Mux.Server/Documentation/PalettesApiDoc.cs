namespace Mux.Server.Documentation
{
    using System;
    using System.Collections.Generic;
    using WatsonWebserver.Core.OpenApi;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// OpenAPI route metadata for the operations in the <c>Palettes</c> tag. Each field is passed to a route
    /// registration in the matching route registrar.
    /// </summary>
    public static class PalettesApiDoc
    {
        /// <summary>Metadata for <c>GET /v3.0/api/palettes</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Get = m => Paged(Sec(Init(m, ApiDocTags.Palettes,
            "List color palettes",
            "Returns a page of built-in and custom palettes, fully resolved with all fourteen color roles. The active choice is at `GET /palettes/active`.",
            operationId: "listPalettes")), "id, name")
            .WithResponse(200, OkList("PaletteDto"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/palettes/{id}</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> GetOne = m => Sec(Init(m, ApiDocTags.Palettes,
            "Read a palette",
            "Returns one built-in or custom palette.",
            operationId: "getPalette"))
            .WithParameter(PathParam("id", "The palette id."))
            .WithResponse(200, Ok("PaletteDto"))
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>GET /v3.0/api/palettes/active</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> GetActive = m => Sec(Init(m, ApiDocTags.Palettes,
            "Read the active palette choice",
            "Returns the active palette id (`active`, null until one is chosen; `system` follows the OS), the default id, and whether the TUI caret blinks.",
            operationId: "getActivePalette"))
            .WithResponse(200, Ok("PaletteActiveDto"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>PUT /v3.0/api/palettes/active</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> SetActive = m => Sec(Init(m, ApiDocTags.Palettes,
            "Choose the active palette",
            "Sets the palette every surface renders with (`colorPalette` in settings.json). `id` is a built-in or custom palette id, or `system`.",
            operationId: "setActivePalette"))
            .WithRequestBody(Body("PaletteActiveRequest", "The palette to activate."))
            .WithResponse(200, Ok("PaletteActiveDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>POST /v3.0/api/palettes</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Create = m => Sec(Init(m, ApiDocTags.Palettes,
            "Create a custom palette",
            "Adds a custom palette. The id must be kebab-case and not a built-in id (409 `ProtectedRecord`); an id in use is refused with 409 `Conflict`. Colors must be hex; colors left out are inherited from `base` (default `mux` for a dark palette, `mux-light` for a light one). Activating is a separate call.",
            operationId: "createPalette"))
            .WithRequestBody(Body("PaletteDto", "The palette."))
            .WithResponse(201, Created("PaletteDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(409, Conflict());

        /// <summary>Metadata for <c>PUT /v3.0/api/palettes/{id}</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Put = m => Sec(Init(m, ApiDocTags.Palettes,
            "Replace a custom palette",
            "Replaces one custom palette. Built-in palettes are protected (409 `ProtectedRecord`).",
            operationId: "replacePalette"))
            .WithParameter(PathParam("id", "The custom palette id."))
            .WithRequestBody(Body("PaletteDto", "The palette (`id` in the body is ignored)."))
            .WithResponse(200, Ok("PaletteDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound())
            .WithResponse(409, Conflict());

        /// <summary>Metadata for <c>DELETE /v3.0/api/palettes/{id}</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Delete = m => Sec(Init(m, ApiDocTags.Palettes,
            "Delete a custom palette",
            "Deletes one custom palette and returns it. When it was active, the default palette becomes active. Built-in palettes are protected (409 `ProtectedRecord`).",
            operationId: "deletePalette"))
            .WithParameter(PathParam("id", "The custom palette id."))
            .WithResponse(200, Ok("PaletteDto"))
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound())
            .WithResponse(409, Conflict());
    }
}
