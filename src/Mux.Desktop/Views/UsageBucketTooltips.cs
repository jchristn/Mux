namespace Mux.Desktop.Views
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.Telemetry;
    using Mux.Desktop.I18n;
    using Mux.Desktop.Services;

    /// <summary>
    /// The tooltips of the over-time usage charts.
    /// </summary>
    internal sealed class UsageBucketTooltips
    {
        private readonly UsageChartState _State;

        /// <summary>Instantiate the tooltips.</summary>
        /// <param name="state">The window state. Required.</param>
        /// <exception cref="ArgumentNullException">Thrown when a required argument is null.</exception>
        internal UsageBucketTooltips(UsageChartState state)
        {
            _State = state ?? throw new ArgumentNullException(nameof(state));
        }

        /// <summary>The tooltip of a bucket in every chart except the split chart.</summary>
        /// <param name="bucket">The bucket.</param>
        /// <param name="metric">The chart.</param>
        /// <returns>The text.</returns>
        internal string BucketTooltip(UsageBucket bucket, ChartMetric metric)
        {
            string time = BucketTitle(bucket);
            UsageMetrics m = bucket.Metrics;
            string hint = "\n" + Localizer.T("usage.tip.drill");

            if (metric == ChartMetric.Calls)
            {
                long succeeded = UsageChartShaping.CallStack(m).Succeeded;
                long failed = UsageChartShaping.CallStack(m).Failed;
                double rate = m.Calls > 0 ? (double)failed / m.Calls : 0.0;
                return time
                    + "\n" + Localizer.T("usage.legend.succeeded") + ": " + succeeded.ToString("#,##0")
                    + "\n" + Localizer.T("usage.legend.failed") + ": " + failed.ToString("#,##0")
                    + "\n" + Localizer.T("usage.kpi.errorRate") + ": " + (rate * 100).ToString("0.#") + "%"
                    + hint;
            }

            if (metric == ChartMetric.Tokens)
            {
                long uncached = UsageChartShaping.TokenStack(m).Uncached;
                long cached = UsageChartShaping.TokenStack(m).Cached;
                long output = UsageChartShaping.TokenStack(m).Output;
                long total = UsageChartShaping.TokenStack(m).Total;
                return time
                    + "\n" + Localizer.T("usage.legend.prompt") + ": " + uncached.ToString("#,##0")
                    + "\n" + Localizer.T("usage.legend.cached") + ": " + cached.ToString("#,##0")
                    + "\n" + Localizer.T("usage.legend.output") + ": " + output.ToString("#,##0")
                    + "\n" + Localizer.T("usage.tip.total") + ": " + total.ToString("#,##0")
                    + hint;
            }

            if (metric == ChartMetric.Cost)
            {
                return time
                    + "\n" + Localizer.T("usage.kpi.cost") + ": $" + m.CostUsd.ToString("0.0000")
                    + "\n" + Localizer.T("usage.kpi.calls") + ": " + m.Calls.ToString("#,##0")
                    + hint;
            }

            UsageDistribution d = UsageMetricSelector.DistFor(m, metric);
            string unit = metric == ChartMetric.Throughput ? " tok/s" : " ms";
            string format = metric == ChartMetric.Throughput ? "0.#" : "#,##0";
            return time
                + "\n" + Localizer.T("usage.tip.max") + ":  " + d.Max.ToString(format) + unit
                + "\np99:  " + d.P99.ToString(format) + unit
                + "\np95:  " + d.P95.ToString(format) + unit
                + "\n" + Localizer.T("usage.legend.avg") + ":  " + d.Avg.ToString(format) + unit
                + "\n" + Localizer.T("usage.tip.min") + ":  " + d.Min.ToString(format) + unit
                + "\n" + Localizer.T("usage.tip.samples") + ": " + d.Count.ToString("#,##0")
                + hint;
        }

        /// <summary>The tooltip of a bucket in the split chart: every layer and their total.</summary>
        /// <param name="bucket">The bucket.</param>
        /// <param name="stack">The layers.</param>
        /// <param name="stackByStart">Each layer's metrics by bucket start.</param>
        /// <returns>The text.</returns>
        internal string SplitTooltip(UsageBucket bucket, List<UsageStackLayer> stack, List<Dictionary<long, UsageMetrics>> stackByStart)
        {
            string text = BucketTitle(bucket) + "\n" + Localizer.T(UsageChartShaping.SplitMetricLabelKey(_State.SplitMetric));
            double total = 0;
            for (int k = 0; k < stack.Count; k++)
            {
                double amount = stackByStart[k].TryGetValue(bucket.BucketStartUnixMs, out UsageMetrics? part) ? UsageChartShaping.SplitValue(part, _State.SplitMetric) : 0;
                total += amount;
                text += "\n" + UsageText.SeriesLabel(stack[k].Series) + ": " + UsageText.FormatSplitValue(amount, _State.SplitMetric);
            }

            return text + "\n" + Localizer.T("usage.tip.total") + ": " + UsageText.FormatSplitValue(total, _State.SplitMetric) + "\n" + Localizer.T("usage.tip.drill");
        }

        private string BucketTitle(UsageBucket bucket)
        {
            return UsageChartShaping.FormatBucketWindow(bucket.BucketStartUnixMs, _State.BucketWidth);
        }
    }
}
