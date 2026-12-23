namespace Mux.Core.Agent
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Llm;
    using Mux.Core.Models;
    using Mux.Core.Telemetry;

    /// <summary>
    /// Tracks what a run spends, call by call, and stops it before the next model call once a spend cap is reached.
    /// Each call is priced with the model that answered it, so a run routed across endpoints is priced correctly. A
    /// model the pricing table has no price for counts as $0 and is reported once.
    /// <para>Thread safety: not thread-safe; one instance per run, used from the run's loop.</para>
    /// </summary>
    public sealed class SpendCapGuard
    {
        #region Private-Members

        private readonly LimitsSettings? _Limits;
        private readonly IDailySpendSource? _Daily;
        private readonly PricingTable? _Pricing;
        private readonly HashSet<string> _UnpricedReported = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private double _RunUsd = 0;
        private double _TodayBaseUsd = 0;
        private bool _Initialized = false;

        #endregion

        #region Public-Members

        /// <summary>True when a run or daily cap is set.</summary>
        public bool Enabled => _Limits != null && _Limits.Enabled;

        /// <summary>The run's spend so far, in US dollars.</summary>
        public double RunUsd => _RunUsd;

        /// <summary>Today's spend: earlier runs (read once at the start) plus this run, in US dollars.</summary>
        public double TodayUsd => _TodayBaseUsd + _RunUsd;

        /// <summary>True when any call so far had no price and was counted as $0.</summary>
        public bool HadUnpricedCall => _UnpricedReported.Count > 0;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="limits">The caps; null means none.</param>
        /// <param name="daily">Reads today's earlier spend; null counts earlier spend as 0.</param>
        /// <param name="pricing">Prices each call; null prices nothing (every call counts as $0, with no warning).</param>
        public SpendCapGuard(LimitsSettings? limits, IDailySpendSource? daily, PricingTable? pricing)
        {
            _Limits = limits?.Clone();
            _Daily = daily;
            _Pricing = pricing;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Read today's earlier spend once. Later calls do nothing.
        /// </summary>
        /// <param name="token">Cancellation token.</param>
        /// <returns>A task that completes when the spend is read.</returns>
        public async Task InitializeAsync(CancellationToken token)
        {
            if (_Initialized) return;
            _Initialized = true;
            if (_Daily == null) return;
            double usd = await _Daily.GetSpendTodayUsdAsync(token).ConfigureAwait(false);
            _TodayBaseUsd = double.IsNaN(usd) || usd < 0 ? 0 : usd;
        }

        /// <summary>
        /// Whether a cap is reached, checked before each model call.
        /// </summary>
        /// <returns>The reason the run must stop, or null to go on.</returns>
        public string? CheckBeforeCall()
        {
            if (!Enabled) return null;
            if (_Limits!.MaxRunUsd.HasValue && _RunUsd >= _Limits.MaxRunUsd.Value)
            {
                return "This run has spent " + Usd(_RunUsd) + ", reaching the per-run spend cap of " + Usd(_Limits.MaxRunUsd.Value) + " (limits.maxRunUsd). Stopping before the next model call.";
            }

            if (_Limits.MaxDailyUsd.HasValue && TodayUsd >= _Limits.MaxDailyUsd.Value)
            {
                return "Today's spend is " + Usd(TodayUsd) + ", reaching the daily spend cap of " + Usd(_Limits.MaxDailyUsd.Value) + " (limits.maxDailyUsd). Stopping before the next model call.";
            }

            return null;
        }

        /// <summary>
        /// Add one model call's cost.
        /// </summary>
        /// <param name="model">The model that answered.</param>
        /// <param name="usage">The call's token usage; null adds nothing.</param>
        /// <returns>A status event when a cap is set or the model is unpriced (first time only); otherwise null.</returns>
        public SpendStatusEvent? RecordCall(string? model, LlmUsage? usage)
        {
            string? unpriced = null;
            if (usage != null)
            {
                if (_Pricing != null && _Pricing.TryGetPricing(model, out _))
                {
                    double cost = _Pricing.ComputeCostUsd(model, usage.InputTokens, usage.CachedTokens, usage.OutputTokens);
                    if (!double.IsNaN(cost) && cost > 0) _RunUsd += cost;
                }
                else if (_Pricing != null && !String.IsNullOrEmpty(model) && _UnpricedReported.Add(model!))
                {
                    unpriced = model;
                }
            }

            if (!Enabled && unpriced == null) return null;
            return new SpendStatusEvent
            {
                RunUsd = _RunUsd,
                TodayUsd = TodayUsd,
                MaxRunUsd = _Limits?.MaxRunUsd,
                MaxDailyUsd = _Limits?.MaxDailyUsd,
                UnpricedModel = unpriced
            };
        }

        /// <summary>
        /// Format an amount as US dollars with cents (fractions of a cent keep four places).
        /// </summary>
        /// <param name="usd">The amount.</param>
        /// <returns>For example <c>$1.25</c> or <c>$0.0042</c>.</returns>
        public static string Usd(double usd)
        {
            return "$" + usd.ToString(usd != 0 && Math.Abs(usd) < 0.01 ? "0.0000" : "0.00", CultureInfo.InvariantCulture);
        }

        #endregion
    }
}
