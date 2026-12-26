namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Runtime.InteropServices;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Localization;
    using TUIKit;
    using TUIKit.Input;

    /// <summary>
    /// File-mention and slash-command completion for the composer of the interactive shell, and the footer
    /// hint that shows them.
    /// </summary>
    internal sealed class TuiCompletionController
    {
        #region Private-Members

        private readonly ITuiShell _Shell;
        private readonly TuiContext _Context;
        private readonly TuiControllers _Controllers;
        private Mux.Core.Context.FileMentionResolver? _MentionResolver;
        private List<string> _SlashSuggestions = new List<string>();
        private int _SlashSuggestionIndex;
        private string? _SlashDismissedText;
        private string _SlashSuggestionQuery = string.Empty;
        private List<string> _MentionSuggestions = new List<string>();
        private int _MentionIndex;
        private int _MentionTokenStart = -1;
        private int _MentionDismissedAt = -1;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiCompletionController"/> class.
        /// </summary>
        /// <param name="shell">The shell that hosts the terminal session. Must not be null.</param>
        /// <param name="context">The state shared by the shell and its collaborators. Must not be null.</param>
        /// <param name="controllers">The shell's collaborators, for calls between them. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        internal TuiCompletionController(ITuiShell shell, TuiContext context, TuiControllers controllers)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
            _Context = context ?? throw new ArgumentNullException(nameof(context));
            _Controllers = controllers ?? throw new ArgumentNullException(nameof(controllers));
        }

        #endregion

        #region Internal-Members

        /// <summary>The number of file-mention suggestions currently offered.</summary>
        internal int MentionSuggestionCount => _MentionSuggestions.Count;

        /// <summary>The number of slash-command suggestions currently offered.</summary>
        internal int SlashSuggestionCount => _SlashSuggestions.Count;

        /// <summary>
        /// Redraws the footer hint: the active completion list, or the mode and chord hints.
        /// </summary>
        internal void RefreshFooter()
        {
            if (_SlashSuggestions.Count > 0)
            {
                StyledText hint = Text.From("/ ").Green().Bold();
                int start = Math.Max(0, _SlashSuggestionIndex - 2);
                for (int i = start; i < Math.Min(start + 5, _SlashSuggestions.Count); i++)
                    hint = hint.Append(i == _SlashSuggestionIndex ? Text.From("[" + _SlashSuggestions[i] + "] ").Green().Bold() : Text.From(_SlashSuggestions[i] + " ").Dim());
                SetFooterHint(hint.Append(Text.From(Loc.T("tui.completion.slashHint")).Dim()));
                return;
            }
            if (_MentionSuggestions.Count > 0)
            {
                SetFooterHint(BuildMentionHint());
                return;
            }

            SetFooterHint(BuildFooterHint(_Context.Mode));
        }

        /// <summary>
        /// Keys while @ suggestions are showing: Tab (or Enter) accepts the highlighted path, Up and Down move the
        /// highlight, Esc dismisses the list for this mention. Enter submits as usual when the typed path already
        /// matches the highlighted suggestion exactly.
        /// </summary>
        internal bool HandleMentionKey(KeyEvent key, SubmitDecision submit)
        {
            if (key.Code == KeyCode.Tab || submit == SubmitDecision.Submit)
            {
                if (submit == SubmitDecision.Submit && MentionQueryMatchesSelection())
                {
                    ClearMentionSuggestions();
                    return false;
                }

                AcceptMention();
                return true;
            }

            if (key.Code == KeyCode.Escape)
            {
                _MentionDismissedAt = _MentionTokenStart;
                ClearMentionSuggestions();
                return true;
            }

            if (key.Code == KeyCode.Up || key.Code == KeyCode.Down)
            {
                int count = _MentionSuggestions.Count;
                _MentionIndex = (_MentionIndex + (key.Code == KeyCode.Down ? 1 : count - 1)) % count;
                RefreshFooter();
                return true;
            }

            return false;
        }

        /// <summary>
        /// Recomputes the slash-command suggestions for the composer text.
        /// </summary>
        internal void UpdateSlashSuggestions()
        {
            string text = _Context.Composer.Text ?? string.Empty;
            if (text != _SlashSuggestionQuery)
            {
                _SlashSuggestionQuery = text;
                _SlashSuggestionIndex = 0;
                _SlashDismissedText = null;
            }
            List<string> aliases = new List<string>();
            foreach (CommandDescriptor command in _Context.Catalog.Commands) aliases.AddRange(command.SlashAliases);
            _SlashSuggestions = _SlashDismissedText == text ? new List<string>()
                : Mux.Core.Interaction.SlashCommandCompletion.Match(text, _Controllers.Composer.ComposerCaretOffset(text), aliases);
            if (_SlashDismissedText != text && text.StartsWith("/endpoint ", StringComparison.OrdinalIgnoreCase))
            {
                List<string> names = new List<string>();
                foreach (EndpointConfig endpoint in TuiEndpointController.LoadEndpointsSafe()) names.Add(endpoint.Name);
                _SlashSuggestions = Mux.Core.Interaction.SlashCommandCompletion.MatchArgument(text, _Controllers.Composer.ComposerCaretOffset(text), "endpoint", names);
            }
            if (_SlashSuggestionIndex >= _SlashSuggestions.Count) _SlashSuggestionIndex = 0;
            RefreshFooter();
        }

        /// <summary>
        /// Handles a key while slash suggestions are shown.
        /// </summary>
        /// <param name="key">The key event.</param>
        /// <param name="submit">How the submit resolver classified the key.</param>
        /// <returns>True when the key was consumed.</returns>
        internal bool HandleSlashCompletionKey(KeyEvent key, SubmitDecision submit)
        {
            if (_SlashSuggestions.Count == 0 || key.Modifiers != KeyModifiers.None) return false;
            if (submit == SubmitDecision.Submit && _Context.Composer.Text.Trim().Equals("/endpoint", StringComparison.OrdinalIgnoreCase)) return false;
            if (key.Code == KeyCode.Escape)
            {
                _SlashDismissedText = _Context.Composer.Text;
                _SlashSuggestions.Clear();
                RefreshFooter();
                return true;
            }
            if (key.Code == KeyCode.Up || key.Code == KeyCode.Down)
            {
                _SlashSuggestionIndex = (_SlashSuggestionIndex + (key.Code == KeyCode.Down ? 1 : _SlashSuggestions.Count - 1)) % _SlashSuggestions.Count;
                RefreshFooter();
                return true;
            }
            string selected = _SlashSuggestions[_SlashSuggestionIndex];
            if (key.Code == KeyCode.Tab || (submit == SubmitDecision.Submit && !string.Equals(_Context.Composer.Text, selected, StringComparison.OrdinalIgnoreCase)))
            {
                _Context.Composer.Text = selected + " ";
                _Shell.RefreshComposerLayout();
                return true;
            }
            return false;
        }

        /// <summary>
        /// Recomputes the file-mention suggestions for the token at the caret.
        /// </summary>
        internal void UpdateMentionSuggestions()
        {
            string text = _Context.Composer.Text.Replace("\r\n", "\n").Replace("\r", "\n");
            string before = text.Substring(0, Math.Min(_Controllers.Composer.ComposerCaretOffset(text), text.Length));
            if (!Mux.Core.Context.FileMentionResolver.TryGetActiveToken(before, out int start, out string query))
            {
                _MentionDismissedAt = -1;
                ClearMentionSuggestions();
                return;
            }

            if (start == _MentionDismissedAt)
            {
                return;
            }

            List<string> suggestions;
            try
            {
                suggestions = GetMentionResolver().Complete(query, 6);
            }
            catch (Exception)
            {
                suggestions = new List<string>();
            }

            bool hadSuggestions = _MentionSuggestions.Count > 0;
            _MentionSuggestions = suggestions;
            _MentionTokenStart = start;
            if (_MentionIndex >= suggestions.Count) _MentionIndex = 0;
            if (suggestions.Count > 0 || hadSuggestions)
            {
                RefreshFooter();
            }
        }

        /// <summary>
        /// Resolves @path mentions and reports what was attached; returns the text to send to the model.
        /// </summary>
        internal string ExpandFileMentions(string prompt)
        {
            if (string.IsNullOrEmpty(prompt) || prompt.IndexOf('@') < 0)
            {
                return prompt ?? string.Empty;
            }

            try
            {
                Mux.Core.Context.FileMentionResolver resolver = new Mux.Core.Context.FileMentionResolver(_Context.HookWorkingDirectory, LoadFileMentionBudget());
                Mux.Core.Context.FileMentionResult result = resolver.ResolveAsync(prompt, _Shell.ShutdownToken).GetAwaiter().GetResult();
                foreach (string line in Mux.Core.Context.FileMentionResolver.Describe(result))
                {
                    _Shell.WriteNotice((line.StartsWith("Attached ", StringComparison.Ordinal) ? "📎 " : "⚠ ") + line); // i18n: ignore
                }

                return result.Prompt;
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                _Shell.WriteNotice(Loc.T("tui.completion.attachFailed", ex.Message));
                return prompt;
            }
        }

        #endregion

        #region Private-Methods

        private void SetFooterHint(StyledText hint)
        {
            // A blank spacer line sits above the hint (the footer region is two rows) so the transcript
            // never butts directly into the prompt area.
            _Context.Footer.Clear();
            _Context.Footer.WriteLine(Text.From(string.Empty));
            _Context.Footer.WriteLine(hint);
        }

        private bool MentionQueryMatchesSelection()
        {
            string text = _Context.Composer.Text.Replace("\r\n", "\n").Replace("\r", "\n");
            string before = text.Substring(0, Math.Min(_Controllers.Composer.ComposerCaretOffset(text), text.Length));
            return Mux.Core.Context.FileMentionResolver.TryGetActiveToken(before, out _, out string query)
                && string.Equals(query, _MentionSuggestions[_MentionIndex], StringComparison.Ordinal);
        }

        private void AcceptMention()
        {
            string text = _Context.Composer.Text.Replace("\r\n", "\n").Replace("\r", "\n");
            int caret = Math.Min(_Controllers.Composer.ComposerCaretOffset(text), text.Length);
            if (!Mux.Core.Context.FileMentionResolver.TryGetActiveToken(text.Substring(0, caret), out int start, out _))
            {
                ClearMentionSuggestions();
                return;
            }

            string chosen = _MentionSuggestions[Math.Clamp(_MentionIndex, 0, _MentionSuggestions.Count - 1)];
            for (int i = 0; i < caret - start; i++)
            {
                _Context.Composer.Backspace();
            }

            // A directory stays open so its contents are offered next; a file ends the mention with a space.
            bool directory = chosen.EndsWith("/", StringComparison.Ordinal);
            _Context.Composer.InsertText(Mux.Core.Context.FileMentionResolver.FormatMention(chosen) + (directory ? string.Empty : " "));
            _Shell.RefreshComposerLayout();
        }

        private void ClearMentionSuggestions()
        {
            if (_MentionSuggestions.Count == 0)
            {
                return;
            }

            _MentionSuggestions = new List<string>();
            _MentionIndex = 0;
            _MentionTokenStart = -1;
            RefreshFooter();
        }

        private Mux.Core.Context.FileMentionResolver GetMentionResolver()
        {
            Mux.Core.Context.FileMentionResolver? resolver = _MentionResolver;
            if (resolver == null || !string.Equals(resolver.WorkingDirectory, Path.GetFullPath(_Context.HookWorkingDirectory).TrimEnd(Path.DirectorySeparatorChar), StringComparison.Ordinal))
            {
                resolver = new Mux.Core.Context.FileMentionResolver(_Context.HookWorkingDirectory, LoadFileMentionBudget());
                _MentionResolver = resolver;
            }

            return resolver;
        }

        private static int LoadFileMentionBudget()
        {
            try
            {
                return SettingsLoader.LoadSettings().FileMentionMaxBytes;
            }
            catch (Exception)
            {
                return Mux.Core.Context.FileMentionResolver.DefaultMaxBytes;
            }
        }

        private StyledText BuildMentionHint()
        {
            StyledText hint = Text.From(new string(' ', TuiLayoutMetrics.PromptText.Length) + "@ ").Green().Bold();
            for (int i = 0; i < _MentionSuggestions.Count; i++)
            {
                if (i > 0) hint = hint.Append(Text.From("  ").Dim());
                hint = i == _MentionIndex
                    ? hint.Append(Text.From("[" + _MentionSuggestions[i] + "]").Green().Bold())
                    : hint.Append(Text.From(_MentionSuggestions[i]).Dim());
            }

            return hint.Append(Text.From(Loc.T("tui.completion.mentionHint")).Dim());
        }

        private static StyledText BuildFooterHint(Mux.Core.Interaction.InteractionModeEnum mode)
        {
            // The chords are terminal-independent (Ctrl/F1/Esc work everywhere), so the hint is stable
            // across platforms; only the modifier labels adapt (e.g. Alt renders as OPTION on macOS).
            // Each hint draws its key chord in the accent color and its label dimmed, the same treatment
            // Armor's shortcut bar uses, with a two-space gap between hints instead of a divider glyph.
            string ctrl = ModifierLabel(KeyModifiers.Ctrl);
            // Indent by the prompt-marker width so the hint aligns under the composer's typed text (which
            // begins after the "> " marker) rather than under the marker itself.
            StyledText hint = Text.From(new string(' ', TuiLayoutMetrics.PromptText.Length));
            if (mode == Mux.Core.Interaction.InteractionModeEnum.Plan)
            {
                hint = hint.Append(Text.From(Loc.T("tui.completion.planModeBadge")).Yellow().Bold());
            }
            else if (mode == Mux.Core.Interaction.InteractionModeEnum.AutoApprove)
            {
                hint = hint.Append(Text.From(Loc.T("tui.completion.autoApproveBadge")).Yellow().Bold());
            }

            hint = hint.Append(Text.From(Loc.T("tui.completion.footerPrompt")).Dim());
            hint = AppendFooterHint(hint, ctrl + "+J", Loc.T("tui.completion.footerNewline"));
            hint = AppendFooterHint(hint, "Shift+Tab", Loc.T("tui.completion.footerMode")); // i18n: ignore
            hint = AppendFooterHint(hint, "F1", Loc.T("tui.completion.footerHelp"));
            hint = AppendFooterHint(hint, "F12", Loc.T("tui.completion.footerMouse"));
            hint = AppendFooterHint(hint, "Esc", Loc.T("tui.completion.footerCancel")); // i18n: ignore
            hint = AppendFooterHint(hint, ctrl + "-Q", Loc.T("tui.completion.footerQuit"));
            return hint;
        }

        // Appends "  <chord> <label>" to the footer hint, the chord in the accent color and the label
        // dimmed. Two spaces separate hints; a single space separates a chord from its label (the color
        // change keeps the two readable without a divider glyph), matching Armor's shortcut bar.
        private static StyledText AppendFooterHint(StyledText hint, string chord, string label)
        {
            return hint
                .Append(Text.From("  ").Dim())
                .Append(Text.From(chord).Green().Bold())
                .Append(Text.From(" " + label).Dim());
        }

        internal static string ModifierLabel(KeyModifiers modifier)
        {
            bool isMac = RuntimeInformation.IsOSPlatform(OSPlatform.OSX);
            switch (modifier)
            {
                case KeyModifiers.Ctrl: return "CTRL";
                case KeyModifiers.Alt: return isMac ? "OPTION" : "ALT";
                case KeyModifiers.Super: return isMac ? "CMD" : "SUPER";
                case KeyModifiers.Shift: return "SHIFT";
                default: return string.Empty;
            }
        }

        #endregion
    }
}
