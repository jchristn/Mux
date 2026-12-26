namespace Mux.Cli.App
{
    using System;
    using Mux.Core.Models;
    using Mux.Localization;
    using TUIKit;
    using TUIKit.Input;
    using TUIKit.Modals;

    /// <summary>
    /// Composer input for the interactive shell: key handling, paste, submit, history recall, word and
    /// line editing, and slash-command routing.
    /// </summary>
    internal sealed class TuiComposerController
    {
        #region Private-Members

        private readonly ITuiShell _Shell;
        private readonly TuiContext _Context;
        private readonly TuiControllers _Controllers;
        private readonly SubmitKeyResolver _SubmitResolver = new SubmitKeyResolver();

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiComposerController"/> class.
        /// </summary>
        /// <param name="shell">The shell that hosts the terminal session. Must not be null.</param>
        /// <param name="context">The state shared by the shell and its collaborators. Must not be null.</param>
        /// <param name="controllers">The shell's collaborators, for calls between them. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        internal TuiComposerController(ITuiShell shell, TuiContext context, TuiControllers controllers)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
            _Context = context ?? throw new ArgumentNullException(nameof(context));
            _Controllers = controllers ?? throw new ArgumentNullException(nameof(controllers));
        }

        #endregion

        #region Internal-Members

        /// <summary>
        /// Pre-widget key filter: dispatches submits, command chords, completion, and editing keys, and forwards
        /// the rest to the composer.
        /// </summary>
        /// <param name="key">The key event.</param>
        /// <returns>True when the key was handled here.</returns>
        internal bool OnKeyFilter(KeyEvent key)
        {
            // Submit vs. insert-newline is resolved by TUIKit's SubmitKeyResolver: bare Enter submits,
            // Shift+Enter and Ctrl+J (the terminal-independent line-feed chord) insert a newline. Ctrl+J is
            // handled here rather than in the Ctrl switch below.
            // The steer chord (mux.steer, Ctrl+Enter unless keybindings.json rebinds it) sends the text into the
            // running turn. It is checked first because the resolver would treat a modified Enter as a submit.
            if (TuiSteerKey.Matches(_Context.Catalog, key))
            {
                _Controllers.Turns.Steering.SendComposerText();
                return true;
            }

            SubmitDecision submit = _SubmitResolver.Resolve(key);
            if (_Controllers.Completion.HandleSlashCompletionKey(key, submit)) return true;
            if (_Controllers.Completion.MentionSuggestionCount > 0 && _Controllers.Completion.HandleMentionKey(key, submit))
            {
                return true;
            }

            // Shift+Tab cycles the turn mode: normal, auto-approve, plan.
            if (key.Code == KeyCode.Tab && (key.Modifiers & KeyModifiers.Shift) != 0)
            {
                _Controllers.Turns.CycleInteractionMode();
                return true;
            }

            if (submit == SubmitDecision.Submit)
            {
                OnEnter();
                return true;
            }

            if (submit == SubmitDecision.InsertNewline)
            {
                _Context.Composer.InsertNewline();
                _Shell.RefreshComposerLayout();
                return true;
            }

            // Fallback for terminals that deliver a modified Enter as a raw carriage-return or line-feed
            // character (rune 13/10) rather than a decoded key, which the resolver classifies as Ignore.
            // Alt+Enter is intercepted by Windows Terminal for the full-screen toggle and never reaches us.
            if (TuiPresentation.IsCarriageReturn(key))
            {
                _Context.Composer.InsertNewline();
                _Shell.RefreshComposerLayout();
                return true;
            }

            // Function-key and Ctrl chords. The focused composer swallows every Ctrl+key, so command
            // chords must be dispatched here rather than through the app's command router.
            if (key.Code == KeyCode.F1)
            {
                _Shell.OpenCommandMenu();
                return true;
            }

            if (key.Code == KeyCode.F12)
            {
                _Controllers.Theme.ToggleMouseCapture();
                return true;
            }

            // Ctrl+End returns a scrolled-up transcript to the newest output; plain End stays with the composer.
            if (key.Code == KeyCode.End && (key.Modifiers & KeyModifiers.Ctrl) != 0)
            {
                _Context.Conversation.ScrollToBottom();
                return true;
            }

            // Ctrl+Backspace / Alt+Backspace delete the previous word. In the enhanced keyboard protocol
            // Ctrl+Backspace arrives as a dedicated Backspace key carrying the modifier; the control-character
            // form (0x08/0x7F, and Alt+Backspace as ESC-prefixed DEL) is handled in the Character branch below
            // for terminals without that protocol.
            if (key.Code == KeyCode.Backspace && (key.Modifiers & (KeyModifiers.Ctrl | KeyModifiers.Alt)) != 0)
            {
                DeletePreviousWord();
                return true;
            }

            // Ctrl+Delete deletes the next word.
            if (key.Code == KeyCode.Delete && (key.Modifiers & (KeyModifiers.Ctrl | KeyModifiers.Alt)) != 0)
            {
                DeleteNextWord();
                return true;
            }

            // Ctrl+Left / Ctrl+Right (CSI "1;5D" / "1;5C") and Alt+Left / Alt+Right (CSI "1;3D" / "1;3C",
            // the macOS word-jump chord) move the caret one word at a time.
            if (key.Code == KeyCode.Left && (key.Modifiers & (KeyModifiers.Ctrl | KeyModifiers.Alt)) != 0)
            {
                MoveComposerWordLeft();
                return true;
            }

            if (key.Code == KeyCode.Right && (key.Modifiers & (KeyModifiers.Ctrl | KeyModifiers.Alt)) != 0)
            {
                MoveComposerWordRight();
                return true;
            }

            // Alt+Backspace (delete previous word) arrives as the DEL/BS control character carrying the Alt
            // modifier rather than a decoded Backspace key, so it is caught here ahead of the Ctrl branch.
            if (key.Code == KeyCode.Character && (key.Modifiers & KeyModifiers.Alt) != 0
                && (key.Rune == 127 || key.Rune == 8))
            {
                DeletePreviousWord();
                return true;
            }

            // Readline word chords Alt+B / Alt+F / Alt+D (ESC b, ESC f, ESC d). macOS Terminal sends ESC b and
            // ESC f for Option+Left and Option+Right by default, so these are its word-jump keys.
            if (key.Code == KeyCode.Character && key.Modifiers == KeyModifiers.Alt)
            {
                switch (key.Rune)
                {
                    case 'b': MoveComposerWordLeft(); return true;
                    case 'f': MoveComposerWordRight(); return true;
                    case 'd': DeleteNextWord(); return true;
                }
            }

            if (key.Code == KeyCode.Character && (key.Modifiers & KeyModifiers.Ctrl) != 0)
            {
                // Ctrl+Backspace deletes the previous word (0x7F/0x08 carrying the Ctrl modifier).
                if (key.Rune == 127 || key.Rune == 8)
                {
                    DeletePreviousWord();
                    return true;
                }

                switch (char.ToLowerInvariant((char)key.Rune))
                {
                    // Ctrl+J (insert newline) is resolved above by SubmitKeyResolver before reaching here.
                    case 'q': _Shell.RequestQuit(); return true;
                    case 'l': _Controllers.Session.ClearTranscript(); return true;
                    case 'b': _Shell.ToggleSidebar(); return true;
                    case 's': _Controllers.Session.SaveSession(); return true;
                    case 'e': _Controllers.Endpoints.OpenEndpointModal(); return true;
                    case 'g': _Controllers.Turns.OpenQueueEditor(); return true;
                    case 'p': _Controllers.ModelSettings.OpenPromptEditor(); return true;

                    // Composer line-editing chords (readline / Claude Code / Codex parity). These do not
                    // collide with the command chords above, so they edit the prompt rather than dispatch.
                    case 'w': DeletePreviousWord(); return true;
                    case 'a': MoveComposerLineStart(); return true;
                    case 'u': DeleteToLineStart(); return true;
                    case 'k': DeleteToLineEnd(); return true;
                    case 'z': _Context.Composer.Undo(); _Shell.RefreshComposerLayout(); return true;
                    case 'y': _Context.Composer.Redo(); _Shell.RefreshComposerLayout(); return true;
                }

                // Swallow any other Ctrl+key so control codes never land in the composer as text.
                return true;
            }

            if (key.Code == KeyCode.Escape)
            {
                _Controllers.Turns.CancelActiveTurn();
                return true;
            }

            if (key.Code == KeyCode.Up && _Context.Composer.CaretRow == 0 && RecallPrevious())
            {
                return true;
            }

            if (key.Code == KeyCode.Down && _Context.Composer.CaretRow == ComposerLogicalLineCount() - 1 && RecallNext())
            {
                return true;
            }

            // Everything else is ordinary editing: forward to the composer and consume it so the app's
            // focus routing does not handle it a second time.
            _Context.Composer.HandleKey(key);
            _Shell.RefreshComposerLayout();
            return true;
        }

        /// <summary>
        /// Inserts bracketed-paste content into the composer as one block.
        /// </summary>
        /// <param name="text">The pasted text.</param>
        internal void OnPaste(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            // Insert verbatim at the caret; newlines are preserved so a pasted block stays one unit. Enter
            // still submits the whole composer, so a multi-line paste is sent to the model as a single prompt.
            _Context.Composer.InsertText(text);
            _Shell.RefreshComposerLayout();
        }

        /// <summary>
        /// Routes a slash-command submission to the catalog, endpoint, toast, or skill handlers.
        /// </summary>
        /// <param name="input">The submitted text, starting with <c>/</c>.</param>
        internal void RouteSlash(string input)
        {
            // Built-in and custom (hooks.json) commands win; a skill with the same name is only reached when
            // neither claims the input.
            bool handled = TryHandleEndpointCommand(input) || TryHandleToastCommand(input) || (_Context.SlashHandler != null && _Context.SlashHandler(input));
            if (!handled && !_Controllers.Skills.TryInvokeSkill(input))
            {
                _Context.Conversation.WriteLine(Text.From(Loc.T("tui.composer.unknownCommand", input)).Yellow());
            }
        }

        /// <summary>
        /// Absolute caret offset into the composer's newline-normalized text, counting each line break as a
        /// single character. Word edits and word navigation work on this flat offset so they cross line
        /// boundaries the same way the underlying editor's Backspace/DeleteForward do.
        /// </summary>
        internal int ComposerCaretOffset(string normalized)
        {
            int row = _Context.Composer.CaretRow;
            int col = _Context.Composer.CaretColumn;
            string[] lines = normalized.Split('\n');
            int offset = 0;
            for (int r = 0; r < row && r < lines.Length; r++)
            {
                offset += lines[r].Length + 1;
            }

            if (row >= 0 && row < lines.Length)
            {
                offset += Math.Min(col, lines[row].Length);
            }

            return offset;
        }

        /// <summary>
        /// The number of visual (wrapped) rows the composer occupies at its current render width, so the
        /// composer grows to fit wrapped text rather than letting it run off the right edge.
        /// </summary>
        internal int ComposerLineCount()
        {
            return _Context.Composer.VisualLineCount(ComposerWidth());
        }

        #endregion

        #region Private-Methods

        private void OnEnter()
        {
            string prompt = _Context.Composer.Text;
            if (string.IsNullOrWhiteSpace(prompt))
            {
                return;
            }

            _Context.Composer.Text = string.Empty;
            _Shell.RefreshComposerLayout();
            _Context.PromptHistory.Add(prompt);

            if (prompt.TrimStart().StartsWith("/", StringComparison.Ordinal))
            {
                RouteSlash(prompt.TrimStart());
                return;
            }

            if (_Controllers.Memory.TryQuickRemember(prompt))
            {
                return;
            }

            _Controllers.Turns.EnqueueOrRun(prompt);
        }

        private bool TryHandleEndpointCommand(string input)
        {
            string text = input.Trim();
            int space = text.IndexOfAny(new[] { ' ', '\t' });
            if (space < 0 || !text.Substring(0, space).Equals("/endpoint", StringComparison.OrdinalIgnoreCase)) return false;
            string name = text.Substring(space + 1).Trim();
            if (name.Length == 0) return false;
            foreach (EndpointConfig endpoint in TuiEndpointController.LoadEndpointsSafe())
                if (endpoint.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    _Controllers.Endpoints.SwitchEndpoint(endpoint);
                    return true;
                }
            _Context.Composer.Text = "/endpoint " + name;
            _Shell.RefreshComposerLayout();
            if (_Controllers.Completion.SlashSuggestionCount == 0) _Shell.WriteNotice(Loc.T("tui.composer.endpointNotFound", name));
            return true;
        }

        // Intentionally kept outside the catalog: diagnostic commands must not appear in menus or palettes.
        private bool TryHandleToastCommand(string input)
        {
            string trimmed = input.Trim();
            if (!trimmed.StartsWith("/toast", StringComparison.OrdinalIgnoreCase)
                || (trimmed.Length > 6 && !char.IsWhiteSpace(trimmed[6]))) return false;
            string argument = trimmed.Length > 6 ? trimmed.Substring(6).Trim() : string.Empty;
            int separator = argument.IndexOfAny(new[] { ' ', '\t' });
            string level = separator < 0 ? argument : argument.Substring(0, separator);
            string message = separator < 0 ? string.Empty : argument.Substring(separator + 1).Trim();
            if (level.Length == 0 || level == "?" || level.Equals("help", StringComparison.OrdinalIgnoreCase))
            {
                _Shell.WriteNotice(Loc.T("tui.composer.toastSeverities"));
                _Shell.WriteNotice(Loc.T("tui.composer.toastUsage"));
                return true;
            }
            NotificationSeverity severity;
            switch (level.ToLowerInvariant())
            {
                case "debug":
                case "info": severity = NotificationSeverity.Info; break;
                case "success": severity = NotificationSeverity.Success; break;
                case "warn":
                case "warning": severity = NotificationSeverity.Warning; break;
                case "error": severity = NotificationSeverity.Error; break;
                default:
                    _Shell.WriteNotice(Loc.T("tui.composer.toastUnknownSeverity", level));
                    return true;
            }
            _Shell.App.Notify(message.Length > 0 ? message : Loc.T("tui.composer.testToast", char.ToUpperInvariant(level[0]) + level.Substring(1).ToLowerInvariant()), severity);
            return true;
        }

        private bool RecallPrevious()
        {
            if (_Context.PromptHistory.TryPrevious(_Context.Composer.Text ?? string.Empty, out string entry))
            {
                _Context.Composer.Text = entry;
                _Shell.RefreshComposerLayout();
                return true;
            }

            return false;
        }

        private bool RecallNext()
        {
            if (_Context.PromptHistory.TryNext(out string entry))
            {
                _Context.Composer.Text = entry;
                _Shell.RefreshComposerLayout();
                return true;
            }

            return false;
        }

        // Ctrl+Backspace / Ctrl+W / Alt+Backspace: delete the word before the caret, crossing a line break
        // when the caret sits at the start of a line.
        private void DeletePreviousWord()
        {
            string text = _Context.Composer.Text.Replace("\r\n", "\n").Replace("\r", "\n");
            int caret = ComposerCaretOffset(text);
            int target = TuiPresentation.WordStartBefore(text, caret);
            int count = caret - target;
            if (count <= 0)
            {
                count = caret > 0 ? 1 : 0;
            }

            for (int k = 0; k < count; k++)
            {
                _Context.Composer.Backspace();
            }

            _Shell.RefreshComposerLayout();
        }

        // Ctrl+Delete: delete the word after the caret, crossing a line break at the end of a line.
        private void DeleteNextWord()
        {
            string text = _Context.Composer.Text.Replace("\r\n", "\n").Replace("\r", "\n");
            int caret = ComposerCaretOffset(text);
            int target = TuiPresentation.WordEndAfter(text, caret);
            int count = target - caret;
            if (count <= 0)
            {
                count = caret < text.Length ? 1 : 0;
            }

            for (int k = 0; k < count; k++)
            {
                _Context.Composer.DeleteForward();
            }

            _Shell.RefreshComposerLayout();
        }

        // Ctrl+Left: move the caret to the start of the previous word.
        private void MoveComposerWordLeft()
        {
            string text = _Context.Composer.Text.Replace("\r\n", "\n").Replace("\r", "\n");
            int caret = ComposerCaretOffset(text);
            int target = TuiPresentation.WordStartBefore(text, caret);
            int steps = caret - target;
            if (steps <= 0 && caret > 0)
            {
                steps = 1;
            }

            for (int k = 0; k < steps; k++)
            {
                _Context.Composer.MoveLeft();
            }

            _Shell.RefreshComposerLayout();
        }

        // Ctrl+Right: move the caret to the end of the next word.
        private void MoveComposerWordRight()
        {
            string text = _Context.Composer.Text.Replace("\r\n", "\n").Replace("\r", "\n");
            int caret = ComposerCaretOffset(text);
            int target = TuiPresentation.WordEndAfter(text, caret);
            int steps = target - caret;
            if (steps <= 0 && caret < text.Length)
            {
                steps = 1;
            }

            for (int k = 0; k < steps; k++)
            {
                _Context.Composer.MoveRight();
            }

            _Shell.RefreshComposerLayout();
        }

        // Ctrl+A: move the caret to the start of the current line.
        private void MoveComposerLineStart()
        {
            while (_Context.Composer.CaretColumn > 0)
            {
                _Context.Composer.MoveLeft();
            }

            _Shell.RefreshComposerLayout();
        }

        // Ctrl+U: delete from the caret back to the start of the current line.
        private void DeleteToLineStart()
        {
            int count = _Context.Composer.CaretColumn;
            for (int k = 0; k < count; k++)
            {
                _Context.Composer.Backspace();
            }

            _Shell.RefreshComposerLayout();
        }

        // Ctrl+K: delete from the caret to the end of the current line.
        private void DeleteToLineEnd()
        {
            _Context.Composer.KillToEndOfLine();
            _Shell.RefreshComposerLayout();
        }

        // The composer's render width: the terminal width less the prompt label column.
        private int ComposerWidth()
        {
            return Math.Max(1, _Context.Backend.Size.Width - TuiLayoutMetrics.PromptText.Length);
        }

        // The number of logical lines (newline-separated) in the composer, used for history recall so Down at
        // the last typed line steps into history regardless of soft wrapping.
        private int ComposerLogicalLineCount()
        {
            string text = _Context.Composer.Text;
            int lines = 1;
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] == '\n')
                {
                    lines++;
                }
            }

            return lines;
        }

        #endregion
    }
}
