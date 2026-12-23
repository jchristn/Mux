namespace Mux.Core.Telemetry
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// A daily spend source that always reports the same amount, for tests and for callers that track spend elsewhere.
    /// <para>Thread safety: immutable.</para>
    /// </summary>
    public sealed class FixedDailySpendSource : IDailySpendSource
    {
        #region Private-Members

        private readonly double _Usd;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="usd">The amount to report; negative or NaN becomes 0.</param>
        public FixedDailySpendSource(double usd)
        {
            _Usd = double.IsNaN(usd) || usd < 0 ? 0 : usd;
        }

        #endregion

        #region Public-Methods

        /// <inheritdoc/>
        public Task<double> GetSpendTodayUsdAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return Task.FromResult(_Usd);
        }

        #endregion
    }
}
