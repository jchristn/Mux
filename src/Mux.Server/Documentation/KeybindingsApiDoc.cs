namespace Mux.Server.Documentation
{
    using System;
    using System.Collections.Generic;
    using WatsonWebserver.Core.OpenApi;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// OpenAPI route metadata for the operations in the <c>Keybindings</c> tag. Each field is passed to a route
    /// registration in the matching route registrar.
    /// </summary>
    public static class KeybindingsApiDoc
    {
        /// <summary>Metadata for <c>GET /v3.0/api/keybindings/commands</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> KeybindingCommandsGet = m => Sec(Init(m, ApiDocTags.Keybindings,
            "List bindable commands",
            "Every bindable command with its title, category, shipped default chord, the chord in effect after overrides, and whether it is overridden.",
            operationId: "listKeybindingCommands"))
            .WithParameter(Query("pageNumber", "One-based page number (default 1).", false, M.Integer()))
            .WithParameter(Query("pageSize", "Page size, 1 to 1000 (default 25).", false, M.Integer()))
            .WithParameter(Query("sortBy", "`commandId`, `title`, or `category`.", false))
            .WithParameter(Query("q", "Search in command id and title.", false))
            .WithResponse(200, OkList("KeybindingCommandDto"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/keybindings</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Get = m => Sec(Init(m, ApiDocTags.Keybindings,
            "List keybinding overrides",
            "Returns a page of keybinding overrides (command id and chord; a null chord unbinds the command).",
            operationId: "listKeybindings"))
            .WithParameter(Query("pageNumber", "One-based page number (default 1).", false, M.Integer()))
            .WithParameter(Query("pageSize", "Page size, 1 to 1000 (default 25).", false, M.Integer()))
            .WithResponse(200, OkList("KeybindingDto"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>PUT /v3.0/api/keybindings/{commandId}</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Put = m => Sec(Init(m, ApiDocTags.Keybindings,
            "Set one keybinding",
            "Overrides one command's chord. A null or blank `chord` unbinds the command. Other overrides are not touched.",
            operationId: "setKeybinding"))
            .WithParameter(PathParam("commandId", "The command id, for example `app.quit`."))
            .WithRequestBody(Body("KeybindingDto", "The chord (`commandId` in the body is ignored)."))
            .WithResponse(200, Ok("KeybindingDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>DELETE /v3.0/api/keybindings/{commandId}</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Delete = m => Sec(Init(m, ApiDocTags.Keybindings,
            "Reset one keybinding",
            "Removes one command's override so its shipped default applies again, and returns the removed override.",
            operationId: "resetKeybinding"))
            .WithParameter(PathParam("commandId", "The command id."))
            .WithResponse(200, Ok("KeybindingDto"))
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());
    }
}
