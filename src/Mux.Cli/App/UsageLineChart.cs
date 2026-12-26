namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using TUIKit;

    /// <summary>
    /// The lines mode of the stacked over-time charts.
    /// </summary>
    internal sealed class UsageLineChart
    {
        #region Private-Members

        // Braille dot bits by (column, row) within a cell: the left column is dots 1, 2, 3, 7 and the right 4, 5, 6, 8.
        private static readonly int[,] _BrailleBits = { { 0x01, 0x02, 0x04, 0x40 }, { 0x08, 0x10, 0x20, 0x80 } };

        private readonly UsageChartsState _State;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="UsageLineChart"/> class.
        /// </summary>
        /// <param name="state">The charts state.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="state"/> is null.</exception>
        internal UsageLineChart(UsageChartsState state)
        {
            _State = state ?? throw new ArgumentNullException(nameof(state));
        }

        #endregion

        #region Internal-Methods

        /// <summary>
        /// Draws one unstacked line per series through the bucket centers, in braille dots (two by four per cell) so slopes
        /// read smoothly; the first series is drawn last so it stays on top where lines cross. With room to spare (at least
        /// six columns per bucket) each bucket also gets a point marker. The cursor column keeps its tint.
        /// </summary>
        /// <param name="surface">The surface to draw on.</param>
        /// <param name="plotX">The left column of the plot.</param>
        /// <param name="y">The top row of the plot.</param>
        /// <param name="plotW">The plot width in columns.</param>
        /// <param name="plotH">The plot height in rows.</param>
        /// <param name="series">The series.</param>
        /// <param name="value">The value of a series (first argument) in a bucket (second argument).</param>
        /// <param name="max">The value at the top of the plot.</param>
        internal void Draw(ISurface surface, int plotX, int y, int plotW, int plotH, IReadOnlyList<UsageChartSeries> series, Func<int, int, double> value, double max)
        {
            int cursorLeft = -1, cursorRight = -1;
            for (int c = 0; c < _State.VisibleBuckets; c++)
            {
                int left = plotX + c * plotW / _State.VisibleBuckets;
                int right = plotX + (c + 1) * plotW / _State.VisibleBuckets;
                if (_State.BarBucketOffset + c == _State.Cursor)
                {
                    cursorLeft = left;
                    cursorRight = left + Math.Max(1, right - left - 1);
                }
            }

            if (cursorLeft >= 0) surface.Fill(new Rect(cursorLeft, y, cursorRight - cursorLeft, plotH), Cell.Blank(CellStyle.Default.WithBackground(UsageChartColors.CursorTint)));
            if (max <= 0 || series.Count == 0) return;

            int dotsW = plotW * 2, dotsH = plotH * 4;
            int[,] bits = new int[plotW, plotH];
            int[,] owner = new int[plotW, plotH];
            for (int cx = 0; cx < plotW; cx++)
                for (int cy = 0; cy < plotH; cy++) owner[cx, cy] = -1;
            List<UsageLineMarker> markers = new List<UsageLineMarker>();
            bool showMarkers = _State.VisibleBuckets * 6 <= plotW;

            void Dot(int dx, int dy, int s)
            {
                if (dx < 0 || dy < 0 || dx >= dotsW || dy >= dotsH) return;
                bits[dx / 2, dy / 4] |= _BrailleBits[dx % 2, dy % 4];
                owner[dx / 2, dy / 4] = s;
            }

            for (int s = series.Count - 1; s >= 0; s--)
            {
                int px = -1, py = -1;
                for (int c = 0; c < _State.VisibleBuckets; c++)
                {
                    int bucket = _State.BarBucketOffset + c;
                    int left = plotX + c * plotW / _State.VisibleBuckets - plotX;
                    int right = plotX + (c + 1) * plotW / _State.VisibleBuckets - plotX;
                    int width = Math.Max(1, right - left - 1);
                    int dx = Math.Clamp(left * 2 + width - 1, 0, dotsW - 1);
                    double v = Math.Max(0, value(s, bucket));
                    int dy = dotsH - 1 - (int)Math.Round(Math.Clamp(v / max, 0, 1) * (dotsH - 1));
                    if (px < 0)
                    {
                        Dot(dx, dy, s);
                    }
                    else
                    {
                        // Bresenham from the previous bucket's point.
                        int x0 = px, y0 = py, ddx = Math.Abs(dx - x0), ddy = -Math.Abs(dy - y0), sx = x0 < dx ? 1 : -1, sy = y0 < dy ? 1 : -1, err = ddx + ddy;
                        while (true)
                        {
                            Dot(x0, y0, s);
                            if (x0 == dx && y0 == dy) break;
                            int e2 = 2 * err;
                            if (e2 >= ddy) { err += ddy; x0 += sx; }
                            if (e2 <= ddx) { err += ddx; y0 += sy; }
                        }
                    }

                    if (showMarkers) markers.Add(new UsageLineMarker(plotX + dx / 2, y + dy / 4, s));
                    px = dx;
                    py = dy;
                }
            }

            for (int cx = 0; cx < plotW; cx++)
            {
                for (int cy = 0; cy < plotH; cy++)
                {
                    if (bits[cx, cy] == 0) continue;
                    int sx = plotX + cx;
                    CellStyle style = CellStyle.Default.WithForeground(series[owner[cx, cy]].Color);
                    if (sx >= cursorLeft && sx < cursorRight) style = style.WithBackground(UsageChartColors.CursorTint);
                    surface.Set(sx, y + cy, Cell.Glyph(char.ConvertFromUtf32(0x2800 + bits[cx, cy]), style, 1));
                }
            }

            foreach (UsageLineMarker marker in markers)
            {
                CellStyle style = CellStyle.Default.WithForeground(series[marker.Series].Color);
                if (marker.X >= cursorLeft && marker.X < cursorRight) style = style.WithBackground(UsageChartColors.CursorTint);
                surface.Set(marker.X, marker.Row, Cell.Glyph("●", style, 1));
            }
        }

        #endregion
    }
}
