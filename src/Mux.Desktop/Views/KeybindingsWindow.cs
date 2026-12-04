namespace Mux.Desktop.Views
{
    using System;
    using System.Collections.Generic;
    using Avalonia;
    using Avalonia.Controls;
    using Avalonia.Layout;
    using Avalonia.Media;
    using Mux.Core.Enums;
    using Mux.Core.Keybindings;
    using Mux.Core.Settings;
    using Mux.Desktop.I18n;
    using Mux.Desktop.Services;

    /// <summary>
    /// The keybindings editor (parity row 30): a sortable table of the shared command catalog showing each
    /// command's effective key chord, with rebind / unbind / reset-to-default row actions. Edits layer over the
    /// defaults through a <see cref="KeybindingEditorModel"/> and persist to <c>keybindings.json</c> (shared with the
    /// TUI) through <see cref="KeybindingMutations"/>: each action saves only the commands it changed, against the
    /// file as it is now, so bindings changed elsewhere while the window is open are kept.
    /// </summary>
    public sealed class KeybindingsWindow : Window
    {
        private readonly KeybindingMutations _Mutations;
        private KeybindingEditorModel _Model;
        private readonly DataTableView<KeybindingCommand> _Table;

        /// <summary>
        /// Instantiate the keybindings editor.
        /// </summary>
        public KeybindingsWindow()
        {
            _Mutations = new KeybindingMutations(SettingsLoader.GetConfigDirectory(), EndpointChangeOriginEnum.Local);
            _Model = new KeybindingEditorModel(SettingsLoader.LoadKeybindings());

            AppTheme theme = AppTheme.Current;

            Title = Localizer.T("nav.keybindings");
            Icon = IconResources.LoadWindowIcon();
            Width = 820;
            Height = 640;
            MinWidth = 620;
            MinHeight = 400;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = theme.Surface;

            _Table = new DataTableView<KeybindingCommand>(BuildColumns(), BuildActions, OnRebind);
            Content = BuildLayout(theme);
            Refresh();
        }

        private List<TableColumn<KeybindingCommand>> BuildColumns()
        {
            return new List<TableColumn<KeybindingCommand>>
            {
                new TableColumn<KeybindingCommand>(Localizer.T("keybinding.col.command"), c => c.Title, new GridLength(3, GridUnitType.Star), c => c.Title, tooltip: Localizer.T("keybinding.col.command.tip")),
                new TableColumn<KeybindingCommand>(Localizer.T("keybinding.col.category"), c => c.Category, new GridLength(1.4, GridUnitType.Star), c => c.Category, tooltip: Localizer.T("keybinding.col.category.tip")),
                new TableColumn<KeybindingCommand>(Localizer.T("keybinding.col.chord"), c => ChordText(c.Id), new GridLength(2, GridUnitType.Star), c => ChordText(c.Id), badge: c => _Model.IsOverridden(c.Id) ? Localizer.T("keybinding.badge.custom") : null, tooltip: Localizer.T("keybinding.col.chord.tip"))
            };
        }

        private IReadOnlyList<TableRowAction<KeybindingCommand>> BuildActions(KeybindingCommand command)
        {
            return new List<TableRowAction<KeybindingCommand>>
            {
                new TableRowAction<KeybindingCommand>(Localizer.T("keybinding.rebind"), c => OnRebind(c)),
                new TableRowAction<KeybindingCommand>(Localizer.T("keybinding.unbind"), c => OnUnbind(c)),
                new TableRowAction<KeybindingCommand>(Localizer.T("keybinding.resetDefault"), c => OnReset(c))
            };
        }

        private Control BuildLayout(AppTheme theme)
        {
            Grid root = new Grid
            {
                Margin = new Thickness(20),
                RowDefinitions = new RowDefinitions("Auto,*")
            };

            DockPanel header = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };

            Button resetAll = new Button { Content = Localizer.T("keybinding.resetAll"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(12, 6, 12, 6) };
            resetAll.Tip(Localizer.T("keybinding.resetAll.tip"));
            resetAll.Click += (sender, args) => OnResetAll();
            DockPanel.SetDock(resetAll, Dock.Right);
            header.Children.Add(resetAll);

            StackPanel text = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = Localizer.T("keybinding.header"), FontSize = 17, FontWeight = FontWeight.SemiBold, Foreground = theme.Text });
            text.Children.Add(new TextBlock { Text = Localizer.T("keybinding.header.subtitle"), FontSize = 12, Foreground = theme.Muted, TextWrapping = TextWrapping.Wrap });
            header.Children.Add(text);

            Grid.SetRow(header, 0);
            root.Children.Add(header);

            Grid.SetRow(_Table, 1);
            root.Children.Add(_Table);

            return root;
        }

        private string ChordText(string id)
        {
            string? chord = _Model.EffectiveChord(id);
            return string.IsNullOrEmpty(chord) ? "—" : chord;
        }

        private void Refresh()
        {
            _Table.SetRows(KeybindingCatalog.Commands);
        }

        private async void OnRebind(KeybindingCommand command)
        {
            string? chord = await new KeyChordCaptureDialog(command.Title, _Model.EffectiveChord(command.Id)).ShowDialog<string?>(this);
            if (chord == null)
            {
                return;
            }

            string? conflictId = _Model.FindConflict(command.Id, chord);
            if (conflictId != null)
            {
                KeybindingCommand? other = KeybindingCatalog.Find(conflictId);
                bool proceed = await new ConfirmDialog(
                    Localizer.T("keybinding.conflict.title"),
                    chord + " " + Localizer.T("keybinding.conflict.boundTo") + " \"" + (other?.Title ?? conflictId) + "\". " + Localizer.T("keybinding.conflict.rebindAnyway"),
                    Localizer.T("keybinding.conflict.confirm"),
                    destructive: false).ShowDialog<bool>(this);
                if (!proceed)
                {
                    return;
                }
            }

            Dictionary<string, string?> before = Overrides();
            _Model.SetChord(command.Id, chord);
            Persist(before);
        }

        private void OnUnbind(KeybindingCommand command)
        {
            Dictionary<string, string?> before = Overrides();
            _Model.Unbind(command.Id);
            Persist(before);
        }

        private void OnReset(KeybindingCommand command)
        {
            Dictionary<string, string?> before = Overrides();
            _Model.Reset(command.Id);
            Persist(before);
        }

        private async void OnResetAll()
        {
            if (!await new ConfirmDialog(Localizer.T("keybinding.resetAll.title"), Localizer.T("keybinding.resetAll.message"), Localizer.T("keybinding.resetAll"), destructive: true).ShowDialog<bool>(this))
            {
                return;
            }

            Dictionary<string, string?> before = Overrides();
            foreach (KeybindingCommand command in KeybindingCatalog.Commands)
            {
                _Model.Reset(command.Id);
            }

            Persist(before);
        }

        /// <summary>
        /// Reload the overrides from <c>keybindings.json</c>, after a change made elsewhere. A file that does not parse
        /// leaves the table as shown.
        /// </summary>
        public void ReloadFromDisk()
        {
            Dictionary<string, string?>? stored = DesktopConfigEdit.Reload(_Mutations.Store.LoadEntries);
            if (stored != null) _Model = new KeybindingEditorModel(stored);
            Refresh();
        }

        private Dictionary<string, string?> Overrides()
        {
            return new Dictionary<string, string?>(_Model.Overrides, StringComparer.Ordinal);
        }

        // Saves only the commands the action changed, then redisplays the bindings as saved (or as stored, when the
        // save failed).
        private void Persist(Dictionary<string, string?> before)
        {
            Dictionary<string, string?> after = Overrides();
            Dictionary<string, string?>? saved = DesktopConfigEdit.Apply(() => _Mutations.ApplyEdits(before, after).Saved ?? new Dictionary<string, string?>(), _Mutations.Store.LoadEntries);
            if (saved != null) _Model = new KeybindingEditorModel(saved);
            Refresh();
        }
    }
}
