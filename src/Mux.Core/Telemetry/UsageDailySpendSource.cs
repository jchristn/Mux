namespace Mux.Core.Telemetry
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Models;

    /// <summary>
    /// Reads today's spend from the usage telemetry database (<c>usage.db</c>), priced with the effective pricing
    /// table. Each call opens the database, sums the cost of calls since local midnight, and closes it. A disabled or
    /// unreadable database reports 0.
    /// <para>Thread safety: safe to call concurrently.</para>
    /// </summary>
    public sealed class UsageDailySpendSource : IDailySpendSource
    {
        #region Private-Members

        private readonly Func<UsageQueryService?> _QueryFactory;
        private readonly Func<DateTimeOffset> _Now;
        private readonly MuxSettings? _Settings;
        private readonly string? _ConfigDirectory;
        private readonly Func<PricingTable>? _Pricing;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate over a query service factory.
        /// </summary>
        /// <param name="queryFactory">Creates the query service, or returns null when telemetry is off. Required.</param>
        /// <param name="now">The clock; null uses the local time now.</param>
        /// <exception cref="ArgumentNullException"><paramref name="queryFactory"/> is null.</exception>
        public UsageDailySpendSource(Func<UsageQueryService?> queryFactory, Func<DateTimeOffset>? now = null)
        {
            _QueryFactory = queryFactory ?? throw new ArgumentNullException(nameof(queryFactory));
            _Now = now ?? (() => DateTimeOffset.Now);
        }

        /// <summary>
        /// A source over the configured usage database, priced with <paramref name="pricing"/>. The database is opened
        /// for each read and closed after it.
        /// </summary>
        /// <param name="settings">The settings (telemetry group). Null or telemetry off reports 0.</param>
        /// <param name="configDirectory">The configuration directory. Required.</param>
        /// <param name="pricing">Supplies the pricing table. Required.</param>
        /// <returns>The source.</returns>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public static UsageDailySpendSource FromSettings(MuxSettings? settings, string configDirectory, Func<PricingTable> pricing)
        {
            if (configDirectory == null) throw new ArgumentNullException(nameof(configDirectory));
            if (pricing == null) throw new ArgumentNullException(nameof(pricing));
            return new UsageDailySpendSource(settings, configDirectory, pricing);
        }

        private UsageDailySpendSource(MuxSettings? settings, string configDirectory, Func<PricingTable> pricing)
        {
            _QueryFactory = () => null;
            _Now = () => DateTimeOffset.Now;
            _Settings = settings;
            _ConfigDirectory = configDirectory;
            _Pricing = pricing;
        }

        #endregion

        #region Public-Methods

        /// <inheritdoc/>
        public async Task<double> GetSpendTodayUsdAsync(CancellationToken token)
        {
            DateTimeOffset now = _Now();
            DateTimeOffset midnight = new DateTimeOffset(now.Year, now.Month, now.Day, 0, 0, 0, now.Offset);
            UsageFilter filter = new UsageFilter { FromUnixMs = midnight.ToUnixTimeMilliseconds(), ToUnixMs = now.ToUnixTimeMilliseconds() + 1 };
            try
            {
                if (_ConfigDirectory != null)
                {
                    using (UsageTelemetry telemetry = UsageTelemetry.Create(_Settings, _ConfigDirectory, null))
                    {
                        UsageQueryService? owned = telemetry.CreateQueryService(_Pricing!);
                        return owned == null ? 0 : await SumAsync(owned, filter, token).ConfigureAwait(false);
                    }
                }

                UsageQueryService? query = _QueryFactory();
                return query == null ? 0 : await SumAsync(query, filter, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                // A missing or unreadable database never blocks a run; it counts as nothing spent.
                return 0;
            }
        }

        #endregion

        #region Private-Methods

        private static async Task<double> SumAsync(UsageQueryService query, UsageFilter filter, CancellationToken token)
        {
            UsageSummary summary = await query.GetSummaryAsync(filter, token).ConfigureAwait(false);
            double cost = summary.Metrics?.CostUsd ?? 0;
            return double.IsNaN(cost) || cost < 0 ? 0 : cost;
        }

        #endregion
    }
}
