namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using Mux.Core.Settings;
    using Mux.Core.Telemetry;
    using Mux.Localization;
    using TUIKit;
    using TUIKit.Input;
    using TUIKit.Modals;

    /// <summary>
    /// A large, paged usage-analytics view. Each chart is its own page, in this order: calls (succeeded and failed,
    /// with failure reasons), tokens by type, a metric (tokens, calls, or cost) by a dimension (model, endpoint,
    /// provider, or call kind), cost, box plots of latency, time to first token, streaming time, and throughput, usage
    /// by the same dimension (ranked by the same metric), and a token activity heatmap. ←/→ (or Tab/Shift+Tab) change
    /// pages; 1-7 pick the range (hour, day, week, month, quarter, year, all); d/D cycle the dimension and m/M the
    /// metric; l switches the stacked over-time charts between bars and lines; e exports the page's data as CSV
    /// (<see cref="UsageCsv"/>) into the exports folder and shows the path in the footer; [ and ] (or Home/End) move a
    /// bucket cursor on the over-time pages and Enter opens the calls in the selected bucket
    /// (<see cref="UsageCallsModal"/>); Esc closes. All data comes from injected providers; the only I/O is the export.
    /// </summary>
    public sealed class UsageChartsModal : Modal
    {
        #region Public-Members

        /// <summary>The dimension keys the "&lt;Metric&gt; by" and "Usage by" pages cycle through, in order.</summary>
        public static IReadOnlyList<string> Dimensions { get; } = new[] { "model", "endpoint", "provider", "callkind" };

        /// <summary>The metric keys m/M cycle through, in order (tokens first; see <see cref="UsageCsv.Metrics"/>).</summary>
        public static IReadOnlyList<string> Metrics
        {
            get => UsageCsv.Metrics;
        }

        /// <summary>The number of pages.</summary>
        public static int PageCount
        {
            get => UsageChartPages.Total;
        }

        /// <summary>The zero-based index of the current page.</summary>
        public int Page
        {
            get => _State.Page;
        }

        /// <summary>The selected range.</summary>
        public UsageRange Range
        {
            get => _State.Range;
        }

        /// <summary>The selected dimension key (see <see cref="Dimensions"/>).</summary>
        public string Dimension
        {
            get => _State.Dimension;
        }

        /// <summary>The selected metric key for the "&lt;Metric&gt; by" and "Usage by" pages (see <see cref="Metrics"/>).</summary>
        public string Metric
        {
            get => _State.Metric;
        }

        /// <summary>True when the stacked over-time charts (calls, tokens, metric by dimension, cost) draw lines instead of bars.</summary>
        public bool Lines
        {
            get => _State.Lines;
        }

        /// <summary>The full path of the last CSV export, or null when nothing has been exported.</summary>
        public string? LastExportPath
        {
            get => _Exporter.LastExportPath;
        }

        /// <summary>The footer notice from the last export (the saved path or why nothing was saved), or empty.</summary>
        public string Notice
        {
            get => _Exporter.Notice;
        }

        /// <summary>The index of the bucket under the cursor on the over-time pages, or -1 when there are no buckets.</summary>
        public int Cursor
        {
            get => _State.Cursor;
        }

        /// <summary>The open bucket drill-down, or null when the charts are showing.</summary>
        public UsageCallsModal? DrillDown
        {
            get => _Drill;
        }

        #endregion

        #region Private-Members

        private const int PadX = 2;
        private const int PadY = 1;
        private const long MinuteMs = 60_000L;
        private const long DayMs = 1440L * MinuteMs;

        private static readonly UsageRange[] _Ranges =
        {
            UsageRange.Hour, UsageRange.Day, UsageRange.Week, UsageRange.Month, UsageRange.Quarter, UsageRange.Year, UsageRange.All
        };

        private readonly string _Title;
        private readonly Func<long, long, UsageEventPage>? _CallsProvider;
        private readonly UsageChartsState _State;
        private readonly UsageChartPageView _PageView;
        private readonly UsageChartExporter _Exporter;
        private UsageCallsModal? _Drill;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="UsageChartsModal"/> class.
        /// </summary>
        /// <param name="title">The box title.</param>
        /// <param name="provider">Supplies pre-computed chart data for a requested range. Required.</param>
        /// <param name="initialRange">The range shown first.</param>
        /// <param name="dimensionProvider">Supplies the split series and whole-range rows for a dimension over the window
        /// of loaded chart data; null leaves the "Tokens by" and "Usage by" pages empty.</param>
        /// <param name="callsProvider">Supplies the calls in an inclusive window (from, to; Unix ms) for a bucket
        /// drill-down; null makes the drill-down report that call history is unavailable.</param>
        /// <param name="initialDimension">The dimension shown first ("model" when null or unknown).</param>
        /// <param name="initialMetric">The metric shown first ("tokens" when null or unknown).</param>
        /// <param name="initialLines">True to start the stacked over-time charts in lines mode.</param>
        /// <param name="exportDirectory">The folder CSV exports are written to; null uses <c>exports</c> under
        /// <see cref="SettingsLoader.GetConfigDirectory"/>.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="provider"/> is null.</exception>
        public UsageChartsModal(
            string title,
            Func<UsageRange, UsageChartData> provider,
            UsageRange initialRange,
            Func<UsageChartData, string, UsageDimensionData>? dimensionProvider = null,
            Func<long, long, UsageEventPage>? callsProvider = null,
            string? initialDimension = null,
            string? initialMetric = null,
            bool initialLines = false,
            string? exportDirectory = null)
        {
            _Title = title ?? Loc.T("tui.usage.title");
            _CallsProvider = callsProvider;
            _State = new UsageChartsState(provider ?? throw new ArgumentNullException(nameof(provider)), dimensionProvider);
            _State.MetricIndex = Math.Max(0, UsageCsv.Metrics.ToList().IndexOf(UsageCsv.NormalizeMetric(initialMetric)));
            _State.Lines = initialLines;
            _State.Range = initialRange;
            int dim = initialDimension == null ? 0 : Array.IndexOf(Dimensions.ToArray(), initialDimension.Trim().ToLowerInvariant());
            _State.DimensionIndex = dim < 0 ? 0 : dim;
            _PageView = new UsageChartPageView(_State);
            _Exporter = new UsageChartExporter(_State, exportDirectory);
            _State.Load();
        }

        #endregion

        #region Public-Methods

        /// <inheritdoc/>
        public override bool HandleKey(KeyEvent key)
        {
            if (_Drill != null)
            {
                _Drill.HandleKey(key);
                if (_Drill.IsClosed || _Drill.Completion.IsCompleted) _Drill = null;
                return true;
            }

            if (key.Code == KeyCode.Escape)
            {
                Close(null);
                return true;
            }

            // An export notice stays in the footer until the next key.
            _Exporter.ClearNotice();

            if (key.Code == KeyCode.Enter)
            {
                if (UsageChartPages.IsOverTimePage(_State.Page)) OpenDrillDown();
                return true;
            }

            if (key.Code == KeyCode.Right || (key.Code == KeyCode.Tab && key.Modifiers != KeyModifiers.Shift))
            {
                _State.SetPage((_State.Page + 1) % UsageChartPages.Total);
                return true;
            }

            if (key.Code == KeyCode.Left || (key.Code == KeyCode.Tab && key.Modifiers == KeyModifiers.Shift))
            {
                _State.SetPage((_State.Page + UsageChartPages.Total - 1) % UsageChartPages.Total);
                return true;
            }

            int bucketCount = _State.Data.Buckets.Count;
            if (UsageChartPages.IsOverTimePage(_State.Page) && bucketCount > 0)
            {
                if (key.Rune == '[' || key.Rune == ']')
                {
                    _State.Cursor = Math.Clamp(_State.Cursor + (key.Rune == ']' ? 1 : -1), 0, bucketCount - 1);
                    return true;
                }

                if (key.Code == KeyCode.Home || key.Code == KeyCode.End)
                {
                    _State.Cursor = key.Code == KeyCode.Home ? 0 : bucketCount - 1;
                    return true;
                }

                if (key.Code == KeyCode.PageDown || key.Code == KeyCode.PageUp)
                {
                    int step = key.Code == KeyCode.PageDown ? _State.VisibleBuckets : -_State.VisibleBuckets;
                    _State.BarBucketOffset = Math.Clamp(_State.BarBucketOffset + step, 0, Math.Max(0, bucketCount - _State.VisibleBuckets));
                    _State.Cursor = Math.Clamp(_State.Cursor + step, _State.BarBucketOffset, Math.Min(bucketCount - 1, _State.BarBucketOffset + _State.VisibleBuckets - 1));
                    return true;
                }
            }

            if (_State.Page == UsageChartPages.Heatmap && (key.Code == KeyCode.PageDown || key.Code == KeyCode.PageUp))
            {
                // PgUp scrolls to older columns (left), PgDn to newer (right).
                int step = key.Code == KeyCode.PageDown ? _State.HeatmapVisibleColumns : -_State.HeatmapVisibleColumns;
                int limit = Math.Max(0, _State.HeatmapColumns - _State.HeatmapVisibleColumns);
                _State.HeatmapColumnOffset = Math.Clamp(Math.Min(_State.HeatmapColumnOffset, limit) + step, 0, limit);
                return true;
            }

            if (key.Code == KeyCode.Down || key.Code == KeyCode.Up || (_State.Page == UsageChartPages.UsageBy && (key.Code == KeyCode.PageDown || key.Code == KeyCode.PageUp)))
            {
                int step = key.Code == KeyCode.Down ? 1 : key.Code == KeyCode.Up ? -1 : key.Code == KeyCode.PageDown ? _State.ListVisibleRows : -_State.ListVisibleRows;
                _State.ListOffset = Math.Clamp(_State.ListOffset + step, 0, Math.Max(0, _State.ListRows - _State.ListVisibleRows));
                return true;
            }

            if (key.Rune == 'd' || key.Rune == 'D')
            {
                _State.DimensionIndex = (_State.DimensionIndex + (key.Rune == 'd' ? 1 : Dimensions.Count - 1)) % Dimensions.Count;
                _State.ListOffset = 0;
                _State.LoadDimension();
                return true;
            }

            if (key.Rune == 'm' || key.Rune == 'M')
            {
                _State.MetricIndex = (_State.MetricIndex + (key.Rune == 'm' ? 1 : Metrics.Count - 1)) % Metrics.Count;
                _State.ListOffset = 0;
                _State.AlignDimension();
                return true;
            }

            if (key.Rune == 'l' || key.Rune == 'L')
            {
                _State.Lines = !_State.Lines;
                return true;
            }

            if (key.Rune == 'e' || key.Rune == 'E')
            {
                _Exporter.Export();
                return true;
            }

            if (key.Rune >= '1' && key.Rune < '1' + _Ranges.Length)
            {
                _State.Range = _Ranges[key.Rune - '1'];
                _State.HeatmapColumnOffset = int.MaxValue;
                _State.BarBucketOffset = 0;
                _State.ListOffset = 0;
                _State.Load();
                return true;
            }

            return true;
        }

        /// <inheritdoc/>
        public override void Render(ISurface surface)
        {
            if (surface == null) throw new ArgumentNullException(nameof(surface));
            if (surface.Size.Width <= 0 || surface.Size.Height <= 0) return;

            int boxWidth = surface.Size.Width;
            int boxHeight = surface.Size.Height;
            Rect box = new Rect(0, 0, boxWidth, boxHeight);

            surface.Fill(box, Cell.Blank(CellStyle.Default));
            surface.DrawBox(box, CellStyle.Default.WithForeground(Color.FromPalette(8)), _Title);

            int contentX = 1 + PadX;
            int contentW = Math.Max(1, boxWidth - 2 - (2 * PadX));
            int firstRow = 1 + PadY;
            int footerRow = boxHeight - 1 - PadY;

            CellStyle heading = CellStyle.Default.WithForeground(Color.FromPalette(6));
            CellStyle muted = CellStyle.Default.WithForeground(Color.FromPalette(8));

            string header = Loc.T("tui.usage.chartHeader", UsageChartLabels.PageTitle(_State, _State.Page), UsageChartLabels.RangeLabel(_State), _State.Page + 1, UsageChartPages.Total);
            surface.DrawText(contentX, firstRow, UsageChartFormat.Trim(header, contentW), heading);
            string kpi = _State.Error.Length > 0 ? _State.Error : (_State.Data.HeaderLines.Count > 0 ? _State.Data.HeaderLines[0] : Loc.T("tui.usage.noUsage"));
            surface.DrawText(contentX, firstRow + 1, UsageChartFormat.Trim(kpi, contentW), _State.Error.Length > 0 ? CellStyle.Default.WithForeground(Color.FromPalette(9)) : CellStyle.Default);

            int chartTop = firstRow + 3;
            int chartBottom = footerRow - 1;
            if (chartBottom >= chartTop && _State.Error.Length == 0)
            {
                _PageView.Render(surface, contentX, chartTop, contentW, chartBottom - chartTop + 1, muted);
            }

            if (footerRow > firstRow + 1)
            {
                if (_Exporter.Notice.Length > 0)
                {
                    surface.DrawText(contentX, footerRow, TrimStart(_Exporter.Notice, contentW), CellStyle.Default.WithForeground(Color.FromPalette((byte)(_Exporter.NoticeIsError ? 9 : 10))));
                }
                else
                {
                    surface.DrawText(contentX, footerRow, UsageChartFooter.Hint(_State, contentW), muted);
                }
            }

            _Drill?.Render(surface);
        }

        #endregion

        #region Private-Methods

        private void OpenDrillDown()
        {
            if (_State.Cursor < 0 || _State.Cursor >= _State.Data.Buckets.Count) return;
            long width = _State.BucketWidthMs();
            long start = _State.Cursor < _State.Data.BucketStartsUnixMs.Count ? _State.Data.BucketStartsUnixMs[_State.Cursor] : 0;
            string title = Loc.T("tui.usage.callsInWindow", start > 0 ? UsageChartFormat.BucketWindow(start, width) : UsageChartLabels.BucketLabel(_State, _State.Cursor));
            UsageEventPage? page = null;
            string? error = null;
            if (_CallsProvider == null || start <= 0)
            {
                error = Loc.T("tui.usage.callHistoryUnavailable");
            }
            else
            {
                try
                {
                    page = _CallsProvider(start, start + width - 1);
                }
                catch (Exception ex)
                {
                    error = Loc.T("tui.usage.readCallsFailed", ex.Message);
                }
            }

            _Drill = new UsageCallsModal(title, page, error, width >= DayMs);
        }

        // Keeps the end of a long text (a file path's name matters most), with a leading ellipsis.
        private static string TrimStart(string text, int width)
        {
            if (width <= 0) return string.Empty;
            if (text.Length <= width) return text;
            return width == 1 ? "…" : "…" + text.Substring(text.Length - (width - 1));
        }

        #endregion
    }
}
