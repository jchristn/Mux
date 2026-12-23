namespace Mux.Server.Documentation
{
    using System;
    using WatsonWebserver.Core.OpenApi;
    using static Mux.Server.Documentation.OpenApiBuilders;

    /// <summary>
    /// OpenAPI metadata for the <c>Update</c> operation.
    /// </summary>
    public static class UpdateApiDoc
    {
        /// <summary>Metadata for <c>GET /v3.0/api/update</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Get = m =>
        {
            Sec(Init(m, ApiDocTags.Health,
                "Update status",
                "Reports whether a newer mux release is available: the running and latest versions, the release page, how this copy was installed, and the command that updates it. It never installs. A plain call answers from the last check (no network) and starts the daily background check when `update.autoCheck` allows; `refresh=true` checks the release feed now. A failed check is reported in `error` with status 200.",
                operationId: "getUpdate"))
                .WithResponse(200, Ok("UpdateCheckResult"))
                .WithResponse(401, Unauthorized());
            m.WithParameter(Query("refresh", "`true` checks the release feed now instead of answering from the last check.", false, WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata.Boolean()));
        };
    }
}
