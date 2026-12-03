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
        /// <summary>Metadata for <c>GET /v3.0/api/keybindings</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> KeybindingCommandsGet = m => Sec(Init(m, ApiDocTags.Keybindings,
            "List bindable commands",
            "Every bindable command with its title, category, shipped default chord, the chord in effect after overrides, and whether it is overridden.",
            operationId: "listKeybindingCommands"))
            .WithResponse(200, OkList("KeybindingCommandDto"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/keybindings</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Get = m => Sec(Init(m, ApiDocTags.Keybindings,
            "List keybinding overrides",
            "Returns the keybinding overrides (command id → chord).",
            operationId: "listKeybindings"))
            .WithResponse(200, OkList("KeybindingDto"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>PUT /v3.0/api/keybindings</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Put = m => Sec(Init(m, ApiDocTags.Keybindings,
            "Replace keybinding overrides",
            "Replaces the keybinding overrides with the supplied list. A null/blank `Chord` unbinds the command.",
            operationId: "putKeybindings"))
            .WithRequestBody(BodyList("KeybindingDto", "The complete desired keybinding overrides."))
            .WithResponse(200, OkList("KeybindingDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());
    }
}
