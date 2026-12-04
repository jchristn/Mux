namespace Mux.Server.Administration
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Models;
    using Mux.Server.Models;
    using WatsonWebserver.Core;

    /// <summary>
    /// The local server's administration state: <c>requests.db</c> with request history and the audit log, the
    /// per-request capture and audit hook, retention pruning, the settings that changed since start and need a restart,
    /// and the restart request a host may honor. <see cref="MuxServer"/> creates one, opens it on start, and calls
    /// <see cref="CompleteRequestAsync"/> after every request. When <c>requests.db</c> cannot be opened the server still
    /// runs: history and audit routes answer with empty pages and nothing is recorded.
    /// <para>Thread safety: every member is safe to call concurrently.</para>
    /// </summary>
    public sealed class ServerAdministration : IDisposable
    {
        #region Public-Members

        /// <summary>
        /// The open database, or null before <see cref="Open"/> or when it failed.
        /// </summary>
        public RequestsDatabase? Database { get; private set; }

        /// <summary>
        /// Request history, or null when the database is not open.
        /// </summary>
        public RequestHistoryStore? RequestHistory { get; private set; }

        /// <summary>
        /// The audit recorder, or null when the database is not open.
        /// </summary>
        public AuditRecorder? Audit { get; private set; }

        /// <summary>
        /// The REST settings the server runs with. Live request history changes are applied to
        /// <see cref="RestServerSettings.RequestHistory"/> here.
        /// </summary>
        public RestServerSettings Running { get; }

        /// <summary>
        /// Days audit records are kept. Clamped to 1-3650. Defaults to 90.
        /// </summary>
        public int AuditRetentionDays
        {
            get { return _AuditRetentionDays; }
            set { _AuditRetentionDays = Math.Clamp(value, 1, 3650); }
        }

        /// <summary>
        /// Raised (on a thread-pool thread, shortly after the request that asked for it has answered) when a restart is
        /// requested through <c>POST /v3.0/api/restart</c>. The host that runs the server subscribes and restarts it:
        /// the tray agent and the desktop app restart their embedded server, and <c>mux serve</c> stops its server and
        /// starts it again in the same process. With no subscriber the route answers <c>409 RestartUnavailable</c>.
        /// </summary>
        public event EventHandler? RestartRequested;

        /// <summary>
        /// Whether a host has subscribed to <see cref="RestartRequested"/>.
        /// </summary>
        public bool RestartAvailable
        {
            get { return RestartRequested != null; }
        }

        /// <summary>
        /// Setting paths saved since the server started whose new value applies only after a restart.
        /// </summary>
        public IReadOnlyList<string> PendingRestart
        {
            get
            {
                lock (_Sync) { return new List<string>(_PendingRestart); }
            }
        }

        #endregion

        #region Private-Members

        private readonly Action<string>? _Logger;
        private readonly object _Sync = new object();
        private readonly List<string> _PendingRestart = new List<string>();
        private Timer? _PruneTimer;
        private int _AuditRetentionDays = 90;
        private int _RestartRequested;
        private bool _Disposed;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate. Nothing is opened until <see cref="Open"/>.
        /// </summary>
        /// <param name="running">The REST settings the server runs with.</param>
        /// <param name="logger">Optional log sink.</param>
        /// <exception cref="ArgumentNullException">running is null.</exception>
        public ServerAdministration(RestServerSettings running, Action<string>? logger = null)
        {
            Running = running ?? throw new ArgumentNullException(nameof(running));
            _Logger = logger;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Open <c>requests.db</c> and start hourly retention pruning. A failure is logged and leaves the stores null.
        /// </summary>
        /// <param name="configDirectory">The configuration directory holding <c>requests.db</c>.</param>
        /// <returns>True when the database opened.</returns>
        public bool Open(string configDirectory)
        {
            if (Database != null) return true;
            try
            {
                RequestsDatabase db = new RequestsDatabase(Path.Combine(configDirectory, RequestsDatabase.FileName), _Logger);
                Database = db;
                RequestHistory = new RequestHistoryStore(db);
                Audit = new AuditRecorder(new AuditStore(db), _Logger);
                _PruneTimer = new Timer(_ => { _ = PruneAsync(CancellationToken.None); }, null, TimeSpan.FromSeconds(10), TimeSpan.FromHours(1));
                return true;
            }
            catch (Exception e)
            {
                _Logger?.Invoke("[MuxServer] request history and audit are off: requests.db could not be opened: " + e.Message);
                return false;
            }
        }

        /// <summary>
        /// Record a finished request in request history and, when it is an audit event, in the audit log. Never throws.
        /// </summary>
        /// <param name="ctx">The request, after its response was sent.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>Task.</returns>
        public async Task CompleteRequestAsync(HttpContextBase ctx, CancellationToken token)
        {
            if (ctx == null || Database == null) return;
            try
            {
                RequestHistoryEntry? entry = RequestCapture.Build(ctx, Running.RequestHistory);
                if (entry != null && RequestHistory != null) await RequestHistory.InsertAsync(entry, token).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                _Logger?.Invoke("[MuxServer] request history capture failed: " + e.Message);
            }

            try
            {
                if (Audit != null) await Audit.ObserveAsync(ctx, token).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                _Logger?.Invoke("[MuxServer] audit failed: " + e.Message);
            }
        }

        /// <summary>
        /// Apply retention: request history by <see cref="RequestHistorySettings.RetentionDays"/> and
        /// <see cref="RequestHistorySettings.MaxEntries"/>, audit by <see cref="AuditRetentionDays"/>. Never throws.
        /// </summary>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The number of rows deleted.</returns>
        public async Task<int> PruneAsync(CancellationToken token)
        {
            int deleted = 0;
            try
            {
                if (RequestHistory != null) deleted += await RequestHistory.PruneAsync(Running.RequestHistory.RetentionDays, Running.RequestHistory.MaxEntries, token).ConfigureAwait(false);
                if (Audit != null) deleted += await Audit.Store.PruneAsync(AuditRetentionDays, token).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                _Logger?.Invoke("[MuxServer] request history pruning failed: " + e.Message);
            }

            return deleted;
        }

        /// <summary>
        /// Note setting paths that were saved but apply only after a restart.
        /// </summary>
        /// <param name="paths">The paths; null is ignored.</param>
        public void MarkPendingRestart(IEnumerable<string>? paths)
        {
            if (paths == null) return;
            lock (_Sync)
            {
                foreach (string path in paths)
                {
                    if (!String.IsNullOrWhiteSpace(path) && !_PendingRestart.Contains(path)) _PendingRestart.Add(path);
                }
            }
        }

        /// <summary>
        /// Ask the host to restart the server: <see cref="RestartRequested"/> is raised once, 250 ms later, so the
        /// answer to the request reaches the caller first. Later calls before the restart are ignored.
        /// </summary>
        /// <returns>False when no host subscribed (nothing happens); true otherwise.</returns>
        public bool RequestRestart()
        {
            EventHandler? handler = RestartRequested;
            if (handler == null) return false;
            if (Interlocked.Exchange(ref _RestartRequested, 1) == 1) return true;
            _ = Task.Run(async () =>
            {
                await Task.Delay(250, CancellationToken.None).ConfigureAwait(false);
                try { handler(this, EventArgs.Empty); }
                catch (Exception e) { _Logger?.Invoke("[MuxServer] restart handler failed: " + e.Message); }
            }, CancellationToken.None);
            return true;
        }

        /// <summary>
        /// Stop pruning and close the database.
        /// </summary>
        public void Dispose()
        {
            if (_Disposed) return;
            _Disposed = true;
            try { _PruneTimer?.Dispose(); } catch (Exception) { }
            try { Database?.Dispose(); } catch (Exception) { }
        }

        #endregion
    }
}
