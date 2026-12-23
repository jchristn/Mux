namespace Mux.Desktop.Views
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Avalonia;
    using Avalonia.Controls;
    using Avalonia.Layout;
    using Avalonia.Media;
    using Avalonia.Threading;
    using Mux.Core.McpImport;
    using Mux.Core.Settings;
    using Mux.Desktop.I18n;
    using Mux.Localization;

    /// <summary>
    /// Imports MCP servers from other tools (parity with <c>mux mcp import</c> and the TUI's <c>/mcp</c> Import): lists
    /// every server Claude Desktop, Claude Code, Cursor, VS Code, Codex, and Gemini CLI define, grouped by file, with a
    /// check box on each new one (checked) and the reason on each skipped one. A server with literal secrets gets a second
    /// box, unchecked, to copy them; otherwise mux saves environment references. Returns true from
    /// <c>ShowDialog&lt;bool&gt;</c> when servers were imported.
    /// </summary>
    public sealed class McpImportDialog : Window
    {
        private readonly McpImportService _Service;
        private readonly StackPanel _List = new StackPanel { Spacing = 4 };
        private readonly Dictionary<string, CheckBox> _Selected = new Dictionary<string, CheckBox>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, CheckBox> _Secrets = new Dictionary<string, CheckBox>(StringComparer.OrdinalIgnoreCase);
        private readonly TextBlock _Status;
        private readonly Button _Import;

        /// <summary>
        /// Instantiate the dialog and start scanning.
        /// </summary>
        /// <param name="service">The import service, or null for the active configuration and this user's files.</param>
        public McpImportDialog(McpImportService? service = null)
        {
            _Service = service ?? new McpImportService(SettingsLoader.GetConfigDirectory(), McpImportEnvironment.FromCurrentProcess(null));
            AppTheme theme = AppTheme.Current;
            Title = Localizer.T("mcpImport.desktop.title");
            Icon = IconResources.LoadWindowIcon();
            Width = 760;
            Height = 620;
            MinWidth = 520;
            MinHeight = 400;
            CanResize = true;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = theme.Surface;

            _Status = new TextBlock { Text = Localizer.T("mcpImport.desktop.scanning"), Foreground = theme.Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap };
            _Import = new Button { Content = Localizer.T("mcpImport.desktop.import"), Background = theme.AccentButton, Foreground = theme.AccentText, IsEnabled = false };
            _Import.Tip(Localizer.T("mcpImport.desktop.import.tip"));
            _Import.Click += (sender, args) => _ = ImportAsync();
            Content = BuildContent(theme);
            _ = ScanAsync();
        }

        private Control BuildContent(AppTheme theme)
        {
            DockPanel root = new DockPanel { Margin = new Thickness(20) };
            StackPanel head = new StackPanel { Spacing = 4 };
            head.Children.Add(new TextBlock { Text = Localizer.T("mcpImport.desktop.title"), FontSize = 18, FontWeight = FontWeight.SemiBold, Foreground = theme.Text });
            head.Children.Add(new TextBlock { Text = Localizer.T("mcpImport.desktop.intro"), Foreground = theme.Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap });
            head.Children.Add(_Status);
            DockPanel.SetDock(head, Dock.Top);
            root.Children.Add(head);

            StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Margin = new Thickness(0, 12, 0, 0) };
            Button cancel = new Button { Content = Localizer.T("act.cancel") };
            cancel.Click += (sender, args) => Close(false);
            buttons.Children.Add(cancel);
            buttons.Children.Add(_Import);
            DockPanel.SetDock(buttons, Dock.Bottom);
            root.Children.Add(buttons);
            root.Children.Add(new ScrollViewer { Classes = { Mux.Desktop.Styling.MuxThemeStyles.GutterClass }, Content = _List, Margin = new Thickness(0, 12, 0, 0) });
            return root;
        }

        private async Task ScanAsync()
        {
            McpImportScanResult? scan = null;
            string? error = null;
            try
            {
                using CancellationTokenSource cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                scan = await _Service.ScanAsync(cts.Token);
            }
            catch (Exception exception)
            {
                error = exception.Message;
            }

            Dispatcher.UIThread.Post(() => Render(scan, error));
        }

        private void Render(McpImportScanResult? scan, string? error)
        {
            AppTheme theme = AppTheme.Current;
            _List.Children.Clear();
            _Selected.Clear();
            _Secrets.Clear();
            if (scan == null)
            {
                _Status.Foreground = theme.Error;
                _Status.Text = Loc.T("mcpImport.failed", error ?? string.Empty);
                return;
            }

            List<McpImportSourceReport> files = scan.Sources.Where(s => s.Exists).ToList();
            if (files.Count == 0)
            {
                _Status.Text = Localizer.T("mcpImport.noneFound");
                return;
            }

            foreach (McpImportSourceReport file in files)
            {
                string title = file.Scope == McpImportScopeEnum.Project ? Loc.T("mcpImport.projectFile", file.SourceName) : file.SourceName;
                _List.Children.Add(new TextBlock { Text = title, FontWeight = FontWeight.SemiBold, Foreground = theme.Text, Margin = new Thickness(0, 10, 0, 0) });
                _List.Children.Add(new TextBlock { Text = file.Path, Foreground = theme.Muted, FontSize = 11, TextWrapping = TextWrapping.Wrap });
                if (file.Error != null)
                {
                    _List.Children.Add(new TextBlock { Text = file.Error, Foreground = theme.Error, FontSize = 12, TextWrapping = TextWrapping.Wrap });
                    continue;
                }

                foreach (McpImportCandidate candidate in scan.Candidates.Where(c => c.Path == file.Path && c.SourceId == file.SourceId))
                {
                    AddCandidate(candidate, theme);
                }
            }

            int fresh = scan.Candidates.Count(c => c.Importable);
            _Status.Foreground = theme.Muted;
            _Status.Text = fresh == 0 ? Localizer.T("mcpImport.nothingNew") : Loc.T("mcpImport.desktop.found", scan.Candidates.Count, fresh);
            UpdateImportEnabled();
        }

        private void AddCandidate(McpImportCandidate candidate, AppTheme theme)
        {
            CheckBox box = new CheckBox
            {
                Content = candidate.Name + "   " + McpImportText.Detail(candidate.Server),
                IsChecked = candidate.Importable && candidate.Scope == McpImportScopeEnum.User,
                IsEnabled = candidate.Importable,
                Foreground = candidate.Importable ? theme.Text : theme.Muted
            };
            box.IsCheckedChanged += (sender, args) => UpdateImportEnabled();
            _List.Children.Add(box);
            if (candidate.Importable) _Selected[candidate.Id] = box;
            else _List.Children.Add(Note(McpImportText.Reason(candidate, Localizer.T), theme.Muted));

            if (candidate.Importable && candidate.Secrets.Count > 0)
            {
                CheckBox secrets = new CheckBox
                {
                    Content = Loc.T("mcpImport.desktop.copySecrets", string.Join(", ", candidate.Secrets.Select(s => s.Key))),
                    IsChecked = false,
                    Margin = new Thickness(28, 0, 0, 0),
                    Foreground = theme.Muted
                };
                secrets.Tip(Localizer.T("mcpImport.desktop.copySecrets.tip"));
                _Secrets[candidate.Id] = secrets;
                _List.Children.Add(secrets);
            }

            foreach (string warning in candidate.Warnings)
            {
                _List.Children.Add(Note(warning, theme.Muted));
            }
        }

        private static TextBlock Note(string text, IBrush brush)
        {
            return new TextBlock { Text = text, Foreground = brush, FontSize = 11, Margin = new Thickness(28, 0, 0, 0), TextWrapping = TextWrapping.Wrap };
        }

        private void UpdateImportEnabled()
        {
            _Import.IsEnabled = _Selected.Values.Any(b => b.IsChecked == true);
        }

        private async Task ImportAsync()
        {
            McpImportRequest request = new McpImportRequest
            {
                CandidateIds = _Selected.Where(p => p.Value.IsChecked == true).Select(p => p.Key).ToList(),
                IncludeSecrets = _Secrets.Where(p => p.Value.IsChecked == true && _Selected.TryGetValue(p.Key, out CheckBox? chosen) && chosen.IsChecked == true).Select(p => p.Key).ToList()
            };
            if (request.CandidateIds.Count == 0) return;
            _Import.IsEnabled = false;
            McpImportResult? result = null;
            string? error = null;
            try
            {
                using CancellationTokenSource cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                result = await _Service.ImportAsync(request, cts.Token);
            }
            catch (Exception exception)
            {
                error = exception.Message;
            }

            Dispatcher.UIThread.Post(() =>
            {
                if (result == null)
                {
                    _Status.Foreground = AppTheme.Current.Error;
                    _Status.Text = Loc.T("mcpImport.failed", error ?? string.Empty);
                    _Import.IsEnabled = true;
                    return;
                }

                Close(result.Imported.Count > 0);
            });
        }
    }
}
