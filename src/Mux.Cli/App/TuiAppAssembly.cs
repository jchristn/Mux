namespace Mux.Cli.App
{
    using TUIKit;
    using TUIKit.Content;
    using TUIKit.Hosting;
    using TUIKit.Input;
    using TUIKit.Terminal;
    using TUIKit.Widgets;

    /// <summary>
    /// Assembles the TUIKit application that hosts the shell, in the order the shell's constructor needs: the
    /// application itself, then its region widgets, then its commands and input handling.
    /// </summary>
    internal static class TuiAppAssembly
    {
        /// <summary>
        /// Creates the application and sets its mouse, theme, and overlay behavior.
        /// </summary>
        /// <param name="backend">The terminal backend.</param>
        /// <param name="controllers">The shell's collaborators.</param>
        /// <returns>The application.</returns>
        internal static TuiApplication CreateApplication(ITerminalBackend backend, TuiControllers controllers)
        {
            TuiApplication app = new TuiApplication(backend);
            app.CtrlCPolicy = CtrlCPolicy.DoubleTapToExit;
            app.MouseCaptureEnabled = true; // always on by default; F12 hands the mouse back for native text selection
            app.MouseTextSelectionEnabled = true; // click-drag selects within a pane; Ctrl+C copies the selection
            app.TextCopied += controllers.Theme.OnTextCopied;
            app.Theme = TuiThemeController.MuxTheme; // no background color; the terminal's own background shows through
            app.AutoRenderNotifications = false;
            app.RenderOverlay = surface =>
            {
                controllers.Theme.DrawBoundaries(surface);
                SeverityToastRenderer.Render(surface, app.Notifications, app.NowMilliseconds);
                controllers.Theme.ApplyPaletteFrame(surface);
            };
            return app;
        }

        /// <summary>
        /// Writes the prompt label, binds every region to its widget, and paints the pane backgrounds.
        /// </summary>
        /// <param name="app">The TUIKit application.</param>
        /// <param name="context">The state shared by the shell and its collaborators.</param>
        /// <param name="controllers">The shell's collaborators.</param>
        /// <param name="queueStrip">The queue strip.</param>
        internal static void BindRegions(TuiApplication app, TuiContext context, TuiControllers controllers, TuiQueueStrip queueStrip)
        {
            context.PromptLabel.WriteLine(Text.From(TuiLayoutMetrics.PromptText).Green().Bold());

            app.BindPane(TuiLayoutMetrics.TranscriptRegion, context.Conversation);
            app.Bind("pinnedprompt", new PinnedPromptView(context.PinnedPrompt));
            context.PinnedPrompt.Background = context.InputSurface;
            app.BindPane(TuiLayoutMetrics.SidebarRegion, context.SidebarPane);
            app.BindPane(TuiLayoutMetrics.PromptLabelRegion, context.PromptLabel);
            app.Bind(TuiLayoutMetrics.FooterRegion, new FooterView(context, controllers));
            app.BindPane(TuiLayoutMetrics.QueueRegion, queueStrip.Pane);
            app.Bind(TuiLayoutMetrics.ComposerRegion, context.Composer);

            // Fill every pane's blank cells with the theme background so the rectangles conform to the
            // active theme (the mux default is transparent, so this is a no-op until a theme is selected).
            controllers.Theme.ApplyPaneBackgrounds(TuiThemeController.MuxTheme);
        }

        /// <summary>
        /// Registers the commands with the user's key overrides, and routes slash commands, keys, and pastes.
        /// </summary>
        /// <param name="app">The TUIKit application.</param>
        /// <param name="shell">The shell the commands act on.</param>
        /// <param name="context">The state shared by the shell and its collaborators.</param>
        /// <param name="controllers">The shell's collaborators.</param>
        /// <returns>The catalog-derived menu bar.</returns>
        internal static MenuBar BindCommandsAndInput(TuiApplication app, MuxTuiApp shell, TuiContext context, TuiControllers controllers)
        {
            TuiCommandCatalogBuilder.Register(context.Catalog, shell, controllers, context.PluginRegistry);

            // Apply user keybinding overrides (~/.mux/keybindings.json) before wiring the surfaces so the
            // key bindings, menu, and footer all reflect the customized chords. An unparseable chord is
            // dropped rather than allowed to crash the shell.
            context.Catalog.ApplyOverrides(TuiCommandCatalogBuilder.LoadValidatedKeybindingOverrides());
            context.Catalog.ApplyTo(app);
            MenuBar menuBar = MenuBarBuilder.Build(context.Catalog);
            context.SlashHandler = new SlashCommandParser(context.Catalog).TryHandle;

            // Own input via the pre-widget KeyFilter. The composer (a focusable TextEditor) would otherwise consume
            // Enter and every Ctrl+key before they reached us, so we dispatch submits, chords, and edits ourselves
            // and forward the remaining keys to the composer. Modals and the Ctrl+C policy still run first.
            app.KeyFilter = controllers.Composer.OnKeyFilter;

            // Bracketed paste delivers pasted content as one event rather than a stream of key presses, so
            // a multi-line paste (its embedded newlines and all) lands in the composer as a single block and
            // is sent as one prompt. InsertText normalizes CRLF/CR to LF. Without this, the paste event is
            // dropped and the text never appears.
            app.PasteReceived += controllers.Composer.OnPaste;
            return menuBar;
        }
    }
}
