namespace Mux.Cli.App
{
    /// <summary>
    /// Region ids and fixed dimensions of the interactive shell's layout, shared by the shell and its
    /// collaborators.
    /// </summary>
    internal static class TuiLayoutMetrics
    {
        /// <summary>The transcript region id.</summary>
        internal const string TranscriptRegion = "transcript";

        /// <summary>The sidebar region id.</summary>
        internal const string SidebarRegion = "sidebar";

        /// <summary>The composer region id.</summary>
        internal const string ComposerRegion = "composer";

        /// <summary>The prompt-label region id.</summary>
        internal const string PromptLabelRegion = "promptlabel";

        /// <summary>The footer region id.</summary>
        internal const string FooterRegion = "footer";

        /// <summary>The queue-strip region id.</summary>
        internal const string QueueRegion = "queue";

        /// <summary>The pinned-prompt region id.</summary>
        internal const string PinnedPromptRegion = "pinnedprompt";

        /// <summary>The most rows the queue strip may take.</summary>
        internal const int MaxQueueStripRows = 7;

        /// <summary>The most rows the composer may grow to.</summary>
        internal const int MaxComposerRows = 8;

        /// <summary>The prompt label left of the composer.</summary>
        internal const string PromptText = "> ";

        /// <summary>The sidebar width in columns.</summary>
        internal const int SidebarWidth = 24;

        /// <summary>
        /// A one-column gutter kept clear between the transcript (and queue strip) on the left and the
        /// right-anchored sidebar, so the two panes never butt directly against each other. The sidebar stays
        /// anchored at <see cref="SidebarWidth"/>; the left panes simply reserve this extra column on their right.
        /// </summary>
        internal const int SidebarGap = 1;

        /// <summary>Terminal widths below this collapse the sidebar.</summary>
        internal const int CollapseThreshold = 100;
    }
}
