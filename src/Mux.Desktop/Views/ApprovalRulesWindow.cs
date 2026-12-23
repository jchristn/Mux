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
    using Mux.Core.Approvals.Rules;
    using Mux.Core.Enums;
    using Mux.Core.Settings;
    using Mux.Desktop.I18n;
    using Mux.Localization;

    /// <summary>
    /// The approval rules editor: the user's ordered rules (<c>approvalRules</c> in <c>settings.json</c>, shared with the
    /// terminal <c>/permissions</c> view, the web dashboard, and the REST API) with add, edit, move up, move down, and
    /// delete actions, and the current project's rules from <c>.mux/settings.json</c>, read-only. Every change saves
    /// immediately and applies to the next tool call on every surface.
    /// </summary>
    public sealed class ApprovalRulesWindow : Window
    {
        private readonly ApprovalRuleStore _Store = new ApprovalRuleStore();
        private readonly string _WorkingDirectory;
        private readonly DataTableView<ApprovalRuleRow> _Table;
        private readonly TextBlock _Project = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap };
        private readonly TextBlock _Error = new TextBlock { Foreground = new SolidColorBrush(Color.Parse("#cf222e")), FontSize = 12, TextWrapping = TextWrapping.Wrap };
        private List<ApprovalRule> _Rules = new List<ApprovalRule>();

        /// <summary>
        /// Instantiate the editor.
        /// </summary>
        /// <param name="workingDirectory">The working directory whose project rules are shown; null uses the process's.</param>
        public ApprovalRulesWindow(string? workingDirectory = null)
        {
            _WorkingDirectory = string.IsNullOrWhiteSpace(workingDirectory) ? Directory.GetCurrentDirectory() : workingDirectory;
            AppTheme theme = AppTheme.Current;
            Title = Localizer.T("rules.title");
            Icon = IconResources.LoadWindowIcon();
            Width = 900;
            Height = 620;
            MinWidth = 640;
            MinHeight = 400;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = theme.Surface;
            _Project.Foreground = theme.Muted;

            _Table = new DataTableView<ApprovalRuleRow>(BuildColumns(), BuildActions, row => OnEdit(row));
            Content = BuildLayout(theme);
            ReloadFromDisk();
        }

        /// <summary>
        /// Reload the rules from <c>settings.json</c> and the project file, after a change made elsewhere.
        /// </summary>
        public void ReloadFromDisk()
        {
            try
            {
                _Rules = _Store.Load();
                _Error.Text = string.Empty;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Text.Json.JsonException)
            {
                _Error.Text = ex.Message;
            }

            Refresh();
        }

        private List<TableColumn<ApprovalRuleRow>> BuildColumns()
        {
            return new List<TableColumn<ApprovalRuleRow>>
            {
                new TableColumn<ApprovalRuleRow>("#", r => r.Position.ToString(System.Globalization.CultureInfo.InvariantCulture), new GridLength(40), r => r.Position),
                new TableColumn<ApprovalRuleRow>(Localizer.T("rules.col.action"), r => ActionLabel(r.Rule), new GridLength(1, GridUnitType.Star), r => ActionLabel(r.Rule), tooltip: Localizer.T("rules.action.tip")),
                new TableColumn<ApprovalRuleRow>(Localizer.T("rules.col.tool"), r => r.Rule.Tool, new GridLength(1.4, GridUnitType.Star), r => r.Rule.Tool, tooltip: Localizer.T("rules.tool.tip")),
                new TableColumn<ApprovalRuleRow>(Localizer.T("rules.col.pattern"), r => r.Rule.Pattern ?? "*", new GridLength(2.4, GridUnitType.Star), r => r.Rule.Pattern ?? string.Empty, tooltip: Localizer.T("rules.pattern.tip")),
                new TableColumn<ApprovalRuleRow>(Localizer.T("rules.col.description"), r => r.Rule.Description ?? string.Empty, new GridLength(2, GridUnitType.Star), r => r.Rule.Description ?? string.Empty)
            };
        }

        private IReadOnlyList<TableRowAction<ApprovalRuleRow>> BuildActions(ApprovalRuleRow row)
        {
            return new List<TableRowAction<ApprovalRuleRow>>
            {
                new TableRowAction<ApprovalRuleRow>(Localizer.T("rules.edit"), r => OnEdit(r)),
                new TableRowAction<ApprovalRuleRow>(Localizer.T("rules.moveUp"), r => OnMove(r, -1)),
                new TableRowAction<ApprovalRuleRow>(Localizer.T("rules.moveDown"), r => OnMove(r, 1)),
                new TableRowAction<ApprovalRuleRow>(Localizer.T("rules.delete"), r => OnDelete(r), destructive: true)
            };
        }

        private Control BuildLayout(AppTheme theme)
        {
            Grid root = new Grid { Margin = new Thickness(20), RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto") };
            DockPanel header = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            Button add = new Button { Content = Localizer.T("rules.add"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(12, 6, 12, 6), Background = theme.AccentButton, Foreground = theme.AccentText };
            add.Click += (sender, args) => OnAdd();
            DockPanel.SetDock(add, Dock.Right);
            header.Children.Add(add);

            StackPanel text = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = Localizer.T("rules.header"), FontSize = 17, FontWeight = FontWeight.SemiBold, Foreground = theme.Text });
            text.Children.Add(new TextBlock { Text = Localizer.T("rules.header.subtitle"), FontSize = 12, Foreground = theme.Muted, TextWrapping = TextWrapping.Wrap });
            header.Children.Add(text);

            Grid.SetRow(header, 0);
            root.Children.Add(header);
            Grid.SetRow(_Table, 1);
            root.Children.Add(_Table);
            _Project.Margin = new Thickness(0, 10, 0, 0);
            Grid.SetRow(_Project, 2);
            root.Children.Add(_Project);
            Grid.SetRow(_Error, 3);
            root.Children.Add(_Error);
            return root;
        }

        private static string ActionLabel(ApprovalRule rule)
        {
            if (rule.IsHardDeny) return Localizer.T("rules.action.hardDeny");
            return rule.Action == ApprovalRuleActionEnum.Allow ? Localizer.T("rules.action.allow") : rule.Action == ApprovalRuleActionEnum.Deny ? Localizer.T("rules.action.deny") : Localizer.T("rules.action.ask");
        }

        private void Refresh()
        {
            List<ApprovalRuleRow> rows = new List<ApprovalRuleRow>();
            for (int i = 0; i < _Rules.Count; i++) rows.Add(new ApprovalRuleRow(i + 1, _Rules[i]));
            _Table.SetRows(rows);

            ProjectSettingsSnapshot project = new ProjectSettingsLoader().Load(_WorkingDirectory);
            ApprovalRuleLoadResult effective = ApprovalRuleLoader.Combine(_Rules, project);
            List<string> lines = new List<string>();
            if (project.Settings.ApprovalRules.Count == 0)
            {
                lines.Add(Loc.T("rules.project.none", project.FilePath));
            }
            else
            {
                lines.Add(Loc.T("rules.project.title", project.FilePath, project.IsTrusted ? Localizer.T("rules.project.trusted") : Localizer.T("rules.project.untrusted")));
                foreach (ApprovalRule rule in project.Settings.ApprovalRules) lines.Add("  " + rule);
            }

            lines.AddRange(effective.Warnings);
            _Project.Text = string.Join("\n", lines);
        }

        private async void OnAdd()
        {
            ApprovalRuleFormDialog dialog = new ApprovalRuleFormDialog(null);
            if (!await dialog.ShowDialog<bool>(this) || dialog.Result == null) return;
            List<ApprovalRule> next = new List<ApprovalRule>(_Rules) { dialog.Result };
            await SaveAsync(next);
        }

        private async void OnEdit(ApprovalRuleRow row)
        {
            ApprovalRuleFormDialog dialog = new ApprovalRuleFormDialog(row.Rule);
            if (!await dialog.ShowDialog<bool>(this) || dialog.Result == null) return;
            List<ApprovalRule> next = new List<ApprovalRule>(_Rules);
            if (row.Position < 1 || row.Position > next.Count) return;
            next[row.Position - 1] = dialog.Result;
            await SaveAsync(next);
        }

        private async void OnMove(ApprovalRuleRow row, int delta)
        {
            List<ApprovalRule> next = new List<ApprovalRule>(_Rules);
            if (!ApprovalRuleEditing.Move(next, row.Position, row.Position + delta)) return;
            await SaveAsync(next);
        }

        private async void OnDelete(ApprovalRuleRow row)
        {
            if (!await new ConfirmDialog(Localizer.T("rules.delete.title"), row.Rule.ToString(), Localizer.T("rules.delete"), destructive: true).ShowDialog<bool>(this)) return;
            List<ApprovalRule> next = new List<ApprovalRule>(_Rules);
            if (ApprovalRuleEditing.RemoveAt(next, row.Position) == null) return;
            await SaveAsync(next);
        }

        private async Task SaveAsync(List<ApprovalRule> next)
        {
            try
            {
                _Rules = await _Store.SaveAsync(next.ConvertAll<ApprovalRule?>(r => r), CancellationToken.None);
                _Error.Text = string.Empty;
            }
            catch (ApprovalRuleValidationException ex)
            {
                _Error.Text = string.Join("\n", ex.Errors);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Text.Json.JsonException)
            {
                _Error.Text = ex.Message;
            }

            Refresh();
        }
    }
}
