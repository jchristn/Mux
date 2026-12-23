namespace Mux.Desktop.Views
{
    using System;
    using System.Runtime.InteropServices;
    using Avalonia;
    using Avalonia.Threading;
    using Avalonia.Controls;
    using Avalonia.Input;
    using Avalonia.Layout;
    using Avalonia.Media;
    using Mux.Core.Settings;
    using Mux.Core.Setup;
    using Mux.Desktop.I18n;
    using Mux.Desktop.Services;

    /// <summary>
    /// The About window. Shows the mux ASCII-art wordmark in the accent color over the app's current theme
    /// surface, the version and license, a clickable repository link, and a short getting-started note.
    /// Follows the active <see cref="AppTheme"/> so it matches the rest of the desktop app.
    /// </summary>
    public sealed class AboutWindow : Window
    {
        private const string RepositoryUrl = "https://github.com/jchristn/Mux";


        /// <summary>
        /// Instantiate the About window.
        /// </summary>
        /// <param name="localization">The localization service supplying UI strings. Required.</param>
        /// <param name="autoClose">When set, the window closes by itself after this long (the startup splash); a click closes it sooner. Null keeps it open until the user closes it.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="localization"/> is null.</exception>
        public AboutWindow(ILocalizationService localization, TimeSpan? autoClose = null)
        {
            ArgumentNullException.ThrowIfNull(localization);

            AppTheme theme = AppTheme.Current;

            Title = localization.Get(StringKeys.AboutHelp);
            Icon = IconResources.LoadWindowIcon();
            Width = 560;
            Height = 465;
            CanResize = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = theme.Surface;

            StackPanel panel = new StackPanel
            {
                Margin = new Thickness(28, 14),
                Spacing = 10,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            // Drawn as shapes, not text: block glyphs are shorter than a font's line height, which left bands
            // between the rows (see BlockArt).
            panel.Children.Add(new Mux.Desktop.Controls.BlockArtView
            {
                Fill = theme.Accent,
                PixelSize = 8,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 4)
            });

            panel.Children.Add(new TextBlock
            {
                Text = localization.Get(StringKeys.AppTagline),
                Foreground = theme.Text,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            });

            panel.Children.Add(new TextBlock
            {
                Text = "v" + Defaults.ProductVersion + "  ·  " + localization.Get(StringKeys.License),
                Foreground = theme.Muted,
                FontSize = 12,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            });

            TextBlock link = new TextBlock
            {
                Text = "github.com/jchristn/Mux",
                Foreground = theme.Accent,
                TextDecorations = TextDecorations.Underline,
                Cursor = new Cursor(StandardCursorType.Hand),
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 2, 0, 0)
            };
            link.PointerPressed += (sender, args) => BrowserLauncher.OpenUrl(RepositoryUrl);
            panel.Children.Add(link);

            panel.Children.Add(new Border
            {
                BorderBrush = theme.Border,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Margin = new Thickness(0, 10, 0, 4),
                Width = 380
            });

            StackPanel diagnostics = new StackPanel { Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center };
            diagnostics.Children.Add(DiagnosticRow(localization.Get("about.version"), Defaults.ProductVersion, localization.Get("about.version.tip"), theme));
            diagnostics.Children.Add(DiagnosticRow(localization.Get("about.configDir"), SafeConfigDirectory(), localization.Get("about.configDir.tip"), theme));
            diagnostics.Children.Add(DiagnosticRow(localization.Get("about.runtime"), RuntimeInformation.FrameworkDescription, localization.Get("about.runtime.tip"), theme));
            diagnostics.Children.Add(DiagnosticRow(localization.Get("about.os"), RuntimeInformation.OSDescription.Trim(), localization.Get("about.os.tip"), theme));
            diagnostics.Children.Add(DiagnosticRow(localization.Get("about.architecture"), RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant(), localization.Get("about.architecture.tip"), theme));
            diagnostics.Children.Add(DiagnosticRow(localization.Get("about.update"), CachedUpdateLine(localization), localization.Get("about.update.tip"), theme));
            panel.Children.Add(diagnostics);

            panel.Children.Add(new TextBlock
            {
                Text = "(c)2026 Joel Christner", // i18n: ignore
                Foreground = theme.Muted,
                FontSize = 11,
                Margin = new Thickness(0, 6, 0, 0),
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            });

            Content = panel;

            if (autoClose.HasValue)
            {
                // As a startup splash: no taskbar entry, close after the delay, and close at once on a click.
                ShowInTaskbar = false;
                DispatcherTimer timer = new DispatcherTimer { Interval = autoClose.Value };
                timer.Tick += (object? sender, EventArgs args) =>
                {
                    timer.Stop();
                    Close();
                };
                PointerPressed += (object? sender, Avalonia.Input.PointerPressedEventArgs args) =>
                {
                    timer.Stop();
                    Close();
                };
                Opened += (object? sender, EventArgs args) => timer.Start();
            }
        }

        private static string CachedUpdateLine(ILocalizationService localization)
        {
            // From the last check (no network); Help, Check for Updates checks now.
            try { return UpdatePrompt.For(UpdateNotifier.ForCurrentProcess().Cached(), localization).AboutLine; }
            catch (Exception) { return localization.Get("update.aboutUnknown"); }
        }

        private static Control DiagnosticRow(string label, string value, string tip, AppTheme theme)
        {
            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center };
            row.Children.Add(new TextBlock { Text = label, Foreground = theme.Muted, FontSize = 12, FontWeight = FontWeight.SemiBold });
            row.Children.Add(new TextBlock
            {
                Text = value,
                Foreground = theme.Text,
                FontSize = 12,
                MaxWidth = 360,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            return row.Tip(tip + "  (" + value + ")");
        }

        private static string SafeConfigDirectory()
        {
            try
            {
                return SettingsLoader.GetConfigDirectory();
            }
            catch (Exception)
            {
                return "(unavailable)";
            }
        }
    }
}
