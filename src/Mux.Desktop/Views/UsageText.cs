namespace Mux.Desktop.Views
{
    using System;
    using System.Globalization;
    using Mux.Core.Telemetry;
    using Mux.Desktop.I18n;
    using Mux.Desktop.Services;

    /// <summary>
    /// The localized labels and formatted values of the usage window.
    /// </summary>
    internal static class UsageText
    {
        /// <summary>Formats a localized template in the current culture.</summary>
        /// <param name="key">The localization key.</param>
        /// <param name="args">The template arguments.</param>
        /// <returns>The text.</returns>
        internal static string Format(string key, params object[] args)
        {
            return string.Format(CultureInfo.CurrentCulture, Localizer.T(key), args);
        }

        /// <summary>"&lt;Metric&gt; by &lt;dimension&gt;", for example "Calls by Call kind".</summary>
        /// <param name="splitMetric">The split metric.</param>
        /// <param name="dimension">The dimension.</param>
        /// <returns>The label.</returns>
        internal static string SplitLabel(string splitMetric, string dimension)
        {
            return string.Format(
                CultureInfo.CurrentCulture,
                Localizer.T("usage.metric.metricBy"),
                Localizer.T(UsageChartShaping.SplitMetricLabelKey(splitMetric)),
                Localizer.T(UsageChartShaping.DimensionLabelKey(dimension)));
        }

        /// <summary>A localized template filled with a dimension's label.</summary>
        /// <param name="key">The localization key.</param>
        /// <param name="dimension">The dimension.</param>
        /// <returns>The label.</returns>
        internal static string ByLabel(string key, string dimension)
        {
            return string.Format(CultureInfo.CurrentCulture, Localizer.T(key), Localizer.T(UsageChartShaping.DimensionLabelKey(dimension)));
        }

        /// <summary>The display name of a split series.</summary>
        /// <param name="series">The series.</param>
        /// <returns>The name, the localized "Other", or a dash for a blank key.</returns>
        internal static string SeriesLabel(UsageSeries series)
        {
            if (series.IsOther)
            {
                return Localizer.T("usage.legend.other");
            }

            return string.IsNullOrWhiteSpace(series.Key) ? "\u2014" : series.Key;
        }

        /// <summary>A count shortened to thousands ("1.2k") or millions ("3.4M").</summary>
        /// <param name="value">The count.</param>
        /// <returns>The text.</returns>
        internal static string FormatCount(long value)
        {
            if (value >= 1_000_000)
            {
                return (value / 1_000_000.0).ToString("0.#") + "M";
            }

            if (value >= 1_000)
            {
                return (value / 1_000.0).ToString("0.#") + "k";
            }

            return value.ToString("#,##0");
        }

        /// <summary>A split value in the metric's unit: "$0.0123" for cost, a grouped count for tokens and calls.</summary>
        /// <param name="value">The value.</param>
        /// <param name="splitMetric">The split metric.</param>
        /// <returns>The text.</returns>
        internal static string FormatSplitValue(double value, string splitMetric)
        {
            return splitMetric == UsageCsv.MetricCost ? "$" + value.ToString("0.0000", CultureInfo.CurrentCulture) : value.ToString("#,##0", CultureInfo.CurrentCulture);
        }

        /// <summary>A y-axis label in the chart's unit.</summary>
        /// <param name="value">The axis value.</param>
        /// <param name="metric">The chart.</param>
        /// <param name="splitMetric">The split metric.</param>
        /// <returns>The text.</returns>
        internal static string FormatY(double value, ChartMetric metric, string splitMetric)
        {
            switch (metric)
            {
                case ChartMetric.Cost:
                    return "$" + value.ToString("0.00");
                case ChartMetric.Throughput:
                    return value.ToString("0.#");
                case ChartMetric.Latency:
                case ChartMetric.Ttft:
                case ChartMetric.Streaming:
                    return value.ToString("#,##0");
                case ChartMetric.Calls:
                    return value >= 1000 ? FormatCount((long)Math.Round(value)) : value.ToString("#,##0.#");
                case ChartMetric.TokensBy when splitMetric == UsageCsv.MetricCost:
                    return "$" + value.ToString("0.00");
                case ChartMetric.TokensBy when splitMetric == UsageCsv.MetricCalls:
                    return value >= 1000 ? FormatCount((long)Math.Round(value)) : value.ToString("#,##0.#");
                default:
                    return FormatCount((long)Math.Round(value));
            }
        }
    }
}
