namespace Mux.Server.Routes
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Enums;
    using Mux.Core.Settings;
    using Mux.Core.Telemetry;
    using Mux.Server.Exceptions;
    using Mux.Server.Http;
    using Mux.Server.Models;
    using WatsonWebserver;
    using WatsonWebserver.Core;

    /// <summary>
    /// Read-only usage-telemetry routes plus the pricing read/write surface. Summaries, time series,
    /// breakdowns, and the paginated event history all read the shared SQLite store through a
    /// <see cref="UsageQueryService"/>; when telemetry is disabled the query endpoints return empty results
    /// with an <c>enabled: false</c> signal so the dashboard shows an explanatory empty state rather than an
    /// error. Pricing is served from <c>pricing.json</c> independently of telemetry, so it works either way.
    /// </summary>
    public sealed class UsageRoutes
    {
        #region Private-Members

        private readonly ListPager<ModelPricingDto> _PricingPager = new ListPager<ModelPricingDto>().Sort("modelId", p => p.ModelId).Sort("inputPerMTok", p => p.InputPerMTok).Sort("outputPerMTok", p => p.OutputPerMTok).Search(p => p.ModelId);

        private readonly UsageQueryService? _Query;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="query">The usage query service, or null when telemetry is disabled.</param>
        public UsageRoutes(UsageQueryService? query)
        {
            _Query = query;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Register routes.
        /// </summary>
        /// <param name="routes">The route builder.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="routes"/> is null.</exception>
        public void Register(RouteBuilder routes)
        {
            if (routes == null) throw new ArgumentNullException(nameof(routes));

            routes.Get("/v3.0/api/usage/summary", async (req) =>
            {
                UsageFilterParser.ValidateRange(req.Http);
                if (_Query == null)
                {
                    req.Http.Response.StatusCode = 200;
                    return (object)new UsageSummary();
                }

                UsageFilter filter = UsageFilterParser.Build(req.Http);
                UsageSummary summary = await _Query.GetSummaryAsync(filter, CancellationToken.None).ConfigureAwait(false);
                req.Http.Response.StatusCode = 200;
                return (object)summary;
            }, Documentation.UsageApiDoc.Summary);

            routes.Get("/v3.0/api/usage/timeseries", async (req) =>
            {
                UsageFilterParser.ValidateRange(req.Http);
                if (_Query == null)
                {
                    req.Http.Response.StatusCode = 200;
                    return (object)new ListResponse<UsageBucket>(new List<UsageBucket>());
                }

                UsageFilter filter = UsageFilterParser.Build(req.Http);
                // Derive an aligned, fixed-granularity window from the range so the series has a fixed number
                // of evenly-spaced slices (60 x 1-min for the hour, 96 x 15-min for the day, 84 x 2-hour for
                // the week, 60 x 12-hour for the month). Overrides the coarse window BuildFilter set.
                long bucketMs = await UsageFilterParser.ResolveTimeseriesWindowAsync(req.Http, filter, _Query).ConfigureAwait(false);
                List<UsageBucket> buckets = await _Query.GetTimeseriesAsync(filter, bucketMs, CancellationToken.None).ConfigureAwait(false);
                req.Http.Response.StatusCode = 200;
                return (object)new ListResponse<UsageBucket>(buckets, true);
            }, Documentation.UsageApiDoc.Timeseries);

            routes.Get("/v3.0/api/usage/timeseries/split", async (req) =>
            {
                UsageFilterParser.ValidateRange(req.Http);
                if (_Query == null)
                {
                    req.Http.Response.StatusCode = 200;
                    return (object)new ListResponse<UsageSeries>(new List<UsageSeries>());
                }

                string dimension = req.Http.Request.Query.Elements["dimension"] ?? "model";
                int top = UsageFilterParser.Int(req.Http, "top", 6);
                UsageFilter filter = UsageFilterParser.Build(req.Http);
                long bucketMs = await UsageFilterParser.ResolveTimeseriesWindowAsync(req.Http, filter, _Query).ConfigureAwait(false);
                try
                {
                    List<UsageSeries> series = await _Query.GetSplitTimeseriesAsync(dimension, filter, bucketMs, top, CancellationToken.None).ConfigureAwait(false);
                    req.Http.Response.StatusCode = 200;
                    return (object)new ListResponse<UsageSeries>(series, true);
                }
                catch (ArgumentException ex)
                {
                    req.Http.Response.StatusCode = 400;
                    return (object)new ApiError("BadRequest", ex.Message);
                }
            }, Documentation.UsageApiDoc.TimeseriesSplit);

            routes.Get("/v3.0/api/usage/heatmap", async (req) =>
            {
                UsageFilterParser.ValidateRange(req.Http);
                UsageRange range = UsageWindow.ParseRange(req.Http.Request.Query.Elements["range"], UsageRange.Day);
                int offset = UsageHeatmapLayout.FromJavaScriptOffset(UsageFilterParser.Int(req.Http, "tzOffsetMinutes", 0));
                long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                if (_Query == null)
                {
                    req.Http.Response.StatusCode = 200;
                    return (object)new UsageHeatmap(UsageHeatmapLayout.Compute(range, now, offset));
                }

                // Only the non-time constraints matter: the layout sets the window.
                UsageFilter filter = UsageFilterParser.Build(req.Http);
                filter.FromUnixMs = 0;
                filter.ToUnixMs = 0;
                UsageHeatmap heatmap = await _Query.GetHeatmapAsync(range, filter, now, offset, CancellationToken.None).ConfigureAwait(false);
                req.Http.Response.StatusCode = 200;
                return (object)heatmap;
            }, Documentation.UsageApiDoc.Heatmap);

            routes.Get("/v3.0/api/usage/errors", async (req) =>
            {
                UsageFilterParser.ValidateRange(req.Http);
                if (_Query == null)
                {
                    req.Http.Response.StatusCode = 200;
                    return (object)new ListResponse<UsageErrorCount>(new List<UsageErrorCount>());
                }

                UsageFilter filter = UsageFilterParser.Build(req.Http);
                List<UsageErrorCount> counts = await _Query.GetErrorCountsAsync(filter, CancellationToken.None).ConfigureAwait(false);
                req.Http.Response.StatusCode = 200;
                return (object)new ListResponse<UsageErrorCount>(counts);
            }, Documentation.UsageApiDoc.Errors);

            routes.Get("/v3.0/api/usage/breakdown", async (req) =>
            {
                UsageFilterParser.ValidateRange(req.Http);
                if (_Query == null)
                {
                    req.Http.Response.StatusCode = 200;
                    return (object)new ListResponse<UsageBreakdownRow>(new List<UsageBreakdownRow>());
                }

                string dimension = req.Http.Request.Query.Elements["dimension"] ?? "model";
                UsageFilter filter = UsageFilterParser.Build(req.Http);
                List<UsageBreakdownRow> rows = await _Query.GetBreakdownAsync(dimension, filter, CancellationToken.None).ConfigureAwait(false);
                req.Http.Response.StatusCode = 200;
                return (object)new ListResponse<UsageBreakdownRow>(rows);
            }, Documentation.UsageApiDoc.Breakdown);

            routes.Get("/v3.0/api/usage/filters", async (req) =>
            {
                UsageFiltersDto dto = new UsageFiltersDto { Enabled = _Query != null };
                if (_Query != null)
                {
                    dto.Endpoints = await _Query.GetEndpointsAsync(CancellationToken.None).ConfigureAwait(false);
                    dto.Models = await _Query.GetModelsAsync(CancellationToken.None).ConfigureAwait(false);
                    dto.Labels = await _Query.GetLabelsAsync(CancellationToken.None).ConfigureAwait(false);
                    List<Mux.Core.Sessions.SessionTag> tags = await _Query.GetTagsAsync(CancellationToken.None).ConfigureAwait(false);
                    foreach (Mux.Core.Sessions.SessionTag tag in tags)
                    {
                        dto.Tags.Add(new UsageTagDto { Key = tag.Key, Value = tag.Value });
                    }
                }

                req.Http.Response.StatusCode = 200;
                return (object)dto;
            }, Documentation.UsageApiDoc.Filters);

            routes.Add(HttpMethod.GET, "/v3.0/api/pricing/models", RouteOperationEnum.Read, Documentation.UsageApiDoc.PricingGet, ListPricingAsync);
            routes.Add(HttpMethod.GET, "/v3.0/api/pricing/models/{modelId}", RouteOperationEnum.Read, Documentation.UsageApiDoc.PricingGetOne, GetPricingAsync);
            routes.Add(HttpMethod.PUT, "/v3.0/api/pricing/models/{modelId}", RouteOperationEnum.Write, Documentation.UsageApiDoc.PricingPut, PutPricingAsync);
            routes.Add(HttpMethod.DELETE, "/v3.0/api/pricing/models/{modelId}", RouteOperationEnum.Write, Documentation.UsageApiDoc.PricingDelete, DeletePricingAsync);
        }

        #endregion

        #region Private-Methods

        private Task ListPricingAsync(HttpContextBase ctx)
        {
            IEnumerable<ModelPricingDto> items = SettingsLoader.LoadPricing().Models.Select(kv => PricingDto(kv.Key, kv.Value));
            return Api.OkAsync(ctx, _PricingPager.Page(ctx, items));
        }

        private Task GetPricingAsync(HttpContextBase ctx)
        {
            string modelId = Api.Path(ctx, "modelId");
            if (!SettingsLoader.LoadPricing().Models.TryGetValue(modelId, out ModelPricing? pricing) || pricing == null) throw new ResourceNotFoundException("No pricing for model '" + modelId + "'.");
            return Api.OkAsync(ctx, PricingDto(modelId, pricing));
        }

        private async Task PutPricingAsync(HttpContextBase ctx)
        {
            string modelId = Api.Path(ctx, "modelId").Trim();
            ModelPricingDto body = Api.ReadJson<ModelPricingDto>(ctx);
            if (body.InputPerMTok < 0) throw InvalidInputException.ForField("inputPerMTok", "OutOfRange", "inputPerMTok must be 0 or more.");
            if (body.CachedInputPerMTok < 0) throw InvalidInputException.ForField("cachedInputPerMTok", "OutOfRange", "cachedInputPerMTok must be 0 or more.");
            if (body.OutputPerMTok < 0) throw InvalidInputException.ForField("outputPerMTok", "OutOfRange", "outputPerMTok must be 0 or more.");
            ModelPricing pricing = new ModelPricing(body.InputPerMTok, body.CachedInputPerMTok, body.OutputPerMTok);
            await Pricing(ctx).SetAsync(modelId, pricing, ctx.Token).ConfigureAwait(false);
            await Api.OkAsync(ctx, PricingDto(modelId, pricing)).ConfigureAwait(false);
        }

        private async Task DeletePricingAsync(HttpContextBase ctx)
        {
            string modelId = Api.Path(ctx, "modelId");
            if (!SettingsLoader.LoadPricing().Models.TryGetValue(modelId, out ModelPricing? pricing) || pricing == null) throw new ResourceNotFoundException("No pricing for model '" + modelId + "'.");
            await Pricing(ctx).RemoveAsync(modelId, ctx.Token).ConfigureAwait(false);
            await Api.OkAsync(ctx, PricingDto(modelId, pricing)).ConfigureAwait(false);
        }

        private static PricingMutations Pricing(HttpContextBase ctx)
        {
            return new PricingMutations(SettingsLoader.GetConfigDirectory(), Api.Context(ctx).IsRelayed ? EndpointChangeOriginEnum.Relay : EndpointChangeOriginEnum.Rest);
        }

        private static ModelPricingDto PricingDto(string modelId, ModelPricing pricing)
        {
            return new ModelPricingDto { ModelId = modelId, InputPerMTok = pricing.InputPerMTok, CachedInputPerMTok = pricing.CachedInputPerMTok, OutputPerMTok = pricing.OutputPerMTok };
        }

        #endregion
    }
}
