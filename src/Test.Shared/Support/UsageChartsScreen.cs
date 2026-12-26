namespace Test.Shared.Support
{
    using System.Collections.Generic;
    using System.Text;
    using Mux.Cli.App;
    using TUIKit;

    /// <summary>
    /// Renders the usage charts modal into a headless buffer and reads its charts back.
    /// </summary>
    internal static class UsageChartsScreen
    {
        /// <summary>The color of the Other series.</summary>
        internal static readonly Color OtherGrey = Color.FromRgb(128, 128, 128);

        private static readonly Color _CursorTint = Color.FromRgb(60, 64, 72);

        /// <summary>Renders the modal into a headless buffer.</summary>
        /// <param name="modal">The modal.</param>
        /// <param name="width">The width in columns.</param>
        /// <param name="height">The height in rows.</param>
        /// <returns>The buffer.</returns>
        internal static CellBuffer RenderBuffer(UsageChartsModal modal, int width, int height)
        {
            CellBuffer buffer = new CellBuffer(width, height);
            modal.Render(new BufferSurface(buffer));
            return buffer;
        }

        /// <summary>Flattens a buffer to one string, one line per row.</summary>
        /// <param name="buffer">The rendered buffer.</param>
        /// <returns>The text.</returns>
        internal static string Flatten(CellBuffer buffer)
        {
            StringBuilder sb = new StringBuilder();
            for (int y = 0; y < buffer.Height; y++)
            {
                for (int x = 0; x < buffer.Width; x++) sb.Append(buffer.Get(x, y).Grapheme);
                sb.Append('\n');
            }

            return sb.ToString();
        }

        /// <summary>Renders the modal and flattens it to a single string for substring assertions.</summary>
        /// <param name="modal">The modal.</param>
        /// <param name="width">The width in columns.</param>
        /// <param name="height">The height in rows.</param>
        /// <returns>The text.</returns>
        internal static string Render(UsageChartsModal modal, int width, int height)
        {
            return Flatten(RenderBuffer(modal, width, height));
        }

        /// <summary>The foreground colors of full bar blocks inside the plot area.</summary>
        /// <param name="buffer">The rendered buffer.</param>
        /// <returns>The colors.</returns>
        internal static HashSet<Color> BarColors(CellBuffer buffer)
        {
            HashSet<Color> colors = new HashSet<Color>();
            for (int y = 5; y < buffer.Height - 3; y++)
                for (int x = 13; x < buffer.Width - 3; x++)
                {
                    Cell cell = buffer.Get(x, y);
                    if (cell.Grapheme == "█") colors.Add(cell.Style.Foreground);
                }

            return colors;
        }

        /// <summary>The foreground colors of braille line cells (U+2801..U+28FF) in the plot area.</summary>
        /// <param name="buffer">The rendered buffer.</param>
        /// <returns>The colors.</returns>
        internal static HashSet<Color> BrailleColors(CellBuffer buffer)
        {
            HashSet<Color> colors = new HashSet<Color>();
            for (int y = 3; y < buffer.Height - 3; y++)
                for (int x = 13; x < buffer.Width - 3; x++)
                {
                    string g = buffer.Get(x, y).Grapheme;
                    if (g.Length == 1 && g[0] > '\u2800' && g[0] <= '\u28FF') colors.Add(buffer.Get(x, y).Style.Foreground);
                }

            return colors;
        }

        /// <summary>The leftmost column carrying the cursor tint.</summary>
        /// <param name="buffer">The rendered buffer.</param>
        /// <returns>The column, or -1.</returns>
        internal static int TintColumn(CellBuffer buffer)
        {
            for (int x = 0; x < buffer.Width; x++)
                for (int y = 0; y < buffer.Height; y++)
                    if (buffer.Get(x, y).Style.Background == _CursorTint) return x;
            return -1;
        }
    }
}
