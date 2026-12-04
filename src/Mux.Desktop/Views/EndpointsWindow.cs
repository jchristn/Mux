namespace Mux.Desktop.Views
{
    using System;
    using System.Collections.Generic;
    using Avalonia;
    using Avalonia.Controls;
    using Avalonia.Layout;
    using Avalonia.Media;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Desktop.I18n;

    /// <summary>
    /// A manager for the configured endpoints (parity with the TUI's <c>/endpoint</c>): a sortable table with
    /// per-row actions (edit, set-default, delete) and a green <c>default</c> badge on the active endpoint.
    /// Persists to <c>endpoints.json</c> through <see cref="SettingsLoader"/> and invokes a callback after any
    /// change so the shell's model picker can refresh.
    /// </summary>
    public sealed class EndpointsWindow : Window
    {
        private readonly Action? _OnChanged;
        private readonly Func<EndpointConfig, bool>? _OnUse;
        private readonly List<EndpointConfig> _Endpoints;
        private readonly DataTableView<EndpointConfig> _Table;

        /// <summary>
        /// Instantiate the endpoints manager.
        /// </summary>
        /// <param name="onChanged">Invoked after endpoints are saved; null to ignore.</param>
        /// <param name="onUse">Selects an endpoint for the active conversation; true closes the editor.</param>
        public EndpointsWindow(Action? onChanged, Func<EndpointConfig, bool>? onUse = null)
        {
            _OnChanged = onChanged;
            _OnUse = onUse;
            _Endpoints = SettingsLoader.LoadEndpoints();

            AppTheme theme = AppTheme.Current;

            Title = Localizer.T("nav.endpoints");
            Icon = IconResources.LoadWindowIcon();
            Width = 860;
            Height = 560;
            MinWidth = 640;
            MinHeight = 360;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = theme.Surface;

            _Table = new DataTableView<EndpointConfig>(BuildColumns(), BuildActions, OnEdit);
            Content = BuildLayout(theme);
            Refresh();
        }

        private static List<TableColumn<EndpointConfig>> BuildColumns()
        {
            return new List<TableColumn<EndpointConfig>>
            {
                new TableColumn<EndpointConfig>(Localizer.T("col.name"), e => e.Name, new GridLength(2, GridUnitType.Star), e => e.Name, e => e.IsDefault ? Localizer.T("endpoint.badge.default") : null, tooltip: Localizer.T("endpoint.col.name.tip")),
                new TableColumn<EndpointConfig>(Localizer.T("endpoint.col.adapter"), e => e.AdapterType.ToString(), new GridLength(1.2, GridUnitType.Star), e => e.AdapterType.ToString(), tooltip: Localizer.T("endpoint.col.adapter.tip")),
                new TableColumn<EndpointConfig>(Localizer.T("col.model"), e => string.IsNullOrEmpty(e.Model) ? "—" : e.Model, new GridLength(2, GridUnitType.Star), e => e.Model, tooltip: Localizer.T("endpoint.col.model.tip")),
                new TableColumn<EndpointConfig>(Localizer.T("endpoint.col.baseUrl"), e => e.BaseUrl, new GridLength(2.5, GridUnitType.Star), e => e.BaseUrl, tooltip: Localizer.T("endpoint.col.baseUrl.tip")),
                new TableColumn<EndpointConfig>(Localizer.T("endpoint.col.context"), e => e.ContextWindow.ToString("N0"), new GridLength(1, GridUnitType.Star), e => e.ContextWindow, tooltip: Localizer.T("endpoint.col.context.tip"))
            };
        }

        private IReadOnlyList<TableRowAction<EndpointConfig>> BuildActions(EndpointConfig endpoint)
        {
            List<TableRowAction<EndpointConfig>> actions = new List<TableRowAction<EndpointConfig>>
            {
                new TableRowAction<EndpointConfig>(Localizer.T("act.edit"), e => OnEdit(e)),
                new TableRowAction<EndpointConfig>(Localizer.T("endpoint.action.validate"), e => OnValidate(e)),
                new TableRowAction<EndpointConfig>(Localizer.T("endpoint.action.duplicate"), e => OnDuplicate(e)),
                new TableRowAction<EndpointConfig>(Localizer.T("endpoint.action.import"), e => OnImport(e))
            };

            if (_OnUse != null)
                actions.Insert(0, new TableRowAction<EndpointConfig>(Localizer.T("endpoint.action.use"), e =>
                {
                    if (_OnUse(e)) Close();
                }));

            if (!endpoint.IsDefault)
            {
                actions.Add(new TableRowAction<EndpointConfig>(Localizer.T("endpoint.action.setDefault"), e => OnSetDefault(e)));
            }

            actions.Add(new TableRowAction<EndpointConfig>(Localizer.T("act.delete"), e => OnDelete(e), destructive: true));
            return actions;
        }

        private Control BuildLayout(AppTheme theme)
        {
            DockPanel root = new DockPanel { Margin = new Thickness(20) };

            DockPanel header = new DockPanel();
            TextBlock title = new TextBlock { Text = Localizer.T("nav.endpoints"), FontSize = 20, FontWeight = FontWeight.SemiBold, Foreground = theme.Text, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(title, Dock.Left);
            header.Children.Add(title);

            Button add = new Button { Content = Localizer.T("endpoint.add"), Background = theme.AccentButton, Foreground = theme.AccentText, HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(12, 6, 12, 6) };
            add.Tip(Localizer.T("endpoint.add.tip"));
            add.Click += (sender, args) => OnAdd();
            DockPanel.SetDock(add, Dock.Right);
            header.Children.Add(add);

            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);

            _Table.Margin = new Thickness(0, 14, 0, 0);
            root.Children.Add(_Table);
            return root;
        }

        /// <summary>
        /// Reload the list from <c>endpoints.json</c>, after a change made elsewhere (another surface, another process,
        /// or a hand edit). A file that does not parse leaves the list as shown.
        /// </summary>
        public void ReloadFromDisk()
        {
            List<EndpointConfig> current;
            try { current = SettingsLoader.LoadEndpoints(); }
            catch (Exception) { return; }
            _Endpoints.Clear();
            _Endpoints.AddRange(current);
            Refresh();
        }

        private void Refresh()
        {
            _Table.SetRows(_Endpoints);
        }

        private async void OnAdd()
        {
            EndpointConfig endpoint = new EndpointConfig
            {
                Name = string.Empty,
                AdapterType = Mux.Core.Enums.AdapterTypeEnum.Ollama,
                BaseUrl = "http://localhost:11434",
                Model = string.Empty,
                MaxTokens = 8192,
                Temperature = 0.1,
                ContextWindow = 32768
            };

            if (await new EndpointFormDialog(endpoint, isNew: true).ShowDialog<bool>(this))
            {
                _Endpoints.Add(endpoint);
                Persist(endpoint);
            }
        }

        private async void OnEdit(EndpointConfig endpoint)
        {
            if (await new EndpointFormDialog(endpoint, isNew: false).ShowDialog<bool>(this))
            {
                Persist(endpoint);
            }
        }

        private async void OnDuplicate(EndpointConfig source)
        {
            EndpointConfig clone = source.Clone();
            clone.Id = null;
            clone.Name = UniqueName(source.Name + " (copy)");
            clone.IsDefault = false;

            if (await new EndpointFormDialog(clone, isNew: true).ShowDialog<bool>(this))
            {
                _Endpoints.Add(clone);
                Persist(clone);
            }
        }

        private async void OnValidate(EndpointConfig endpoint)
        {
            await new EndpointValidationWindow(endpoint).ShowDialog(this);
        }

        private async void OnImport(EndpointConfig source)
        {
            HashSet<string> existingModels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (EndpointConfig existing in _Endpoints)
            {
                if (!string.IsNullOrEmpty(existing.Model))
                {
                    existingModels.Add(existing.Model);
                }
            }

            List<string>? selected = await new ImportModelsDialog(source, existingModels).ShowDialog<List<string>?>(this);
            if (selected == null || selected.Count == 0)
            {
                return;
            }

            // The shared copy keeps every field of the source (headers, region, project, auth placement, quirks).
            _Endpoints.AddRange(Mux.Core.Utility.EndpointModelImport.CreateEndpoints(source, selected, _Endpoints));
            Persist(null);
        }

        private string UniqueName(string baseName)
        {
            string candidate = string.IsNullOrWhiteSpace(baseName) ? "endpoint" : baseName;
            string name = candidate;
            int suffix = 2;
            while (_Endpoints.Exists(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                name = candidate + " (" + suffix + ")";
                suffix++;
            }

            return name;
        }

        private async void OnDelete(EndpointConfig endpoint)
        {
            bool confirmed = await new ConfirmDialog(Localizer.T("endpoint.delete.title"), Localizer.T("endpoint.delete.confirm") + " \"" + endpoint.Name + "\"?", Localizer.T("act.delete"), destructive: true).ShowDialog<bool>(this);
            if (confirmed)
            {
                _Endpoints.Remove(endpoint);
                Persist(null);
            }
        }

        private void OnSetDefault(EndpointConfig endpoint)
        {
            foreach (EndpointConfig other in _Endpoints)
            {
                other.IsDefault = ReferenceEquals(other, endpoint);
            }

            Persist(null);
        }

        private void Persist(EndpointConfig? justEditedDefault)
        {
            if (justEditedDefault != null && justEditedDefault.IsDefault)
            {
                foreach (EndpointConfig other in _Endpoints)
                {
                    if (!ReferenceEquals(other, justEditedDefault))
                    {
                        other.IsDefault = false;
                    }
                }
            }

            try
            {
                SettingsLoader.SaveEndpoints(_Endpoints);
            }
            catch (Exception)
            {
                // Best-effort; a later pass surfaces save errors inline.
            }

            Refresh();
            _OnChanged?.Invoke();
        }
    }
}
