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

        private static readonly JsonSerializerOptions _JsonOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        private readonly ListPager<ModelPricingDto> _PricingPager = new ListPager<ModelPricingDto>().Sort("modelId", p => p.ModelId).Sort("inputPerMTok", p => p.InputPerMTok).Sort("outputPerMTok", p => p.OutputPerMTok).Search(p => p.ModelId);

        private readonly string? _ApiKey;
        private readonly UsageQueryService? _Query;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="apiKey">Configured API key, or null for no-auth.</param>
        /// <param name="query">The usage query service, or null when telemetry is disabled.</param>
        public UsageRoutes(string? apiKey, UsageQueryService? query)
        {
            _ApiKey = apiKey;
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
                if (_Query == null)
                {
                    req.Http.Response.StatusCode = 200;
                    return (object)new UsageSummary();
                }

                UsageFilter filter = BuildFilter(req.Http);
                UsageSummary summary = await _Query.GetSummaryAsync(filter, CancellationToken.None).ConfigureAwait(false);
                req.Http.Response.StatusCode = 200;
                return (object)summary;
            }, Documentation.UsageApiDoc.Summary);

            routes.Get("/v3.0/api/usage/timeseries", async (req) =>
            {
                if (_Query == null)
                {
                    req.Http.Response.StatusCode = 200;
                    return (object)new ListResponse<UsageBucket>(new List<UsageBucket>());
                }

                UsageFilter filter = BuildFilter(req.Http);
                // Derive an aligned, fixed-granularity window from the range so the series has a fixed number
                // of evenly-spaced slices (60 x 1-min for the hour, 96 x 15-min for the day, 84 x 2-hour for
                // the week, 60 x 12-hour for the month). Overrides the coarse window BuildFilter set.
                long bucketMs = await ResolveTimeseriesWindowAsync(req.Http, filter, _Query).ConfigureAwait(false);
                List<UsageBucket> buckets = await _Query.GetTimeseriesAsync(filter, bucketMs, CancellationToken.None).ConfigureAwait(false);
                req.Http.Response.StatusCode = 200;
                return (object)new ListResponse<UsageBucket>(buckets, true);
            }, Documentation.UsageApiDoc.Timeseries);

            routes.Get("/v3.0/api/usage/timeseries/split", async (req) =>
            {
                if (_Query == null)
                {
                    req.Http.Response.StatusCode = 200;
                    return (object)new ListResponse<UsageSeries>(new List<UsageSeries>());
                }

                string dimension = req.Http.Request.Query.Elements["dimension"] ?? "model";
                int top = ParseInt(req.Http.Request.Query.Elements["top"], 6);
                UsageFilter filter = BuildFilter(req.Http);
                long bucketMs = await ResolveTimeseriesWindowAsync(req.Http, filter, _Query).ConfigureAwait(false);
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
                UsageRange range = UsageWindow.ParseRange(req.Http.Request.Query.Elements["range"], UsageRange.Day);
                int offset = UsageHeatmapLayout.FromJavaScriptOffset(ParseInt(req.Http.Request.Query.Elements["tzOffsetMinutes"], 0));
                long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                if (_Query == null)
                {
                    req.Http.Response.StatusCode = 200;
                    return (object)new UsageHeatmap(UsageHeatmapLayout.Compute(range, now, offset));
                }

                // Only the non-time constraints matter: the layout sets the window.
                UsageFilter filter = BuildFilter(req.Http);
                filter.FromUnixMs = 0;
                filter.ToUnixMs = 0;
                UsageHeatmap heatmap = await _Query.GetHeatmapAsync(range, filter, now, offset, CancellationToken.None).ConfigureAwait(false);
                req.Http.Response.StatusCode = 200;
                return (object)heatmap;
            }, Documentation.UsageApiDoc.Heatmap);

            routes.Get("/v3.0/api/usage/errors", async (req) =>
            {
                if (_Query == null)
                {
                    req.Http.Response.StatusCode = 200;
                    return (object)new ListResponse<UsageErrorCount>(new List<UsageErrorCount>());
                }

                UsageFilter filter = BuildFilter(req.Http);
                List<UsageErrorCount> counts = await _Query.GetErrorCountsAsync(filter, CancellationToken.None).ConfigureAwait(false);
                req.Http.Response.StatusCode = 200;
                return (object)new ListResponse<UsageErrorCount>(counts);
            }, Documentation.UsageApiDoc.Errors);

            routes.Get("/v3.0/api/usage/breakdown", async (req) =>
            {
                if (_Query == null)
                {
                    req.Http.Response.StatusCode = 200;
                    return (object)new ListResponse<UsageBreakdownRow>(new List<UsageBreakdownRow>());
                }

                string dimension = req.Http.Request.Query.Elements["dimension"] ?? "model";
                UsageFilter filter = BuildFilter(req.Http);
                List<UsageBreakdownRow> rows = await _Query.GetBreakdownAsync(dimension, filter, CancellationToken.None).ConfigureAwait(false);
                req.Http.Response.StatusCode = 200;
                return (object)new ListResponse<UsageBreakdownRow>(rows);
            }, Documentation.UsageApiDoc.Breakdown);

            routes.Get("/v3.0/api/usage/events", async (req) =>
            {
                if (_Query == null)
                {
                    req.Http.Response.StatusCode = 200;
                    return (object)new UsageEventPage();
                }

                UsageFilter filter = BuildFilter(req.Http);
                int page = ParseInt(req.Http.Request.Query.Elements["page"], 1);
                int pageSize = ParseInt(req.Http.Request.Query.Elements["pageSize"], 25);
                UsageEventPage result = await _Query.GetEventsAsync(filter, page, pageSize, CancellationToken.None).ConfigureAwait(false);
                req.Http.Response.StatusCode = 200;
                return (object)result;
            }, Documentation.UsageApiDoc.Events);

            routes.Delete("/v3.0/api/usage/events", async (req) =>
            {
                if (_Query == null)
                {
                    req.Http.Response.StatusCode = 200;
                    return (object)new ApiError("Unavailable", "Usage telemetry is disabled.");
                }

                string? idText = req.Http.Request.Query.Elements["id"];
                if (!long.TryParse(idText, NumberStyles.Integer, CultureInfo.InvariantCulture, out long id))
                {
                    req.Http.Response.StatusCode = 400;
                    return (object)new ApiError("BadRequest", "A numeric 'id' query parameter is required.");
                }

                try
                {
                    int deleted = await _Query.DeleteEventAsync(id, CancellationToken.None).ConfigureAwait(false);
                    req.Http.Response.StatusCode = 200;
                    return (object)new UsageDeleteResult { Deleted = deleted };
                }
                catch (Exception ex)
                {
                    req.Http.Response.StatusCode = 500;
                    return (object)new ApiError("DeleteFailed", "Failed to delete usage event: " + ex.Message);
                }
            }, Documentation.UsageApiDoc.EventsDelete);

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

        private object Unauthorized()
        {
            return new ApiError("Unauthorized", "Authentication required.");
        }

        private static UsageFilter BuildFilter(WatsonWebserver.Core.HttpContextBase ctx)
        {
            UsageFilter filter = new UsageFilter();

            long from = ParseLong(ctx.Request.Query.Elements["from"], 0);
            long to = ParseLong(ctx.Request.Query.Elements["to"], 0);

            // A `range` keyword (hour/day/week/month/quarter/year/all) is a convenience: when explicit from/to are
            // not supplied, derive the window from the server clock ("all" leaves it unbounded). Explicit from/to
            // always win.
            string? range = ctx.Request.Query.Elements["range"];
            if (from == 0 && to == 0 && !string.IsNullOrWhiteSpace(range))
            {
                long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                long span = UsageWindow.NaturalSpanMs(range);
                if (span > 0)
                {
                    filter.FromUnixMs = nowMs - span;
                    filter.ToUnixMs = nowMs;
                }
            }
            else
            {
                filter.FromUnixMs = from;
                filter.ToUnixMs = to;
            }

            filter.EndpointName = NullIfBlank(ctx.Request.Query.Elements["endpoint"]);
            filter.Model = NullIfBlank(ctx.Request.Query.Elements["model"]);
            filter.SessionId = NullIfBlank(ctx.Request.Query.Elements["session"]);

            // Labels and tags are comma-separated. Labels: `label=wip,customer-acme`. Tags: `tag=env:prod,tier:gold`.
            List<string> labels = ParseLabels(ctx.Request.Query.Elements["label"]);
            if (labels.Count > 0)
            {
                filter.Labels = labels;
            }

            List<Mux.Core.Sessions.SessionTag> tags = ParseTags(ctx.Request.Query.Elements["tag"]);
            if (tags.Count > 0)
            {
                filter.Tags = tags;
            }

            string? callKind = ctx.Request.Query.Elements["callKind"];
            if (!string.IsNullOrWhiteSpace(callKind) && Enum.TryParse(callKind, true, out UsageCallKindEnum parsedKind))
            {
                filter.CallKind = parsedKind;
            }

            string? success = ctx.Request.Query.Elements["success"];
            if (!string.IsNullOrWhiteSpace(success) && bool.TryParse(success, out bool parsedSuccess))
            {
                filter.Success = parsedSuccess;
            }

            return filter;
        }

        /// <summary>
        /// Resolves an aligned, fixed-granularity window for the time series and returns the bucket width in
        /// milliseconds. The window is snapped to the bucket grid and sized to a fixed slice count per range:
        /// hour = 60 x 1-minute, day = 96 x 15-minute, week = 84 x 2-hour, month = 60 x 12-hour. An explicit
        /// from/to (custom range) is honored with a bucket width chosen for roughly 90 slices. The resolved
        /// window is written back onto <paramref name="filter"/> (From/To), overriding the coarse window.
        /// </summary>
        private static async Task<long> ResolveTimeseriesWindowAsync(WatsonWebserver.Core.HttpContextBase ctx, UsageFilter filter, UsageQueryService query)
        {
            long explicitFrom = ParseLong(ctx.Request.Query.Elements["from"], 0);
            long explicitTo = ParseLong(ctx.Request.Query.Elements["to"], 0);

            if (explicitFrom > 0 && explicitTo > explicitFrom)
            {
                long span = explicitTo - explicitFrom;
                long width = UsageWindow.NiceBucketMs(span / 90L);
                filter.FromUnixMs = explicitFrom;
                filter.ToUnixMs = explicitTo;
                return width;
            }

            string? rangeKey = ctx.Request.Query.Elements["range"];
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

            // "All time" spans from the oldest matching event to now; with no events it falls back to the day grid.
            if (UsageWindow.ParseRange(rangeKey, UsageRange.Day) == UsageRange.All)
            {
                UsageWindow all = await query.ResolveWindowAsync(UsageRange.All, filter, now, CancellationToken.None).ConfigureAwait(false);
                filter.FromUnixMs = all.FromUnixMs;
                filter.ToUnixMs = all.ToUnixMs - 1;
                return all.BucketMs;
            }

            UsageWindow.Bucketing(rangeKey, out long bucketMs, out int count);
            long lastStart = (now / bucketMs) * bucketMs;
            long firstStart = lastStart - ((count - 1) * bucketMs);
            filter.FromUnixMs = firstStart;
            filter.ToUnixMs = lastStart + bucketMs - 1;
            return bucketMs;
        }

        private static long ParseLong(string? value, long fallback)
        {
            return long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed) ? parsed : fallback;
        }

        private static int ParseInt(string? value, int fallback)
        {
            return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) ? parsed : fallback;
        }

        private static string? NullIfBlank(string? value)
        {
            return string.IsNullOrWhiteSpace(value) ? null : value;
        }

        // Splits a comma-separated label parameter and normalizes each entry, dropping any that fail
        // normalization. Duplicates (case-insensitive) are collapsed.
        private static List<string> ParseLabels(string? raw)
        {
            List<string> labels = new List<string>();
            if (string.IsNullOrWhiteSpace(raw))
            {
                return labels;
            }

            foreach (string part in raw.Split(','))
            {
                if (Mux.Core.Sessions.SessionMetadataNormalizer.TryNormalizeLabel(part, out string normalized, out _))
                {
                    if (!labels.Exists(l => string.Equals(l, normalized, System.StringComparison.OrdinalIgnoreCase)))
                    {
                        labels.Add(normalized);
                    }
                }
            }

            return labels;
        }

        // Splits a comma-separated tag parameter (`key:value,key:value`) and normalizes each `key:value`,
        // dropping any that fail parsing.
        private static List<Mux.Core.Sessions.SessionTag> ParseTags(string? raw)
        {
            List<Mux.Core.Sessions.SessionTag> tags = new List<Mux.Core.Sessions.SessionTag>();
            if (string.IsNullOrWhiteSpace(raw))
            {
                return tags;
            }

            foreach (string part in raw.Split(','))
            {
                if (Mux.Core.Sessions.SessionMetadataNormalizer.TryParseTag(part, out Mux.Core.Sessions.SessionTag? tag, out _) && tag != null)
                {
                    tags.Add(tag);
                }
            }

            return tags;
        }

        #endregion
    }
}
