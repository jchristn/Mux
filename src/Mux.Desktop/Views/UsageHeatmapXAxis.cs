namespace Mux.Desktop.Views
{
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using Avalonia;
    using Avalonia.Controls;
    using Avalonia.Media;
    using Mux.Core.Telemetry;
    using Mux.Desktop.Services;

    /// <summary>
    /// The heatmap's x-axis labels, laid out for the width it is given: labels placed by
    /// UsageHeatmapLayout.PlaceColumnLabels so none collide, each left-justified at the first column it names (a
    /// weekday at its AM column); a label that would run past the grid is dropped, and the axis clips to its bounds.
    /// It redraws on resize, so labels thin and return as the window narrows and widens.
    /// </summary>
    internal sealed class UsageHeatmapXAxis : Control
    {
        private readonly UsageHeatmapLayout _Layout;
        private readonly List<string> _Labels;
        private readonly IBrush _Brush;

        /// <summary>Instantiate the axis.</summary>
        /// <param name="layout">The heatmap layout.</param>
        /// <param name="labels">One label per column.</param>
        /// <param name="brush">The text color.</param>
        internal UsageHeatmapXAxis(UsageHeatmapLayout layout, List<string> labels, IBrush brush)
        {
            _Layout = layout;
            _Labels = labels;
            _Brush = brush;
            ClipToBounds = true;
        }

        /// <inheritdoc/>
        public override void Render(DrawingContext context)
        {
            double width = Bounds.Width;
            if (width <= 0 || _Labels.Count == 0)
            {
                return;
            }

            Typeface face = new Typeface(FontFamily.Default);
            FormattedText Text(string text) => new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, 10, _Brush);
            double widest = _Labels.Max(l => Text(l).Width);
            foreach (int column in _Layout.PlaceColumnLabels(UsageChartShaping.HeatmapLabelGap(widest, width, _Layout.Columns)))
            {
                context.DrawText(Text(_Labels[column]), new Point(UsageChartShaping.HeatmapLabelLeft(column, width, _Layout.Columns), 0));
            }
        }
    }
}
