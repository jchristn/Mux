namespace Mux.Server.Documentation
{
    using System;
    using WatsonWebserver.Core.OpenApi;
    using static Mux.Server.Documentation.OpenApiBuilders;

    /// <summary>
    /// OpenAPI route metadata for the pricing source operations (in the <c>Usage</c> tag, beside the model prices). Each
    /// field is passed to a route registration in <see cref="Mux.Server.Routes.PricingSourceRoutes"/>.
    /// </summary>
    public static class PricingApiDoc
    {
        /// <summary>Metadata for <c>GET /v3.0/api/pricing/source</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> SourceGet = m => Sec(Init(m, ApiDocTags.Usage,
            "Read the pricing source",
            "Returns where usage cost comes from: the configured source (`file` for `pricing.json`, or a provider such as `weathertop`), how fresh its cached prices are, the last refresh attempt and its error, and how many models each layer prices. Reads local files only.",
            operationId: "getPricingSource"))
            .WithResponse(200, Ok("PricingSourceStatus"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>PUT /v3.0/api/pricing/source</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> SourcePut = m => Sec(Init(m, ApiDocTags.Usage,
            "Choose the pricing source",
            "Saves `pricing.source` in `settings.json` (other settings are untouched) and, when `refresh` is true (the default) and the source is remote, fetches its prices at once. A failed refresh does not undo the switch: `pricing.json` applies until a refresh succeeds, and the status says why. 400 when `source` is blank or no provider has that name.",
            operationId: "setPricingSource"))
            .WithRequestBody(Body("PricingSourceRequest", "The source and whether to refresh it."))
            .WithResponse(200, Ok("PricingSourceStatus"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>POST /v3.0/api/pricing/refresh</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Refresh = m => Sec(Init(m, ApiDocTags.Usage,
            "Refresh prices now",
            "Fetches the configured source's prices and caches them. Answers 200 with `success: false` and an `errorCode` when the provider fails; the last good prices stay in use. A `file` source answers `skipped: true`. Sends only provider names to the pricing service, never prompts or usage.",
            operationId: "refreshPricing"))
            .WithResponse(200, Ok("PricingRefreshResult"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/pricing/providers</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Providers = m => Paged(Sec(Init(m, ApiDocTags.Usage,
            "List pricing providers",
            "Returns a page of the registered pricing providers, the configured one marked `active`.",
            operationId: "listPricingProviders")), "name, displayName")
            .WithResponse(200, OkList("PricingProviderSummary"))
            .WithResponse(401, Unauthorized());
    }
}
