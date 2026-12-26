namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using Mux.Localization;
    using TUIKit;
    using TUIKit.Input;
    using TUIKit.Unicode;
    using TUIKit.Widgets;

    /// <summary>
    /// The footer region: the key hints, plus a "Jump to bottom" control on the row above them while the
    /// transcript is scrolled up. The control uses the footer's spacer row, so showing it never moves the layout.
    /// Thread-safe.
    /// </summary>
    internal sealed class FooterView : IWidget, IMouseAware
    {
        #region Private-Members

        private readonly TuiContext _Context;
        private readonly TuiControllers _Controllers;
        private readonly object _Sync = new object();
        private Rect _ControlRect;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="FooterView"/> class.
        /// </summary>
        /// <param name="context">The state shared by the shell and its collaborators. Must not be null.</param>
        /// <param name="controllers">The shell's collaborators. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        internal FooterView(TuiContext context, TuiControllers controllers)
        {
            _Context = context ?? throw new ArgumentNullException(nameof(context));
            _Controllers = controllers ?? throw new ArgumentNullException(nameof(controllers));
        }

        #endregion

        #region Public-Methods

        /// <inheritdoc/>
        public Size Measure(Size available) => _Context.Footer.Measure(available);

        /// <inheritdoc/>
        public void Render(ISurface surface)
        {
            ArgumentNullException.ThrowIfNull(surface);
            _Context.Footer.Render(surface);

            Rect control = default;
            int width = surface.Size.Width;
            if (width > 0 && surface.Size.Height > 1 && !_Context.Conversation.IsAtBottom && !SuggestionsNeedBothRows(width))
            {
                string label = TextFit.Ellipsize(BuildLabel(_Context.Conversation.NewSinceDetached), width);
                int labelWidth = Math.Min(width, TextFit.Width(label));
                control = new Rect((width - labelWidth) / 2, 0, labelWidth, 1);

                // On a narrow terminal the hints wrap onto this row; clear it so the control stands alone.
                CellStyle background = _Context.Footer.Background;
                surface.Fill(new Rect(0, 0, width, 1), Cell.Blank(background));
                surface.DrawText(control.X, 0, label, background.WithAttribute(CellAttributes.Reverse, true).WithAttribute(CellAttributes.Bold, true));
            }

            lock (_Sync)
            {
                _ControlRect = control;
            }
        }

        /// <summary>
        /// Jumps to the bottom of the transcript on a left click on the control, and scrolls the transcript on a
        /// wheel event.
        /// </summary>
        /// <param name="mouse">The mouse event in footer-local coordinates. Must not be null.</param>
        /// <returns><c>true</c> when the event was used; otherwise <c>false</c>.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="mouse"/> is null.</exception>
        public bool HandleMouse(MouseEvent mouse)
        {
            ArgumentNullException.ThrowIfNull(mouse);
            if (mouse.Kind == MouseEventKind.Wheel)
            {
                return _Context.Conversation.HandleMouse(mouse);
            }

            if (mouse.Kind != MouseEventKind.Press || mouse.Button != MouseButton.Left)
            {
                return false;
            }

            lock (_Sync)
            {
                if (_ControlRect.Width <= 0 || !_ControlRect.Contains(new Point(mouse.X, mouse.Y)))
                {
                    return false;
                }
            }

            _Context.Conversation.ScrollToBottom();
            return true;
        }

        #endregion

        #region Private-Methods

        private static string BuildLabel(int newLines)
        {
            string label = " ↓ " + Loc.T("tui.completion.jumpToBottom");
            if (newLines > 0)
            {
                label += " · " + Loc.Plural("tui.completion.jumpNewLines", newLines);
            }

            return label + " · " + TuiCompletionController.ModifierLabel(KeyModifiers.Ctrl) + "+End "; // i18n: ignore
        }

        // Completion choices matter more than the control while the user is picking one, so when they wrap onto
        // the control's row they keep it.
        private bool SuggestionsNeedBothRows(int width)
        {
            if (_Controllers.Completion.SlashSuggestionCount == 0 && _Controllers.Completion.MentionSuggestionCount == 0)
            {
                return false;
            }

            IReadOnlyList<string> lines = _Context.Footer.SnapshotPlainLines();
            return lines.Count > 0 && Graphemes.MeasureWidth(lines[lines.Count - 1]) > width;
        }

        #endregion
    }
}
