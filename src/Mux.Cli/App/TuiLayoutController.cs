namespace Mux.Cli.App
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;
    using TUIKit.Layout;

    /// <summary>
    /// Builds the shell's expanded and collapsed layouts and applies the one that fits: the responsive width rule, the
    /// manual sidebar toggle, and the composer and queue heights. Layout state is guarded by <see cref="ITuiShell.Sync"/>.
    /// </summary>
    internal sealed class TuiLayoutController
    {
        #region Private-Members

        private readonly ITuiShell _Shell;
        private readonly TuiContext _Context;
        private readonly TuiControllers _Controllers;
        private Layout _ExpandedLayout = null!;
        private Layout _CollapsedLayout = null!;
        private bool _ManualCollapsed;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiLayoutController"/> class.
        /// </summary>
        /// <param name="shell">The shell surface. Must not be null.</param>
        /// <param name="context">The state shared by the shell and its collaborators. Must not be null.</param>
        /// <param name="controllers">The shell's collaborators. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        internal TuiLayoutController(ITuiShell shell, TuiContext context, TuiControllers controllers)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
            _Context = context ?? throw new ArgumentNullException(nameof(context));
            _Controllers = controllers ?? throw new ArgumentNullException(nameof(controllers));
        }

        #endregion

        #region Internal-Members

        /// <summary>
        /// Builds both layout variants for the given heights without applying either.
        /// </summary>
        /// <param name="composerHeight">The composer height in rows.</param>
        /// <param name="queueHeight">The queue strip height in rows; zero leaves the strip out.</param>
        internal void BuildLayouts(int composerHeight, int queueHeight)
        {
            int promptWidth = TuiLayoutMetrics.PromptText.Length;

            // Bottom rows, from the bottom up: composer (composerHeight) · footer (2 rows: a blank spacer
            // above the hint so the transcript never butts into the prompt area) · queue strip (queueHeight,
            // zero when empty). The transcript fills whatever remains above them. When boundary lines are on,
            // one empty row is reserved above the composer (the input rule) and one above the queue strip
            // (the queue rule); those rows carry no pane content and are painted by DrawBoundaries.
            const int footerHeight = 2;
            int inputBoundary = _Context.ShowBoundaries ? 1 : 0;
            int queueBoundary = (_Context.ShowBoundaries && queueHeight > 0) ? 1 : 0;
            int reserve = composerHeight + inputBoundary + footerHeight + queueHeight + queueBoundary;
            int footerOffset = composerHeight + inputBoundary;
            int queueOffset = footerOffset + footerHeight;

            LayoutBuilder expanded = Layout.Create()
                .Add(TuiLayoutMetrics.TranscriptRegion, r => r.FillWidth(0, TuiLayoutMetrics.SidebarWidth + TuiLayoutMetrics.SidebarGap).FillHeight(_Context.PromptPinned ? 1 : 0, reserve).WithPadding(0))
                .Add(TuiLayoutMetrics.SidebarRegion, r => r.RightAnchored(0, TuiLayoutMetrics.SidebarWidth).FillHeight(0, reserve).WithPadding(0))
                .Add(TuiLayoutMetrics.FooterRegion, r => r.FillWidth().BottomAnchored(footerOffset, footerHeight).WithPadding(0))
                .Add(TuiLayoutMetrics.PromptLabelRegion, r => r.LeftAnchored(0, promptWidth).BottomAnchored(0, composerHeight).Background(_Context.InputSurface.Background).WithPadding(0))
                .Add(TuiLayoutMetrics.ComposerRegion, r => r.FillWidth(promptWidth, 0).BottomAnchored(0, composerHeight).WithPadding(0));
            if (queueHeight > 0)
            {
                expanded.Add(TuiLayoutMetrics.QueueRegion, r => r.FillWidth(0, TuiLayoutMetrics.SidebarWidth + TuiLayoutMetrics.SidebarGap).BottomAnchored(queueOffset, queueHeight).WithPadding(0));
            }

            if (_Context.PromptPinned) expanded.Add("pinnedprompt", r => r.FillWidth(0, TuiLayoutMetrics.SidebarWidth + TuiLayoutMetrics.SidebarGap).TopAnchored(0, 1).Background(_Context.InputSurface.Background).WithPadding(0));
            _ExpandedLayout = expanded.Build();

            LayoutBuilder collapsed = Layout.Create()
                .Add(TuiLayoutMetrics.TranscriptRegion, r => r.FillWidth().FillHeight(_Context.PromptPinned ? 1 : 0, reserve).WithPadding(0))
                .Add(TuiLayoutMetrics.FooterRegion, r => r.FillWidth().BottomAnchored(footerOffset, footerHeight).WithPadding(0))
                .Add(TuiLayoutMetrics.PromptLabelRegion, r => r.LeftAnchored(0, promptWidth).BottomAnchored(0, composerHeight).Background(_Context.InputSurface.Background).WithPadding(0))
                .Add(TuiLayoutMetrics.ComposerRegion, r => r.FillWidth(promptWidth, 0).BottomAnchored(0, composerHeight).WithPadding(0));
            if (queueHeight > 0)
            {
                collapsed.Add(TuiLayoutMetrics.QueueRegion, r => r.FillWidth().BottomAnchored(queueOffset, queueHeight).WithPadding(0));
            }

            if (_Context.PromptPinned) collapsed.Add("pinnedprompt", r => r.FillWidth().TopAnchored(0, 1).Background(_Context.InputSurface.Background).WithPadding(0));
            _CollapsedLayout = collapsed.Build();
        }

        /// <summary>
        /// Toggles the manual sidebar collapse and re-applies the responsive layout.
        /// </summary>
        internal void ToggleSidebar()
        {
            lock (_Shell.Sync)
            {
                _ManualCollapsed = !_ManualCollapsed;
            }

            ApplyResponsiveLayout();
        }

        /// <summary>
        /// Applies the collapsed or expanded layout based on the manual toggle and the current terminal
        /// width. Idempotent; safe to call from the render loop or from tests after a resize.
        /// </summary>
        internal void ApplyResponsiveLayout()
        {
            lock (_Shell.Sync)
            {
                bool shouldCollapse = _ManualCollapsed || _Context.Backend.Size.Width < TuiLayoutMetrics.CollapseThreshold;
                if (shouldCollapse == _Context.CollapsedApplied && _Shell.App.Layout != null)
                {
                    return;
                }

                _Shell.App.Layout = shouldCollapse ? _CollapsedLayout : _ExpandedLayout;
                _Context.CollapsedApplied = shouldCollapse;
            }
        }

        /// <summary>
        /// Re-applies the responsive layout every 150 milliseconds until the token is cancelled.
        /// </summary>
        /// <param name="cancellationToken">Stops the monitor.</param>
        /// <returns>A task that completes when the monitor stops.</returns>
        internal async Task MonitorResponsiveAsync(CancellationToken cancellationToken)
        {
            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    ApplyResponsiveLayout();
                    await Task.Delay(150, cancellationToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
            }
        }

        /// <summary>
        /// Grows or shrinks the composer to fit its current line count (up to a cap), so Ctrl+J newlines are
        /// visible as they are typed. Called after any composer edit; rebuilds the layout only on a change.
        /// </summary>
        internal void RefreshComposerLayout()
        {
            _Controllers.Theme.NoteComposerInput(_Shell.App.NowMilliseconds);
            _Controllers.Completion.UpdateSlashSuggestions();
            _Controllers.Completion.UpdateMentionSuggestions();

            int desired = Math.Clamp(_Controllers.Composer.ComposerLineCount(), 1, TuiLayoutMetrics.MaxComposerRows);
            lock (_Shell.Sync)
            {
                if (desired == _Context.ComposerHeight)
                {
                    return;
                }

                _Context.ComposerHeight = desired;
                RebuildLayoutNoLock();
            }
        }

        /// <summary>
        /// Rebuilds both layout variants from the current composer/queue heights and re-applies the active
        /// one. Caller must hold <see cref="ITuiShell.Sync"/>.
        /// </summary>
        internal void RebuildLayoutNoLock()
        {
            BuildLayouts(_Context.ComposerHeight, _Context.QueueHeight);
            bool collapse = _ManualCollapsed || _Context.Backend.Size.Width < TuiLayoutMetrics.CollapseThreshold;
            _Shell.App.Layout = collapse ? _CollapsedLayout : _ExpandedLayout;
            _Context.CollapsedApplied = collapse;
        }

        #endregion
    }
}
