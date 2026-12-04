namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Core.Theming;
    using Mux.Localization;
    using TUIKit;
    using TUIKit.Theming;

    /// <summary>
    /// Color palettes, themes, cursor blink, mouse capture, boundary lines, and the palette and prompt
    /// overlays drawn over each frame of the interactive shell.
    /// </summary>
    internal sealed class TuiThemeController
    {
        #region Private-Members

        /// <summary>
        /// The mux default theme: no background color, so the terminal's own background shows through.
        /// </summary>
        internal static readonly Theme MuxTheme = CreateTheme();

        private readonly ITuiShell _Shell;
        private readonly TuiContext _Context;
        private readonly TuiControllers _Controllers;
        private readonly HashSet<Color> _PromptBackgrounds = new HashSet<Color>();
        private readonly HashSet<Color> _PromptMarkers = new HashSet<Color>();
        private int _ThemeIndex;
        // The palettes the theme picker offers (built-ins, then custom palettes from settings). Index 0 is the
        // mux default, which keeps the terminal's own background; every other palette paints the whole screen.
        private List<ColorPalette> _Palettes = ColorPaletteCatalog.GetAll(null);
        private ColorPalette _CaretPalette = ColorPaletteCatalog.Resolve(ColorPaletteCatalog.DefaultId, null);
        private volatile ColorPalette? _PaintedPalette;
        private volatile bool _CursorBlink = true;
        private long _LastComposerInputMs;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiThemeController"/> class.
        /// </summary>
        /// <param name="shell">The shell that hosts the terminal session. Must not be null.</param>
        /// <param name="context">The state shared by the shell and its collaborators. Must not be null.</param>
        /// <param name="controllers">The shell's collaborators, for calls between them. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        internal TuiThemeController(ITuiShell shell, TuiContext context, TuiControllers controllers)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
            _Context = context ?? throw new ArgumentNullException(nameof(context));
            _Controllers = controllers ?? throw new ArgumentNullException(nameof(controllers));
        }

        #endregion

        #region Internal-Members

        /// <summary>
        /// Restores the persisted palettes, cursor blink, and theme so the shell opens in the user's chosen
        /// appearance.
        /// </summary>
        /// <param name="settings">The loaded settings. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="settings"/> is null.</exception>
        internal void RestorePersisted(MuxSettings settings)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            _Palettes = ColorPaletteCatalog.GetAll(settings.CustomPalettes);
            _CursorBlink = settings.CursorBlink;
            ApplyThemeByName(ColorPaletteSettings.EffectiveTuiId(settings), persist: false);
        }

        /// <summary>
        /// Records the time of the latest composer input, so the caret stays solid while the user types.
        /// </summary>
        /// <param name="nowMilliseconds">The host clock reading.</param>
        internal void NoteComposerInput(long nowMilliseconds)
        {
            Interlocked.Exchange(ref _LastComposerInputMs, nowMilliseconds);
        }

        /// <summary>
        /// Opens the color palette picker: every built-in and custom palette (the active one marked), then
        /// actions to create, edit, or delete a custom palette and to toggle the caret blink. The chosen palette
        /// is applied to the whole UI via <see cref="ApplyTheme"/> and saved as the shared <c>colorPalette</c>,
        /// so the desktop app and web dashboard open in it too.
        /// </summary>
        internal void OpenThemeSelector()
        {
            // Pick up palettes created or deleted on another surface since this shell started.
            try
            {
                ReloadPalettes();
            }
            catch (Exception)
            {
                // Keep the palettes already loaded.
            }

            List<string> labels = new List<string>();
            List<int> paletteRows = new List<int>();
            List<ColorPalette> palettes;
            int active;
            lock (_Shell.Sync)
            {
                palettes = new List<ColorPalette>(_Palettes);
                active = _ThemeIndex;
            }

            bool anyCustom = false;
            for (int i = 0; i < palettes.Count; i++)
            {
                ColorPalette palette = palettes[i];
                anyCustom |= !palette.BuiltIn;
                string marker = i == active ? "● " : "  ";
                labels.Add(marker + TuiPresentation.PaletteLabel(palette));
                paletteRows.Add(i);
            }

            labels.Add(string.Empty);
            paletteRows.Add(-1);
            labels.Add(Loc.T("tui.theme.newPalette"));
            paletteRows.Add(-2);
            if (anyCustom)
            {
                labels.Add(Loc.T("tui.theme.editPalette"));
                paletteRows.Add(-3);
                labels.Add(Loc.T("tui.theme.deletePalette"));
                paletteRows.Add(-4);
            }

            labels.Add(Loc.T(_CursorBlink ? "tui.theme.cursorBlinkRowOn" : "tui.theme.cursorBlinkRowOff"));
            paletteRows.Add(-5);

            WideSelectModal modal = WideSelectModal.Fit(Loc.T("tui.theme.paletteSelectorTitle"), labels);
            _Shell.App.Modals.Push(modal);
            _ = ResolveThemeSelectorAsync(modal, palettes, paletteRows);
        }

        /// <summary>
        /// Turns the caret blink on or off and saves the choice (<c>cursorBlink</c> in settings.json).
        /// </summary>
        internal void ToggleCursorBlink()
        {
            _CursorBlink = !_CursorBlink;
            try
            {
                MuxSettings settings = SettingsLoader.LoadSettings();
                settings.CursorBlink = _CursorBlink;
                SettingsLoader.SaveSettings(settings);
            }
            catch (Exception)
            {
                // Best-effort; the choice still applies for this session.
            }

            _Shell.App.Notify(Loc.T(_CursorBlink ? "tui.theme.cursorBlinkOn" : "tui.theme.cursorBlinkOff"), timeoutMilliseconds: 1500);
        }

        /// <summary>
        /// Applies the palette at the given index to the application and to every bound pane. The mux default
        /// (index 0) keeps the terminal's background; every other palette paints the screen, the prompt
        /// rectangle, and the caret in its own colors. The index wraps.
        /// </summary>
        /// <param name="index">The index into the palette list; wraps if out of range.</param>
        internal void ApplyTheme(int index)
        {
            lock (_Shell.Sync)
            {
                int count = _Palettes.Count;
                _ThemeIndex = ((index % count) + count) % count;
                ColorPalette palette = _Palettes[_ThemeIndex];
                bool native = string.Equals(palette.Id, ColorPaletteCatalog.DefaultId, StringComparison.Ordinal);
                Theme theme = native ? MuxTheme : TuiPalette.BuildTheme(palette);

                _CaretPalette = palette;
                _PaintedPalette = native ? null : palette;
                _Context.InputSurface = TuiPalette.InputSurfaceFor(native ? null : palette);
                _Context.CurrentPromptMarker = TuiPalette.MarkerFor(_Context.InputSurface.Background);
                _PromptBackgrounds.Add(_Context.InputSurface.Background);
                _PromptMarkers.Add(_Context.CurrentPromptMarker);

                _Shell.App.Theme = theme;
                _Context.Composer.NormalStyle = _Context.InputSurface;
                _Context.PinnedPrompt.Background = _Context.InputSurface;
                ApplyPaneBackgrounds(theme);
                _Shell.RebuildLayoutNoLock();
            }

            // Rewrite the panes so the new background repaints immediately rather than on the next content
            // change.
            RepaintPromptLabel();
            _Shell.RefreshSidebar();
            _Controllers.Completion.RefreshFooter();
        }

        /// <summary>
        /// Applies a palette by id (any built-in or custom palette) or by a legacy theme name (<c>dark</c>,
        /// <c>light</c>, <c>highcontrast</c>) and, when requested, saves it as the shared <c>colorPalette</c>.
        /// </summary>
        /// <param name="name">The palette id or legacy theme name; unknown names fall back to the mux default.</param>
        /// <param name="persist">True to save the choice to settings.json.</param>
        internal void ApplyThemeByName(string name, bool persist)
        {
            int index = IndexOfPalette(name);
            if (index < 0)
            {
                index = Math.Max(0, IndexOfPalette(ColorPaletteCatalog.FromLegacyTheme(name, fromTui: true)));
            }

            ApplyTheme(index);

            if (persist)
            {
                PersistPalette(_Palettes[_ThemeIndex].Id);
            }
        }

        /// <summary>
        /// Runs after the panes and overlays compose each frame: paints cells left at the terminal default with
        /// the active palette (painted palettes only), then redraws the composer's caret in the palette's cursor
        /// color, blinking unless cursorBlink is off.
        /// </summary>
        internal void ApplyPaletteFrame(ISurface surface)
        {
            if (!(surface is BufferSurface buffer))
            {
                return;
            }

            ColorPalette? painted = _PaintedPalette;
            ColorPalette caret = _CaretPalette;
            if (painted != null)
            {
                TuiPalette.PaintDefaults(
                    buffer,
                    TuiPalette.ToColor(painted.Colors.Background, Color.Default),
                    TuiPalette.ToColor(painted.Colors.Text, Color.Default));
            }

            Rect? bounds = _Shell.App.GetRegionContentBounds(TuiLayoutMetrics.ComposerRegion);
            if (bounds.HasValue)
            {
                bool visible = TuiPalette.CaretVisible(_Shell.App.NowMilliseconds, Interlocked.Read(ref _LastComposerInputMs), _CursorBlink);
                TuiPalette.RestyleCaret(
                    buffer,
                    bounds.Value,
                    TuiPalette.ToColor(caret.Colors.Cursor, Color.FromPalette(2)),
                    _Context.InputSurface.Background,
                    visible);
            }
        }

        /// <summary>
        /// The active palette's id (for example <c>mux</c>, <c>midnight</c>, or a custom id).
        /// </summary>
        internal string PaletteId
        {
            get
            {
                lock (_Shell.Sync)
                {
                    return _Palettes[_ThemeIndex].Id;
                }
            }
        }

        /// <summary>
        /// The number of palettes the picker offers (built-in plus custom).
        /// </summary>
        internal int PaletteCount
        {
            get
            {
                lock (_Shell.Sync)
                {
                    return _Palettes.Count;
                }
            }
        }

        /// <summary>
        /// Advances to the next palette. Retained for programmatic and test use; the interactive surface is
        /// the modal picker (<see cref="OpenThemeSelector"/>).
        /// </summary>
        internal void CycleTheme()
        {
            int next;
            lock (_Shell.Sync)
            {
                next = _ThemeIndex + 1;
            }

            ApplyTheme(next);
        }

        /// <summary>
        /// Fills every pane's blank cells with the theme background.
        /// </summary>
        /// <param name="theme">The theme.</param>
        internal void ApplyPaneBackgrounds(Theme theme)
        {
            CellStyle background = theme.Text;
            _Context.Conversation.Background = background;
            _Context.SidebarPane.Background = _PaintedPalette != null && theme.HasStyle(Theme.SidebarRole) ? theme.GetStyle(Theme.SidebarRole) : background;
            // The prompt marker shares the composer's input surface, not the theme background, so the "> " label
            // and the composer read as one continuous input rectangle across palette switches.
            _Context.PromptLabel.Background = _Context.InputSurface;
            _Context.Footer.Background = background;
        }

        /// <summary>
        /// Toggles terminal mouse capture.
        /// </summary>
        internal void ToggleMouseCapture()
        {
            bool captured = _Shell.App.ToggleMouseCapture();
            _Shell.App.Notify(
                captured
                    ? Loc.T("tui.theme.mouseCaptured")
                    : Loc.T("tui.theme.mouseReleased"),
                timeoutMilliseconds: 2500);
        }

        /// <summary>
        /// Brief confirmation after a mouse selection is copied with Ctrl+C. The clipboard write itself is
        /// handled by TUIKit (OSC 52); this just surfaces feedback so the copy is not silent.
        /// </summary>
        internal void OnTextCopied(string text)
        {
            int count = text?.Length ?? 0;
            string message = Loc.Plural("tui.theme.copied", count);
            _Shell.App.Notify(message, timeoutMilliseconds: 1500);
        }

        /// <summary>
        /// Toggles the dark-grey boundary lines on or off, rebuilds the layout so the rules get (or give
        /// back) their reserved rows, and persists the choice to <c>settings.json</c>.
        /// </summary>
        internal void ToggleBoundaries()
        {
            bool enabled;
            lock (_Shell.Sync)
            {
                _Context.ShowBoundaries = !_Context.ShowBoundaries;
                enabled = _Context.ShowBoundaries;
                _Shell.RebuildLayoutNoLock();
            }

            PersistBoundaries(enabled);
            _Shell.WriteNotice(Loc.T(enabled ? "tui.theme.boundaryLinesOn" : "tui.theme.boundaryLinesOff"));
            _Controllers.Completion.RefreshFooter();
        }

        /// <summary>
        /// Paints the optional boundary rules onto the root surface after the panes render. The row/column
        /// positions mirror the reserved gaps computed in BuildLayouts: a rule above the composer input, a
        /// rule above the queue strip (when shown), and a vertical rule in the gutter left of the sidebar.
        /// </summary>
        internal void DrawBoundaries(ISurface surface)
        {
            if (surface is BufferSurface background && !_Context.HasSubmittedPrompt && _Context.Composer.Text.Length == 0 && _Context.ConversationHistory.Count == 0)
            {
                int artWidth = _Context.CollapsedApplied ? surface.Size.Width : Math.Max(0, surface.Size.Width - TuiLayoutMetrics.SidebarWidth - TuiLayoutMetrics.SidebarGap);
                int artHeight = Math.Max(0, surface.Size.Height - _Context.ComposerHeight - 2 - _Context.QueueHeight - (_Context.ShowBoundaries ? 1 : 0) - (_Context.ShowBoundaries && _Context.QueueHeight > 0 ? 1 : 0));
                IdleMuxArtwork.Render(background.CreateView(new Rect(0, 0, artWidth, artHeight)));
            }
            RefreshPinnedPrompt(surface);
            ShadePromptRows(surface);
            if (!_Context.ShowBoundaries || surface == null)
            {
                return;
            }

            int width = surface.Size.Width;
            int height = surface.Size.Height;
            if (width < 2 || height < 4)
            {
                return;
            }

            int composerHeight;
            int queueHeight;
            bool collapsed;
            lock (_Shell.Sync)
            {
                composerHeight = _Context.ComposerHeight;
                queueHeight = _Context.QueueHeight;
                collapsed = _Context.CollapsedApplied;
            }

            const int footerHeight = 2;
            const int inputBoundary = 1;
            int queueBoundary = queueHeight > 0 ? 1 : 0;
            int reserve = composerHeight + inputBoundary + footerHeight + queueHeight + queueBoundary;

            CellStyle style = CellStyle.Default.WithForeground(Color.FromPalette(8)); // dim / dark grey

            // 1) Horizontal rule directly above the prompt input (composer).
            DrawHorizontalRule(surface, height - composerHeight - 1, width, style);

            // 2) Horizontal rule directly above the queued-messages strip, when it is shown.
            if (queueHeight > 0)
            {
                int queueOffset = composerHeight + inputBoundary + footerHeight;
                DrawHorizontalRule(surface, height - queueOffset - queueHeight - 1, width, style);
            }

            // 3) Vertical rule in the gutter to the left of the sidebar, only when the sidebar is shown.
            if (!collapsed)
            {
                int gutterX = width - TuiLayoutMetrics.SidebarWidth - 1;
                int transcriptBottom = height - reserve - 1;
                DrawVerticalRule(surface, gutterX, transcriptBottom, style);
            }
        }

        #endregion

        #region Private-Methods

        private static Theme CreateTheme()
        {
            CellStyle text = CellStyle.Default.WithForeground(Color.FromPalette(7));   // light grey, default background
            CellStyle accent = CellStyle.Default.WithForeground(Color.FromPalette(2)); // mux green
            CellStyle border = CellStyle.Default.WithForeground(Color.FromPalette(8)); // dim
            CellStyle muted = CellStyle.Default.WithForeground(Color.FromPalette(8));
            return new Theme("mux", text, accent, border, muted, false);
        }

        private async Task ResolveThemeSelectorAsync(WideSelectModal modal, List<ColorPalette> palettes, List<int> rows)
        {
            object? result = await modal.Completion.ConfigureAwait(false);
            if (!(result is int index) || index < 0 || index >= rows.Count)
            {
                return;
            }

            int row = rows[index];
            if (row >= 0)
            {
                ApplyThemeByName(palettes[row].Id, persist: true);
                return;
            }

            switch (row)
            {
                case -2:
                    await EditPaletteAsync(null).ConfigureAwait(false);
                    break;
                case -3:
                    {
                        ColorPalette? target = await PickCustomPaletteAsync(palettes, Loc.T("tui.theme.editWhich")).ConfigureAwait(false);
                        if (target != null) await EditPaletteAsync(target).ConfigureAwait(false);
                        break;
                    }

                case -4:
                    {
                        ColorPalette? target = await PickCustomPaletteAsync(palettes, Loc.T("tui.theme.deleteWhich")).ConfigureAwait(false);
                        if (target != null) DeleteCustomPalette(target);
                        break;
                    }

                case -5:
                    ToggleCursorBlink();
                    break;
            }
        }

        private async Task<ColorPalette?> PickCustomPaletteAsync(List<ColorPalette> palettes, string title)
        {
            List<ColorPalette> custom = palettes.FindAll(p => !p.BuiltIn);
            if (custom.Count == 0)
            {
                return null;
            }

            List<string> labels = custom.ConvertAll(p => TuiPresentation.PaletteLabel(p));
            WideSelectModal picker = WideSelectModal.Fit(title, labels);
            _Shell.App.Modals.Push(picker);
            object? chosen = await picker.Completion.ConfigureAwait(false);
            return chosen is int i && i >= 0 && i < custom.Count ? custom[i] : null;
        }

        private async Task EditPaletteAsync(ColorPalette? existing)
        {
            ColorPalette seed = existing ?? (_PaintedPalette ?? _CaretPalette);
            List<ColorPalette> custom;
            lock (_Shell.Sync)
            {
                custom = _Palettes.FindAll(p => !p.BuiltIn);
            }

            PaletteFormModal form = new PaletteFormModal(Loc.T(existing == null ? "tui.theme.newPaletteTitle" : "tui.theme.editPaletteTitle"), seed, existing != null, custom);
            _Shell.App.Modals.Push(form);
            object? result = await form.Completion.ConfigureAwait(false);
            if (!(result is ColorPalette palette))
            {
                return;
            }

            try
            {
                ColorPalette saved = ColorPaletteSettings.SaveCustom(palette, activate: true);
                ReloadPalettes();
                ApplyThemeByName(saved.Id, persist: false);
                _Shell.WriteNotice(Loc.T("tui.theme.saved", saved.Name, saved.Id));
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice(Loc.T("tui.theme.saveFailed", ex.Message));
            }
        }

        private void DeleteCustomPalette(ColorPalette palette)
        {
            try
            {
                string activeId;
                lock (_Shell.Sync)
                {
                    activeId = _Palettes[_ThemeIndex].Id;
                }

                if (ColorPaletteSettings.DeleteCustom(palette.Id))
                {
                    ReloadPalettes();
                    ApplyThemeByName(activeId == palette.Id ? ColorPaletteCatalog.DefaultId : activeId, persist: false);
                    _Shell.WriteNotice(Loc.T("tui.theme.deleted", palette.Name));
                }
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice(Loc.T("tui.theme.deleteFailed", ex.Message));
            }
        }

        private void ReloadPalettes()
        {
            List<ColorPalette> all = ColorPaletteCatalog.GetAll(SettingsLoader.LoadSettings().CustomPalettes);
            lock (_Shell.Sync)
            {
                // Keep pointing at the active palette by id; the list may have gained or lost entries before it.
                string activeId = _Palettes[_ThemeIndex].Id;
                _Palettes = all;
                int index = all.FindIndex(p => p.Id == activeId);
                _ThemeIndex = index >= 0 ? index : Math.Min(_ThemeIndex, all.Count - 1);
            }
        }

        private int IndexOfPalette(string? id)
        {
            string normalized = ColorPaletteCatalog.NormalizeId(id);
            lock (_Shell.Sync)
            {
                return _Palettes.FindIndex(p => p.Id == normalized);
            }
        }

        private static void PersistPalette(string id)
        {
            try
            {
                ColorPaletteSettings.SetActive(id);
            }
            catch (Exception)
            {
                // Best-effort; the palette still applies for this session.
            }
        }

        private void RepaintPromptLabel()
        {
            _Context.PromptLabel.Clear();
            _Context.PromptLabel.WriteLine(Text.From(TuiLayoutMetrics.PromptText).Green().Bold());
        }

        private static void PersistBoundaries(bool enabled)
        {
            // Best-effort persistence: a save failure must never take down the interactive session, so a
            // failed write just leaves the choice in effect for this run.
            try
            {
                MuxSettings settings = SettingsLoader.LoadSettings();
                settings.ShowBoundaryLines = enabled;
                SettingsLoader.SaveSettings(settings);
            }
            catch (Exception)
            {
            }
        }

        private void RefreshPinnedPrompt(ISurface surface)
        {
            if (!_Context.HasPinnedPrompt || !(surface is BufferSurface root)) return;
            int width = _Context.CollapsedApplied ? surface.Size.Width : Math.Max(0, surface.Size.Width - TuiLayoutMetrics.SidebarWidth - TuiLayoutMetrics.SidebarGap);
            int reserve = _Context.ComposerHeight + 2 + _Context.QueueHeight + (_Context.ShowBoundaries ? 1 : 0)
                + (_Context.ShowBoundaries && _Context.QueueHeight > 0 ? 1 : 0);
            int height = surface.Size.Height - reserve;
            if (width <= 0 || height <= 1) return;

            // Test the viewport without a header so the header itself cannot force the prompt offscreen.
            CellBuffer probe = new CellBuffer(width, height);
            _Context.Conversation.Render(new BufferSurface(probe));
            bool visible = false;
            for (int y = 0; y < height && !visible; y++)
                for (int x = 0; x < width; x++)
                    if (_PromptMarkers.Contains(probe.Get(x, y).Style.Background)) { visible = true; break; }
            bool pinned = !visible;
            bool changed = _Context.PromptPinned != pinned;
            if (changed)
            {
                lock (_Shell.Sync)
                {
                    _Context.PromptPinned = pinned;
                    _Shell.RebuildLayoutNoLock();
                }
            }
            int offset = pinned ? 1 : 0;
            if (changed)
            {
                _Context.Conversation.Render(root.CreateView(new Rect(0, offset, width, height - offset)));
                if (pinned) new PinnedPromptView(_Context.PinnedPrompt).Render(root.CreateView(new Rect(0, 0, width, 1)));
            }
            else if (pinned)
            {
                // Restore the pane's viewport dimensions after the probe without replacing selection highlights.
                _Context.Conversation.Render(new BufferSurface(new CellBuffer(width, height - offset)));
            }
        }

        private void ShadePromptRows(ISurface surface)
        {
            if (!(surface is BufferSurface readable)) return;
            int width = _Context.CollapsedApplied ? surface.Size.Width : Math.Max(0, surface.Size.Width - TuiLayoutMetrics.SidebarWidth - TuiLayoutMetrics.SidebarGap);
            int bottom = surface.Size.Height - _Context.ComposerHeight - 2 - _Context.QueueHeight;
            for (int y = 0; y < Math.Max(0, bottom); y++)
            {
                bool promptRow = false;
                for (int x = 0; x < width; x++)
                    if (_PromptBackgrounds.Contains(readable.Get(x, y).Style.Background) || _PromptMarkers.Contains(readable.Get(x, y).Style.Background)) { promptRow = true; break; }
                if (!promptRow) continue;
                for (int x = 0; x < width; x++)
                {
                    Cell cell = readable.Get(x, y);
                    if (!cell.IsContinuation)
                        surface.Set(x, y, Cell.Glyph(cell.Grapheme, cell.Style.WithBackground(_Context.InputSurface.Background), cell.Width));
                }
            }
        }

        private static void DrawHorizontalRule(ISurface surface, int row, int width, CellStyle style)
        {
            if (row < 0 || row >= surface.Size.Height)
            {
                return;
            }

            surface.DrawText(0, row, new string('─', Math.Max(0, Math.Min(width, surface.Size.Width))), style);
        }

        private static void DrawVerticalRule(ISurface surface, int col, int bottomRow, CellStyle style)
        {
            if (col < 0 || col >= surface.Size.Width)
            {
                return;
            }

            int bottom = Math.Min(bottomRow, surface.Size.Height - 1);
            for (int y = 0; y <= bottom; y++)
            {
                surface.DrawText(col, y, "│", style);
            }
        }

        #endregion
    }
}
