namespace Mux.Cli.App
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Settings;
    using Mux.Localization;

    /// <summary>
    /// Runs the shell: the startup work ahead of the first frame, the splash, the once-a-second loop tick, and the TUIKit
    /// input and render loop.
    /// </summary>
    internal sealed class TuiRunLoop
    {
        #region Private-Members

        private readonly ITuiShell _Shell;
        private readonly TuiContext _Context;
        private readonly TuiControllers _Controllers;
        private readonly TuiLayoutController _Layout;
        private TimeSpan _SplashDuration;
        private Timer? _LoopTimer;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiRunLoop"/> class.
        /// </summary>
        /// <param name="shell">The shell surface. Must not be null.</param>
        /// <param name="context">The state shared by the shell and its collaborators. Must not be null.</param>
        /// <param name="controllers">The shell's collaborators. Must not be null.</param>
        /// <param name="layout">The layout controller. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        internal TuiRunLoop(ITuiShell shell, TuiContext context, TuiControllers controllers, TuiLayoutController layout)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
            _Context = context ?? throw new ArgumentNullException(nameof(context));
            _Controllers = controllers ?? throw new ArgumentNullException(nameof(controllers));
            _Layout = layout ?? throw new ArgumentNullException(nameof(layout));
        }

        #endregion

        #region Internal-Members

        /// <summary>
        /// Opens the startup splash modal.
        /// </summary>
        /// <param name="splashDuration">How long the splash stays up once the loop runs, or null for 2.5 seconds.</param>
        internal void ShowSplash(TimeSpan? splashDuration)
        {
            // Terminal.app draws block glyphs from the font with gaps between rows; there the wordmark is drawn
            // as filled cells above the splash text instead.
            MuxBoxModal splash = Mux.Core.Branding.BlockArt.TerminalMode() == Mux.Core.Branding.BlockArtMode.Cells
                ? new MuxBoxModal("mux", MuxBanner.SplashText(Defaults.ProductVersion), Loc.T("tui.app.pressAnyKey"), centered: true, blockArt: MuxBanner.WordmarkLines())
                : new MuxBoxModal("mux", MuxBanner.SplashLines(Defaults.ProductVersion), Loc.T("tui.app.pressAnyKey"), centered: true);
            _SplashDuration = splashDuration ?? TimeSpan.FromSeconds(2.5);
            _Context.SplashModal = splash;
            _Shell.App.Modals.Push(splash);
        }

        /// <summary>
        /// Runs the interactive input and render loop until the user quits or the token is cancelled,
        /// while a background monitor keeps the layout responsive to terminal-size changes.
        /// </summary>
        /// <param name="cancellationToken">A token used to stop the loop.</param>
        /// <returns>A task that completes when the loop exits.</returns>
        internal async Task RunAsync(CancellationToken cancellationToken)
        {
            using (CancellationTokenSource loopCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _Shell.ShutdownToken))
            {
                Task monitor = _Layout.MonitorResponsiveAsync(loopCts.Token);
                try
                {
                    // Warm the starting endpoint's model on launch, the same load/validate step an endpoint
                    // switch performs, so lazily loading backends (Ollama) are pulled into memory and hosted
                    // credentials/URLs are validated before the first turn. Runs in the background and surfaces
                    // its outcome as a notice, exactly like a switch.
                    _Controllers.Endpoints.WarmInitialModel();

                    // Submit the startup prompt (if any) before entering the loop. Runs on this thread, so it
                    // is ordered ahead of any input; the echo and thinking indicator buffer into the panes and
                    // flush on the first rendered frame, exactly as a typed prompt would.
                    _Controllers.Turns.SubmitInitialPrompt();

                    // Mirror the current conversation so runs on other surfaces sync in automatically, and follow
                    // configuration changes made anywhere (endpoints, prompts, MCP servers).
                    _Controllers.Session.StartSessionMirror(_Context.JobManager.SessionId);
                    _Controllers.ConfigWatch.Start();

                    // The splash closes by itself after a short moment; any key still closes it sooner.
                    if (_Context.SplashModal != null)
                    {
                        MuxBoxModal splash = _Context.SplashModal;
                        _ = Task.Delay(_SplashDuration, loopCts.Token).ContinueWith(
                            (Task delay) =>
                            {
                                if (delay.IsCanceled) return;
                                _Shell.App.Post(() =>
                                {
                                    // TUIKit only prunes closed modals after input, so remove it here.
                                    splash.Dismiss();
                                    _Shell.App.Modals.RemoveClosed();
                                });
                            },
                            TaskScheduler.Default);
                    }

                    // Check once a second for due loop iterations (and keep the sidebar countdown current).
                    if (_Context.Loops != null)
                    {
                        _LoopTimer = new Timer(_ => _Controllers.Loops.OnLoopTick(), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
                    }

                    // First run: with no usable endpoint and setup not yet completed, guide the user through
                    // defining an endpoint, checking connectivity, and sending a first prompt. Deferred until
                    // after the startup splash is dismissed so the wizard renders in its place, never stacked
                    // on top of it.
                    _Controllers.Wizard.StartFirstRunWizardWhenReady();

                    await _Shell.App.RunAsync(loopCts.Token).ConfigureAwait(false);
                }
                finally
                {
                    if (_Context.Mirror != null) { _ = _Context.Mirror.DisposeAsync(); }
                    loopCts.Cancel();
                    try
                    {
                        await monitor.ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                    }
                }
            }
        }

        /// <summary>
        /// Stops the once-a-second loop tick. Safe to call when it never started.
        /// </summary>
        internal void StopLoopTimer()
        {
            try { _LoopTimer?.Dispose(); } catch (Exception) { }
        }

        #endregion
    }
}
