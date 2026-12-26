namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Text.RegularExpressions;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Cli.App;
    using Mux.Core.Telemetry;
    using Test.Shared.Support;
    using Touchstone.Core;
    using TUIKit;
    using TUIKit.Input;
    using static Test.Shared.Support.UsageChartsFixture;
    using static Test.Shared.Support.UsageChartsScreen;
    using static Test.Shared.Support.UsageHeatmapScreen;

    /// <summary>
    /// Touchstone suite for the heatmap page of <see cref="UsageChartsModal"/>: shades, cell sizes, axis labels, sideways
    /// scrolling, local-time rows, and the month calendar, for every range.
    /// </summary>
    public static class UsageChartsModalHeatmapSuite
    {
        private const string SuiteId = "UsageChartsModalHeatmap";

        /// <summary>
        /// Builds the usage-charts-modal heatmap suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/> for the usage-charts-modal heatmap cases.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(
                SuiteId,
                "Usage charts modal: token activity heatmap",
                new List<TestCaseDescriptor>
                {
                    new TestCaseDescriptor(SuiteId, "HeatmapIntensityAndEmptyRange", "Heatmap colors distinguish zero, low, and peak usage and handle empty ranges", (CancellationToken ct) =>
                    {
                        UsageHeatmap heatmap = new UsageHeatmap(UsageHeatmapLayout.Compute(UsageRange.Day, HeatNow, 0));
                        heatmap.TotalTokens[1] = 1;
                        heatmap.TotalTokens[2] = 100;
                        UsageChartData data = new UsageChartData { Heatmap = heatmap };
                        UsageChartsModal modal = new UsageChartsModal("Usage", r => data, UsageRange.Day);
                        modal.HandleKey(KeyEvent.Special(KeyCode.Left));
                        CellBuffer buffer = RenderBuffer(modal, 120, 40);
                        HashSet<Color> colors = new HashSet<Color>();
                        for (int y = 0; y < 40; y++)
                            for (int x = 0; x < 120; x++) colors.Add(buffer.Get(x, y).Style.Background);
                        MuxAssert.IsFalse(colors.Contains(Color.FromRgb(45, 48, 52)), "zero usage has no dark fill that could pass for a shade");
                        MuxAssert.IsTrue(colors.Contains(Color.FromRgb(31, 107, 72)), "low usage cell");
                        MuxAssert.IsTrue(colors.Contains(Peak), "peak usage cell");
                        int dots = 0;
                        for (int y = 2; y < 30; y++)
                            for (int x = 7; x < 120; x++)
                                if (buffer.Get(x, y).Grapheme == "·" && buffer.Get(x, y).Style.Background == CellStyle.Default.Background) dots++;
                        MuxAssert.IsTrue(dots >= 1, "zero usage is drawn as an unfilled dot");
                        MuxAssert.Contains("· none", Render(modal, 120, 40), "legend names the empty cell");
                        UsageChartsModal empty = new UsageChartsModal("Usage", r => new UsageChartData(), UsageRange.Day);
                        empty.HandleKey(KeyEvent.Special(KeyCode.Left));
                        MuxAssert.Contains("No usage in this range.", Render(empty, 120, 40), "empty heatmap");
                        UsageChartsModal zeros = new UsageChartsModal("Usage", r => new UsageChartData { Heatmap = new UsageHeatmap(UsageHeatmapLayout.Compute(UsageRange.Day, HeatNow, 0)) }, UsageRange.Day);
                        zeros.HandleKey(KeyEvent.Special(KeyCode.Left));
                        MuxAssert.Contains("No usage in this range.", Render(zeros, 120, 40), "all-zero heatmap");
                        for (int height = 1; height <= 20; height++) Render(modal, 14, height);
                        return Task.CompletedTask;
                    }),

                    new TestCaseDescriptor(SuiteId, "HeatmapCellsFillTheWidth", "Heatmap cells stretch to the terminal's width, time runs left to right, and every cell in the window is drawn once", (CancellationToken ct) =>
                    {
                        foreach (UsageRange range in new[] { UsageRange.Hour, UsageRange.Day, UsageRange.Week, UsageRange.Month, UsageRange.Quarter, UsageRange.Year })
                        {
                            UsageHeatmapLayout layout = UsageHeatmapLayout.Compute(range, HeatNow, 0);
                            int previousWidth = 0;
                            foreach (Size size in new[] { new Size(80, 40), new Size(140, 50), new Size(240, 60) })
                            {
                                UsageChartsModal modal = new UsageChartsModal("Usage", _ => HeatmapData(layout), range);
                                modal.HandleKey(KeyEvent.Special(KeyCode.Left));
                                CellBuffer buffer = RenderBuffer(modal, size.Width, size.Height);
                                string text = Flatten(buffer);
                                string at = " for " + range + " at " + size.Width + "x" + size.Height;
                                MuxAssert.IsFalse(Scrolls(text), "fits without scrolling" + at);
                                Point peak = FirstPeak(buffer);
                                int left = peak.X, top = peak.Y;
                                MuxAssert.IsTrue(left >= 0, "a cell is drawn" + at);
                                int runWidth = 0, cellHeight = 0;
                                while (buffer.Get(left + runWidth, top).Style.Background == Peak) runWidth++;
                                while (buffer.Get(left, top + cellHeight).Style.Background == Peak) cellHeight++;
                                // Each cell is drawn once: peak characters = cells in the window x cell area (cells with a gap
                                // between columns; a year at 80 columns has none, one character per cell).
                                int cellWidth = range == UsageRange.Year && size.Width == 80 ? 1 : runWidth;
                                MuxAssert.AreEqual(PastCells(layout) * cellWidth * cellHeight, CountPeak(buffer), "every cell in the window is drawn once" + at);
                                MuxAssert.IsTrue(cellWidth >= previousWidth, "a wider terminal never narrows cells" + at);
                                if (range == UsageRange.Day || range == UsageRange.Quarter) MuxAssert.IsTrue(cellWidth > previousWidth || cellWidth == 8, "a wider terminal widens cells up to 8" + at);
                                MuxAssert.IsTrue(cellWidth <= 8 && cellHeight <= 3, "cells stay within 8x3" + at);
                                previousWidth = cellWidth;
                            }
                        }

                        // Time runs left to right: the oldest cell is in the first column, now in the last.
                        UsageHeatmapLayout day = UsageHeatmapLayout.Compute(UsageRange.Day, HeatNow, 0);
                        UsageHeatmap single = new UsageHeatmap(day);
                        single.TotalTokens[day.IndexOf(HeatNow)] = 100;
                        UsageChartsModal one = new UsageChartsModal("Usage", _ => new UsageChartData { Heatmap = single }, UsageRange.Day);
                        one.HandleKey(KeyEvent.Special(KeyCode.Left));
                        CellBuffer oneBuffer = RenderBuffer(one, 160, 40);
                        int nowLeft = FirstPeak(oneBuffer).X;
                        MuxAssert.IsTrue(nowLeft > 100, "now is drawn at the right end: " + nowLeft);
                        return Task.CompletedTask;
                    }),

                    new TestCaseDescriptor(SuiteId, "HeatmapAxesLabelRowsAndColumns", "Both axes are labeled for every range: periods along the top (thinned, never colliding, the first kept) and steps on the left", (CancellationToken ct) =>
                    {
                        UsageHeatmapAxisCase[] cases =
                        {
                            new UsageHeatmapAxisCase(UsageRange.Hour, "60 spots", "1 min/spot", "Columns: 5 minutes starting · Rows: minutes after the column start", "+0m", "+4m"),
                            new UsageHeatmapAxisCase(UsageRange.Day, "96 spots", "15 min/spot", "Columns: hour of day · Rows: minute of the hour", ":00", ":45"),
                            new UsageHeatmapAxisCase(UsageRange.Week, "84 spots", "2 hour/spot", "Columns: day · Rows: time of day", "00:00", "22:00"),
                            new UsageHeatmapAxisCase(UsageRange.Month, "84 spots", "12 hour/spot", "Columns: day of the week (AM, PM) · Rows: week starting", "2026-09-14", "2026-10-12"),
                            new UsageHeatmapAxisCase(UsageRange.Quarter, "91 spots", "1 day/spot", "Columns: week starting · Rows: day of the week", "Mon", "Sun"),
                            new UsageHeatmapAxisCase(UsageRange.Year, "371 spots", "1 day/spot", "Columns: week (by month) · Rows: day of the week", "Mon", "Sun")
                        };
                        foreach (UsageHeatmapAxisCase c in cases)
                        {
                            UsageHeatmapLayout layout = UsageHeatmapLayout.Compute(c.Range, HeatNow, 0);
                            foreach (int width in new[] { 80, 160 })
                            {
                                UsageChartsModal modal = new UsageChartsModal("Usage", _ => HeatmapData(layout), c.Range);
                                modal.HandleKey(KeyEvent.Special(KeyCode.Left));
                                string text = Render(modal, width, 50);
                                string at = " for " + c.Range + " at " + width;
                                MuxAssert.Contains(c.Spots, text, "spot count" + at);
                                MuxAssert.Contains(c.Interval, text, "interval" + at);
                                if (width >= 160) MuxAssert.Contains(c.Caption, text, "axis caption" + at);
                                MuxAssert.Contains(c.FirstRow, text, "first row label" + at);
                                MuxAssert.Contains(c.LastRow, text, "last row label" + at);
                                string header = HeaderLine(text);
                                MuxAssert.IsTrue(header.StartsWith(layout.ColumnLabels[0], StringComparison.Ordinal), "first column labeled" + at + ": " + header);
                                // Labels never run into each other: the line splits back into whole labels.
                                HashSet<string> words = new HashSet<string>(layout.ColumnLabels.SelectMany(l => l.Split(' ')));
                                foreach (string word in header.Split(' ', StringSplitOptions.RemoveEmptyEntries)) MuxAssert.IsTrue(words.Contains(word), "label '" + word + "' is whole, not run into a neighbour" + at + ": " + header);
                            }
                        }

                        UsageHeatmapLayout all = UsageHeatmapLayout.Compute(UsageRange.All, HeatNow, 0, HeatNow - 200L * 24L * HourMs);
                        UsageChartsModal allModal = new UsageChartsModal("Usage", _ => HeatmapData(all), UsageRange.All);
                        allModal.HandleKey(KeyEvent.Special(KeyCode.Left));
                        CellBuffer allBuffer = RenderBuffer(allModal, 160, 60);
                        string allText = Flatten(allBuffer);
                        MuxAssert.Contains(all.CellCount + " spots", allText, "all-time spot count");
                        MuxAssert.Contains("1 week/spot", allText, "all-time interval");
                        MuxAssert.Contains(all.ColumnLabels[0], allText, "all-time date columns");
                        MuxAssert.Contains("+3w", allText, "all-time week rows");
                        MuxAssert.AreEqual(PastCells(all), CountSpots(allBuffer, 160, 60), "every past all-time cell drawn once");
                        return Task.CompletedTask;
                    }),

                    new TestCaseDescriptor(SuiteId, "HeatmapColumnLabelsStartAtTheirColumns", "Every x-axis label's first character is at its column's first cell, for every range and width, and none runs past the grid", (CancellationToken ct) =>
                    {
                        long wednesday = new DateTimeOffset(2026, 11, 11, 15, 30, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
                        long monday = new DateTimeOffset(2026, 11, 9, 8, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
                        UsageHeatmapLayoutCase[] cases =
                        {
                            new UsageHeatmapLayoutCase("hour", UsageHeatmapLayout.Compute(UsageRange.Hour, HeatNow, 0)), new UsageHeatmapLayoutCase("day", UsageHeatmapLayout.Compute(UsageRange.Day, HeatNow, 0)),
                            new UsageHeatmapLayoutCase("week", UsageHeatmapLayout.Compute(UsageRange.Week, HeatNow, 0)), new UsageHeatmapLayoutCase("month (5 rows)", UsageHeatmapLayout.Compute(UsageRange.Month, wednesday, 0)),
                            new UsageHeatmapLayoutCase("month (6 rows)", UsageHeatmapLayout.Compute(UsageRange.Month, monday, 0)), new UsageHeatmapLayoutCase("quarter", UsageHeatmapLayout.Compute(UsageRange.Quarter, HeatNow, 0)),
                            new UsageHeatmapLayoutCase("year", UsageHeatmapLayout.Compute(UsageRange.Year, HeatNow, 0))
                        };
                        foreach (UsageHeatmapLayoutCase c in cases)
                        {
                            // Alternate columns get different shades so adjacent cells stay apart even without a gap.
                            UsageHeatmap heatmap = new UsageHeatmap(c.Layout);
                            for (int i = 0; i < c.Layout.CellCount; i++) heatmap.TotalTokens[i] = c.Layout.IsOutsideWindow(i) ? 0 : (i % c.Layout.Columns) % 2 == 0 ? 100 : 50;
                            foreach (int width in new[] { 60, 100, 160 })
                            {
                                UsageChartsModal modal = new UsageChartsModal("Usage", _ => new UsageChartData { Heatmap = heatmap }, Enum.Parse<UsageRange>(c.Layout.Range, true));
                                modal.HandleKey(KeyEvent.Special(KeyCode.Left));
                                CellBuffer buffer = RenderBuffer(modal, width, 50);
                                string text = Flatten(buffer);
                                string at = " for " + c.Name + " at " + width;
                                string[] lines = text.Split('\n');
                                int headerY = Array.FindIndex(lines, l => l.Contains("Columns:", StringComparison.Ordinal)) + 1;
                                MuxAssert.IsTrue(headerY > 0, "the heatmap is drawn" + at);
                                Match scroll = Regex.Match(text, "columns (\\d+)–(\\d+)/\\d+");
                                int offset = scroll.Success ? int.Parse(scroll.Groups[1].Value) - 1 : 0;
                                int visible = scroll.Success ? int.Parse(scroll.Groups[2].Value) - offset : c.Layout.Columns;
                                // Each column's cells, from every row (no one row need hold every column in the window).
                                List<UsageCellRun> cells = Enumerable.Range(headerY + 1, buffer.Height - headerY - 6).SelectMany(y => ShadeRuns(buffer, y))
                                    .GroupBy(r => r.Left).Select(g => new UsageCellRun(g.Key, g.Max(r => r.Right))).OrderBy(r => r.Left).ToList();
                                MuxAssert.AreEqual(visible, cells.Count, "every visible column found" + at);
                                string header = lines[headerY];
                                int gridRight = cells[cells.Count - 1].Right, border = header.LastIndexOfAny(new[] { '│', '║' });
                                List<int> labeled = new List<int>();
                                int cursor = cells[0].Left, covered = cells[0].Left;
                                for (int v = 0; v < visible; v++)
                                {
                                    string label = c.Layout.ColumnLabels[offset + v];
                                    int left = cells[v].Left;
                                    if (left < cursor || header[left - 1] != ' ' || string.CompareOrdinal(header, left, label, 0, label.Length) != 0) continue;
                                    MuxAssert.IsTrue(header.Substring(covered, left - covered).Trim().Length == 0, "nothing but labels on the axis line" + at + ": " + header);
                                    labeled.Add(v);
                                    cursor = left + label.Length + 1;
                                    covered = left + label.Length;
                                    MuxAssert.IsTrue(covered - 1 <= gridRight, "'" + label + "' does not run past the grid" + at + ": " + header);
                                }

                                MuxAssert.IsTrue(header.Substring(covered, (border > covered ? border : header.Length) - covered).Trim().Length == 0, "every label starts at its column's first cell, nothing past the grid" + at + ": " + header);
                                MuxAssert.IsTrue(labeled.Count >= 2, "labels drawn" + at + ": " + header);
                                MuxAssert.AreEqual(0, labeled[0], "the first visible column is labeled" + at + ": " + header);
                                if (c.Layout.ColumnGroup > 1) MuxAssert.IsTrue(labeled.All(v => (offset + v) % 2 == 0), "each weekday at its AM column" + at + ": " + header);
                            }
                        }

                        return Task.CompletedTask;
                    }),

                    new TestCaseDescriptor(SuiteId, "HeatmapRangesAndScrolling", "Number keys switch the heatmap range, and a grid too wide for the terminal scrolls sideways with PgUp/PgDn from the newest columns", (CancellationToken ct) =>
                    {
                        UsageChartsModal modal = new UsageChartsModal("Usage", range => HeatmapData(UsageHeatmapLayout.Compute(range, HeatNow, 0)), UsageRange.Day);
                        modal.HandleKey(KeyEvent.Special(KeyCode.Left));
                        string[] expected = { "60 spots", "96 spots", "84 spots", "84 spots", "91 spots", "371 spots" };
                        for (int i = 0; i < expected.Length; i++)
                        {
                            modal.HandleKey(KeyEvent.Char('1' + i));
                            string rendered = Render(modal, 160, 40);
                            MuxAssert.Contains(expected[i], rendered, "fixed spot count for range " + i);
                            MuxAssert.Contains("Columns: ", rendered, "x axis caption");
                            MuxAssert.Contains(" · Rows: ", rendered, "y axis caption");
                        }

                        // The year at 44 columns: one-character cells without gaps still do not fit 53 weeks.
                        modal.HandleKey(KeyEvent.Char('6'));
                        string newest = Render(modal, 44, 30);
                        MuxAssert.IsTrue(Scrolls(newest), "a too-wide grid scrolls");
                        MuxAssert.Contains("PgUp/PgDn", newest, "the scroll keys are named");
                        MuxAssert.IsTrue(Regex.IsMatch(newest, "columns \\d+–53/53"), "starts at the newest weeks");
                        modal.HandleKey(KeyEvent.Special(KeyCode.PageUp));
                        string older = Render(modal, 44, 30);
                        MuxAssert.IsTrue(older != newest, "PgUp scrolls to older weeks");
                        for (int i = 0; i < 5; i++) modal.HandleKey(KeyEvent.Special(KeyCode.PageUp));
                        MuxAssert.IsTrue(Regex.IsMatch(Render(modal, 44, 30), "columns 1–\\d+/53"), "stops at the oldest week");
                        for (int i = 0; i < 10; i++) modal.HandleKey(KeyEvent.Special(KeyCode.PageDown));
                        MuxAssert.AreEqual(newest, Render(modal, 44, 30), "PgDn returns to the newest weeks");
                        string header = HeaderLine(newest);
                        MuxAssert.IsTrue(header.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= 2, "a scrolled grid labels its visible columns");
                        modal.HandleKey(KeyEvent.Char('2'));
                        MuxAssert.IsFalse(Scrolls(Render(modal, 80, 30)), "a day fits 80 columns");
                        return Task.CompletedTask;
                    }),

                    new TestCaseDescriptor(SuiteId, "HeatmapUsesLocalClockRows", "The heatmap draws its own local-time grid, not the rolling chart buckets, and leaves future cells blank", (CancellationToken ct) =>
                    {
                        long offBoundary = new DateTimeOffset(2026, 10, 13, 12, 6, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
                        UsageHeatmapLayout layout = UsageHeatmapLayout.Compute(UsageRange.Day, offBoundary, 330);
                        UsageChartData data = HeatmapData(layout);
                        for (int i = 0; i < 96; i++)
                        {
                            data.Buckets.Add(new UsageMetrics { TotalTokens = 9999, Calls = 1 });
                            data.BucketStartsUnixMs.Add(offBoundary + i * 900000L);
                        }

                        UsageChartsModal modal = new UsageChartsModal("Usage", r => data, UsageRange.Day);
                        modal.HandleKey(KeyEvent.Special(KeyCode.Left));
                        string rendered = Render(modal, 160, 60);
                        string[] header = HeaderLine(rendered).Split(' ', StringSplitOptions.RemoveEmptyEntries);
                        MuxAssert.AreEqual("18", header[0], "columns start on the local hour at UTC+5:30 (12:06 UTC is 17:36 local)");
                        MuxAssert.AreEqual("17", header[header.Length - 1], "the last column is the local hour holding now");
                        MuxAssert.Contains("peak 100", rendered, "heatmap values, not the rolling series");
                        MuxAssert.IsTrue(!rendered.Contains(":06"), "off-boundary rolling timestamps do not label the heatmap");
                        MuxAssert.IsTrue(PastCells(layout) < layout.CellCount, "the current column has future cells");
                        MuxAssert.Contains("Oldest at the left, newest at the right", rendered, "reading order");
                        return Task.CompletedTask;
                    }),

                    new TestCaseDescriptor(SuiteId, "HeatmapMonthCalendar", "The month heatmap is a calendar of 14 half-day columns and 5 or 6 week rows, labels each weekday once, and draws exactly its 30 days", (CancellationToken ct) =>
                    {
                        long wednesday = new DateTimeOffset(2026, 11, 11, 15, 30, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
                        long monday = new DateTimeOffset(2026, 11, 9, 8, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
                        long[] times = { wednesday, monday, HeatNow };
                        int[] weekRows = { 5, 6, 6 };
                        for (int t = 0; t < times.Length; t++)
                        {
                            long now = times[t];
                            int rows = weekRows[t];
                            UsageHeatmapLayout layout = UsageHeatmapLayout.Compute(UsageRange.Month, now, 0);
                            MuxAssert.AreEqual(rows, layout.Rows, "week rows");
                            UsageHeatmap heatmap = new UsageHeatmap(layout);
                            for (int i = 0; i < layout.CellCount; i++) heatmap.TotalTokens[i] = 100; // Even the cells outside the window.
                            foreach (Size size in new[] { new Size(60, 24), new Size(160, 60) })
                            {
                                UsageChartsModal modal = new UsageChartsModal("Usage", _ => new UsageChartData { Heatmap = heatmap }, UsageRange.Month);
                                modal.HandleKey(KeyEvent.Special(KeyCode.Left));
                                CellBuffer buffer = RenderBuffer(modal, size.Width, size.Height);
                                string text = Flatten(buffer);
                                string at = " with " + rows + " rows at " + size.Width + "x" + size.Height;
                                if (size.Width >= 100) MuxAssert.Contains("Columns: day of the week (AM, PM) · Rows: week starting", text, "caption" + at);
                                MuxAssert.IsFalse(Scrolls(text), "the calendar fits without scrolling" + at);
                                MuxAssert.AreEqual(60, CountSpots(buffer, size.Width, size.Height), "only the 60 half-days in the window are drawn" + at);
                                MuxAssert.Contains("Oldest at the top-left, newest at the bottom-right", text, "calendar reading order" + at);
                                string header = HeaderLine(text);
                                string[] days = { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" };
                                foreach (string day in days)
                                {
                                    MuxAssert.AreEqual(1, header.Split(day).Length - 1, day + " labeled once" + at);
                                }

                                // Each weekday starts at its AM cell (Sun at Sun AM too, not centred or pushed to the
                                // grid's end).
                                string[] lines = text.Split('\n');
                                int headerY = Array.FindIndex(lines, l => l.Contains("Columns:", StringComparison.Ordinal)) + 1;
                                List<UsageCellRun> cells = Enumerable.Range(headerY + 1, buffer.Height - headerY - 1).Select(y => PeakRuns(buffer, y)).FirstOrDefault(r => r.Count == 14) ?? new List<UsageCellRun>();
                                MuxAssert.AreEqual(14, cells.Count, "a full week row has 14 half-day cells" + at);
                                for (int d = 0; d < days.Length; d++)
                                {
                                    MuxAssert.AreEqual(cells[2 * d].Left, lines[headerY].IndexOf(days[d], StringComparison.Ordinal), days[d] + " starts at its AM cell" + at + ": " + lines[headerY]);
                                }

                                foreach (string week in layout.RowLabels) MuxAssert.Contains(week, text, "week row " + week + at);
                            }
                        }

                        return Task.CompletedTask;
                    })
                });
        }
    }
}
