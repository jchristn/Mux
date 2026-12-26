namespace Mux.Desktop.Views
{
    using System;
    using System.IO;
    using System.Text;
    using System.Threading;
    using System.Threading.Tasks;
    using Avalonia;
    using Avalonia.Controls;
    using Avalonia.Layout;
    using Avalonia.Media;
    using Avalonia.Media.Imaging;
    using Avalonia.Platform.Storage;
    using Mux.Desktop.I18n;
    using Mux.Desktop.Services;

    /// <summary>
    /// Saves the selected usage chart as CSV or PNG and shows the last result.
    /// </summary>
    internal sealed class UsageChartExporter
    {
        private readonly TopLevel _Owner;
        private readonly UsageChartState _State;
        private readonly Control _Chart;

        /// <summary>Instantiate the exporter.</summary>
        /// <param name="owner">The window whose file picker is used. Required.</param>
        /// <param name="state">The window state. Required.</param>
        /// <param name="chart">The chart area to render as an image. Required.</param>
        /// <exception cref="ArgumentNullException">Thrown when a required argument is null.</exception>
        internal UsageChartExporter(TopLevel owner, UsageChartState state, Control chart)
        {
            _Owner = owner ?? throw new ArgumentNullException(nameof(owner));
            _State = state ?? throw new ArgumentNullException(nameof(state));
            _Chart = chart ?? throw new ArgumentNullException(nameof(chart));
        }

        /// <summary>The result of the last export: the saved path or the error.</summary>
        internal TextBlock Status { get; } = new TextBlock { FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };

        /// <summary>Saves the chart's data as CSV; does nothing when the chart has no data.</summary>
        /// <param name="cancellationToken">Token to cancel writing the file.</param>
        /// <returns>A task that completes when the file is saved, canceled, or failed.</returns>
        internal async Task ExportCsvAsync(CancellationToken cancellationToken)
        {
            string kind = UsageMetricSelector.ChartKind(_State.Metric);
            string? csv = UsageChartExport.BuildCsv(_State.Data, kind, _State.SplitMetric);
            if (csv == null)
            {
                return;
            }

            byte[] bytes = new UTF8Encoding(false).GetBytes(csv);
            await SaveAsync(kind, "csv", Localizer.T("usage.export.csvType"), "text/csv", "public.comma-separated-values-text", stream => stream.WriteAsync(bytes, 0, bytes.Length, cancellationToken));
        }

        /// <summary>Saves the chart area (with its background) as PNG, rendered at twice its size so the image stays sharp on any display.</summary>
        /// <param name="cancellationToken">Token to cancel writing the file.</param>
        /// <returns>A task that completes when the file is saved, canceled, or failed.</returns>
        internal async Task SavePngAsync(CancellationToken cancellationToken)
        {
            string kind = UsageMetricSelector.ChartKind(_State.Metric);
            if (!UsageChartExport.HasData(_State.Data, kind) || _Chart.Bounds.Width <= 0 || _Chart.Bounds.Height <= 0)
            {
                return;
            }

            byte[] png;
            try
            {
                PixelSize size = new PixelSize((int)Math.Ceiling(_Chart.Bounds.Width * 2), (int)Math.Ceiling(_Chart.Bounds.Height * 2));
                using RenderTargetBitmap bitmap = new RenderTargetBitmap(size, new Vector(192, 192));
                bitmap.Render(_Chart);
                using MemoryStream buffer = new MemoryStream();
                bitmap.Save(buffer, PngBitmapEncoderOptions.Default);
                png = buffer.ToArray();
            }
            catch (Exception ex)
            {
                Status.Text = UsageText.Format("usage.export.failed", ex.Message);
                return;
            }

            await SaveAsync(kind, "png", Localizer.T("usage.export.pngType"), "image/png", "public.png", stream => stream.WriteAsync(png, 0, png.Length, cancellationToken));
        }

        private async Task SaveAsync(string kind, string extension, string typeName, string mimeType, string appleType, Func<Stream, Task> write)
        {
            try
            {
                FilePickerFileType type = new FilePickerFileType(typeName)
                {
                    Patterns = new[] { "*." + extension },
                    MimeTypes = new[] { mimeType },
                    AppleUniformTypeIdentifiers = new[] { appleType }
                };
                IStorageFile? file = await _Owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = Localizer.T(extension == "png" ? "usage.export.png" : "usage.export.csv"),
                    SuggestedFileName = UsageChartExport.FileName(kind, _State.SplitMetric, _State.Dimension, _State.Range, DateTime.Now, extension),
                    DefaultExtension = extension,
                    FileTypeChoices = new[] { type },
                    ShowOverwritePrompt = true
                });
                if (file == null)
                {
                    return;
                }

                await using (Stream stream = await file.OpenWriteAsync())
                {
                    await write(stream);
                }

                Status.Text = UsageText.Format("usage.export.saved", file.TryGetLocalPath() ?? file.Name);
                Status.Tip(Status.Text);
            }
            catch (Exception ex)
            {
                Status.Text = UsageText.Format("usage.export.failed", ex.Message);
            }
        }
    }
}
