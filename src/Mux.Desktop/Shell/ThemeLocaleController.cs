namespace Mux.Desktop.Shell
{
    using System;
    using System.Collections.Generic;
    using Avalonia;
    using Avalonia.Controls;
    using Avalonia.Media;
    using Avalonia.Styling;
    using Mux.Core.Settings;
    using Mux.Core.Theming;
    using Mux.Desktop.I18n;
    using Mux.Desktop.Services;
    using Mux.Desktop.Views;
    using Mux.Localization;

    /// <summary>
    /// Theme, palette, and locale: applying a palette or the system theme, following OS theme changes, switching
    /// the interface language (and right-to-left flow), and persisting the desktop preferences.
    /// </summary>
    internal sealed class ThemeLocaleController
    {
        private readonly MainWindow _Shell;
        private bool _ThemeSubscribed;

        internal string ThemeMode { get; private set; } = "dark";
        internal string LocaleCode { get; set; } = "en";
        internal bool AutoExpandThinking { get; set; }

        /// <summary>
        /// Instantiate the collaborator for a shell window.
        /// </summary>
        /// <param name="shell">The owning main window. Required.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="shell"/> is null.</exception>
        internal ThemeLocaleController(MainWindow shell)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
        }

        internal void SetThemeMode(string mode)
        {
            ApplyThemeForMode(mode);
            _Shell.RebuildContent();
            SaveThemeMode();
        }

        internal async void OpenPaletteEditor()
        {
            try
            {
                string? chosen = await new PaletteEditorDialog(ThemeMode).ShowDialog<string?>(_Shell);
                if (chosen != null)
                {
                    SetThemeMode(chosen);
                }
            }
            catch (Exception)
            {
                // A failed dialog leaves the current palette in place.
            }
        }

        // Apply the palette for a palette id or "system" (legacy "light"/"dark"/"highcontrast" modes map onto
        // their palettes). Does not rebuild the layout; callers rebuild when appropriate. Shared by startup and
        // the settings selector.
        internal void ApplyThemeForMode(string mode)
        {
            string id = ColorPaletteCatalog.NormalizeId(mode);
            if (id == "light" || id == "dark" || id == "highcontrast")
            {
                id = ColorPaletteCatalog.FromLegacyTheme(id, fromTui: false);
            }

            if (id == ColorPaletteCatalog.SystemId)
            {
                AppTheme.Set(ResolveThemeVariant(ColorPaletteCatalog.SystemId));
                return;
            }

            List<ColorPalette>? custom = null;
            try
            {
                custom = SettingsLoader.LoadSettings().CustomPalettes;
            }
            catch (Exception)
            {
                // Built-ins only.
            }

            ColorPalette palette = ColorPaletteCatalog.Resolve(id, custom);
            ThemeMode = palette.Id;
            if (Application.Current != null)
            {
                Application.Current.RequestedThemeVariant = palette.Dark ? ThemeVariant.Dark : ThemeVariant.Light;
            }

            AppTheme.SetPalette(palette);
        }

        internal LocaleInfo? CurrentLocaleInfo()
        {
            foreach (LocaleInfo locale in _Shell.Localization.SupportedLocales)
            {
                if (string.Equals(locale.Code, _Shell.Localization.CurrentLocale, StringComparison.OrdinalIgnoreCase))
                {
                    return locale;
                }
            }

            return null;
        }

        internal void OnLocaleSelected(object? sender, SelectionChangedEventArgs e)
        {
            if (sender is ComboBox picker && picker.SelectedItem is LocaleInfo locale)
            {
                SetLocale(locale.Code);
            }
        }

        private void SetLocale(string code)
        {
            if (string.IsNullOrEmpty(code) || string.Equals(code, _Shell.Localization.CurrentLocale, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _Shell.Localization.SetActiveLocale(code);
            LocaleCode = _Shell.Localization.CurrentLocale;
            // Right-to-left locales (Arabic) flip the whole window's flow direction.
            _Shell.FlowDirection = _Shell.Localization.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            SavePreferences();
            _Shell.RebuildContent();
        }

        private bool ResolveThemeVariant(string mode)
        {
            ThemeMode = mode;

            if (string.Equals(mode, "system", StringComparison.OrdinalIgnoreCase))
            {
                if (Application.Current != null)
                {
                    // Let Avalonia follow the OS; we then mirror the resolved variant into our palette.
                    Application.Current.RequestedThemeVariant = ThemeVariant.Default;
                    if (!_ThemeSubscribed)
                    {
                        Application.Current.ActualThemeVariantChanged += OnActualThemeVariantChanged;
                        _ThemeSubscribed = true;
                    }
                }

                return MainWindowText.ResolveSystemDark();
            }

            bool dark = string.Equals(mode, "dark", StringComparison.OrdinalIgnoreCase);
            if (Application.Current != null)
            {
                Application.Current.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
            }

            return dark;
        }

        private void SaveThemeMode()
        {
            SavePreferences();
            try
            {
                ColorPaletteSettings.SetActive(ThemeMode);
            }
            catch (Exception)
            {
                // Best-effort; the palette still applies for this session.
            }
        }

        internal void SavePreferences()
        {
            try
            {
                new DesktopPreferencesStore(_Shell.ConfigDirectory).Save(new DesktopPreferences
                {
                    // The desktop preference keeps its legacy light/dark/system/highcontrast vocabulary; the exact
                    // palette lives in the shared settings.json (colorPalette).
                    ThemeMode = LegacyThemeMode(),
                    SidebarCollapsed = _Shell.LayoutBuilder.SidebarCollapsed,
                    AutoExpandThinking = AutoExpandThinking,
                    LocaleCode = LocaleCode
                });
            }
            catch (Exception)
            {
                // Best-effort; a failed write just means the choice is not remembered.
            }
        }

        private string LegacyThemeMode()
        {
            if (ThemeMode == ColorPaletteCatalog.SystemId) return "system";
            if (ThemeMode == ColorPaletteCatalog.HighContrastId) return "highcontrast";
            return AppTheme.Current.IsDark ? "dark" : "light";
        }

        private void OnActualThemeVariantChanged(object? sender, EventArgs e)
        {
            if (string.Equals(ThemeMode, "system", StringComparison.OrdinalIgnoreCase))
            {
                ApplyThemeDark(MainWindowText.ResolveSystemDark());
            }
        }

        private void ApplyThemeDark(bool dark)
        {
            // Re-apply when leaving high contrast even if the dark/light bit is unchanged.
            if (dark == _Shell.ActiveTheme.IsDark && !_Shell.ActiveTheme.IsHighContrast)
            {
                return;
            }

            AppTheme.Set(dark);
            _Shell.RebuildContent();
        }
    }
}
