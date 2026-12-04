namespace Mux.Desktop.Views
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using Avalonia;
    using Avalonia.Controls;
    using Avalonia.Layout;
    using Avalonia.Media;
    using Mux.Core.ConfigRecords;
    using Mux.Core.Enums;
    using Mux.Core.Settings;
    using Mux.Core.Telemetry;
    using Mux.Desktop.I18n;
    using Mux.Desktop.Services;

    /// <summary>
    /// An editor for the model pricing table (parity row 40): a sortable table of per-model input/cached/
    /// output rates, with add, edit, and delete. Each action saves only the models it changed, through
    /// <see cref="PricingMutations"/> against <c>pricing.json</c> as it is now, so prices changed elsewhere are kept.
    /// </summary>
    public sealed class PricingWindow : Window
    {
        private readonly PricingMutations _Mutations;
        private readonly List<PricingRow> _Rows = new List<PricingRow>();
        private readonly DataTableView<PricingRow> _View;

        /// <summary>
        /// Instantiate the pricing editor.
        /// </summary>
        public PricingWindow()
        {
            _Mutations = new PricingMutations(SettingsLoader.GetConfigDirectory(), EndpointChangeOriginEnum.Local);
            ShowEntries(SettingsLoader.LoadPricing().Models);

            AppTheme theme = AppTheme.Current;

            Title = Localizer.T("pricing.title");
            Icon = IconResources.LoadWindowIcon();
            Width = 900;
            Height = 600;
            MinWidth = 640;
            MinHeight = 360;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = theme.Surface;

            _View = new DataTableView<PricingRow>(BuildColumns(), BuildActions, OnEdit);
            Content = BuildLayout(theme);
            Refresh();
        }

        private static List<TableColumn<PricingRow>> BuildColumns()
        {
            return new List<TableColumn<PricingRow>>
            {
                new TableColumn<PricingRow>(Localizer.T("col.model"), r => r.Model, new GridLength(3, GridUnitType.Star), r => r.Model, tooltip: Localizer.T("pricing.col.model.tip")),
                new TableColumn<PricingRow>(Localizer.T("pricing.col.input"), r => Money(r.Pricing.InputPerMTok), new GridLength(1.5, GridUnitType.Star), r => r.Pricing.InputPerMTok, tooltip: Localizer.T("pricing.col.input.tip")),
                new TableColumn<PricingRow>(Localizer.T("pricing.col.cached"), r => Money(r.Pricing.CachedInputPerMTok), new GridLength(1.5, GridUnitType.Star), r => r.Pricing.CachedInputPerMTok, tooltip: Localizer.T("pricing.col.cached.tip")),
                new TableColumn<PricingRow>(Localizer.T("pricing.col.output"), r => Money(r.Pricing.OutputPerMTok), new GridLength(1.5, GridUnitType.Star), r => r.Pricing.OutputPerMTok, tooltip: Localizer.T("pricing.col.output.tip"))
            };
        }

        private IReadOnlyList<TableRowAction<PricingRow>> BuildActions(PricingRow row)
        {
            return new List<TableRowAction<PricingRow>>
            {
                new TableRowAction<PricingRow>(Localizer.T("act.edit"), r => OnEdit(r)),
                new TableRowAction<PricingRow>(Localizer.T("act.delete"), r => OnDelete(r), destructive: true)
            };
        }

        private static string Money(double value)
        {
            return "$" + value.ToString("0.####", CultureInfo.InvariantCulture);
        }

        private Control BuildLayout(AppTheme theme)
        {
            DockPanel root = new DockPanel { Margin = new Thickness(20) };

            DockPanel header = new DockPanel();
            TextBlock title = new TextBlock { Text = Localizer.T("pricing.title"), FontSize = 20, FontWeight = FontWeight.SemiBold, Foreground = theme.Text, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(title, Dock.Left);
            header.Children.Add(title);

            Button add = new Button { Content = "＋  " + Localizer.T("pricing.add"), Background = theme.AccentButton, Foreground = theme.AccentText, HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(12, 6, 12, 6) };
            add.Tip(Localizer.T("pricing.add.tip"));
            add.Click += (sender, args) => OnAdd();
            DockPanel.SetDock(add, Dock.Right);
            header.Children.Add(add);

            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);

            _View.Margin = new Thickness(0, 14, 0, 0);
            root.Children.Add(_View);
            return root;
        }

        /// <summary>
        /// Reload the prices from <c>pricing.json</c>, after a change made elsewhere. A file that does not parse leaves
        /// the table as shown.
        /// </summary>
        public void ReloadFromDisk()
        {
            ShowEntries(DesktopConfigEdit.Reload(_Mutations.Store.LoadEntries));
            Refresh();
        }

        private void Refresh()
        {
            _View.SetRows(_Rows);
        }

        private async void OnAdd()
        {
            Dictionary<string, ModelPricing> before = Snapshot();
            ModelPricing pricing = new ModelPricing();
            PricingFormDialog dialog = new PricingFormDialog(string.Empty, pricing, isNew: true);
            if (await dialog.ShowDialog<bool>(this))
            {
                _Rows.Add(new PricingRow(dialog.ModelName, pricing));
                Persist(before);
            }
        }

        private async void OnEdit(PricingRow row)
        {
            Dictionary<string, ModelPricing> before = Snapshot();
            PricingFormDialog dialog = new PricingFormDialog(row.Model, row.Pricing, isNew: false);
            if (await dialog.ShowDialog<bool>(this))
            {
                row.Model = dialog.ModelName;
                Persist(before);
            }
        }

        private async void OnDelete(PricingRow row)
        {
            bool confirmed = await new ConfirmDialog(Localizer.T("pricing.delete.title"), string.Format(Localizer.T("pricing.delete.confirm"), row.Model), Localizer.T("act.delete"), destructive: true).ShowDialog<bool>(this);
            if (confirmed)
            {
                Dictionary<string, ModelPricing> before = Snapshot();
                _Rows.Remove(row);
                Persist(before);
            }
        }

        // A deep copy of the rows as shown, keyed by model.
        private Dictionary<string, ModelPricing> Snapshot()
        {
            Dictionary<string, ModelPricing> entries = new Dictionary<string, ModelPricing>(StringComparer.OrdinalIgnoreCase);
            foreach (PricingRow row in _Rows)
            {
                if (!string.IsNullOrWhiteSpace(row.Model)) entries[row.Model] = ConfigRecordFields.Copy(row.Pricing);
            }

            return entries;
        }

        // Saves only the models the action added, changed, renamed, or removed, then redisplays the table as saved
        // (or as stored, when the save failed).
        private void Persist(Dictionary<string, ModelPricing> before)
        {
            Dictionary<string, ModelPricing> after = Snapshot();
            ShowEntries(DesktopConfigEdit.Apply(() => _Mutations.ApplyEdits(before, after).Saved ?? new Dictionary<string, ModelPricing>(), _Mutations.Store.LoadEntries));
            Refresh();
        }

        private void ShowEntries(Dictionary<string, ModelPricing>? entries)
        {
            if (entries == null) return;
            _Rows.Clear();
            foreach (KeyValuePair<string, ModelPricing> pair in entries)
            {
                _Rows.Add(new PricingRow(pair.Key, pair.Value));
            }
        }

        private sealed class PricingRow
        {
            public PricingRow(string model, ModelPricing pricing)
            {
                Model = model ?? string.Empty;
                Pricing = pricing ?? new ModelPricing();
            }

            public string Model { get; set; }

            public ModelPricing Pricing { get; }
        }
    }
}
