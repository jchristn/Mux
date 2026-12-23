namespace Mux.Core.Telemetry
{
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// Reports how much this machine has spent today (the local calendar day), for the daily spend cap and the
    /// <c>spendTodayAboveUsd</c> routing condition.
    /// </summary>
    public interface IDailySpendSource
    {
        /// <summary>
        /// Today's recorded spend in US dollars. Implementations never throw for a missing or unreadable store; they
        /// return 0.
        /// </summary>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The spend, 0 or more.</returns>
        Task<double> GetSpendTodayUsdAsync(CancellationToken token);
    }
}
