namespace Test.Shared.Suites.Routing
{
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Telemetry;

    /// <summary>
    /// A usage recorder that keeps every event in memory, for asserting usage record fields.
    /// </summary>
    public sealed class CapturingUsageRecorder : IUsageRecorder
    {
        #region Public-Members

        /// <summary>The recorded events, in order.</summary>
        public List<UsageEvent> Events { get; } = new List<UsageEvent>();

        #endregion

        #region Public-Methods

        /// <inheritdoc/>
        public void Record(UsageEvent usageEvent)
        {
            lock (Events) Events.Add(usageEvent);
        }

        /// <inheritdoc/>
        public Task FlushAsync(CancellationToken token)
        {
            return Task.CompletedTask;
        }

        #endregion
    }
}
