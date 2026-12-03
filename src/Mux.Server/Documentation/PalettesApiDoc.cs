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
        public static readonly Action<OpenApiRouteMetadata> Get = m => Sec(Init(m, ApiDocTags.Palettes,
            "List color palettes",
            "Returns every built-in and custom palette (fully resolved, with all fourteen color roles), the active palette id (`Active`, null until one is chosen; `system` follows the OS), and whether the TUI caret blinks.",
            operationId: "listPalettes"))
            .WithResponse(200, Ok("PaletteListDto"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>PUT /v3.0/api/palettes/active</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> SetActive = m => Sec(Init(m, ApiDocTags.Palettes,
            "Choose the active palette",
            "Sets the palette every surface renders with (`colorPalette` in settings.json). `Id` is a built-in or custom palette id, or `system`.",
            operationId: "setActivePalette"))
            .WithRequestBody(Body("PaletteActiveRequest", "The palette to activate."))
            .WithResponse(200, Ok("PaletteListDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>PUT /v3.0/api/palettes</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Put = m => Sec(Init(m, ApiDocTags.Palettes,
            "Save a custom palette",
            "Adds or replaces a custom palette (matched by id). The id must be kebab-case and not a built-in id; colors must be hex. Colors left out are inherited from `Base` (default `mux` for a dark palette, `mux-light` for a light one). `Activate: true` also makes it the active palette.",
            operationId: "putPalette"))
            .WithRequestBody(Body("PaletteSaveRequest", "The palette to save."))
            .WithResponse(200, Ok("PaletteListDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>DELETE /v3.0/api/palettes</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Delete = m => Sec(Init(m, ApiDocTags.Palettes,
            "Delete a custom palette",
            "Deletes the custom palette named by the `id` query parameter. When it was active, the default palette becomes active. Built-in palettes cannot be deleted.",
            operationId: "deletePalette"))
            .WithParameter(Query("id", "The custom palette id.", true))
            .WithResponse(200, Ok("PaletteListDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());
    }
}
