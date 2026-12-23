namespace Mux.Desktop.Views
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using Avalonia;
    using Avalonia.Controls;
    using Avalonia.Layout;
    using Avalonia.Media;
    using Mux.Core.Agent;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Core.Telemetry;
    using Mux.Desktop.I18n;
    using Mux.Desktop.Routing;
    using Mux.Localization;

    /// <summary>
    /// The model routing editor: the profiles in <c>routing.json</c> (shared with the terminal <c>/routing</c> view, the
    /// web dashboard, and the REST API), the active profile, the rules of the profile being edited with add, edit,
    /// move, and delete actions, and a line with today's spend and the spend caps. Every change saves immediately and
    /// applies to the next run on every surface.
    /// </summary>
    public sealed class RoutingWindow : Window
    {
        private readonly RoutingEditorModel _Model = new RoutingEditorModel();
        private readonly DataTableView<RoutingRuleRow> _Table;
        private readonly ComboBox _Active = new ComboBox { MinWidth = 180 };
        private readonly ComboBox _Editing = new ComboBox { MinWidth = 180 };
        private readonly TextBlock _Spend = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap };
        private readonly TextBlock _Error = new TextBlock { Foreground = new SolidColorBrush(Color.Parse("#cf222e")), FontSize = 12, TextWrapping = TextWrapping.Wrap };
        private List<string> _Endpoints = new List<string>();
        private bool _Refreshing;

        /// <summary>
        /// Instantiate the editor.
        /// </summary>
        public RoutingWindow()
        {
            AppTheme theme = AppTheme.Current;
            Title = Localizer.T("routingWin.title");
            Icon = IconResources.LoadWindowIcon();
            Width = 900;
            Height = 600;
            MinWidth = 640;
            MinHeight = 380;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = theme.Surface;
            _Spend.Foreground = theme.Muted;
            _Active.SelectionChanged += (sender, args) => OnActiveChanged();
            _Editing.SelectionChanged += (sender, args) => OnEditingChanged();
            _Table = new DataTableView<RoutingRuleRow>(BuildColumns(), BuildActions, row => OnEditRule(row));
            Content = BuildLayout(theme);
            ReloadFromDisk();
        }

        /// <summary>
        /// Reload <c>routing.json</c>, the endpoint names, and today's spend, after a change made elsewhere.
        /// </summary>
        public void ReloadFromDisk()
        {
            try
            {
                _Model.Reload();
                _Endpoints = new List<string>();
                foreach (EndpointConfig endpoint in SettingsLoader.LoadEndpoints()) if (!String.IsNullOrEmpty(endpoint.Name)) _Endpoints.Add(endpoint.Name);
                _Error.Text = String.Empty;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Text.Json.JsonException)
            {
                _Error.Text = ex.Message;
            }

            Refresh();
            _ = RefreshSpendAsync();
        }

        private List<TableColumn<RoutingRuleRow>> BuildColumns()
        {
            return new List<TableColumn<RoutingRuleRow>>
            {
                new TableColumn<RoutingRuleRow>("#", r => (r.Index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), new GridLength(40), r => r.Index),
                new TableColumn<RoutingRuleRow>(Localizer.T("routingWin.col.rule"), r => r.Rule.Label(r.Index), new GridLength(1.4, GridUnitType.Star), r => r.Rule.Label(r.Index)),
                new TableColumn<RoutingRuleRow>(Localizer.T("routingWin.col.when"), r => RoutingEditorModel.Conditions(r.Rule.When), new GridLength(2.6, GridUnitType.Star), r => RoutingEditorModel.Conditions(r.Rule.When)),
                new TableColumn<RoutingRuleRow>(Localizer.T("routingWin.col.endpoint"), r => r.Rule.Endpoint, new GridLength(1.4, GridUnitType.Star), r => r.Rule.Endpoint)
            };
        }

        private IReadOnlyList<TableRowAction<RoutingRuleRow>> BuildActions(RoutingRuleRow row)
        {
            return new List<TableRowAction<RoutingRuleRow>>
            {
                new TableRowAction<RoutingRuleRow>(Localizer.T("rules.edit"), r => OnEditRule(r)),
                new TableRowAction<RoutingRuleRow>(Localizer.T("rules.moveUp"), r => Run(_Model.MoveRuleAsync(r.Index, -1, CancellationToken.None))),
                new TableRowAction<RoutingRuleRow>(Localizer.T("rules.moveDown"), r => Run(_Model.MoveRuleAsync(r.Index, 1, CancellationToken.None))),
                new TableRowAction<RoutingRuleRow>(Localizer.T("rules.delete"), r => OnDeleteRule(r), destructive: true)
            };
        }

        private Control BuildLayout(AppTheme theme)
        {
            Grid root = new Grid { Margin = new Thickness(20), RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*,Auto") };
            StackPanel text = new StackPanel { Spacing = 1, Margin = new Thickness(0, 0, 0, 10) };
            text.Children.Add(new TextBlock { Text = Localizer.T("routingWin.header"), FontSize = 17, FontWeight = FontWeight.SemiBold, Foreground = theme.Text });
            text.Children.Add(new TextBlock { Text = Localizer.T("routingWin.subtitle"), FontSize = 12, Foreground = theme.Muted, TextWrapping = TextWrapping.Wrap });
            Grid.SetRow(text, 0);
            root.Children.Add(text);

            WrapPanel bar = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            bar.Children.Add(Labeled(Localizer.T("routingWin.active"), _Active));
            bar.Children.Add(Labeled(Localizer.T("routingWin.editing"), _Editing));
            bar.Children.Add(BarButton(Localizer.T("routingWin.addProfile"), theme, true, OnAddProfile));
            bar.Children.Add(BarButton(Localizer.T("routingWin.renameProfile"), theme, false, OnRenameProfile));
            bar.Children.Add(BarButton(Localizer.T("routingWin.deleteProfile"), theme, false, OnDeleteProfile));
            bar.Children.Add(BarButton(Localizer.T("routingWin.addRule"), theme, true, OnAddRule));
            Grid.SetRow(bar, 1);
            root.Children.Add(bar);

            _Spend.Margin = new Thickness(0, 0, 0, 8);
            Grid.SetRow(_Spend, 2);
            root.Children.Add(_Spend);
            Grid.SetRow(_Table, 3);
            root.Children.Add(_Table);
            _Error.Margin = new Thickness(0, 8, 0, 0);
            Grid.SetRow(_Error, 4);
            root.Children.Add(_Error);
            return root;
        }

        private static Control Labeled(string label, Control control)
        {
            StackPanel panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 0, 12, 6), VerticalAlignment = VerticalAlignment.Center };
            panel.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Foreground = AppTheme.Current.Text });
            panel.Children.Add(control);
            return panel;
        }

        private static Button BarButton(string label, AppTheme theme, bool accent, Action onClick)
        {
            Button button = new Button { Content = label, Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 6) };
            if (accent)
            {
                button.Background = theme.AccentButton;
                button.Foreground = theme.AccentText;
            }

            button.Click += (sender, args) => onClick();
            return button;
        }

        private void Refresh()
        {
            _Refreshing = true;
            List<string> names = new List<string>();
            foreach (RoutingProfile profile in _Model.Config.Profiles) names.Add(profile.Name);
            List<string> activeItems = new List<string> { Localizer.T("routingWin.off") };
            activeItems.AddRange(names);
            _Active.ItemsSource = activeItems;
            _Active.SelectedIndex = _Model.Config.ActiveProfile == null ? 0 : Math.Max(0, names.FindIndex(n => String.Equals(n, _Model.Config.ActiveProfile, StringComparison.OrdinalIgnoreCase)) + 1);
            _Editing.ItemsSource = names;
            _Editing.SelectedIndex = _Model.Selected == null ? -1 : names.IndexOf(_Model.Selected);
            _Refreshing = false;

            List<RoutingRuleRow> rows = new List<RoutingRuleRow>();
            RoutingProfile? selected = _Model.SelectedProfile;
            if (selected != null) for (int i = 0; i < selected.Rules.Count; i++) rows.Add(new RoutingRuleRow(i, selected.Rules[i]));
            _Table.SetRows(rows);
            List<string> warnings = _Model.Warnings(_Endpoints);
            if (warnings.Count > 0 && String.IsNullOrEmpty(_Error.Text)) _Error.Text = String.Join("\n", warnings);
        }

        private async Task RefreshSpendAsync()
        {
            MuxSettings settings = SettingsLoader.LoadSettings();
            double today = await UsageDailySpendSource.FromSettings(settings, SettingsLoader.GetConfigDirectory(), () => SettingsLoader.LoadPricing()).GetSpendTodayUsdAsync(CancellationToken.None);
            _Spend.Text = Loc.T("routingWin.spend", SpendCapGuard.Usd(today), Cap(settings.Limits.MaxRunUsd), Cap(settings.Limits.MaxDailyUsd));
        }

        private static string Cap(double? usd)
        {
            return usd.HasValue ? SpendCapGuard.Usd(usd.Value) : Localizer.T("routing.cmd.capOff");
        }

        private void OnActiveChanged()
        {
            if (_Refreshing) return;
            int index = _Active.SelectedIndex;
            string? name = index <= 0 || index > _Model.Config.Profiles.Count ? null : _Model.Config.Profiles[index - 1].Name;
            Run(_Model.SetActiveAsync(name, CancellationToken.None));
        }

        private void OnEditingChanged()
        {
            if (_Refreshing) return;
            _Model.Select(_Editing.SelectedItem as string);
            Refresh();
        }

        private async void OnAddProfile()
        {
            string? name = await new InputDialog(Localizer.T("routingWin.addProfile"), Localizer.T("routingWin.profileName"), null).ShowDialog<string?>(this);
            if (name != null) Run(_Model.PutProfileAsync(null, name, null, CancellationToken.None));
        }

        private async void OnRenameProfile()
        {
            RoutingProfile? profile = _Model.SelectedProfile;
            if (profile == null) return;
            string? name = await new InputDialog(Localizer.T("routingWin.renameProfile"), Localizer.T("routingWin.profileName"), profile.Name).ShowDialog<string?>(this);
            if (name != null) Run(_Model.PutProfileAsync(profile.Name, name, profile.Description, CancellationToken.None));
        }

        private async void OnDeleteProfile()
        {
            RoutingProfile? profile = _Model.SelectedProfile;
            if (profile == null) return;
            if (!await new ConfirmDialog(Loc.T("routingWin.deleteProfile.title", profile.Name), Localizer.T("routingWin.deleteBody"), Localizer.T("rules.delete"), destructive: true).ShowDialog<bool>(this)) return;
            Run(_Model.RemoveSelectedProfileAsync(CancellationToken.None));
        }

        private async void OnAddRule()
        {
            if (_Model.SelectedProfile == null)
            {
                _Error.Text = Localizer.T("routingWin.err.noProfile");
                return;
            }

            RoutingRuleFormDialog dialog = new RoutingRuleFormDialog(null, _Endpoints);
            if (await dialog.ShowDialog<bool>(this) && dialog.Result != null) Run(_Model.PutRuleAsync(null, dialog.Result, CancellationToken.None));
        }

        private async void OnEditRule(RoutingRuleRow row)
        {
            RoutingRuleFormDialog dialog = new RoutingRuleFormDialog(row.Rule, _Endpoints);
            if (await dialog.ShowDialog<bool>(this) && dialog.Result != null) Run(_Model.PutRuleAsync(row.Index, dialog.Result, CancellationToken.None));
        }

        private async void OnDeleteRule(RoutingRuleRow row)
        {
            if (!await new ConfirmDialog(Loc.T("routingWin.deleteRule.title", row.Index + 1), Localizer.T("routingWin.deleteBody"), Localizer.T("rules.delete"), destructive: true).ShowDialog<bool>(this)) return;
            Run(_Model.RemoveRuleAsync(row.Index, CancellationToken.None));
        }

        private async void Run(Task<List<string>> edit)
        {
            try
            {
                List<string> errors = await edit;
                _Error.Text = String.Join("\n", errors);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Text.Json.JsonException)
            {
                _Error.Text = ex.Message;
            }

            Refresh();
        }
    }
}
