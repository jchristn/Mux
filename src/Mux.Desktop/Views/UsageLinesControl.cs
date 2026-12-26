namespace Mux.Desktop.Views
{
    using System.Collections.Generic;
    using System.Linq;
    using Avalonia;
    using Avalonia.Controls;
    using Avalonia.Media;
    using Mux.Desktop.Services;

    /// <summary>
    /// Lines mode: one 2px line per series through the bucket centers (see UsageChartShaping.LinePoints), in the
    /// bars' colors, with a point marker per bucket when there are few buckets. The first series is drawn last, so
    /// it stays on top where lines cross. It does not take input; the bucket columns under it handle hover and click.
    /// </summary>
    internal sealed class UsageLinesControl : Control
    {
        private readonly List<UsageLineSeries> _Series;
        private readonly double _Max;

        /// <summary>Instantiate the lines.</summary>
        /// <param name="series">The lines, first on top.</param>
        /// <param name="max">The scale maximum.</param>
        internal UsageLinesControl(List<UsageLineSeries> series, double max)
        {
            _Series = series;
            _Max = max;
        }

        /// <inheritdoc/>
        public override void Render(DrawingContext context)
        {
            double width = Bounds.Width;
            double height = Bounds.Height;
            if (width <= 0 || height <= 0)
            {
                return;
            }

            for (int s = _Series.Count - 1; s >= 0; s--)
            {
                IBrush color = _Series[s].Color;
                List<Point> points = UsageChartShaping.LinePoints(_Series[s].Values, width, height, _Max).Select(p => new Point(p.X, p.Y)).ToList();
                if (points.Count == 0)
                {
                    continue;
                }

                if (points.Count > 1)
                {
                    StreamGeometry geometry = new StreamGeometry();
                    using (StreamGeometryContext path = geometry.Open())
                    {
                        path.BeginFigure(points[0], false);
                        for (int i = 1; i < points.Count; i++)
                        {
                            path.LineTo(points[i]);
                        }

                        path.EndFigure(false);
                    }

                    context.DrawGeometry(null, new Pen(color, 2, null, PenLineCap.Round, PenLineJoin.Round, 10), geometry);
                }

                if (points.Count == 1 || UsageChartShaping.ShowLineMarkers(points.Count))
                {
                    foreach (Point point in points)
                    {
                        context.DrawEllipse(color, null, point, 3, 3);
                    }
                }
            }
        }
    }
}
