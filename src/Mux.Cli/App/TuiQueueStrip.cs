namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using Mux.Localization;
    using TUIKit;
    using TUIKit.Content;

    /// <summary>
    /// The strip above the composer that lists the prompts queued behind the running turn.
    /// </summary>
    internal sealed class TuiQueueStrip
    {
        #region Private-Members

        private readonly ITuiShell _Shell;
        private readonly TuiContext _Context;
        private readonly Pane _QueuePane = new Pane(TuiLayoutMetrics.QueueRegion);

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiQueueStrip"/> class.
        /// </summary>
        /// <param name="shell">The shell surface. Must not be null.</param>
        /// <param name="context">The state shared by the shell and its collaborators. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        internal TuiQueueStrip(ITuiShell shell, TuiContext context)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
            _Context = context ?? throw new ArgumentNullException(nameof(context));
        }

        #endregion

        #region Internal-Members

        /// <summary>The pane the strip is written to.</summary>
        internal Pane Pane => _QueuePane;

        /// <summary>
        /// Renders the pending-prompt strip above the composer and resizes it to fit, so an empty queue
        /// takes no space and a growing queue pushes the transcript up. Called whenever the queue changes.
        /// </summary>
        internal void Update()
        {
            List<string> queued;
            bool paused;
            lock (_Shell.Sync)
            {
                queued = new List<string>(_Context.PendingPrompts);
                paused = _Context.QueuePaused;

                // Rows: a blank spacer, the header, then one row per queued prompt (capped).
                int desired = queued.Count == 0 ? 0 : Math.Min(queued.Count + 2, TuiLayoutMetrics.MaxQueueStripRows);
                if (desired != _Context.QueueHeight)
                {
                    _Context.QueueHeight = desired;
                    _Shell.RebuildLayoutNoLock();
                }
            }

            RenderQueueStrip(queued, paused);
        }

        #endregion

        #region Private-Methods

        private void RenderQueueStrip(List<string> queued, bool paused)
        {
            _QueuePane.Clear();
            if (queued.Count == 0)
            {
                return;
            }

            // A blank spacer above the header so the transcript never butts into the queue strip.
            _QueuePane.WriteLine(Text.From(string.Empty));

            _QueuePane.WriteLine(Text.From(Loc.Plural("tui.queue.stripHeader", queued.Count, Loc.T(paused ? "tui.queue.stripPaused" : "tui.queue.stripEditHint"))).Yellow().Bold());

            // A spacer row and a header row, then up to MaxQueueStripRows-2 prompt rows; the last row
            // summarizes any excess.
            int promptRows = TuiLayoutMetrics.MaxQueueStripRows - 2;
            if (queued.Count <= promptRows)
            {
                for (int i = 0; i < queued.Count; i++)
                {
                    _QueuePane.WriteLine(Text.From($"  {i + 1}. {TuiPresentation.PromptPreview(queued[i])}").Dim());
                }

                return;
            }

            for (int i = 0; i < promptRows - 1; i++)
            {
                _QueuePane.WriteLine(Text.From($"  {i + 1}. {TuiPresentation.PromptPreview(queued[i])}").Dim());
            }

            _QueuePane.WriteLine(Text.From(Loc.Plural("tui.queue.stripMore", queued.Count - (promptRows - 1))).Dim());
        }

        #endregion
    }
}
