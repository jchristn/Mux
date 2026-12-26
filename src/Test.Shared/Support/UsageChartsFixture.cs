namespace Test.Shared.Support
{
    using Mux.Cli.App;
    using Mux.Core.Telemetry;

    /// <summary>
    /// Sample data for the usage charts modal suites: seven hourly buckets, a split by dimension, a calls page, and heatmaps.
    /// </summary>
    internal static class UsageChartsFixture
    {
        /// <summary>One hour in milliseconds.</summary>
        internal const long HourMs = 3_600_000L;

        /// <summary>The first bucket start: 2026-10-13 00:00 UTC.</summary>
        internal const long Start = 1_791_849_600_000L;

        /// <summary>The current time the heatmap layouts are computed for.</summary>
        internal const long HeatNow = 1_791_870_000_000L;

        /// <summary>Builds a modal over the sample data, starting on the day range.</summary>
        /// <returns>The modal.</returns>
        internal static UsageChartsModal NewModal()
        {
            return new UsageChartsModal("Usage", _ => SampleData(), UsageRange.Day, (d, dim) => DimensionData(dim), (f, t) => CallsPage(3));
        }

        /// <summary>Builds seven hourly buckets with calls, errors, tokens by type, cost, and timing distributions.</summary>
        /// <returns>The chart data.</returns>
        internal static UsageChartData SampleData()
        {
            UsageChartData data = new UsageChartData { BucketMs = HourMs, WindowFromUnixMs = Start, WindowToUnixMs = Start + 7 * HourMs };
            data.HeaderLines.Add("98k tok · $3.20 · 64 calls · 4 err (6.3%)");
            string[] labels = { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" };
            long[] calls = { 4, 8, 6, 14, 10, 3, 12 };
            long[] errors = { 0, 1, 0, 2, 0, 0, 1 };
            long[] tokens = { 1000, 4000, 2500, 8000, 6000, 1500, 9000 };
            double[] costs = { 0.10, 0.40, 0.25, 0.80, 0.60, 0.15, 0.90 };
            double[] total = { 800, 2600, 1400, 6400, 3200, 900, 5000 };
            for (int i = 0; i < labels.Length; i++)
            {
                data.BucketStartsUnixMs.Add(Start + i * HourMs);
                data.BucketLabels.Add(labels[i]);
                data.Buckets.Add(new UsageMetrics
                {
                    Calls = calls[i],
                    Errors = errors[i],
                    InputTokens = tokens[i] * 6 / 10,
                    CachedTokens = tokens[i] * 2 / 10,
                    OutputTokens = tokens[i] * 4 / 10,
                    TotalTokens = tokens[i],
                    CostUsd = costs[i],
                    TotalMsDist = Dist(total[i]),
                    TtftMsDist = Dist(total[i] / 5),
                    StreamMsDist = Dist(total[i] * 0.8),
                    ThroughputDist = Dist(20 + i * 2)
                });
            }

            data.ErrorCounts.Add(new UsageErrorCount { ErrorCode = "rate_limited", Count = 3 });
            data.ErrorCounts.Add(new UsageErrorCount { ErrorCode = "timeout", Count = 1 });
            return data;
        }

        /// <summary>Builds a split with two values and Other.</summary>
        /// <param name="dimension">The dimension key; the values are named after it.</param>
        /// <returns>The split.</returns>
        internal static UsageDimensionData DimensionData(string dimension)
        {
            UsageDimensionData data = new UsageDimensionData { Dimension = dimension };
            string[] keys = { dimension + "-a", dimension + "-b", "Other" };
            for (int s = 0; s < keys.Length; s++)
            {
                UsageSeries series = new UsageSeries { Key = keys[s], IsOther = s == 2 };
                for (int i = 0; i < 7; i++)
                {
                    series.Buckets.Add(new UsageBucket { BucketStartUnixMs = Start + i * HourMs, Metrics = new UsageMetrics { TotalTokens = (3 - s) * 100 * (i + 1), Calls = (s + 1) * (i + 1), CostUsd = (3 - s) * 0.01 * (i + 1) } });
                }

                data.Series.Add(series);
            }

            data.Rows.Add(new UsageBreakdownRow { Dimension = dimension, Value = dimension + "-a", Metrics = new UsageMetrics { TotalTokens = 12000, InputTokens = 8000, CachedTokens = 2000, OutputTokens = 4000, CostUsd = 1.2, Calls = 30 } });
            data.Rows.Add(new UsageBreakdownRow { Dimension = dimension, Value = dimension + "-b", Metrics = new UsageMetrics { TotalTokens = 6000, InputTokens = 4000, CachedTokens = 1000, OutputTokens = 2000, CostUsd = 0.6, Calls = 20 } });
            return data;
        }

        /// <summary>Builds a page of calls inside the sixth bucket, every third one failed.</summary>
        /// <param name="count">The number of calls.</param>
        /// <returns>The page, with a total count ten higher.</returns>
        internal static UsageEventPage CallsPage(int count)
        {
            UsageEventPage page = new UsageEventPage { TotalCount = count + 10, PageNumber = 1, PageSize = 200 };
            for (int i = 0; i < count; i++)
            {
                page.Items.Add(new UsageEventRow
                {
                    TimestampUnixMs = Start + 5 * HourMs + i * 60_000L,
                    Model = "gpt-test",
                    EndpointName = "ep-main",
                    TotalTokens = 1200,
                    TotalMs = 1500,
                    Success = i % 3 != 1,
                    ErrorCode = i % 3 == 1 ? "rate_limited" : null
                });
            }

            return page;
        }

        /// <summary>Builds chart data holding a heatmap with 100 tokens in every past cell of a layout.</summary>
        /// <param name="layout">The heatmap layout.</param>
        /// <returns>The chart data.</returns>
        internal static UsageChartData HeatmapData(UsageHeatmapLayout layout)
        {
            UsageHeatmap heatmap = new UsageHeatmap(layout);
            for (int i = 0; i < layout.CellCount; i++)
            {
                if (!layout.IsOutsideWindow(i)) heatmap.TotalTokens[i] = 100;
            }

            return new UsageChartData { Heatmap = heatmap };
        }

        /// <summary>Counts the cells of a layout inside its window.</summary>
        /// <param name="layout">The heatmap layout.</param>
        /// <returns>The count.</returns>
        internal static int PastCells(UsageHeatmapLayout layout)
        {
            int past = 0;
            for (int i = 0; i < layout.CellCount; i++)
            {
                if (!layout.IsOutsideWindow(i)) past++;
            }

            return past;
        }

        private static UsageDistribution Dist(double avg)
        {
            return new UsageDistribution { Min = avg * 0.25, Avg = avg, P95 = avg * 1.5, P99 = avg * 1.7, Max = avg * 1.8, Count = 5 };
        }
    }
}
