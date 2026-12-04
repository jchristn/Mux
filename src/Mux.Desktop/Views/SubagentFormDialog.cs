namespace Mux.Desktop.Views
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using Avalonia;
    using Avalonia.Controls;
    using Avalonia.Layout;
    using Avalonia.Media;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Core.Subagents;
    using Mux.Desktop.I18n;

    /// <summary>
    /// A form for creating or editing a single subagent definition (name, description, system prompt, optional
    /// endpoint, allowed tools, and iteration cap). Pre-fills from the supplied
    /// <see cref="SubagentDefinition"/> and, on OK, writes the edited values back and returns true.
    /// </summary>
    public sealed class SubagentFormDialog : Window
    {
        private readonly string _InheritLabel = Localizer.T("subagent.form.inheritEndpoint");

        private readonly SubagentDefinition _Definition;
        private readonly TextBox _Name = new TextBox();
        private readonly TextBox _Description = new TextBox();
        private readonly ComboBox _Endpoint = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        private readonly TextBox _SystemPrompt = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 120, FontFamily = new FontFamily("Cascadia Code, Consolas, monospace") };
        private readonly TextBox _AllowedTools = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 72 };
        private readonly TextBox _MaxIterations = new TextBox { Width = 120, HorizontalAlignment = HorizontalAlignment.Left };
        private readonly ComboBox _Isolation = new ComboBox { Width = 280, HorizontalAlignment = HorizontalAlignment.Left };
        private readonly TextBlock _Error = new TextBlock { Foreground = new SolidColorBrush(Color.Parse("#cf222e")), FontSize = 12 };

        /// <summary>
        /// Instantiate the subagent form.
        /// </summary>
        /// <param name="definition">The subagent to edit (pre-filled and written back on OK). Required.</param>
        /// <param name="isNew">True when creating a new subagent (affects the title only).</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="definition"/> is null.</exception>
        public SubagentFormDialog(SubagentDefinition definition, bool isNew)
        {
            ArgumentNullException.ThrowIfNull(definition);
            _Definition = definition;

            Title = isNew ? Localizer.T("subagent.add") : Localizer.T("subagent.edit");
            Icon = IconResources.LoadWindowIcon();
            Width = 1020;
            Height = 780;
            MinWidth = 640;
            MinHeight = 560;
            CanResize = true;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = AppTheme.Current.Surface;

            List<string> endpointOptions = new List<string> { _InheritLabel };
            foreach (EndpointConfig endpoint in SettingsLoader.LoadEndpoints())
            {
                endpointOptions.Add(endpoint.Name);
            }

            _Endpoint.ItemsSource = endpointOptions;
            _Endpoint.SelectedItem = string.IsNullOrEmpty(definition.EndpointName) ? _InheritLabel : definition.EndpointName;
            if (_Endpoint.SelectedItem == null)
            {
                _Endpoint.SelectedIndex = 0;
            }

            _Name.Text = definition.Name;
            _Description.Text = definition.Description;
            _SystemPrompt.Text = definition.SystemPrompt;
            _AllowedTools.Text = string.Join(Environment.NewLine, definition.AllowedTools);
            _MaxIterations.Text = definition.MaxIterations?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
            _Isolation.ItemsSource = new List<string> { Localizer.T("subagent.form.isolation.none"), Localizer.T("subagent.form.isolation.worktree") };
            _Isolation.SelectedIndex = string.Equals(definition.Isolation, "worktree", StringComparison.OrdinalIgnoreCase) ? 1 : 0;

            Content = BuildContent();
        }

        private Control BuildContent()
        {
            AppTheme theme = AppTheme.Current;
            DockPanel root = new DockPanel { Margin = new Thickness(20) };

            StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Margin = new Thickness(0, 12, 0, 0) };
            Button cancel = new Button { Content = Localizer.T("act.cancel") };
            cancel.Tip(Localizer.T("subagent.form.cancel.tip"));
            cancel.Click += (sender, args) => Close(false);
            buttons.Children.Add(cancel);
            Button ok = new Button { Content = Localizer.T("act.save"), Background = theme.AccentButton, Foreground = theme.AccentText };
            ok.Tip(Localizer.T("subagent.form.save.tip"));
            ok.Click += (sender, args) => Ok();
            buttons.Children.Add(ok);
            DockPanel.SetDock(buttons, Dock.Bottom);
            root.Children.Add(buttons);

            DockPanel.SetDock(_Error, Dock.Bottom);
            root.Children.Add(_Error);

            StackPanel form = new StackPanel { Spacing = 10, Margin = new Thickness(0, 0, 14, 0) };
            form.Children.Add(Field(Localizer.T("col.name"), _Name, Localizer.T("subagent.form.name.tip")));
            form.Children.Add(Field(Localizer.T("col.description"), _Description, Localizer.T("subagent.form.description.tip")));
            form.Children.Add(Field(Localizer.T("subagent.col.endpoint"), _Endpoint, Localizer.T("subagent.form.endpoint.tip")));
            form.Children.Add(Field(Localizer.T("subagent.form.systemPrompt"), _SystemPrompt, Localizer.T("subagent.form.systemPrompt.tip")));
            form.Children.Add(Field(Localizer.T("subagent.form.allowedTools"), _AllowedTools, Localizer.T("subagent.form.allowedTools.tip")));
            form.Children.Add(Field(Localizer.T("subagent.form.maxIterations"), _MaxIterations, Localizer.T("subagent.form.maxIterations.tip")));
            form.Children.Add(Field(Localizer.T("subagent.form.isolation"), _Isolation, Localizer.T("subagent.form.isolation.tip")));

            root.Children.Add(new ScrollViewer { Classes = { Mux.Desktop.Styling.MuxThemeStyles.GutterClass }, Content = form });
            return root;
        }

        private Control Field(string label, Control control, string tip)
        {
            StackPanel panel = new StackPanel { Spacing = 4 };
            panel.Children.Add(new TextBlock { Text = label, FontWeight = FontWeight.SemiBold, Foreground = AppTheme.Current.Text });
            panel.Children.Add(control);
            return panel.Tip(tip);
        }

        private void Ok()
        {
            string name = (_Name.Text ?? string.Empty).Trim();
            if (name.Length == 0)
            {
                _Error.Text = Localizer.T("subagent.form.err.nameRequired");
                return;
            }

            string maxText = (_MaxIterations.Text ?? string.Empty).Trim();
            int? maxIterations = null;
            if (maxText.Length > 0)
            {
                if (!int.TryParse(maxText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) || parsed <= 0)
                {
                    _Error.Text = Localizer.T("subagent.form.err.maxIterations");
                    return;
                }

                maxIterations = parsed;
            }

            _Definition.Name = name;
            _Definition.Description = (_Description.Text ?? string.Empty).Trim();
            string endpoint = _Endpoint.SelectedItem as string ?? _InheritLabel;
            _Definition.EndpointName = endpoint == _InheritLabel ? null : endpoint;
            _Definition.SystemPrompt = _SystemPrompt.Text ?? string.Empty;
            _Definition.AllowedTools = ParseLines(_AllowedTools.Text);
            _Definition.MaxIterations = maxIterations;
            _Definition.Isolation = _Isolation.SelectedIndex == 1 ? "worktree" : null;
            Close(true);
        }

        private static List<string> ParseLines(string? text)
        {
            List<string> result = new List<string>();
            if (string.IsNullOrEmpty(text))
            {
                return result;
            }

            foreach (string line in text.Replace("\r\n", "\n").Split('\n'))
            {
                string trimmed = line.Trim();
                if (trimmed.Length > 0)
                {
                    result.Add(trimmed);
                }
            }

            return result;
        }
    }
}
