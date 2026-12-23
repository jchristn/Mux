namespace Mux.Server.Documentation
{
    using System;
    using System.Collections.Generic;
    using WatsonWebserver.Core.OpenApi;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// OpenAPI route metadata for the operations in the <c>Usage</c> tag. Each field is passed to a route
    /// registration in the matching route registrar.
    /// </summary>
    public static class UsageApiDoc
    {
        /// <summary>Metadata for <c>GET /v3.0/api/usage/summary</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Summary = m => Sec(Init(m, ApiDocTags.Usage,
            "Usage summary",
            "Returns aggregate usage metrics (calls, tokens, cost, latency/TTFT distributions) for a window, optionally filtered by endpoint and/or model. When telemetry is disabled, returns empty metrics.",
            operationId: "getUsageSummary"))
            .WithParameter(Query("range", "Convenience window: `hour`, `day`, `week`, `month`, `quarter` (91 days), `year` (52 weeks), or `all`; any other value is refused with 400. Ignored when `fromUtc` or `toUtc` is supplied.", false, M.String()))
            .WithParameter(Query("fromUtc", "Window start, an ISO 8601 UTC time. Overrides `range`.", false, M.String()))
            .WithParameter(Query("toUtc", "Window end (exclusive), an ISO 8601 UTC time. Overrides `range`.", false, M.String()))
            .WithParameter(Query("endpoint", "Filter to a single endpoint name.", false, M.String()))
            .WithParameter(Query("model", "Filter to a single model.", false, M.String()))
            .WithParameter(Query("session", "Filter to one session id.", false, M.String()))
            .WithParameter(Query("label", "Comma-separated session labels; a call matches when its session has every label.", false, M.String()))
            .WithParameter(Query("tag", "Comma-separated `key:value` session tags; a call matches when its session has every tag.", false, M.String()))
            .WithParameter(Query("callKind", "Filter to one call kind: `primary`, `compaction`, `subagent`, `chat`, or `probe`.", false, M.String()))
            .WithResponse(200, Ok("UsageSummary"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/usage/timeseries</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Timeseries = m => Sec(Init(m, ApiDocTags.Usage,
            "Usage time series",
            "Returns an evenly-spaced series of usage buckets for charting a window (60×1-min for the hour, 96×15-min for the day, 84×2-hour for the week, 60×12-hour for the month, 91×1-day for the quarter, 52×1-week for the year; `all` spans from the oldest matching event in about 90 buckets), optionally filtered by endpoint and/or model. Each bucket's `calls` and `errors` give the calls-by-outcome chart.",
            operationId: "getUsageTimeseries"))
            .WithParameter(Query("range", "Convenience window: `hour`, `day`, `week`, `month`, `quarter` (91 days), `year` (52 weeks), or `all`.", false, M.String()))
            .WithParameter(Query("fromUtc", "Window start, an ISO 8601 UTC time. Overrides `range`.", false, M.String()))
            .WithParameter(Query("toUtc", "Window end (exclusive), an ISO 8601 UTC time. Overrides `range`.", false, M.String()))
            .WithParameter(Query("endpoint", "Filter to a single endpoint name.", false, M.String()))
            .WithParameter(Query("model", "Filter to a single model.", false, M.String()))
            .WithParameter(Query("session", "Filter to one session id.", false, M.String()))
            .WithParameter(Query("label", "Comma-separated session labels; a call matches when its session has every label.", false, M.String()))
            .WithParameter(Query("tag", "Comma-separated `key:value` session tags; a call matches when its session has every tag.", false, M.String()))
            .WithParameter(Query("callKind", "Filter to one call kind: `primary`, `compaction`, `subagent`, `chat`, or `probe`.", false, M.String()))
            .WithParameter(Query("pageNumber", "One-based page number (default 1).", false, M.Integer()))
            .WithParameter(Query("pageSize", "Page size, 1 to 1000 (default: every bucket on one page).", false, M.Integer()))
            .WithResponse(200, OkList("UsageBucket"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/usage/heatmap</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Heatmap = m => Sec(Init(m, ApiDocTags.Usage,
            "Usage token heatmap",
            "Returns the token heatmap for a range on the clock-aligned grid every mux surface draws. `columns` are the x-axis and `rows` the y-axis; cell index i is row-major in display order (row x Columns + column). Time runs left to right: each column is one period in the viewer's local time (labeled along the x-axis) and each row one step within it (labeled on the left). hour = 12 five-minute columns x 5 one-minute rows; day = 24 hour columns x 4 quarter-hour rows; week = 7 day columns x 12 two-hour rows; quarter = 13 Monday-start week columns x 7 weekday rows; year = 52 or 53 Monday-start week columns x 7 weekday rows of daily cells covering the last 364 days, labeled by month; `all` picks the shape from its bucket width (2 to 7 rows) and adds columns back to the oldest matching event. month is a calendar instead: 14 half-day columns (Mon AM, Mon PM, ... Sun PM) x 5 or 6 Monday-start week rows, with a 6th row whenever the last 30 days do not fit in 5 weeks, so the whole window is always shown. `layout` carries every cell's start (`cellStartsUnixMs`) and whether it is outside the window (`outsideWindow`: in the future, or before `windowFromUnixMs`), the label kinds, the instants and invariant-culture labels of every row and column, the columns that may carry a label (`columnLabelAnchors`), and `columnGroup` (columns sharing one label: 2 for half-days); `totalTokens` and `calls` hold one value per cell in the same display order. Changed in 1.7.0: the axes were transposed (rows used to be periods), and `rowMs`, `rowUnit`, and `rowStartsUnixMs` were replaced by `columnUnit`, `rowTimesUnixMs`, `columnTimesUnixMs`, `columnLabelAnchors`, `cellStartsUnixMs`, and `outsideWindow`.",
            operationId: "getUsageHeatmap"))
            .WithParameter(Query("range", "`hour`, `day` (default), `week`, `month`, `quarter`, `year`, or `all`.", false, M.String()))
            .WithParameter(Query("tzOffsetMinutes", "The viewer's UTC offset with JavaScript's sign (`new Date().getTimezoneOffset()`: minutes to add to local time to get UTC, so UTC-5 is `300`). Clamped to -840..840; default 0 (UTC).", false, M.Integer("int32")))
            .WithParameter(Query("endpoint", "Filter to a single endpoint name.", false, M.String()))
            .WithParameter(Query("model", "Filter to a single model.", false, M.String()))
            .WithParameter(Query("label", "Comma-separated session labels; a call matches when its session has every label.", false, M.String()))
            .WithParameter(Query("tag", "Comma-separated `key:value` session tags; a call matches when its session has every tag.", false, M.String()))
            .WithParameter(Query("session", "Filter to one session id.", false, M.String()))
            .WithParameter(Query("callKind", "Filter to one call kind: `primary`, `compaction`, `subagent`, `chat`, or `probe`.", false, M.String()))
            .WithResponse(200, Ok("UsageHeatmap"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/usage/timeseries/split</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> TimeseriesSplit = m => Sec(Init(m, ApiDocTags.Usage,
            "Usage time series split by a dimension",
            "Returns one series per dimension value on the same buckets as `/usage/timeseries`, ranked by total tokens over the window. The top `top` values are kept and the rest are folded into one series keyed `Other` (`isOther` true). Buckets carry totals and timing means, not percentiles.",
            operationId: "getUsageTimeseriesSplit"))
            .WithParameter(Query("dimension", "Split dimension: `model` (default), `endpoint`, `provider`, `command`, or `callkind`.", false, M.String()))
            .WithParameter(Query("top", "How many values to keep before folding the rest into `Other` (1-20, default 6).", false, M.Integer("int32")))
            .WithParameter(Query("range", "Convenience window: `hour`, `day`, `week`, `month`, `quarter` (91 days), `year` (52 weeks), or `all`.", false, M.String()))
            .WithParameter(Query("fromUtc", "Window start, an ISO 8601 UTC time. Overrides `range`.", false, M.String()))
            .WithParameter(Query("toUtc", "Window end (exclusive), an ISO 8601 UTC time. Overrides `range`.", false, M.String()))
            .WithParameter(Query("endpoint", "Filter to a single endpoint name.", false, M.String()))
            .WithParameter(Query("model", "Filter to a single model.", false, M.String()))
            .WithParameter(Query("session", "Filter to one session id.", false, M.String()))
            .WithParameter(Query("callKind", "Filter to one call kind: `primary`, `compaction`, `subagent`, `chat`, or `probe`.", false, M.String()))
            .WithParameter(Query("pageNumber", "One-based page number (default 1).", false, M.Integer()))
            .WithParameter(Query("pageSize", "Page size, 1 to 1000 (default: every series on one page).", false, M.Integer()))
            .WithResponse(200, OkList("UsageSeries"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/usage/errors</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Errors = m => Sec(Init(m, ApiDocTags.Usage,
            "Usage failures by error code",
            "Counts the failed calls in a window by error code, most frequent first. Failures with no recorded code are counted under `unknown`.",
            operationId: "getUsageErrors"))
            .WithParameter(Query("range", "Convenience window: `hour`, `day`, `week`, `month`, `quarter` (91 days), `year` (52 weeks), or `all`.", false, M.String()))
            .WithParameter(Query("fromUtc", "Window start, an ISO 8601 UTC time. Overrides `range`.", false, M.String()))
            .WithParameter(Query("toUtc", "Window end (exclusive), an ISO 8601 UTC time. Overrides `range`.", false, M.String()))
            .WithParameter(Query("endpoint", "Filter to a single endpoint name.", false, M.String()))
            .WithParameter(Query("model", "Filter to a single model.", false, M.String()))
            .WithParameter(Query("session", "Filter to one session id.", false, M.String()))
            .WithParameter(Query("label", "Comma-separated session labels; a call matches when its session has every label.", false, M.String()))
            .WithParameter(Query("tag", "Comma-separated `key:value` session tags; a call matches when its session has every tag.", false, M.String()))
            .WithParameter(Query("callKind", "Filter to one call kind: `primary`, `compaction`, `subagent`, `chat`, or `probe`.", false, M.String()))
            .WithParameter(Query("pageNumber", "One-based page number (default 1).", false, M.Integer()))
            .WithParameter(Query("pageSize", "Page size, 1 to 1000 (default 25).", false, M.Integer()))
            .WithResponse(200, OkList("UsageErrorCount"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/usage/breakdown</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Breakdown = m => Sec(Init(m, ApiDocTags.Usage,
            "Usage breakdown",
            "Returns usage grouped by a dimension (`model`, `endpoint`, `callKind`, …) for a window.",
            operationId: "getUsageBreakdown"))
            .WithParameter(Query("dimension", "Group-by dimension: `model` (default), `endpoint`, or `callKind`.", false, M.String()))
            .WithParameter(Query("range", "Convenience window: `hour`, `day`, `week`, `month`, `quarter` (91 days), `year` (52 weeks), or `all`.", false, M.String()))
            .WithParameter(Query("endpoint", "Filter to a single endpoint name.", false, M.String()))
            .WithParameter(Query("model", "Filter to a single model.", false, M.String()))
            .WithParameter(Query("fromUtc", "Window start, an ISO 8601 UTC time. Overrides `range`.", false, M.String()))
            .WithParameter(Query("toUtc", "Window end (exclusive), an ISO 8601 UTC time. Overrides `range`.", false, M.String()))
            .WithParameter(Query("session", "Filter to one session id.", false, M.String()))
            .WithParameter(Query("label", "Comma-separated session labels; a call matches when its session has every label.", false, M.String()))
            .WithParameter(Query("tag", "Comma-separated `key:value` session tags; a call matches when its session has every tag.", false, M.String()))
            .WithParameter(Query("callKind", "Filter to one call kind: `primary`, `compaction`, `subagent`, `chat`, or `probe`.", false, M.String()))
            .WithParameter(Query("pageNumber", "One-based page number (default 1).", false, M.Integer()))
            .WithParameter(Query("pageSize", "Page size, 1 to 1000 (default 25).", false, M.Integer()))
            .WithResponse(200, OkList("UsageBreakdownRow"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/usage/events</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Events = m => Sec(Init(m, ApiDocTags.Usage,
            "Usage event history",
            "Returns a page of raw usage events, newest first, with derived cost. With usage history turned off the page is empty.",
            operationId: "listUsageEvents"))
            .WithParameter(Query("range", "Convenience window: `hour`, `day`, `week`, `month`, `quarter` (91 days), `year` (52 weeks), or `all`.", false, M.String()))
            .WithParameter(Query("fromUtc", "Window start, an ISO 8601 UTC time. Overrides `range`.", false, M.String()))
            .WithParameter(Query("toUtc", "Window end (exclusive), an ISO 8601 UTC time. Overrides `range`.", false, M.String()))
            .WithParameter(Query("endpoint", "Filter to a single endpoint name.", false, M.String()))
            .WithParameter(Query("model", "Filter to a single model.", false, M.String()))
            .WithParameter(Query("session", "Filter to one session id.", false, M.String()))
            .WithParameter(Query("label", "Comma-separated session labels.", false, M.String()))
            .WithParameter(Query("tag", "Comma-separated `key:value` session tags.", false, M.String()))
            .WithParameter(Query("callKind", "Filter to one call kind.", false, M.String()))
            .WithParameter(Query("success", "`true` or `false`.", false, M.Boolean()))
            .WithParameter(Query("pageNumber", "1-based page number (default 1).", false, M.Integer()))
            .WithParameter(Query("pageSize", "Rows per page, 1 to 500 (default 25).", false, M.Integer()))
            .WithResponse(200, OkList("UsageEventRow"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>DELETE /v3.0/api/usage/events/{id}</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> EventsDelete = m => Sec(Init(m, ApiDocTags.Usage,
            "Delete a usage event",
            "Deletes one usage event.",
            operationId: "deleteUsageEvent"))
            .WithParameter(PathParam("id", "The numeric usage event id; a value that is not an integer answers 400.", M.Integer("int64")))
            .WithResponse(200, Ok("DeletedCountResponse"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>DELETE /v3.0/api/usage/events</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> EventsDeleteByFilter = m => Sec(Init(m, ApiDocTags.Usage,
            "Delete usage events by filter",
            "Deletes every usage event the filter matches and returns how many. At least one filter is required; `range=all` deletes every event.",
            operationId: "deleteUsageEvents"))
            .WithParameter(Query("range", "Convenience window: `hour`, `day`, `week`, `month`, `quarter` (91 days), `year` (52 weeks), or `all`.", false, M.String()))
            .WithParameter(Query("fromUtc", "Window start, an ISO 8601 UTC time. Overrides `range`.", false, M.String()))
            .WithParameter(Query("toUtc", "Window end (exclusive), an ISO 8601 UTC time. Overrides `range`.", false, M.String()))
            .WithParameter(Query("endpoint", "Filter to a single endpoint name.", false, M.String()))
            .WithParameter(Query("model", "Filter to a single model.", false, M.String()))
            .WithParameter(Query("session", "Filter to one session id.", false, M.String()))
            .WithParameter(Query("label", "Comma-separated session labels.", false, M.String()))
            .WithParameter(Query("tag", "Comma-separated `key:value` session tags.", false, M.String()))
            .WithParameter(Query("callKind", "Filter to one call kind.", false, M.String()))
            .WithParameter(Query("success", "`true` or `false`.", false, M.Boolean()))
            .WithResponse(200, Ok("DeletedCountResponse"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/usage/filters</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Filters = m => Sec(Init(m, ApiDocTags.Usage,
            "Usage filter values",
            "Returns the distinct endpoints and models seen in the telemetry store (for populating filter controls), plus whether telemetry is enabled.",
            operationId: "getUsageFilters"))
            .WithResponse(200, Ok("UsageFiltersDto"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/pricing/models</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> PricingGet = m => Paged(Sec(Init(m, ApiDocTags.Usage,
            "List model pricing",
            "Returns a page of the effective per-model prices (USD per million tokens) usage is priced with: `pricing.json` when the pricing source is `file`, otherwise the source's cached prices with your `pricing.json` overrides on top. `origin` says where each price came from. Works whether or not usage telemetry is on.",
            operationId: "listModelPricing")), "modelId, inputPerMTok, outputPerMTok")
            .WithResponse(200, OkList("ModelPricingDto"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/pricing/models/{modelId}</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> PricingGetOne = m => Sec(Init(m, ApiDocTags.Usage,
            "Read one model's pricing",
            "Returns one model's prices.",
            operationId: "getModelPricing"))
            .WithParameter(PathParam("modelId", "The model id."))
            .WithResponse(200, Ok("ModelPricingDto"))
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>PUT /v3.0/api/pricing/models/{modelId}</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> PricingPut = m => Sec(Init(m, ApiDocTags.Usage,
            "Set one model's pricing",
            "Creates or replaces one model's prices in `pricing.json`. Other models are not touched. With a pricing provider as the source, the entry is an override that wins over the provider's price (unless `pricing.overridesWin` is false). Negative prices are refused with 400.",
            operationId: "setModelPricing"))
            .WithParameter(PathParam("modelId", "The model id."))
            .WithRequestBody(Body("ModelPricingDto", "The prices (`modelId` in the body is ignored)."))
            .WithResponse(200, Ok("ModelPricingDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>DELETE /v3.0/api/pricing/models/{modelId}</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> PricingDelete = m => Sec(Init(m, ApiDocTags.Usage,
            "Delete one model's pricing",
            "Removes one model's entry from `pricing.json` and returns it. With a pricing provider as the source, the model falls back to the provider's price. 404 when `pricing.json` has no entry for the model.",
            operationId: "deleteModelPricing"))
            .WithParameter(PathParam("modelId", "The model id."))
            .WithResponse(200, Ok("ModelPricingDto"))
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());
    }
}
