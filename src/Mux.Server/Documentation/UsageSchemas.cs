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
                ["enabled"] = Pbool("Whether usage telemetry is enabled and queryable."),
                ["endpoints"] = Parr(Pstr("An endpoint name."), "The distinct endpoint names seen in the store."),
                ["models"] = Parr(Pstr("A model."), "The distinct models seen in the store."),
                ["labels"] = Parr(Pstr("A label."), "The distinct session labels available to filter by."),
                ["tags"] = Parr(Ref("UsageTagDto"), "The distinct session tags available to filter by.")
            }, new Dictionary<string, object?> { ["enabled"] = true, ["endpoints"] = new object[] { "openai-gpt4o", "local-ollama" }, ["models"] = new object[] { "gpt-4o", "qwen2.5-coder:7b" } });

            s["UsageTagDto"] = Obj(new Dictionary<string, M>
            {
                ["key"] = Pstr("The normalized tag key."),
                ["value"] = Pstr("The tag value.")
            }, new Dictionary<string, object?> { ["key"] = "ticket", ["value"] = "MUX-42" }, description: "A session tag usage can be filtered by.");

            s["UsageDistribution"] = Obj(new Dictionary<string, M>
            {
                ["min"] = Pnum("Minimum."),
                ["avg"] = Pnum("Average."),
                ["p95"] = Pnum("95th percentile."),
                ["p99"] = Pnum("99th percentile."),
                ["max"] = Pnum("Maximum."),
                ["count"] = Pint("Sample count.")
            }, new Dictionary<string, object?> { ["min"] = 120, ["avg"] = 240, ["p95"] = 610, ["p99"] = 820, ["max"] = 900, ["count"] = 42 }, description: "A min/avg/p95/p99/max distribution.");

            s["UsageMetrics"] = Obj(new Dictionary<string, M>
            {
                ["calls"] = Pint("Number of calls."),
                ["errors"] = Pint("Number of failed calls."),
                ["errorRate"] = Pnum("Fraction of calls that failed (0–1)."),
                ["inputTokens"] = Pint("Prompt tokens.", "int64"),
                ["cachedTokens"] = Pint("Cached prompt tokens.", "int64"),
                ["outputTokens"] = Pint("Completion tokens.", "int64"),
                ["totalTokens"] = Pint("Total tokens.", "int64"),
                ["costUsd"] = Pnum("Estimated cost in USD."),
                ["cacheHitRate"] = Pnum("Cache hit ratio, cached / (input + cached), 0 to 1 (0 when no input)."),
                ["avgTtftMs"] = Pnum("Average time-to-first-token (ms)."),
                ["p50TtftMs"] = Pnum("50th-percentile time-to-first-token (ms)."),
                ["p95TtftMs"] = Pnum("95th-percentile time-to-first-token (ms)."),
                ["p99TtftMs"] = Pnum("99th-percentile time-to-first-token (ms)."),
                ["avgTotalMs"] = Pnum("Average total latency (ms)."),
                ["p50TotalMs"] = Pnum("50th-percentile total latency (ms)."),
                ["p95TotalMs"] = Pnum("95th-percentile total latency (ms)."),
                ["p99TotalMs"] = Pnum("99th-percentile total latency (ms)."),
                ["avgStreamMs"] = Pnum("Average streaming duration (ms)."),
                ["avgTokensPerSec"] = Pnum("Average output throughput (tokens/second)."),
                ["totalMsDist"] = Ref("UsageDistribution"),
                ["ttftMsDist"] = Ref("UsageDistribution"),
                ["streamMsDist"] = Ref("UsageDistribution"),
                ["throughputDist"] = Ref("UsageDistribution")
            }, new Dictionary<string, object?>
            {
                ["calls"] = 42, ["errors"] = 0, ["errorRate"] = 0.0, ["inputTokens"] = 50400, ["cachedTokens"] = 0,
                ["outputTokens"] = 13400, ["totalTokens"] = 63800, ["costUsd"] = 0.1912, ["avgTtftMs"] = 240,
                ["avgTotalMs"] = 812, ["avgStreamMs"] = 572, ["avgTokensPerSec"] = 23.4
            }, description: "Aggregate usage metrics.");

            s["UsageSummary"] = Obj(new Dictionary<string, M>
            {
                ["fromUnixMs"] = Pint("Window start (Unix ms).", "int64"),
                ["toUnixMs"] = Pint("Window end (Unix ms).", "int64"),
                ["metrics"] = Ref("UsageMetrics")
            }, new Dictionary<string, object?> { ["fromUnixMs"] = 1757836800000, ["toUnixMs"] = 1757923200000 });

            s["UsageBucket"] = Obj(new Dictionary<string, M>
            {
                ["bucketStartUnixMs"] = Pint("Bucket start (Unix ms).", "int64"),
                ["metrics"] = Ref("UsageMetrics")
            }, new Dictionary<string, object?> { ["bucketStartUnixMs"] = 1757836800000 }, description: "One time bucket in a usage series.");

            s["UsageHeatmapLayout"] = Obj(new Dictionary<string, M>
            {
                ["range"] = Pstr("The range key."),
                ["nowUnixMs"] = Pint("The server time the layout was computed for (Unix ms); cells starting later are in the future.", "int64"),
                ["utcOffsetMinutes"] = Pint("The viewer's offset from UTC in minutes, east positive (the negated `tzOffsetMinutes`)."),
                ["fromUnixMs"] = Pint("Start of the earliest cell (Unix ms, inclusive).", "int64"),
                ["windowFromUnixMs"] = Pint("Start of the range's window (Unix ms, inclusive). Equals `FromUnixMs` except for `month` (its last 30 days) and `year` (its last 364 days), whose first week starts earlier; earlier cells are outside the window and hold no usage.", "int64"),
                ["toUnixMs"] = Pint("End of the latest cell (Unix ms, exclusive).", "int64"),
                ["bucketMs"] = Pint("Cell width in milliseconds.", "int64"),
                ["rows"] = Pint("Row count: the y-axis, top to bottom."),
                ["columns"] = Pint("Column count: the x-axis, left to right, oldest first."),
                ["columnGroup"] = Pint("Consecutive columns sharing one label: 2 for `halfday` (a weekday's AM and PM), else 1."),
                ["cellCount"] = Pint("Rows x Columns."),
                ["columnKind"] = Pstr("Column (x) label format, in local time: `minuteofhour` (:05), `hour` (14), `time` (14:30), `datetime` (11/5 14:00), `weekdate` (Thu 11/5), `halfday` (two per weekday, Monday AM first, each pair labeled with its weekday), `date` (a week's start, 11/2), `month` (Nov, where a month starts), or `fulldate` (2026-11-02)."),
                ["rowKind"] = Pstr("Row (y) label format: `minute` (+2m), `minuteofhour` (:15), `hours` (+2h), `clock` (02:00), `weekday` (Monday first), `week` (a week's start date), or `weeks` (+2w)."),
                ["columnUnit"] = Pstr("What a column is, for the x caption: `5m`, `1h`, `1d`, `halfday`, `1w`, `month`, or `period`."),
                ["columnTimesUnixMs"] = Parr(Pint("An instant (Unix ms).", "int64"), "The instant each column's label describes (its period start; for `month` columns, the day a month starts)."),
                ["rowTimesUnixMs"] = Parr(Pint("An instant (Unix ms).", "int64"), "The instant each row's label describes (the row's cell in the first column)."),
                ["columnLabels"] = Parr(Pstr("A column label."), "Each column's label in the invariant culture."),
                ["rowLabels"] = Parr(Pstr("A row label."), "Each row's label in the invariant culture."),
                ["columnLabelAnchors"] = Parr(Pint("A column index."), "The columns that may carry a label, ascending: every column, each weekday's AM column for half-days, or for `year` the first column, each column where a month starts, and the last. Thin them so labels never collide, keeping the first and last."),
                ["cellStartsUnixMs"] = Parr(Pint("A cell start (Unix ms).", "int64"), "Each cell's start in display order (CellCount entries)."),
                ["outsideWindow"] = Parr(Pbool("Whether the cell is outside the window."), "Whether each cell, in display order, is in the future or before `windowFromUnixMs`: drawn blank and not clickable."),
                ["caption"] = Pstr("The English axis caption, for example `Columns: hour of day · Rows: minute of the hour`.")
            }, new Dictionary<string, object?>
            {
                ["range"] = "day", ["utcOffsetMinutes"] = -300, ["bucketMs"] = 900000, ["rows"] = 4, ["columns"] = 24,
                ["columnKind"] = "hour", ["rowKind"] = "minuteofhour", ["columnUnit"] = "1h", ["caption"] = "Columns: hour of day · Rows: minute of the hour"
            }, description: "The clock-aligned token heatmap grid.");

            s["UsageHeatmap"] = Obj(new Dictionary<string, M>
            {
                ["layout"] = Ref("UsageHeatmapLayout"),
                ["totalTokens"] = Parr(Pint("Total tokens in a cell.", "int64"), "Total tokens per cell in display order, row-major (CellCount entries)."),
                ["calls"] = Parr(Pint("Calls in a cell.", "int64"), "Calls per cell in display order, row-major (CellCount entries).")
            }, description: "A token heatmap: the layout and one value per cell.");

            s["UsageBreakdownRow"] = Obj(new Dictionary<string, M>
            {
                ["dimension"] = Pstr("The dimension grouped by (e.g. `model` or `endpoint`)."),
                ["value"] = Pstr("The dimension value (e.g. a model or endpoint name)."),
                ["metrics"] = Ref("UsageMetrics")
            }, new Dictionary<string, object?> { ["dimension"] = "model", ["value"] = "gpt-4o" }, description: "One row of a usage breakdown by dimension.");

            s["UsageSeries"] = Obj(new Dictionary<string, M>
            {
                ["key"] = Pstr("The dimension value (e.g. a model id), or `Other` for the folded remainder."),
                ["isOther"] = Pbool("True for the series that folds every value outside the top N."),
                ["buckets"] = Parr(Ref("UsageBucket"), "The buckets, ascending, aligned with the total series.")
            }, new Dictionary<string, object?> { ["key"] = "gpt-4o", ["isOther"] = false }, description: "One series of a usage time series split by a dimension.");

            s["UsageErrorCount"] = Obj(new Dictionary<string, M>
            {
                ["errorCode"] = Pstr("The error code, or `unknown` when none was recorded."),
                ["count"] = Pint("Failed calls with this code.", "int64")
            }, new Dictionary<string, object?> { ["errorCode"] = "http_429", ["count"] = 3 }, description: "Failed calls that share an error code.");

            s["UsageEventRow"] = Obj(new Dictionary<string, M>
            {
                ["id"] = Pint("Event id (the path id of `DELETE /v3.0/api/usage/events/{id}`).", "int64"),
                ["timestampUnixMs"] = Pint("When the call completed (Unix ms, UTC).", "int64"),
                ["runId"] = PstrNullable("The run correlation id, or null."),
                ["sessionId"] = PstrNullable("The session id, or null."),
                ["callKind"] = Pstr("Call kind: primary, compaction, subagent, chat, or probe."),
                ["command"] = PstrNullable("The command or mode, or null."),
                ["endpointName"] = Pstr("Endpoint name."),
                ["adapterType"] = Pstr("The provider or adapter family."),
                ["model"] = Pstr("Model."),
                ["baseHost"] = PstrNullable("The endpoint base-URL host, or null."),
                ["project"] = PstrNullable("The project label, or null."),
                ["inputTokens"] = Pint("Prompt tokens."),
                ["cachedTokens"] = Pint("Cached prompt tokens."),
                ["outputTokens"] = Pint("Completion tokens."),
                ["reasoningTokens"] = Pint("Reasoning tokens."),
                ["totalTokens"] = Pint("Total tokens."),
                ["timeToFirstTokenMs"] = PintNullable("Time-to-first-token (ms), or null.", "int64"),
                ["streamingMs"] = PintNullable("Streaming duration (ms), or null.", "int64"),
                ["totalMs"] = PintNullable("Total latency (ms), or null.", "int64"),
                ["tokensPerSecond"] = new M { Type = "number", Nullable = true, Description = "Output tokens per second, or null." },
                ["finishReason"] = PstrNullable("The provider finish reason, or null."),
                ["appliedReasoningEffort"] = PstrNullable("The reasoning-effort value sent to the provider, or null."),
                ["routingRule"] = PstrNullable("The routing rule that chose the endpoint (its name, `rule N`, or `default`), or null when routing was off."),
                ["success"] = Pbool("Whether the call succeeded."),
                ["errorCode"] = PstrNullable("The error code when the call failed, or null."),
                ["costUsd"] = Pnum("Estimated cost in USD, computed at read time from the pricing table.")
            }, new Dictionary<string, object?>
            {
                ["id"] = 1201, ["endpointName"] = "openai-gpt4o", ["model"] = "gpt-4o", ["callKind"] = "chat",
                ["success"] = true, ["inputTokens"] = 1200, ["outputTokens"] = 320, ["totalMs"] = 812, ["costUsd"] = 0.006
            }, description: "One raw usage event.");

            s["ModelPricingDto"] = Obj(new Dictionary<string, M>
            {
                ["modelId"] = Pstr("The model id."),
                ["inputPerMTok"] = Pnum("USD per million input tokens."),
                ["cachedInputPerMTok"] = Pnum("USD per million cached input tokens."),
                ["outputPerMTok"] = Pnum("USD per million output tokens."),
                ["origin"] = PstrNullable("Where the price came from: default, file, override, or provider. Ignored on writes."),
                ["upstream"] = PstrNullable("For provider prices, the upstream provider whose rate applies, for example anthropic. Ignored on writes.")
            }, new Dictionary<string, object?> { ["modelId"] = "gpt-4o", ["inputPerMTok"] = 2.5, ["cachedInputPerMTok"] = 1.25, ["outputPerMTok"] = 10.0, ["origin"] = "provider", ["upstream"] = "openai" }, description: "One model's effective price and where it came from.");
        }
    }
}
