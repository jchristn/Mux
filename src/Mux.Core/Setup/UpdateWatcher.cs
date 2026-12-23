namespace Mux.Core.Setup
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Models;

    /// <summary>
    /// Keeps a long-running surface (the tray agent) told about updates: on start and then every
    /// <see cref="PollInterval"/> it runs the daily check when <see cref="UpdatePolicy"/> allows and the last attempt is
    /// a day old, then hands the cached answer to a callback. The network is used at most once a day; between checks it
    /// only reads <c>update-check.json</c>, so a check made by <c>mux update</c> or another surface shows up too.
    /// It never installs and never throws from its loop.
    /// <para>Thread safety: <see cref="Start"/> and <see cref="Dispose"/> may be called from any thread; the callback
    /// runs on a thread-pool thread.</para>
    /// </summary>
    public sealed class UpdateWatcher : IDisposable
    {
        #region Public-Members

        /// <summary>How often the record is re-read. Default 1 hour, clamped to 1 second through 1 day.</summary>
        public TimeSpan PollInterval
        {
            get => _PollInterval;
            set => _PollInterval = TimeSpan.FromTicks(Math.Clamp(value.Ticks, TimeSpan.FromSeconds(1).Ticks, TimeSpan.FromDays(1).Ticks));
        }

        #endregion

        #region Private-Members

        private readonly UpdateNotifier _Notifier;
        private readonly Func<UpdateSettings?> _Settings;
        private readonly Action<UpdateCheckResult> _OnResult;
        private readonly CancellationTokenSource _Stop = new CancellationTokenSource();
        private TimeSpan _PollInterval = TimeSpan.FromHours(1);
        private int _Started = 0;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Create a watcher.
        /// </summary>
        /// <param name="notifier">The notifier holding the check record. Required.</param>
        /// <param name="settings">Reads the current update settings on each pass (null counts as the defaults). Required.</param>
        /// <param name="onResult">Receives the cached answer after each pass. Required; exceptions it throws are ignored.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public UpdateWatcher(UpdateNotifier notifier, Func<UpdateSettings?> settings, Action<UpdateCheckResult> onResult)
        {
            _Notifier = notifier ?? throw new ArgumentNullException(nameof(notifier));
            _Settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _OnResult = onResult ?? throw new ArgumentNullException(nameof(onResult));
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Start the loop. Calling it again does nothing.
        /// </summary>
        /// <returns>The loop task, which ends when the watcher is disposed.</returns>
        public Task Start()
        {
            if (Interlocked.Exchange(ref _Started, 1) == 1) return Task.CompletedTask;
            return Task.Run(() => LoopAsync(_Stop.Token));
        }

        /// <summary>
        /// Stop the loop.
        /// </summary>
        public void Dispose()
        {
            try { _Stop.Cancel(); } catch (ObjectDisposedException) { }
        }

        #endregion

        #region Private-Methods

        private async Task LoopAsync(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    UpdateSettings? settings = null;
                    try { settings = _Settings(); } catch (Exception) { settings = null; }
                    await _Notifier.RefreshIfDueAsync(settings, token).ConfigureAwait(false);
                    if (token.IsCancellationRequested) return;
                    _OnResult(_Notifier.Cached());
                }
                catch (Exception)
                {
                    // A failed pass (offline, a bad record, a throwing callback) is retried on the next one.
                }

                try { await Task.Delay(_PollInterval, token).ConfigureAwait(false); }
                catch (OperationCanceledException) { return; }
            }
        }

        #endregion
    }
}
