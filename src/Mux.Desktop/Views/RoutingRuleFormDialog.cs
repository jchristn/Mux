namespace Mux.Desktop.Views
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using Avalonia;
    using Avalonia.Controls;
    using Avalonia.Layout;
    using Avalonia.Media;
    using Mux.Core.Endpoints.Routing;
    using Mux.Core.Models;
    using Mux.Desktop.I18n;

    /// <summary>
    /// A form for adding or editing one routing rule: an optional name, the endpoint, and the conditions (mode, call
    /// kind, subagent glob, context use above a percent, today's spend above an amount). Empty conditions make a
    /// catch-all. On Save the rule is exposed as <see cref="Result"/> and the dialog returns true.
    /// </summary>
    public sealed class RoutingRuleFormDialog : Window
    {
        private static readonly string?[] _Modes = { null, "plan", "normal" };
        private readonly TextBox _Name = new TextBox();
        private readonly ComboBox _Endpoint = new ComboBox();
        private readonly ComboBox _Mode = new ComboBox();
        private readonly ComboBox _CallKind = new ComboBox();
        private readonly TextBox _Subagent = new TextBox();
        private readonly TextBox _Context = new TextBox();
        private readonly TextBox _Spend = new TextBox();
        private readonly TextBlock _Error = new TextBlock { Foreground = new SolidColorBrush(Color.Parse("#cf222e")), FontSize = 12, TextWrapping = TextWrapping.Wrap };
        private readonly List<string> _Endpoints;
        private readonly List<string?> _CallKinds = new List<string?> { null };

        /// <summary>
        /// Instantiate the form.
        /// </summary>
        /// <param name="rule">The rule to edit, or null to add one.</param>
        /// <param name="endpoints">The configured endpoint names. Required.</param>
        public RoutingRuleFormDialog(RoutingRule? rule, IReadOnlyList<string> endpoints)
        {
            Title = rule == null ? Localizer.T("routingWin.form.addTitle") : Localizer.T("routingWin.form.editTitle");
            Icon = IconResources.LoadWindowIcon();
            Width = 520;
            SizeToContent = SizeToContent.Height;
            CanResize = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = AppTheme.Current.Surface;

            _Endpoints = new List<string>(endpoints ?? Array.Empty<string>());
            if (rule != null && !String.IsNullOrEmpty(rule.Endpoint) && !_Endpoints.Contains(rule.Endpoint)) _Endpoints.Add(rule.Endpoint);
            _Endpoint.ItemsSource = _Endpoints;
            _Endpoint.SelectedIndex = rule == null ? (_Endpoints.Count > 0 ? 0 : -1) : _Endpoints.IndexOf(rule.Endpoint);

            RoutingCondition when = rule?.When ?? new RoutingCondition();
            _Mode.ItemsSource = new List<string> { Localizer.T("routingWin.form.any"), "plan", "normal" }; // i18n: ignore
            _Mode.SelectedIndex = Math.Max(0, Array.IndexOf(_Modes, when.Mode));
            List<string> kindLabels = new List<string> { Localizer.T("routingWin.form.any") };
            foreach (string kind in RoutingCallKinds.All)
            {
                _CallKinds.Add(kind);
                kindLabels.Add(kind);
            }

            _CallKind.ItemsSource = kindLabels;
            _CallKind.SelectedIndex = Math.Max(0, _CallKinds.IndexOf(when.CallKind));
            _Name.Text = rule?.Name ?? String.Empty;
            _Subagent.Text = when.Subagent ?? String.Empty;
            _Subagent.PlaceholderText = "explore*"; // i18n: ignore
            _Context.Text = when.ContextAbovePercent?.ToString(CultureInfo.InvariantCulture) ?? String.Empty;
            _Spend.Text = when.SpendTodayAboveUsd?.ToString(CultureInfo.InvariantCulture) ?? String.Empty;
            Content = BuildContent();
        }

        /// <summary>The rule as entered, or null until Save succeeds.</summary>
        public RoutingRule? Result { get; private set; }

        private Control BuildContent()
        {
            AppTheme theme = AppTheme.Current;
            StackPanel form = new StackPanel { Margin = new Thickness(24), Spacing = 10 };
            form.Children.Add(Field(Localizer.T("routingWin.form.name"), _Name));
            form.Children.Add(Field(Localizer.T("routingWin.col.endpoint"), _Endpoint));
            form.Children.Add(Field(Localizer.T("routingWin.form.mode"), _Mode));
            form.Children.Add(Field(Localizer.T("routingWin.form.callKind"), _CallKind));
            form.Children.Add(Field(Localizer.T("routingWin.form.subagent"), _Subagent));
            form.Children.Add(Field(Localizer.T("routingWin.form.context"), _Context));
            form.Children.Add(Field(Localizer.T("routingWin.form.spend"), _Spend));
            form.Children.Add(_Error);

            StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8 };
            Button cancel = new Button { Content = Localizer.T("act.cancel") };
            cancel.Click += (sender, args) => Close(false);
            buttons.Children.Add(cancel);
            Button ok = new Button { Content = Localizer.T("act.save"), Background = theme.AccentButton, Foreground = theme.AccentText };
            ok.Click += (sender, args) => Ok();
            buttons.Children.Add(ok);
            form.Children.Add(buttons);
            return form;
        }

        private static Control Field(string label, Control control)
        {
            StackPanel panel = new StackPanel { Spacing = 4 };
            panel.Children.Add(new TextBlock { Text = label, Foreground = AppTheme.Current.Text, FontWeight = FontWeight.SemiBold });
            control.HorizontalAlignment = HorizontalAlignment.Stretch;
            panel.Children.Add(control);
            return panel;
        }

        private void Ok()
        {
            int endpointIndex = _Endpoint.SelectedIndex;
            if (endpointIndex < 0 || endpointIndex >= _Endpoints.Count)
            {
                _Error.Text = Localizer.T("routingWin.err.endpoint");
                return;
            }

            RoutingCondition when = new RoutingCondition
            {
                Mode = _Modes[Math.Clamp(_Mode.SelectedIndex, 0, _Modes.Length - 1)],
                CallKind = _CallKinds[Math.Clamp(_CallKind.SelectedIndex, 0, _CallKinds.Count - 1)],
                Subagent = String.IsNullOrWhiteSpace(_Subagent.Text) ? null : _Subagent.Text.Trim()
            };

            if (!String.IsNullOrWhiteSpace(_Context.Text))
            {
                if (!Int32.TryParse(_Context.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int percent) || percent < 1 || percent > 100)
                {
                    _Error.Text = Localizer.T("routingWin.err.context");
                    return;
                }

                when.ContextAbovePercent = percent;
            }

            if (!String.IsNullOrWhiteSpace(_Spend.Text))
            {
                if (!Double.TryParse(_Spend.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double usd) || usd < 0)
                {
                    _Error.Text = Localizer.T("routingWin.err.spend");
                    return;
                }

                when.SpendTodayAboveUsd = usd;
            }

            RoutingRule rule = new RoutingRule
            {
                Name = String.IsNullOrWhiteSpace(_Name.Text) ? null : _Name.Text.Trim(),
                Endpoint = _Endpoints[endpointIndex],
                When = when.IsEmpty ? null : when
            };
            List<string> errors = RoutingValidator.Validate(new RoutingConfig { Profiles = new List<RoutingProfile> { new RoutingProfile { Name = "check", Rules = new List<RoutingRule> { rule } } } }); // i18n: ignore
            if (errors.Count > 0)
            {
                _Error.Text = String.Join("\n", errors);
                return;
            }

            Result = rule;
            Close(true);
        }
    }
}
