namespace Mux.Server.Documentation
{
    using System;
    using System.Collections.Generic;
    using WatsonWebserver.Core.OpenApi;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// OpenAPI route metadata for the operations in the <c>Subagents</c> tag. Each field is passed to a route
    /// registration in the matching route registrar.
    /// </summary>
    public static class SubagentsApiDoc
    {
        /// <summary>Metadata for the per-record subagent routes under <c>/v3.0/api/subagents</c>.</summary>
        internal static readonly RecordRouteDocs Records = RecordRouteDocs.For(ApiDocTags.Subagents, "subagent", "SubagentDto", "Subagent", "name",
            "A blank `endpointName` uses the parent's endpoint.");
    }
}
