namespace Mux.Server.Documentation
{
    using System;
    using System.Collections.Generic;
    using WatsonWebserver.Core.OpenApi;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// OpenAPI route metadata for the operations in the <c>Plugins</c> tag. Each field is passed to a route
    /// registration in the matching route registrar.
    /// </summary>
    public static class PluginsApiDoc
    {
        /// <summary>Metadata for <c>GET /v3.0/api/hooks</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> HooksGet = m => Sec(Init(m, ApiDocTags.Plugins,
            "Read plugin configuration",
            "Returns the event hooks and custom commands.",
            operationId: "getPlugins"))
            .WithResponse(200, Ok("PluginConfigDto"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>PUT /v3.0/api/hooks</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> HooksPut = m => Sec(Init(m, ApiDocTags.Plugins,
            "Replace plugin configuration",
            "Replaces the event hooks and custom commands. Hook events are `session-start`, `user-prompt-submit`, and `session-end`; a `Blocking` hook can veto a vetoable event by exiting non-zero.",
            operationId: "putPlugins"))
            .WithRequestBody(Body("PluginConfigDto", "The complete desired hooks and commands."))
            .WithResponse(200, Ok("PluginConfigDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());
    }
}
