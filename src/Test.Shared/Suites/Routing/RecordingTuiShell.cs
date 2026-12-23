namespace Test.Shared.Suites.Routing
{
    using System.Collections.Generic;
    using System.Threading;
    using Mux.Cli.App;
    using TUIKit.Hosting;

    /// <summary>
    /// A shell for command tests that records notices and sidebar refreshes and does nothing else.
    /// </summary>
    internal sealed class RecordingTuiShell : ITuiShell
    {
        /// <summary>The notices written, in order.</summary>
        public List<string> Notices { get; } = new List<string>();

        /// <summary>How many times the sidebar was refreshed.</summary>
        public int SidebarRefreshes { get; private set; }

        /// <inheritdoc/>
        public TuiApplication App => null!;

        /// <inheritdoc/>
        public object Sync { get; } = new object();

        /// <inheritdoc/>
        public CancellationToken ShutdownToken => CancellationToken.None;

        /// <inheritdoc/>
        public void WriteNotice(string text) { lock (Notices) Notices.Add(text); }

        /// <inheritdoc/>
        public void PostNotice(string text) { WriteNotice(text); }

        /// <inheritdoc/>
        public void WriteHeader() { }

        /// <inheritdoc/>
        public void RefreshSidebar() { SidebarRefreshes++; }

        /// <inheritdoc/>
        public void RefreshFooter() { }

        /// <inheritdoc/>
        public void RebuildLayoutNoLock() { }

        /// <inheritdoc/>
        public void RefreshComposerLayout() { }

        /// <inheritdoc/>
        public void UpdateQueueStrip() { }

        /// <inheritdoc/>
        public void ToggleSidebar() { }

        /// <inheritdoc/>
        public void OpenCommandMenu() { }

        /// <inheritdoc/>
        public void RequestQuit() { }
    }
}
