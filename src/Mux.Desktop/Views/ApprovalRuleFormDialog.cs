namespace Mux.Desktop.Views
{
    using System;
    using System.Collections.Generic;
    using Avalonia;
    using Avalonia.Controls;
    using Avalonia.Layout;
    using Avalonia.Media;
    using Mux.Core.Approvals.Rules;
    using Mux.Core.Enums;
    using Mux.Desktop.I18n;

    /// <summary>
    /// A form for adding or editing one approval rule: the action (allow, ask, deny, hard deny), the tool name or glob,
    /// the optional subject pattern, and a description. On Save it validates the rule with
    /// <see cref="ApprovalRuleValidator"/>, exposes it as <see cref="Result"/>, and returns true.
    /// </summary>
    public sealed class ApprovalRuleFormDialog : Window
    {
        private static readonly string[] _ActionWords = { "allow", "ask", "deny", "hard-deny" };
        private readonly ComboBox _Action = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        private readonly TextBox _Tool = new TextBox();
        private readonly TextBox _Pattern = new TextBox();
        private readonly TextBox _Description = new TextBox();
        private readonly TextBlock _Error = new TextBlock { Foreground = new SolidColorBrush(Color.Parse("#cf222e")), FontSize = 12, TextWrapping = TextWrapping.Wrap };

        /// <summary>
        /// Instantiate the form.
        /// </summary>
        /// <param name="rule">The rule to edit, or null to add a new one.</param>
        public ApprovalRuleFormDialog(ApprovalRule? rule)
        {
            Title = rule == null ? Localizer.T("rules.form.addTitle") : Localizer.T("rules.form.editTitle");
            Icon = IconResources.LoadWindowIcon();
            Width = 560;
            SizeToContent = SizeToContent.Height;
            CanResize = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = AppTheme.Current.Surface;

            List<string> labels = new List<string> { Localizer.T("rules.action.allow"), Localizer.T("rules.action.ask"), Localizer.T("rules.action.deny"), Localizer.T("rules.action.hardDeny") };
            _Action.ItemsSource = labels;
            _Action.SelectedIndex = rule == null || rule.Action == ApprovalRuleActionEnum.Allow ? 0 : rule.Action == ApprovalRuleActionEnum.Ask ? 1 : rule.IsHardDeny ? 3 : 2;
            _Tool.Text = rule?.Tool ?? string.Empty;
            _Tool.PlaceholderText = "run_process"; // i18n: ignore
            _Pattern.Text = rule?.Pattern ?? string.Empty;
            _Pattern.PlaceholderText = "dotnet test *"; // i18n: ignore
            _Description.Text = rule?.Description ?? string.Empty;
            Content = BuildContent();
        }

        /// <summary>The rule as saved, or null until Save succeeds.</summary>
        public ApprovalRule? Result { get; private set; }

        private Control BuildContent()
        {
            AppTheme theme = AppTheme.Current;
            StackPanel form = new StackPanel { Margin = new Thickness(24), Spacing = 10 };
            form.Children.Add(Field(Localizer.T("rules.col.action"), _Action, Localizer.T("rules.action.tip")));
            form.Children.Add(Field(Localizer.T("rules.col.tool"), _Tool, Localizer.T("rules.tool.tip")));
            form.Children.Add(Field(Localizer.T("rules.col.pattern"), _Pattern, Localizer.T("rules.pattern.tip")));
            form.Children.Add(Field(Localizer.T("rules.col.description"), _Description, Localizer.T("rules.description.tip")));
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

        private static Control Field(string label, Control control, string tip)
        {
            StackPanel panel = new StackPanel { Spacing = 4 };
            panel.Children.Add(new TextBlock { Text = label, Foreground = AppTheme.Current.Text, FontWeight = FontWeight.SemiBold });
            control.HorizontalAlignment = HorizontalAlignment.Stretch;
            panel.Children.Add(control);
            return panel.Tip(tip);
        }

        private void Ok()
        {
            int index = Math.Clamp(_Action.SelectedIndex, 0, _ActionWords.Length - 1);
            ApprovalRuleEditing.TryParseAction(_ActionWords[index], out ApprovalRuleActionEnum action, out bool hard);
            string tool = (_Tool.Text ?? string.Empty).Trim();
            if (tool.Length == 0)
            {
                _Error.Text = Localizer.T("rules.err.toolRequired");
                return;
            }

            ApprovalRule rule = new ApprovalRule(tool, _Pattern.Text, action, hard) { Description = _Description.Text };
            List<string> errors = ApprovalRuleValidator.Validate(new List<ApprovalRule?> { rule });
            if (errors.Count > 0)
            {
                _Error.Text = string.Join("\n", errors);
                return;
            }

            Result = rule;
            Close(true);
        }
    }
}
