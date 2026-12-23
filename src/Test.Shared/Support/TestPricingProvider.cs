namespace Test.Shared.Support
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Pricing;
    using Mux.Core.Telemetry;

    /// <summary>
    /// A third pricing provider defined entirely in the tests, to prove a provider is one class plus one registration:
    /// it serves fixed prices, counts its fetches, and can be told to fail.
    /// </summary>
    public sealed class TestPricingProvider : IPricingProvider
    {
        #region Private-Members

        private int _Fetches;

        #endregion

        #region Public-Members

        /// <inheritdoc />
        public string Name { get; set; } = "acme-prices";

        /// <inheritdoc />
        public string DisplayName => "Acme Prices";

        /// <inheritdoc />
        public string Description => "Fixed prices for tests.";

        /// <inheritdoc />
        public bool IsRemote => true;

        /// <inheritdoc />
        public bool SupportsEstimates => false;

        /// <summary>The prices served, by model id.</summary>
        public Dictionary<string, ModelPricing> Prices { get; } = new Dictionary<string, ModelPricing>(StringComparer.OrdinalIgnoreCase)
        {
            ["acme-large"] = new ModelPricing(1.25, 0.125, 5.0),
            ["claude-opus-5-5"] = new ModelPricing(3.0, 0.3, 15.0)
        };

        /// <summary>When set, the next fetches fail with this code.</summary>
        public string? FailWith { get; set; }

        /// <summary>How long each fetch takes. Default zero.</summary>
        public TimeSpan FetchDelay { get; set; } = TimeSpan.Zero;

        /// <summary>How many fetches ran.</summary>
        public int Fetches => Volatile.Read(ref _Fetches);

        #endregion

        #region Public-Methods

        /// <inheritdoc />
        public async Task<PricingSnapshot> FetchAsync(PricingFetchRequest request, CancellationToken token)
        {
            Interlocked.Increment(ref _Fetches);
            if (FetchDelay > TimeSpan.Zero) await Task.Delay(FetchDelay, token).ConfigureAwait(false);
            if (FailWith != null) throw new PricingProviderException(FailWith, "Acme failed with " + FailWith + ".");
            PricingSnapshot snapshot = new PricingSnapshot { Provider = Name, FetchedUtc = DateTime.UtcNow, SourceUrl = "https://acme.example.test" };
            foreach (KeyValuePair<string, ModelPricing> price in Prices)
            {
                PricingSnapshotEntry entry = new PricingSnapshotEntry { Model = price.Key, Provider = "acme", Pricing = price.Value };
                entry.ByProvider["acme"] = price.Value;
                snapshot.Models[price.Key] = entry;
            }

            return snapshot;
        }

        /// <inheritdoc />
        public Task<PricingEstimateResult> EstimateAsync(PricingFetchRequest request, IReadOnlyList<PricingEstimateItem> items, CancellationToken token)
        {
            throw new NotSupportedException("Acme does not estimate.");
        }

        #endregion
    }
}
