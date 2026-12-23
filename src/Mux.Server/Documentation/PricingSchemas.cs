namespace Mux.Server.Documentation
{
    using System.Collections.Generic;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// Registers the component schemas (with example values) used by the pricing source operations.
    /// </summary>
    internal static class PricingSchemas
    {
        /// <summary>
        /// Adds this registrar's schemas to <paramref name="s"/>, keyed by component name.
        /// </summary>
        /// <param name="s">The <c>components.schemas</c> dictionary being built.</param>
        internal static void Register(Dictionary<string, M> s)
        {
            s["PricingSourceRequest"] = Obj(new Dictionary<string, M>
            {
                ["source"] = Pstr("The provider's registry name, for example file or weathertop."),
                ["refresh"] = Pbool("Whether to refresh a remote source right after switching. Defaults to true.")
            }, new Dictionary<string, object?> { ["source"] = "weathertop", ["refresh"] = true }, new List<string> { "source" });

            s["PricingSourceStatus"] = Obj(new Dictionary<string, M>
            {
                ["source"] = Pstr("The configured source name."),
                ["displayName"] = Pstr("The source's display name; the name itself when no provider is registered under it."),
                ["known"] = Pbool("Whether a provider is registered under the source name."),
                ["remote"] = Pbool("Whether the source fetches over the network (cached and refreshed)."),
                ["usingFallback"] = Pbool("True when a provider source is configured but pricing.json applies (no snapshot yet, or unknown source)."),
                ["modelCount"] = Pint("How many models the effective table prices."),
                ["providerModelCount"] = Pint("How many models the cached snapshot prices; 0 without one."),
                ["overrideCount"] = Pint("How many pricing.json entries are user overrides."),
                ["fetchedUtc"] = PstrNullable("When the cached snapshot was fetched (UTC).", "date-time"),
                ["ageHours"] = PnumNullable("The snapshot's age in hours."),
                ["stale"] = Pbool("Whether the snapshot is missing or older than the refresh interval; always false for file."),
                ["refreshing"] = Pbool("Whether a background refresh is running in the server process."),
                ["lastAttemptUtc"] = PstrNullable("When a refresh was last attempted (UTC).", "date-time"),
                ["lastSuccessUtc"] = PstrNullable("When a refresh last succeeded (UTC).", "date-time"),
                ["lastError"] = PstrNullable("Why the last attempt failed."),
                ["lastErrorCode"] = PstrNullable("The last failure's stable code, for example network, timeout, rate_limited, malformed, or a service code such as unknown_provider."),
                ["refreshHours"] = Pint("The refresh interval in hours (1 to 168)."),
                ["overridesWin"] = Pbool("Whether user overrides in pricing.json win over provider prices."),
                ["autoRefresh"] = Pbool("Whether stale snapshots refresh in the background."),
                ["sourceUrl"] = PstrNullable("Where the source's prices come from (a URL or pricing.json)."),
                ["providers"] = Parr(Pstr("An upstream provider id."), "The upstream providers read, in preference order (Weathertop)."),
                ["fallbackProviders"] = Parr(Pstr("An upstream provider id."), "Upstream providers whose prices come from a third-party fallback dataset."),
                ["warnings"] = Parr(Pstr("A warning."), "Warnings from the last successful fetch."),
                ["notices"] = Parr(Pstr("A notice."), "Things a user should know about the effective table.")
            }, new Dictionary<string, object?>
            {
                ["source"] = "weathertop", ["displayName"] = "Weathertop", ["known"] = true, ["remote"] = true, ["usingFallback"] = false,
                ["modelCount"] = 212, ["providerModelCount"] = 190, ["overrideCount"] = 1, ["fetchedUtc"] = "2026-12-22T09:00:00Z", ["ageHours"] = 2.5,
                ["stale"] = false, ["refreshing"] = false, ["lastAttemptUtc"] = "2026-12-22T09:00:00Z", ["lastSuccessUtc"] = "2026-12-22T09:00:00Z",
                ["lastError"] = null, ["lastErrorCode"] = null, ["refreshHours"] = 24, ["overridesWin"] = true, ["autoRefresh"] = true,
                ["sourceUrl"] = "https://weathertop.info", ["providers"] = new[] { "openai", "anthropic", "google", "xai", "google-vertex" },
                ["fallbackProviders"] = new string[0], ["warnings"] = new string[0], ["notices"] = new string[0]
            }, description: "Where usage cost comes from and how fresh it is.");

            s["PricingRefreshResult"] = Obj(new Dictionary<string, M>
            {
                ["source"] = Pstr("The source that was refreshed."),
                ["success"] = Pbool("Whether a new snapshot was fetched and cached."),
                ["skipped"] = Pbool("Whether nothing was fetched because the source needs no refresh (file)."),
                ["message"] = Pstr("A one-line summary."),
                ["errorCode"] = PstrNullable("The failure's stable code."),
                ["modelCount"] = Pint("How many models the new snapshot prices."),
                ["fetchedUtc"] = PstrNullable("When the new snapshot was fetched (UTC).", "date-time"),
                ["warnings"] = Parr(Pstr("A warning."), "Warnings from the fetch."),
                ["fallbackProviders"] = Parr(Pstr("An upstream provider id."), "Upstream providers served from fallback data.")
            }, new Dictionary<string, object?>
            {
                ["source"] = "weathertop", ["success"] = true, ["skipped"] = false, ["message"] = "Weathertop: 190 model prices cached.", ["errorCode"] = null,
                ["modelCount"] = 190, ["fetchedUtc"] = "2026-12-22T09:00:00Z", ["warnings"] = new string[0], ["fallbackProviders"] = new string[0]
            }, description: "The outcome of one pricing refresh.");

            s["PricingProviderSummary"] = Obj(new Dictionary<string, M>
            {
                ["name"] = Pstr("The registry name."),
                ["displayName"] = Pstr("The display name."),
                ["description"] = Pstr("Where its prices come from."),
                ["remote"] = Pbool("Whether it fetches over the network."),
                ["supportsEstimates"] = Pbool("Whether it can price usage exactly (tiers, variants, dated rates)."),
                ["active"] = Pbool("Whether it is the configured source.")
            }, new Dictionary<string, object?> { ["name"] = "weathertop", ["displayName"] = "Weathertop", ["description"] = "Live list prices read hourly from each AI provider's official pricing page (https://weathertop.info).", ["remote"] = true, ["supportsEstimates"] = true, ["active"] = true }, description: "One registered pricing provider.");
        }
    }
}
