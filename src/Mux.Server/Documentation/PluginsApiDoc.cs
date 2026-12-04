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
        /// <summary>Metadata for the per-record hook routes under <c>/v3.0/api/hooks</c>.</summary>
        internal static readonly RecordRouteDocs HookRecords = RecordRouteDocs.For(ApiDocTags.Plugins, "hook", "HookDto", "Hook", "name, event",
            "`event` is one of the hook event wire names, for example `session-start` or `pre-tool-use`; an unknown event is refused with 400.");

        /// <summary>Metadata for the per-record custom command routes under <c>/v3.0/api/commands</c>.</summary>
        internal static readonly RecordRouteDocs CommandRecords = RecordRouteDocs.For(ApiDocTags.Plugins, "custom command", "CustomCommandDto", "CustomCommand", "name",
            "Custom commands are stored in `hooks.json` beside the hooks.");
    }
}
