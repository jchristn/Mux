namespace Mux.Desktop.Shell
{
    using System;
    using System.Collections.Generic;
    using Avalonia;
    using Avalonia.Controls;
    using Avalonia.Input;
    using Avalonia.Interactivity;
    using Avalonia.Layout;
    using Mux.Core.Prompting;
    using Mux.Desktop.I18n;
    using Mux.Desktop.Services;
    using Mux.Desktop.ViewModels;
    using Mux.Localization;

    /// <summary>
    /// The composer: Enter, newline, and Escape handling, prompt-history recall, slash-command completion, the
    /// Send/Stop button, and the plan-mode indicator.
    /// </summary>
    internal sealed class ComposerController
    {
        private readonly MainWindow _Shell;
        private List<string> _SlashCompletions = new List<string>();
        private int _SlashCompletionIndex;
        private string _SlashCompletionQuery = string.Empty;
        private string? _DismissedSlashQuery;

        internal PromptHistory PromptHistory { get; } = new PromptHistory();
        internal bool SuppressHistoryReset { get; set; }

        /// <summary>
        /// Instantiate the collaborator for a shell window.
        /// </summary>
        /// <param name="shell">The owning main window. Required.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="shell"/> is null.</exception>
        internal ComposerController(MainWindow shell)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
        }

        internal void OnComposerKeyDown(object? sender, KeyEventArgs e)
        {
            UpdateSlashCompletions();
            if (HandleSlashCompletionKey(e)) { e.Handled = true; return; }
            bool ctrl = (e.KeyModifiers & KeyModifiers.Control) != 0;
            bool shift = (e.KeyModifiers & KeyModifiers.Shift) != 0;

            if (e.Key == Key.Escape && StopActiveTurn())
            {
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                if (ctrl && !shift && _Shell.TabsController.Active?.Steering != null)
                {
                    // Ctrl+Enter while the tab's turn runs sends the text into it (Send now); idle, it stays a newline.
                    e.Handled = true;
                    _ = _Shell.TurnController.SendNowAsync();
                }
                else if (ctrl || shift)
                {
                    e.Handled = true;
                    InsertComposerNewline();
                }
                else
                {
                    e.Handled = true;
                    _ = _Shell.TurnController.SendAsync();
                }
            }
            else if (e.Key == Key.J && ctrl)
            {
                e.Handled = true;
                InsertComposerNewline();
            }
            else if (e.Key == Key.Up && !ctrl && !shift && (PromptHistory.IsNavigating || CaretOnFirstLine()))
            {
                if (PromptHistory.TryPrevious(_Shell.LayoutBuilder.Composer.Text ?? string.Empty, out string recalled))
                {
                    e.Handled = true;
                    SetComposerFromHistory(recalled);
                }
            }
            else if (e.Key == Key.Down && !ctrl && !shift && PromptHistory.IsNavigating && CaretOnLastLine())
            {
                if (PromptHistory.TryNext(out string recalled))
                {
                    e.Handled = true;
                    SetComposerFromHistory(recalled);
                }
            }
        }

        internal void UpdateSlashCompletions()
        {
            if (_Shell.LayoutBuilder.Composer == null) return;
            string text = _Shell.LayoutBuilder.Composer.Text ?? string.Empty;
            if (text != _SlashCompletionQuery)
            {
                _SlashCompletionQuery = text;
                _SlashCompletionIndex = 0;
                _DismissedSlashQuery = null;
            }
            _SlashCompletions = text == _DismissedSlashQuery || _Shell.LayoutBuilder.Composer.SelectionStart != _Shell.LayoutBuilder.Composer.SelectionEnd ? new List<string>()
                : EndpointSelection.CompleteCommand(text, _Shell.LayoutBuilder.Composer.CaretIndex, _Shell.ModelController.PickerEndpoints());
            if (_SlashCompletions.Count == 0 && text != _DismissedSlashQuery && _Shell.LayoutBuilder.Composer.SelectionStart == _Shell.LayoutBuilder.Composer.SelectionEnd)
                _SlashCompletions = Mux.Core.Interaction.SlashCommandCompletion.Match(text, _Shell.LayoutBuilder.Composer.CaretIndex, DesktopSlashCommands.Aliases);
            if (_SlashCompletionIndex >= _SlashCompletions.Count) _SlashCompletionIndex = 0;
            RenderSlashCompletions();
        }

        private void RenderSlashCompletions()
        {
            _Shell.LayoutBuilder.SlashCompletionPanel.Children.Clear();
            _Shell.LayoutBuilder.SlashCompletionPanel.IsVisible = _SlashCompletions.Count > 0;
            int start = Math.Max(0, _SlashCompletionIndex - 2);
            for (int i = start; i < Math.Min(start + 5, _SlashCompletions.Count); i++)
            {
                int index = i;
                Button item = new Button
                {
                    Content = _SlashCompletions[i], Focusable = false, HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(10, 4),
                    Background = i == _SlashCompletionIndex ? _Shell.ActiveTheme.AccentButton : _Shell.ActiveTheme.SurfaceAlt,
                    Foreground = i == _SlashCompletionIndex ? _Shell.ActiveTheme.AccentText : _Shell.ActiveTheme.Text
                };
                item.Click += (sender, args) => AcceptSlashCompletion(index);
                _Shell.LayoutBuilder.SlashCompletionPanel.Children.Add(item);
            }
        }

        private bool HandleSlashCompletionKey(KeyEventArgs e)
        {
            if (_SlashCompletions.Count == 0 || e.KeyModifiers != KeyModifiers.None) return false;
            if (e.Key == Key.Enter && _Shell.LayoutBuilder.Composer.Text?.Trim().Equals("/endpoint", StringComparison.OrdinalIgnoreCase) == true) return false;
            if (e.Key == Key.Escape)
            {
                _DismissedSlashQuery = _Shell.LayoutBuilder.Composer.Text;
                _SlashCompletions.Clear();
                RenderSlashCompletions();
                return true;
            }
            if (e.Key == Key.Up || e.Key == Key.Down)
            {
                _SlashCompletionIndex = (_SlashCompletionIndex + (e.Key == Key.Down ? 1 : _SlashCompletions.Count - 1)) % _SlashCompletions.Count;
                RenderSlashCompletions();
                return true;
            }
            if (e.Key == Key.Enter && _SlashCompletions[_SlashCompletionIndex].StartsWith("/endpoint ", StringComparison.OrdinalIgnoreCase))
            {
                // Execute the chosen endpoint through SendAsync after accepting this suggestion.
                AcceptSlashCompletion(_SlashCompletionIndex);
                return false;
            }
            if (e.Key == Key.Tab || (e.Key == Key.Enter && !string.Equals(_Shell.LayoutBuilder.Composer.Text, _SlashCompletions[_SlashCompletionIndex], StringComparison.OrdinalIgnoreCase)))
            {
                AcceptSlashCompletion(_SlashCompletionIndex);
                return true;
            }
            return false;
        }

        private void AcceptSlashCompletion(int index)
        {
            string selected = _SlashCompletions[index];
            _Shell.LayoutBuilder.Composer.Text = selected + " ";
            _Shell.LayoutBuilder.Composer.CaretIndex = _Shell.LayoutBuilder.Composer.Text.Length;
            _Shell.LayoutBuilder.Composer.Focus();
            UpdateSlashCompletions();
        }

        internal void RecordPrompt(string prompt)
        {
            PromptHistory.Add(prompt);
            try
            {
                new PromptHistoryStore(_Shell.ConfigDirectory).Save(PromptHistory.Entries);
            }
            catch (Exception)
            {
                // Best-effort; history recall just won't survive a restart.
            }
        }

        // History recall triggers only when the caret is on the first/last line so Up/Down still move
        // between lines of a multi-line draft; a single-line (or partial) prompt is always on both.
        private bool CaretOnFirstLine()
        {
            string text = _Shell.LayoutBuilder.Composer.Text ?? string.Empty;
            int caret = Math.Max(0, Math.Min(_Shell.LayoutBuilder.Composer.CaretIndex, text.Length));
            return text.Substring(0, caret).IndexOf('\n') < 0;
        }

        private bool CaretOnLastLine()
        {
            string text = _Shell.LayoutBuilder.Composer.Text ?? string.Empty;
            int caret = Math.Max(0, Math.Min(_Shell.LayoutBuilder.Composer.CaretIndex, text.Length));
            return text.Substring(caret).IndexOf('\n') < 0;
        }

        private void SetComposerFromHistory(string text)
        {
            SuppressHistoryReset = true;
            _Shell.LayoutBuilder.Composer.Text = text;
            _Shell.LayoutBuilder.Composer.CaretIndex = text.Length;
            SuppressHistoryReset = false;
        }

        internal void OnSend(object? sender, RoutedEventArgs e)
        {
            if (StopActiveTurn())
            {
                return;
            }

            _ = _Shell.TurnController.SendAsync();
        }

        // Cancel the active tab's in-flight turn (the Stop button and Esc in the composer). Returns false when
        // the active tab has no turn running.
        private bool StopActiveTurn()
        {
            if (_Shell.TabsController.Active == null || !_Shell.TabsController.Active.IsBusy)
            {
                return false;
            }

            try { _Shell.TabsController.Active.TurnCts?.Cancel(); }
            catch (ObjectDisposedException) { }
            return true;
        }

        // The composer placeholder doubles as the mode indicator.
        internal void UpdateModeIndicator()
        {
            _Shell.LayoutBuilder.Composer.PlaceholderText = _Shell.TurnController.PlanMode
                ? _Shell.L("composer.planModePlaceholder")
                : (_Shell.TurnController.AutoApprove ? Loc.T("composer.autoApprovePlaceholder", _Shell.L(StringKeys.ComposerPlaceholder)) : _Shell.L(StringKeys.ComposerPlaceholder));
        }

        internal void UpdateSendButton()
        {
            bool busy = _Shell.TabsController.Active?.IsBusy ?? false;
            _Shell.LayoutBuilder.SendButton.Content = busy ? _Shell.L(StringKeys.Stop) : _Shell.L(StringKeys.Send);
            // Stop is a cancel action, so colour it red; the idle Send keeps the green accent.
            _Shell.LayoutBuilder.SendButton.Background = busy ? _Shell.ActiveTheme.Error : _Shell.ActiveTheme.AccentButton;
            // "Send now" shows only while the active tab's turn runs, with the number of messages still waiting.
            Mux.Core.Jobs.SteeringInbox? steering = _Shell.TabsController.Active?.Steering;
            _Shell.LayoutBuilder.SendNowButton.IsVisible = busy && steering != null;
            int waiting = steering?.PendingCount ?? 0;
            _Shell.LayoutBuilder.SendNowButton.Content = waiting > 0 ? string.Format(System.Globalization.CultureInfo.CurrentCulture, _Shell.L("main.sendNowWaiting"), waiting) : _Shell.L("main.sendNow");
        }

        private void InsertComposerNewline()
        {
            string text = _Shell.LayoutBuilder.Composer.Text ?? string.Empty;
            int caret = Math.Clamp(_Shell.LayoutBuilder.Composer.CaretIndex, 0, text.Length);
            _Shell.LayoutBuilder.Composer.Text = text.Substring(0, caret) + "\n" + text.Substring(caret);
            _Shell.LayoutBuilder.Composer.CaretIndex = caret + 1;
        }
    }
}
