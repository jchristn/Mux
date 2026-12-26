namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using TUIKit;
    using TUIKit.Testing;
    using TUIKit.Widgets;

    /// <summary>
    /// Consistent reads of the shell's state for its public properties, and plain-text snapshots of its panes for tests.
    /// Values a turn can change are read under <see cref="ITuiShell.Sync"/>.
    /// </summary>
    internal sealed class TuiShellInspector
    {
        #region Private-Members

        private readonly ITuiShell _Shell;
        private readonly TuiContext _Context;
        private readonly TuiControllers _Controllers;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiShellInspector"/> class.
        /// </summary>
        /// <param name="shell">The shell surface. Must not be null.</param>
        /// <param name="context">The state shared by the shell and its collaborators. Must not be null.</param>
        /// <param name="controllers">The shell's collaborators. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        internal TuiShellInspector(ITuiShell shell, TuiContext context, TuiControllers controllers)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
            _Context = context ?? throw new ArgumentNullException(nameof(context));
            _Controllers = controllers ?? throw new ArgumentNullException(nameof(controllers));
        }

        #endregion

        #region Internal-Members

        /// <summary>
        /// The ids of the turn jobs run so far, in order. Each conversation turn is executed as one job.
        /// </summary>
        internal IReadOnlyList<string> JobIds
        {
            get
            {
                lock (_Shell.Sync)
                {
                    return new List<string>(_Context.TurnJobIds);
                }
            }
        }

        /// <summary>
        /// The id of the currently running turn's job, or the most recently run turn's job when idle;
        /// null before the first turn.
        /// </summary>
        internal string? FocusedJobId
        {
            get
            {
                lock (_Shell.Sync)
                {
                    if (_Context.ActiveJob != null)
                    {
                        return _Context.ActiveJob.Id;
                    }

                    return _Context.TurnJobIds.Count > 0 ? _Context.TurnJobIds[_Context.TurnJobIds.Count - 1] : null;
                }
            }
        }

        /// <summary>
        /// Whether a turn is currently running.
        /// </summary>
        internal bool IsBusy
        {
            get
            {
                lock (_Shell.Sync)
                {
                    return _Context.TurnInFlight;
                }
            }
        }

        /// <summary>
        /// The number of prompts queued behind the running turn.
        /// </summary>
        internal int QueuedCount
        {
            get
            {
                lock (_Shell.Sync)
                {
                    return _Context.PendingPrompts.Count;
                }
            }
        }

        /// <summary>
        /// The number of turns started this session.
        /// </summary>
        internal int TurnCount
        {
            get
            {
                lock (_Shell.Sync)
                {
                    return _Context.TurnJobIds.Count;
                }
            }
        }

        /// <summary>
        /// Whether the sidebar is currently collapsed (manually or by the responsive width rule).
        /// </summary>
        internal bool IsSidebarCollapsed
        {
            get
            {
                lock (_Shell.Sync)
                {
                    return _Context.CollapsedApplied;
                }
            }
        }

        /// <summary>
        /// The name of the currently active endpoint (updated when the user switches).
        /// </summary>
        internal string ActiveEndpointName
        {
            get
            {
                lock (_Shell.Sync)
                {
                    return _Context.EndpointName;
                }
            }
        }

        /// <summary>
        /// The current height of the composer region in rows (grows with multi-line input). Test helper.
        /// </summary>
        internal int ComposerRowCount
        {
            get
            {
                lock (_Shell.Sync)
                {
                    return _Context.ComposerHeight;
                }
            }
        }

        /// <summary>
        /// Whether queue processing is currently paused (the queue editor is open). Test helper.
        /// </summary>
        internal bool IsQueuePaused
        {
            get
            {
                lock (_Shell.Sync)
                {
                    return _Context.QueuePaused;
                }
            }
        }

        /// <summary>
        /// Returns a plain-text snapshot of the conversation transcript. Test helper.
        /// </summary>
        /// <returns>The committed transcript lines without styling.</returns>
        internal IReadOnlyList<string> TranscriptSnapshot()
        {
            lock (_Shell.Sync)
            {
                return _Context.Conversation.SnapshotPlainLines();
            }
        }

        /// <summary>
        /// Returns a plain-text snapshot of the sidebar lines. Test helper.
        /// </summary>
        /// <returns>The committed sidebar lines without styling.</returns>
        internal IReadOnlyList<string> SidebarSnapshot()
        {
            return _Context.SidebarPane.SnapshotPlainLines();
        }

        /// <summary>
        /// Returns a plain-text snapshot of the footer lines. Test helper.
        /// </summary>
        /// <returns>The committed footer lines without styling.</returns>
        internal IReadOnlyList<string> FooterSnapshot()
        {
            return _Context.Footer.SnapshotPlainLines();
        }

        /// <summary>
        /// Renders a single region's widget into a fresh cell buffer of the given size and returns its
        /// text grid (via TUIKit's own render path). Deterministic golden-snapshot helper for tests.
        /// Unknown region ids or non-positive dimensions return an empty string.
        /// </summary>
        /// <param name="regionId">One of the shell region ids (transcript/sidebar/composer/footer).</param>
        /// <param name="width">The capture width in cells.</param>
        /// <param name="height">The capture height in cells.</param>
        /// <returns>The rendered grid as newline-separated rows.</returns>
        internal string RenderRegion(string regionId, int width, int height)
        {
            if (width <= 0 || height <= 0)
            {
                return string.Empty;
            }

            IWidget? widget = regionId switch
            {
                TuiLayoutMetrics.TranscriptRegion => _Context.Conversation,
                "pinnedprompt" => _Context.PromptPinned ? new PinnedPromptView(_Context.PinnedPrompt) : null,
                TuiLayoutMetrics.SidebarRegion => _Context.SidebarPane,
                TuiLayoutMetrics.FooterRegion => new FooterView(_Context, _Controllers),
                TuiLayoutMetrics.ComposerRegion => _Context.Composer,
                _ => (IWidget?)null
            };

            return widget == null ? string.Empty : Snapshot.RenderWidget(widget, width, height);
        }

        #endregion
    }
}
