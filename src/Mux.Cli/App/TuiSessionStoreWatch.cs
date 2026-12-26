namespace Mux.Cli.App
{
    using System;
    using Mux.Core.Sessions;

    /// <summary>
    /// Watches the shared session store so a turn or rename written by any other surface reloads the open conversation.
    /// </summary>
    internal sealed class TuiSessionStoreWatch : IDisposable
    {
        #region Private-Members

        private readonly TuiContext _Context;
        private readonly TuiControllers _Controllers;
        private SessionStoreWatcher? _StoreWatcher;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiSessionStoreWatch"/> class.
        /// </summary>
        /// <param name="context">The state shared by the shell and its collaborators. Must not be null.</param>
        /// <param name="controllers">The shell's collaborators. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        internal TuiSessionStoreWatch(TuiContext context, TuiControllers controllers)
        {
            _Context = context ?? throw new ArgumentNullException(nameof(context));
            _Controllers = controllers ?? throw new ArgumentNullException(nameof(controllers));
        }

        #endregion

        #region Internal-Members

        /// <summary>Whether the store is being watched.</summary>
        internal bool IsWatching => _StoreWatcher != null;

        /// <summary>
        /// Starts watching when the shell has a session store; otherwise does nothing.
        /// </summary>
        internal void Start()
        {
            // Watch the shared session store directly, so a turn written by ANY other surface (server-driven or
            // in-process) reloads the open conversation here, independent of the WebSocket hub, which is only a
            // best-effort accelerator. This is the reliable path: every surface shares these files.
            if (_Context.Store != null)
            {
                Mux.Core.Sessions.SessionStoreWatcher watcher = new Mux.Core.Sessions.SessionStoreWatcher(_Context.Store.RootDirectory);
                watcher.Changed += id =>
                {
                    SyncDiagnostics.Log("WATCH changed id=" + id + " active=" + _Context.ActiveSessionId + " match=" + string.Equals(id, _Context.ActiveSessionId, StringComparison.Ordinal)); // i18n: ignore
                    if (string.Equals(id, _Context.ActiveSessionId, StringComparison.Ordinal))
                    {
                        _ = _Controllers.Session.ReloadMirroredSessionAsync(id);

                        // A rename on another surface (desktop, web, mobile) changes no history, so the reload above
                        // skips it; follow the pinned name into the terminal tab separately.
                        _ = _Controllers.SessionMetadata.SyncTerminalTitleFromStoreAsync(id);
                    }
                };
                watcher.Start();
                _StoreWatcher = watcher;
            }
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            try { _StoreWatcher?.Dispose(); } catch (Exception) { }
        }

        #endregion
    }
}
