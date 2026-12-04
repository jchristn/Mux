namespace Mux.Cli.App
{
    using System.Threading;
    using TUIKit.Hosting;

    /// <summary>
    /// The narrow surface the interactive shell (<see cref="MuxTuiApp"/>) offers its collaborators: the hosting
    /// application (modals, notifications, posting to the UI thread), the sync object, the shutdown token,
    /// transcript notices, and sidebar, footer, and layout refresh.
    /// </summary>
    internal interface ITuiShell
    {
        /// <summary>The TUIKit application hosting the shell.</summary>
        TuiApplication App { get; }

        /// <summary>The object guarding the shared conversation, queue, and layout state.</summary>
        object Sync { get; }

        /// <summary>Cancelled when the shell is disposed.</summary>
        CancellationToken ShutdownToken { get; }

        /// <summary>Writes a dim notice line to the transcript.</summary>
        /// <param name="text">The notice text.</param>
        void WriteNotice(string text);

        /// <summary>Writes a notice line to the transcript from any thread.</summary>
        /// <param name="text">The notice text.</param>
        void PostNotice(string text);

        /// <summary>Writes the session header to the transcript.</summary>
        void WriteHeader();

        /// <summary>Redraws the sidebar.</summary>
        void RefreshSidebar();

        /// <summary>Redraws the footer hint.</summary>
        void RefreshFooter();

        /// <summary>Rebuilds both layout variants and re-applies the active one. The caller must hold <see cref="Sync"/>.</summary>
        void RebuildLayoutNoLock();

        /// <summary>Resizes the composer to its content after an edit and refreshes completion.</summary>
        void RefreshComposerLayout();

        /// <summary>Redraws the queue strip above the composer, resizing it when needed.</summary>
        void UpdateQueueStrip();

        /// <summary>Toggles the sidebar.</summary>
        void ToggleSidebar();

        /// <summary>Opens the command menu.</summary>
        void OpenCommandMenu();

        /// <summary>Asks the user to confirm exiting.</summary>
        void RequestQuit();
    }
}
