namespace Test.Shared.Suites.Spend
{
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Telemetry;

    /// <summary>
    /// A usage recorder that stamps and buffers events (as the real recorder does) and writes them to a
    /// <see cref="SqliteUsageStore"/> on demand.
    /// </summary>
    public sealed class DirectRecorder : IUsageRecorder
    {
        #region Private-Members

        private readonly SqliteUsageStore _Store;
        private readonly List<UsageEvent> _Pending = new List<UsageEvent>();

        #endregion

        #region Constructors-and-Factories

        /// <summary>Instantiate.</summary>
        /// <param name="store">The store to write to.</param>
        public DirectRecorder(SqliteUsageStore store)
        {
            _Store = store;
        }

        #endregion

        #region Public-Methods

        /// <inheritdoc/>
        public void Record(UsageEvent usageEvent)
        {
            if (usageEvent.TimestampUnixMs <= 0) usageEvent.TimestampUnixMs = System.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            lock (_Pending) _Pending.Add(usageEvent);
        }

        /// <inheritdoc/>
        public Task FlushAsync(CancellationToken token)
        {
            return DrainAsync(token);
        }

        /// <summary>Writes the buffered events.</summary>
        /// <param name="token">Cancellation token.</param>
        /// <returns>A task.</returns>
        public async Task DrainAsync(CancellationToken token)
        {
            List<UsageEvent> batch;
            lock (_Pending)
            {
                batch = new List<UsageEvent>(_Pending);
                _Pending.Clear();
            }

            await _Store.InsertBatchAsync(batch, token).ConfigureAwait(false);
        }

        #endregion
    }
}
