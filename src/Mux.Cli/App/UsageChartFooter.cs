namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using Mux.Localization;

    /// <summary>
    /// The key hints in the footer of <see cref="UsageChartsModal"/>, fitted to the terminal width.
    /// </summary>
    internal static class UsageChartFooter
    {
        #region Internal-Methods

        /// <summary>
        /// Builds the footer from key hints, shortening and then dropping the least important ones (highest priority number,
        /// later hints first) so it always fits; Esc close is never dropped.
        /// </summary>
        /// <param name="state">The charts state.</param>
        /// <param name="width">The width in columns.</param>
        /// <returns>The footer text.</returns>
        internal static string Hint(UsageChartsState state, int width)
        {
            List<UsageFooterHint> parts = new List<UsageFooterHint>
            {
                new UsageFooterHint(1, new[] { Loc.T("tui.usage.footerPage"), "←/→" }),
                new UsageFooterHint(3, new[] { Loc.T("tui.usage.footerRanges"), Loc.T("tui.usage.footerRange"), "1-7" })
            };
            if (UsageChartPages.IsOverTimePage(state.Page))
            {
                parts.Add(new UsageFooterHint(2, new[] { Loc.T("tui.usage.footerBucket"), "[ ]" }));
                parts.Add(new UsageFooterHint(2, new[] { Loc.T("tui.usage.footerCallsInBucket"), Loc.T("tui.usage.footerCalls"), "Enter" })); // i18n: ignore (key name)
                parts.Add(new UsageFooterHint(5, new[] { Loc.T("tui.usage.footerScroll"), "PgUp/PgDn" })); // i18n: ignore (key name)
            }

            if (state.Page == UsageChartPages.TokensBy || state.Page == UsageChartPages.UsageBy)
            {
                parts.Add(new UsageFooterHint(2, new[] { Loc.T("tui.usage.footerDimensionNamed", UsageChartLabels.DimensionLabel(state)), Loc.T("tui.usage.footerDimension"), Loc.T("tui.usage.footerDimensionShort") }));
                parts.Add(new UsageFooterHint(2, new[] { Loc.T("tui.usage.footerMetricNamed", UsageChartLabels.MetricLabel(state)), Loc.T("tui.usage.footerMetric"), "m" }));
            }

            if (UsageChartPages.IsStackedPage(state.Page)) parts.Add(new UsageFooterHint(4, new[] { Loc.T(state.Lines ? "tui.usage.footerBars" : "tui.usage.footerLines") }));
            parts.Add(new UsageFooterHint(5, new[] { Loc.T("tui.usage.footerExportCsv"), Loc.T("tui.usage.footerExport") }));
            if (state.Page == UsageChartPages.Heatmap && state.HeatmapVisibleColumns < state.HeatmapColumns) parts.Add(new UsageFooterHint(4, new[] { Loc.T("tui.usage.footerScroll"), "PgUp/PgDn" })); // i18n: ignore (key name)
            if (state.Page == UsageChartPages.Calls || state.Page == UsageChartPages.TokensBy || state.Page == UsageChartPages.UsageBy) parts.Add(new UsageFooterHint(6, new[] { Loc.T("tui.usage.footerList"), "↑/↓" }));
            parts.Add(new UsageFooterHint(0, new[] { Loc.T("tui.usage.footerClose"), "Esc" })); // i18n: ignore (key name)

            int[] form = new int[parts.Count];
            bool[] dropped = new bool[parts.Count];
            string Join()
            {
                List<string> shown = new List<string>();
                for (int i = 0; i < parts.Count; i++) if (!dropped[i]) shown.Add(parts[i].Forms[form[i]]);
                return string.Join(" · ", shown);
            }

            // The least important candidate: highest priority number, and the later one among equals.
            int Pick(Func<int, bool> eligible)
            {
                int pick = -1;
                for (int i = 0; i < parts.Count; i++)
                {
                    if (!dropped[i] && eligible(i) && (pick < 0 || parts[i].Priority >= parts[pick].Priority)) pick = i;
                }

                return pick;
            }

            // First use each hint's short wording, then drop hints, then use the terse forms of what is left.
            string text = Join();
            while (text.Length > width)
            {
                int pick = Pick(i => form[i] == 0 && parts[i].Forms.Length > 1 && parts[i].Priority > 0);
                if (pick >= 0)
                {
                    form[pick] = 1;
                }
                else if ((pick = Pick(i => parts[i].Priority > 0)) >= 0)
                {
                    dropped[pick] = true;
                }
                else if ((pick = Pick(i => form[i] < parts[i].Forms.Length - 1)) >= 0)
                {
                    form[pick]++;
                }
                else
                {
                    break;
                }

                text = Join();
            }

            return UsageChartFormat.Trim(text, width);
        }

        #endregion
    }
}
