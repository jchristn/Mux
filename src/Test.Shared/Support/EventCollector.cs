namespace Test.Shared.Support
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// Collects values raised on other threads (watcher events, socket frames) so a test can wait for one that
    /// matches, or confirm that none arrives within a window.
    /// </summary>
    /// <typeparam name="T">The value type.</typeparam>
    public sealed class EventCollector<T>
    {
        #region Private-Members

        private readonly object _Sync = new object();
        private readonly List<T> _Items = new List<T>();
        private readonly SemaphoreSlim _Signal = new SemaphoreSlim(0);

        #endregion

        #region Public-Members

        /// <summary>A copy of every value collected so far, in arrival order.</summary>
        public List<T> Items
        {
            get
            {
                lock (_Sync) return new List<T>(_Items);
            }
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Record a value. Safe to call from any thread.
        /// </summary>
        /// <param name="item">The value.</param>
        public void Add(T item)
        {
            lock (_Sync) _Items.Add(item);
            _Signal.Release();
        }

        /// <summary>
        /// Wait until a collected value matches.
        /// </summary>
        /// <param name="match">The condition.</param>
        /// <param name="timeout">How long to wait.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The first matching value, or the default when none arrived in time.</returns>
        public async Task<T?> WaitForAsync(Func<T, bool> match, TimeSpan timeout, CancellationToken token)
        {
            Stopwatch waited = Stopwatch.StartNew();
            while (true)
            {
                lock (_Sync)
                {
                    foreach (T item in _Items)
                    {
                        if (match(item)) return item;
                    }
                }

                TimeSpan left = timeout - waited.Elapsed;
                if (left <= TimeSpan.Zero) return default;
                await _Signal.WaitAsync(left, token).ConfigureAwait(false);
            }
        }

        #endregion
    }
}
