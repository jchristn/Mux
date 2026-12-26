namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using Mux.Core.Telemetry;
    using Mux.Localization;
    using TUIKit;

    /// <summary>
    /// Draws the current page of <see cref="UsageChartsModal"/>: picks the chart for the page and feeds it the page's series,
    /// formats, and detail line.
    /// </summary>
    internal sealed class UsageChartPageView
    {
        #region Private-Members

        private readonly UsageChartsState _State;
        private readonly UsageStackedChart _Stacked;
        private readonly UsageBoxChart _Boxes;
        private readonly UsageByChart _UsageBy;
        private readonly UsageHeatmapChart _Heatmap;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="UsageChartPageView"/> class.
        /// </summary>
        /// <param name="state">The charts state.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="state"/> is null.</exception>
        internal UsageChartPageView(UsageChartsState state)
        {
            _State = state ?? throw new ArgumentNullException(nameof(state));
            UsageChartAxes axes = new UsageChartAxes(state);
            _Stacked = new UsageStackedChart(state, axes);
            _Boxes = new UsageBoxChart(state, axes);
            _UsageBy = new UsageByChart(state);
            _Heatmap = new UsageHeatmapChart(state);
        }

        #endregion

        #region Internal-Methods

        /// <summary>
        /// Draws the current page, or a note when there is no usage or no room.
        /// </summary>
        /// <param name="surface">The surface to draw on.</param>
        /// <param name="x">The left column.</param>
        /// <param name="y">The top row.</param>
        /// <param name="w">The width in columns.</param>
        /// <param name="h">The height in rows.</param>
        /// <param name="muted">The style of secondary text.</param>
        internal void Render(ISurface surface, int x, int y, int w, int h, CellStyle muted)
        {
            if (_State.Page == UsageChartPages.Heatmap)
            {
                _Heatmap.Render(surface, x, y, w, h, muted);
                return;
            }

            if (_State.Page == UsageChartPages.UsageBy)
            {
                _UsageBy.Render(surface, x, y, w, h, muted);
                return;
            }

            if (!_State.HasUsage())
            {
                surface.DrawText(x, y, UsageChartFormat.Trim(Loc.T("tui.usage.noUsage"), w), muted);
                return;
            }

            if (w <= UsageChartAxes.YAxisWidth + 4 || h < 7)
            {
                surface.DrawText(x, y, UsageChartFormat.Trim(Loc.T("tui.usage.enlargeChart"), w), muted);
                return;
            }

            switch (_State.Page)
            {
                case UsageChartPages.Calls:
                    RenderCalls(surface, x, y, w, h, muted);
                    break;
                case UsageChartPages.Tokens:
                    _Stacked.Render(surface, x, y, w, h, Loc.T("tui.usage.axisTokens"),
                        new[] { new UsageChartSeries(Loc.T("tui.usage.seriesUncached"), UsageChartColors.UncachedColor), new UsageChartSeries(Loc.T("tui.usage.seriesCached"), UsageChartColors.CachedColor), new UsageChartSeries(Loc.T("tui.usage.seriesOutput"), UsageChartColors.OutputColor) },
                        (s, b) =>
                        {
                            UsageMetrics m = _State.Data.Buckets[b];
                            return s == 0 ? Math.Max(0, m.InputTokens - m.CachedTokens) : s == 1 ? m.CachedTokens : m.OutputTokens;
                        },
                        UsageChartFormat.Tokens,
                        b =>
                        {
                            UsageMetrics m = _State.Data.Buckets[b];
                            return Loc.T("tui.usage.detailTokens", UsageChartFormat.Tokens(Math.Max(0, m.InputTokens - m.CachedTokens)), UsageChartFormat.Tokens(m.CachedTokens), UsageChartFormat.Tokens(m.OutputTokens));
                        },
                        muted);
                    break;
                case UsageChartPages.TokensBy:
                    RenderTokensBy(surface, x, y, w, h, muted);
                    break;
                case UsageChartPages.Cost:
                    _Stacked.Render(surface, x, y, w, h, Loc.T("tui.usage.axisCost"),
                        new[] { new UsageChartSeries(Loc.T("tui.usage.seriesCost"), UsageChartColors.CostColor) },
                        (s, b) => _State.Data.Buckets[b].CostUsd,
                        UsageChartFormat.Usd,
                        b => Loc.Plural("tui.usage.detailCost", _State.Data.Buckets[b].Calls, UsageChartFormat.Usd(_State.Data.Buckets[b].CostUsd)),
                        muted);
                    break;
                case UsageChartPages.Latency:
                    _Boxes.Render(surface, x, y, w, h, Loc.T("tui.usage.axisLatency"), m => m.TotalMsDist, UsageChartFormat.Ms, UsageChartColors.Palette[0], muted);
                    break;
                case UsageChartPages.Ttft:
                    _Boxes.Render(surface, x, y, w, h, Loc.T("tui.usage.axisTtft"), m => m.TtftMsDist, UsageChartFormat.Ms, UsageChartColors.Palette[1], muted);
                    break;
                case UsageChartPages.Stream:
                    _Boxes.Render(surface, x, y, w, h, Loc.T("tui.usage.axisStream"), m => m.StreamMsDist, UsageChartFormat.Ms, UsageChartColors.Palette[3], muted);
                    break;
                default:
                    _Boxes.Render(surface, x, y, w, h, Loc.T("tui.usage.axisThroughput"), m => m.ThroughputDist, UsageChartFormat.Rate, UsageChartColors.Palette[5], muted);
                    break;
            }
        }

        #endregion

        #region Private-Methods

        private void RenderCalls(ISurface surface, int x, int y, int w, int h, CellStyle muted)
        {
            List<UsageErrorCount> errors = _State.Data.ErrorCounts;
            bool side = w >= 80;
            int panelW = side ? Math.Min(36, w / 3) : w;
            int listRows = side ? h - 1 : Math.Min(Math.Max(1, errors.Count), Math.Max(1, (h - 8) / 2));
            int chartW = side ? w - panelW - 2 : w;
            int chartH = side ? h : h - listRows - 1;
            int panelX = side ? x + chartW + 2 : x;
            int panelY = side ? y : y + chartH;

            _Stacked.Render(surface, x, y, chartW, chartH, Loc.T("tui.usage.axisCalls"),
                new[] { new UsageChartSeries(Loc.T("tui.usage.seriesSucceeded"), UsageChartColors.SucceededColor), new UsageChartSeries(Loc.T("tui.usage.failed"), UsageChartColors.FailedColor) },
                (s, b) => s == 0 ? Math.Max(0, _State.Data.Buckets[b].Calls - _State.Data.Buckets[b].Errors) : _State.Data.Buckets[b].Errors,
                v => v.ToString("0", CultureInfo.InvariantCulture),
                b =>
                {
                    UsageMetrics m = _State.Data.Buckets[b];
                    double rate = m.Calls > 0 ? (double)m.Errors / m.Calls : 0;
                    return Loc.T("tui.usage.detailCalls", Math.Max(0, m.Calls - m.Errors), m.Errors, UsageChartFormat.Percent(rate));
                },
                muted);

            if (panelY >= y + h) return;
            surface.DrawText(panelX, panelY, UsageChartFormat.Trim(Loc.T("tui.usage.failureReasons"), panelW), CellStyle.Default.WithForeground(Color.FromPalette(6)));
            if (errors.Count == 0)
            {
                _State.ListRows = 0;
                surface.DrawText(panelX, panelY + 1, UsageChartFormat.Trim(Loc.T("tui.usage.noFailures"), panelW), muted);
                return;
            }

            _State.ListRows = errors.Count;
            _State.ListVisibleRows = Math.Max(1, Math.Min(listRows, y + h - panelY - 1));
            _State.ListOffset = Math.Clamp(_State.ListOffset, 0, Math.Max(0, errors.Count - _State.ListVisibleRows));
            for (int i = 0; i < _State.ListVisibleRows && _State.ListOffset + i < errors.Count; i++)
            {
                UsageErrorCount error = errors[_State.ListOffset + i];
                string count = error.Count.ToString(CultureInfo.InvariantCulture);
                string code = string.IsNullOrWhiteSpace(error.ErrorCode) ? Loc.T("tui.usage.unknownError") : error.ErrorCode;
                surface.DrawText(panelX, panelY + 1 + i, UsageChartFormat.Trim(code, panelW - count.Length - 1), CellStyle.Default.WithForeground(UsageChartColors.FailedColor));
                UsageChartAxes.DrawRightAligned(surface, panelX, panelY + 1 + i, panelW, count, CellStyle.Default);
            }

            if (_State.ListVisibleRows < errors.Count && side && panelY + 1 + _State.ListVisibleRows < y + h)
            {
                surface.DrawText(panelX, panelY + 1 + _State.ListVisibleRows, UsageChartFormat.Trim(Loc.T("tui.usage.listPosition", _State.ListOffset + 1, _State.ListOffset + _State.ListVisibleRows, errors.Count), panelW), muted);
            }
        }

        private void RenderTokensBy(ISurface surface, int x, int y, int w, int h, CellStyle muted)
        {
            if (_State.DimError.Length > 0)
            {
                surface.DrawText(x, y, UsageChartFormat.Trim(_State.DimError, w), CellStyle.Default.WithForeground(Color.FromPalette(9)));
                return;
            }

            if (_State.Dim.Series.Count == 0)
            {
                surface.DrawText(x, y, UsageChartFormat.Trim(Loc.T("tui.usage.noUsage"), w), muted);
                return;
            }

            UsageChartSeries[] series = new UsageChartSeries[_State.Dim.Series.Count];
            int rank = 0;
            for (int i = 0; i < _State.Dim.Series.Count; i++)
            {
                UsageSeries s = _State.Dim.Series[i];
                series[i] = s.IsOther ? new UsageChartSeries(Loc.T("tui.usage.seriesOther"), UsageChartColors.OtherColor) : new UsageChartSeries(UsageChartLabels.ValueLabel(_State, s.Key), UsageChartColors.Palette[rank++ % UsageChartColors.Palette.Length]);
            }

            Func<double, string> fmt = UsageChartLabels.MetricFormat(_State);
            string axis = _State.Metric == UsageCsv.MetricCost ? Loc.T("tui.usage.axisCostUnit") : UsageChartLabels.MetricLabel(_State);
            _Stacked.Render(surface, x, y, w, h, Loc.T("tui.usage.axisMetricBy", axis, UsageChartLabels.DimensionNoun(_State)), series,
                (s, b) => b < _State.DimValues[s].Length ? _State.DimValues[s][b] : 0,
                fmt,
                b =>
                {
                    int top = -1;
                    for (int s = 0; s < _State.DimValues.Length; s++) if (b < _State.DimValues[s].Length && _State.DimValues[s][b] > 0 && (top < 0 || _State.DimValues[s][b] > _State.DimValues[top][b])) top = s;
                    string total = UsageChartLabels.MetricTotal(_State, _State.Data.Buckets[b]);
                    return top >= 0 ? Loc.T("tui.usage.detailTotalTop", total, series[top].Name, fmt(_State.DimValues[top][b])) : Loc.T("tui.usage.detailTotal", total);
                },
                muted, true);
        }

        #endregion
    }
}
