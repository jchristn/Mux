namespace Mux.Server.Documentation
{
    using System.Collections.Generic;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// Registers the reusable component schemas (with example values) used by the <c>Usage</c> operations.
    /// </summary>
    internal static class UsageSchemas
    {
        /// <summary>
        /// Adds this registrar's schemas to <paramref name="s"/>, keyed by component name.
        /// </summary>
        /// <param name="s">The <c>components.schemas</c> dictionary being built.</param>
        internal static void Register(Dictionary<string, M> s)
        {
            s["UsageFiltersDto"] = Obj(new Dictionary<string, M>
            {
                ["Enabled"] = Pbool("Whether usage telemetry is enabled and queryable."),
                ["Endpoints"] = Parr(Pstr("An endpoint name."), "The distinct endpoint names seen in the store."),
                ["Models"] = Parr(Pstr("A model."), "The distinct models seen in the store.")
            }, new Dictionary<string, object?> { ["Enabled"] = true, ["Endpoints"] = new object[] { "openai-gpt4o", "local-ollama" }, ["Models"] = new object[] { "gpt-4o", "qwen2.5-coder:7b" } });

            s["UsageDeleteResult"] = Obj(new Dictionary<string, M>
            {
                ["Deleted"] = Pint("The number of rows deleted (0 or 1 for a single-id delete).")
            }, new Dictionary<string, object?> { ["Deleted"] = 1 });

            s["UsageDistribution"] = Obj(new Dictionary<string, M>
            {
                ["Min"] = Pnum("Minimum."),
                ["Avg"] = Pnum("Average."),
                ["P95"] = Pnum("95th percentile."),
                ["P99"] = Pnum("99th percentile."),
                ["Max"] = Pnum("Maximum."),
                ["Count"] = Pint("Sample count.")
            }, new Dictionary<string, object?> { ["Min"] = 120, ["Avg"] = 240, ["P95"] = 610, ["P99"] = 820, ["Max"] = 900, ["Count"] = 42 }, description: "A min/avg/p95/p99/max distribution.");

            s["UsageMetrics"] = Obj(new Dictionary<string, M>
            {
                ["Calls"] = Pint("Number of calls."),
                ["Errors"] = Pint("Number of failed calls."),
                ["ErrorRate"] = Pnum("Fraction of calls that failed (0–1)."),
                ["InputTokens"] = Pint("Prompt tokens.", "int64"),
                ["CachedTokens"] = Pint("Cached prompt tokens.", "int64"),
                ["OutputTokens"] = Pint("Completion tokens.", "int64"),
                ["TotalTokens"] = Pint("Total tokens.", "int64"),
                ["CostUsd"] = Pnum("Estimated cost in USD."),
                ["AvgTtftMs"] = Pnum("Average time-to-first-token (ms)."),
                ["AvgTotalMs"] = Pnum("Average total latency (ms)."),
                ["AvgStreamMs"] = Pnum("Average streaming duration (ms)."),
                ["AvgTokensPerSec"] = Pnum("Average output throughput (tokens/second)."),
                ["TotalMsDist"] = Ref("UsageDistribution"),
                ["TtftMsDist"] = Ref("UsageDistribution"),
                ["StreamMsDist"] = Ref("UsageDistribution"),
                ["ThroughputDist"] = Ref("UsageDistribution")
            }, new Dictionary<string, object?>
            {
                ["Calls"] = 42, ["Errors"] = 0, ["ErrorRate"] = 0.0, ["InputTokens"] = 50400, ["CachedTokens"] = 0,
                ["OutputTokens"] = 13400, ["TotalTokens"] = 63800, ["CostUsd"] = 0.1912, ["AvgTtftMs"] = 240,
                ["AvgTotalMs"] = 812, ["AvgStreamMs"] = 572, ["AvgTokensPerSec"] = 23.4
            }, description: "Aggregate usage metrics.");

            s["UsageSummary"] = Obj(new Dictionary<string, M>
            {
                ["FromUnixMs"] = Pint("Window start (Unix ms).", "int64"),
                ["ToUnixMs"] = Pint("Window end (Unix ms).", "int64"),
                ["Metrics"] = Ref("UsageMetrics")
            }, new Dictionary<string, object?> { ["FromUnixMs"] = 1757836800000, ["ToUnixMs"] = 1757923200000 });

            s["UsageBucket"] = Obj(new Dictionary<string, M>
            {
                ["BucketStartUnixMs"] = Pint("Bucket start (Unix ms).", "int64"),
                ["Metrics"] = Ref("UsageMetrics")
            }, new Dictionary<string, object?> { ["BucketStartUnixMs"] = 1757836800000 }, description: "One time bucket in a usage series.");

            s["UsageHeatmapLayout"] = Obj(new Dictionary<string, M>
            {
                ["Range"] = Pstr("The range key."),
                ["NowUnixMs"] = Pint("The server time the layout was computed for (Unix ms); cells starting later are in the future.", "int64"),
                ["UtcOffsetMinutes"] = Pint("The viewer's offset from UTC in minutes, east positive (the negated `tzOffsetMinutes`)."),
                ["FromUnixMs"] = Pint("Start of the earliest cell (Unix ms, inclusive).", "int64"),
                ["WindowFromUnixMs"] = Pint("Start of the range's window (Unix ms, inclusive). Equals `FromUnixMs` except for `month` (its last 30 days) and `year` (its last 364 days), whose first week starts earlier; earlier cells are outside the window and hold no usage.", "int64"),
                ["ToUnixMs"] = Pint("End of the latest cell (Unix ms, exclusive).", "int64"),
                ["BucketMs"] = Pint("Cell width in milliseconds.", "int64"),
                ["Rows"] = Pint("Row count: the y-axis, top to bottom."),
                ["Columns"] = Pint("Column count: the x-axis, left to right, oldest first."),
                ["ColumnGroup"] = Pint("Consecutive columns sharing one label: 2 for `halfday` (a weekday's AM and PM), else 1."),
                ["CellCount"] = Pint("Rows x Columns."),
                ["ColumnKind"] = Pstr("Column (x) label format, in local time: `minuteofhour` (:05), `hour` (14), `time` (14:30), `datetime` (11/5 14:00), `weekdate` (Thu 11/5), `halfday` (two per weekday, Monday AM first, each pair labeled with its weekday), `date` (a week's start, 11/2), `month` (Nov, where a month starts), or `fulldate` (2026-11-02)."),
                ["RowKind"] = Pstr("Row (y) label format: `minute` (+2m), `minuteofhour` (:15), `hours` (+2h), `clock` (02:00), `weekday` (Monday first), `week` (a week's start date), or `weeks` (+2w)."),
                ["ColumnUnit"] = Pstr("What a column is, for the x caption: `5m`, `1h`, `1d`, `halfday`, `1w`, `month`, or `period`."),
                ["ColumnTimesUnixMs"] = Parr(Pint("An instant (Unix ms).", "int64"), "The instant each column's label describes (its period start; for `month` columns, the day a month starts)."),
                ["RowTimesUnixMs"] = Parr(Pint("An instant (Unix ms).", "int64"), "The instant each row's label describes (the row's cell in the first column)."),
                ["ColumnLabels"] = Parr(Pstr("A column label."), "Each column's label in the invariant culture."),
                ["RowLabels"] = Parr(Pstr("A row label."), "Each row's label in the invariant culture."),
                ["ColumnLabelAnchors"] = Parr(Pint("A column index."), "The columns that may carry a label, ascending: every column, each weekday's AM column for half-days, or for `year` the first column, each column where a month starts, and the last. Thin them so labels never collide, keeping the first and last."),
                ["CellStartsUnixMs"] = Parr(Pint("A cell start (Unix ms).", "int64"), "Each cell's start in display order (CellCount entries)."),
                ["OutsideWindow"] = Parr(Pbool("Whether the cell is outside the window."), "Whether each cell, in display order, is in the future or before `WindowFromUnixMs`: drawn blank and not clickable."),
                ["Caption"] = Pstr("The English axis caption, for example `Columns: hour of day · Rows: minute of the hour`.")
            }, new Dictionary<string, object?>
            {
                ["Range"] = "day", ["UtcOffsetMinutes"] = -300, ["BucketMs"] = 900000, ["Rows"] = 4, ["Columns"] = 24,
                ["ColumnKind"] = "hour", ["RowKind"] = "minuteofhour", ["ColumnUnit"] = "1h", ["Caption"] = "Columns: hour of day · Rows: minute of the hour"
            }, description: "The clock-aligned token heatmap grid.");

            s["UsageHeatmap"] = Obj(new Dictionary<string, M>
            {
                ["Layout"] = Ref("UsageHeatmapLayout"),
                ["TotalTokens"] = Parr(Pint("Total tokens in a cell.", "int64"), "Total tokens per cell in display order, row-major (CellCount entries)."),
                ["Calls"] = Parr(Pint("Calls in a cell.", "int64"), "Calls per cell in display order, row-major (CellCount entries).")
            }, description: "A token heatmap: the layout and one value per cell.");

            s["UsageBreakdownRow"] = Obj(new Dictionary<string, M>
            {
                ["Dimension"] = Pstr("The dimension grouped by (e.g. `model` or `endpoint`)."),
                ["Value"] = Pstr("The dimension value (e.g. a model or endpoint name)."),
                ["Metrics"] = Ref("UsageMetrics")
            }, new Dictionary<string, object?> { ["Dimension"] = "model", ["Value"] = "gpt-4o" }, description: "One row of a usage breakdown by dimension.");

            s["UsageSeries"] = Obj(new Dictionary<string, M>
            {
                ["Key"] = Pstr("The dimension value (e.g. a model id), or `Other` for the folded remainder."),
                ["IsOther"] = Pbool("True for the series that folds every value outside the top N."),
                ["Buckets"] = Parr(Ref("UsageBucket"), "The buckets, ascending, aligned with the total series.")
            }, new Dictionary<string, object?> { ["Key"] = "gpt-4o", ["IsOther"] = false }, description: "One series of a usage time series split by a dimension.");

            s["UsageErrorCount"] = Obj(new Dictionary<string, M>
            {
                ["ErrorCode"] = Pstr("The error code, or `unknown` when none was recorded."),
                ["Count"] = Pint("Failed calls with this code.", "int64")
            }, new Dictionary<string, object?> { ["ErrorCode"] = "http_429", ["Count"] = 3 }, description: "Failed calls that share an error code.");

            s["UsageEvent"] = Obj(new Dictionary<string, M>
            {
                ["Id"] = Pint("Event id.", "int64"),
                ["TimestampUnixMs"] = Pint("When the call occurred (Unix ms).", "int64"),
                ["Endpoint"] = Pstr("Endpoint name."),
                ["Model"] = Pstr("Model."),
                ["CallKind"] = Pstr("Call kind."),
                ["Success"] = Pbool("Whether the call succeeded."),
                ["InputTokens"] = Pint("Prompt tokens."),
                ["OutputTokens"] = Pint("Completion tokens."),
                ["TotalMs"] = Pint("Total latency (ms).", "int64"),
                ["CostUsd"] = Pnum("Estimated cost in USD.")
            }, new Dictionary<string, object?>
            {
                ["Id"] = 1201, ["Endpoint"] = "openai-gpt4o", ["Model"] = "gpt-4o", ["CallKind"] = "chat",
                ["Success"] = true, ["InputTokens"] = 1200, ["OutputTokens"] = 320, ["TotalMs"] = 812, ["CostUsd"] = 0.006
            }, description: "One raw usage event.");

            s["UsageEventPage"] = Obj(new Dictionary<string, M>
            {
                ["Items"] = Parr(Ref("UsageEvent"), "The events on this page."),
                ["Page"] = Pint("1-based page number."),
                ["PageSize"] = Pint("Rows per page."),
                ["Total"] = Pint("Total matching rows.", "int64")
            }, new Dictionary<string, object?> { ["Items"] = new object[0], ["Page"] = 1, ["PageSize"] = 25, ["Total"] = 0 }, description: "A page of usage events.");

            s["PricingEntry"] = Obj(new Dictionary<string, M>
            {
                ["InputPerMillion"] = Pnum("USD per million input tokens."),
                ["CachedPerMillion"] = Pnum("USD per million cached input tokens."),
                ["OutputPerMillion"] = Pnum("USD per million output tokens.")
            }, new Dictionary<string, object?> { ["InputPerMillion"] = 2.5, ["CachedPerMillion"] = 1.25, ["OutputPerMillion"] = 10.0 }, description: "Per-million-token pricing for one model.");

            s["PricingTable"] = new M
            {
                Type = "object",
                Description = "A map of model identifier to its per-million-token pricing.",
                Properties = new Dictionary<string, M>
                {
                    ["Models"] = new M
                    {
                        Type = "object",
                        Description = "Model identifier → pricing entry.",
                        Properties = new Dictionary<string, M> { ["gpt-4o"] = Ref("PricingEntry") }
                    }
                },
                Example = new Dictionary<string, object?>
                {
                    ["Models"] = new Dictionary<string, object?>
                    {
                        ["gpt-4o"] = new Dictionary<string, object?> { ["InputPerMillion"] = 2.5, ["CachedPerMillion"] = 1.25, ["OutputPerMillion"] = 10.0 }
                    }
                }
            };
        }
    }
}
