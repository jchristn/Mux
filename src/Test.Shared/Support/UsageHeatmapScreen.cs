namespace Test.Shared.Support
{
    using System;
    using System.Collections.Generic;
    using System.Text.RegularExpressions;
    using TUIKit;

    /// <summary>
    /// Reads the heatmap page of the usage charts modal back from a rendered buffer or its text.
    /// </summary>
    internal static class UsageHeatmapScreen
    {
        /// <summary>The shade of the busiest cells.</summary>
        internal static readonly Color Peak = Color.FromRgb(155, 232, 189);

        /// <summary>The top-left corner of the first peak cell.</summary>
        /// <param name="buffer">The rendered buffer.</param>
        /// <returns>The corner, or (-1, -1).</returns>
        internal static Point FirstPeak(CellBuffer buffer)
        {
            for (int y = 0; y < buffer.Height - 4; y++)
                for (int x = 0; x < buffer.Width; x++)
                    if (buffer.Get(x, y).Style.Background == Peak) return new Point(x, y);
            return new Point(-1, -1);
        }

        /// <summary>Whether the heatmap footer says the grid scrolls sideways ("columns 20–53/53").</summary>
        /// <param name="text">The rendered text.</param>
        /// <returns>True when it scrolls.</returns>
        internal static bool Scrolls(string text)
        {
            return Regex.IsMatch(text, "columns \\d+–\\d+/\\d+");
        }

        /// <summary>Counts the peak-colored characters above the footer.</summary>
        /// <param name="buffer">The rendered buffer.</param>
        /// <returns>The count.</returns>
        internal static int CountPeak(CellBuffer buffer)
        {
            int count = 0;
            for (int y = 0; y < buffer.Height - 5; y++)
                for (int x = 0; x < buffer.Width; x++)
                    if (buffer.Get(x, y).Style.Background == Peak) count++;
            return count;
        }

        /// <summary>The heatmap's x-axis label line: the line after the axis caption (the first line holding "Columns:").</summary>
        /// <param name="text">The rendered text.</param>
        /// <returns>The trimmed line, or empty.</returns>
        internal static string HeaderLine(string text)
        {
            string[] lines = text.Split('\n');
            int caption = Array.FindIndex(lines, l => l.Contains("Columns:", StringComparison.Ordinal));
            string line = caption >= 0 && caption + 1 < lines.Length ? lines[caption + 1] : string.Empty;
            return line.Replace("│", " ", StringComparison.Ordinal).Replace("║", " ", StringComparison.Ordinal).Trim();
        }

        /// <summary>Counts the top-left corners of peak cells, excluding the legend at the bottom.</summary>
        /// <param name="buffer">The rendered buffer.</param>
        /// <param name="width">The width in columns.</param>
        /// <param name="height">The height in rows.</param>
        /// <returns>The count.</returns>
        internal static int CountSpots(CellBuffer buffer, int width, int height)
        {
            int spots = 0;
            for (int y = 1; y < height - 6; y++)
                for (int x = 1; x < width - 3; x++)
                    if (buffer.Get(x, y).Style.Background == Peak
                        && buffer.Get(x - 1, y).Style.Background != Peak
                        && buffer.Get(x, y - 1).Style.Background != Peak) spots++;
            return spots;
        }

        /// <summary>The runs of one heat shade on one line: each run is one cell, even when adjacent cells of different shades touch.</summary>
        /// <param name="buffer">The rendered buffer.</param>
        /// <param name="y">The line.</param>
        /// <returns>The runs, left to right.</returns>
        internal static List<UsageCellRun> ShadeRuns(CellBuffer buffer, int y)
        {
            List<UsageCellRun> runs = new List<UsageCellRun>();
            Color low = Color.FromRgb(31, 107, 72);
            for (int x = 0; x < buffer.Width; x++)
            {
                Color? shade = buffer.Get(x, y).Style.Background;
                if (shade != Peak && shade != low) continue;
                int start = x;
                while (x + 1 < buffer.Width && buffer.Get(x + 1, y).Style.Background == shade) x++;
                runs.Add(new UsageCellRun(start, x));
            }

            return runs;
        }

        /// <summary>The runs of peak cells on one line.</summary>
        /// <param name="buffer">The rendered buffer.</param>
        /// <param name="y">The line.</param>
        /// <returns>The runs, left to right.</returns>
        internal static List<UsageCellRun> PeakRuns(CellBuffer buffer, int y)
        {
            List<UsageCellRun> runs = new List<UsageCellRun>();
            for (int x = 0; x < buffer.Width; x++)
            {
                if (buffer.Get(x, y).Style.Background != Peak) continue;
                int start = x;
                while (x + 1 < buffer.Width && buffer.Get(x + 1, y).Style.Background == Peak) x++;
                runs.Add(new UsageCellRun(start, x));
            }

            return runs;
        }
    }
}
