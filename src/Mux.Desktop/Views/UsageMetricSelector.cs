namespace Mux.Desktop.Views
{
    using System.Collections.Generic;
    using Mux.Core.Telemetry;
    using Mux.Desktop.Services;

    /// <summary>
    /// Selects what a usage chart plots: its export kind, its value or distribution per bucket, and its scale maximum.
    /// </summary>
    internal static class UsageMetricSelector
    {
        /// <summary>The <see cref="UsageChartExport"/> kind of a chart.</summary>
        /// <param name="metric">The chart.</param>
        /// <returns>The kind.</returns>
        internal static string ChartKind(ChartMetric metric)
        {
            switch (metric)
            {
                case ChartMetric.Tokens: return UsageChartExport.Tokens;
                case ChartMetric.TokensBy: return UsageChartExport.Split;
                case ChartMetric.Cost: return UsageChartExport.Cost;
                case ChartMetric.Latency: return UsageChartExport.Latency;
                case ChartMetric.Ttft: return UsageChartExport.Ttft;
                case ChartMetric.Streaming: return UsageChartExport.Streaming;
                case ChartMetric.Throughput: return UsageChartExport.Throughput;
                case ChartMetric.UsageBy: return UsageChartExport.UsageBy;
                case ChartMetric.Heatmap: return UsageChartExport.Heatmap;
                default: return UsageChartExport.Calls;
            }
        }

        /// <summary>Whether a chart draws distributions (box plots).</summary>
        /// <param name="metric">The chart.</param>
        /// <returns>True for latency, TTFT, streaming, and throughput.</returns>
        internal static bool IsDistribution(ChartMetric metric)
        {
            return metric == ChartMetric.Latency || metric == ChartMetric.Ttft || metric == ChartMetric.Streaming || metric == ChartMetric.Throughput;
        }

        /// <summary>The distribution a chart plots for a bucket.</summary>
        /// <param name="m">The bucket metrics.</param>
        /// <param name="metric">The chart.</param>
        /// <returns>The distribution; total latency when the chart is not a distribution chart.</returns>
        internal static UsageDistribution DistFor(UsageMetrics m, ChartMetric metric)
        {
            switch (metric)
            {
                case ChartMetric.Ttft:
                    return m.TtftMsDist;
                case ChartMetric.Streaming:
                    return m.StreamMsDist;
                case ChartMetric.Throughput:
                    return m.ThroughputDist;
                default:
                    return m.TotalMsDist;
            }
        }

        /// <summary>The single value a chart plots for a bucket.</summary>
        /// <param name="m">The bucket metrics.</param>
        /// <param name="metric">The chart.</param>
        /// <returns>The value; total tokens when the chart has no value of its own.</returns>
        internal static double MetricValue(UsageMetrics m, ChartMetric metric)
        {
            switch (metric)
            {
                case ChartMetric.Cost:
                    return m.CostUsd;
                case ChartMetric.Calls:
                    return m.Calls;
                case ChartMetric.Latency:
                    return m.AvgTotalMs;
                case ChartMetric.Ttft:
                    return m.AvgTtftMs;
                case ChartMetric.Streaming:
                    return m.AvgStreamMs;
                case ChartMetric.Throughput:
                    return m.AvgTokensPerSec;
                default:
                    return UsageChartShaping.TokenStack(m).Total;
            }
        }

        /// <summary>The largest value a chart plots across the buckets.</summary>
        /// <param name="buckets">The buckets.</param>
        /// <param name="metric">The chart.</param>
        /// <returns>The maximum (0 when there is nothing to plot).</returns>
        internal static double ComputeMax(List<UsageBucket> buckets, ChartMetric metric)
        {
            bool distribution = IsDistribution(metric);
            double max = 0;
            foreach (UsageBucket bucket in buckets)
            {
                double value;
                if (distribution)
                {
                    value = DistFor(bucket.Metrics, metric).Max;
                }
                else if (metric == ChartMetric.Calls)
                {
                    value = bucket.Metrics.Calls;
                }
                else if (metric == ChartMetric.Tokens)
                {
                    value = UsageChartShaping.TokenStack(bucket.Metrics).Total;
                }
                else
                {
                    value = MetricValue(bucket.Metrics, metric);
                }

                if (value > max)
                {
                    max = value;
                }
            }

            return max;
        }
    }
}
